using System.Text.Json;
using Ecliptic.PlayerData;
using Npgsql;

namespace Ecliptic.PlayerServer;

internal sealed class PlayerRequestException(int status, string message) : Exception(message)
{
    public int Status { get; } = status;
}

internal sealed class PlayerStore(NpgsqlDataSource database, Guid playerId, JsonSerializerOptions json)
{
    public async Task Initialize(CancellationToken cancellationToken)
    {
        var schema = await File.ReadAllTextAsync(Path.Combine(AppContext.BaseDirectory, "schema.sql"), cancellationToken);
        await using var connection = await database.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        await using var command = Command(connection, transaction, schema + """
            WITH new_player AS (
                INSERT INTO players (player_id, diamonds) VALUES (@player, 100)
                ON CONFLICT (player_id) DO NOTHING RETURNING player_id
            )
            INSERT INTO diamond_entry (player_id, delta, reason)
                SELECT player_id, 100, 'development_credit' FROM new_player;
            """);
        await command.ExecuteNonQueryAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    public async Task<PlayerProfile> ReadProfile(CancellationToken cancellationToken)
    {
        await using var connection = await database.OpenConnectionAsync(cancellationToken);
        await using var command = Command(connection, null, """
            WITH latest AS (
                SELECT DISTINCT ON (story_id, chapter_id) story_id, chapter_id, stats
                FROM chapter_result WHERE player_id = @player
                ORDER BY story_id, chapter_id, result_order DESC
            ), owned AS (
                SELECT story_id, chapter_id FROM chapter_purchase WHERE player_id = @player
            ), saved AS (
                SELECT story_id, chapter_id, jsonb_build_object(
                    'storyId', story_id, 'chapterId', chapter_id,
                    'runId', replace(run_id::text, '-', ''), 'revision', revision,
                    'frame', frame, 'position', position, 'answers', answer_log
                ) AS checkpoint
                FROM chapter_checkpoint WHERE player_id = @player
            )
            SELECT diamonds, COALESCE((
                SELECT jsonb_agg(jsonb_build_object(
                    'storyId', story_id, 'chapterId', chapter_id,
                    'purchased', owned.chapter_id IS NOT NULL,
                    'completed', latest.chapter_id IS NOT NULL,
                    'stats', COALESCE(latest.stats, '[]'::jsonb),
                    'checkpoint', saved.checkpoint
                ) ORDER BY story_id, chapter_id)
                FROM owned FULL JOIN latest USING (story_id, chapter_id)
                FULL JOIN saved USING (story_id, chapter_id)
            ), '[]'::jsonb)::text
            FROM players WHERE player_id = @player;
            """);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        await reader.ReadAsync(cancellationToken);
        return new PlayerProfile
        {
            diamonds = reader.GetInt32(0),
            chapters = JsonSerializer.Deserialize<PlayerChapter[]>(reader.GetString(1), json)
        };
    }

    public async Task SaveCheckpoint(PublishedChapter chapter, ChapterCheckpoint checkpoint, Guid runId,
        CancellationToken cancellationToken)
    {
        if (checkpoint.revision != chapter.revision)
            throw new PlayerRequestException(409, "chapter_revision_mismatch");
        if (!ChapterRules.CanResume(chapter, checkpoint))
            throw new PlayerRequestException(422, "invalid_chapter_route");

        await using var connection = await database.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        await LockPlayer(connection, transaction, cancellationToken);
        await CheckChapterAccess(connection, transaction, chapter, cancellationToken);
        await using var command = ForChapter(connection, transaction, chapter, """
            INSERT INTO chapter_checkpoint (player_id, story_id, chapter_id, run_id, revision, frame, position, answer_log)
            SELECT @player, @story, @chapter, @run, @revision, @frame, @position, CAST(@answers AS jsonb)
            WHERE NOT EXISTS (SELECT 1 FROM chapter_result WHERE player_id = @player AND run_id = @run)
            ON CONFLICT (player_id, story_id, chapter_id) DO UPDATE SET
                run_id = EXCLUDED.run_id, revision = EXCLUDED.revision, frame = EXCLUDED.frame,
                position = EXCLUDED.position, answer_log = EXCLUDED.answer_log;
            """);
        command.Parameters.AddWithValue("run", runId);
        command.Parameters.AddWithValue("revision", checkpoint.revision);
        command.Parameters.AddWithValue("frame", checkpoint.frame);
        command.Parameters.AddWithValue("position", checkpoint.position);
        command.Parameters.AddWithValue("answers", JsonSerializer.Serialize(checkpoint.answers, json));
        if (await command.ExecuteNonQueryAsync(cancellationToken) == 0)
            throw new PlayerRequestException(409, "run_already_completed");
        await transaction.CommitAsync(cancellationToken);
    }

    public async Task Purchase(PublishedChapter chapter, int expectedPrice, CancellationToken cancellationToken)
    {
        await using var connection = await database.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        var balance = await LockPlayer(connection, transaction, cancellationToken);
        if (await OwnsChapter(connection, transaction, chapter, cancellationToken))
            return;

        await CheckPrerequisites(connection, transaction, chapter, cancellationToken);
        if (chapter.price <= 0 || expectedPrice != chapter.price)
            throw new PlayerRequestException(409, "price_changed");
        if (balance < chapter.price)
            throw new PlayerRequestException(409, "insufficient_diamonds");

        await using var command = ForChapter(connection, transaction, chapter, """
            INSERT INTO chapter_purchase (player_id, story_id, chapter_id, price)
                VALUES (@player, @story, @chapter, @price);
            UPDATE players SET diamonds = diamonds - @price WHERE player_id = @player;
            INSERT INTO diamond_entry (player_id, delta, reason, story_id, chapter_id)
                VALUES (@player, -@price, 'chapter_purchase', @story, @chapter);
            """);
        command.Parameters.AddWithValue("price", chapter.price);
        await command.ExecuteNonQueryAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    public async Task Complete(PublishedChapter chapter, ChapterCompletion request, Guid runId, CancellationToken cancellationToken)
    {
        await using var connection = await database.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        await LockPlayer(connection, transaction, cancellationToken);
        var answerLog = JsonSerializer.Serialize(request.answers, json);

        await using (var existing = ForChapter(connection, transaction, chapter, """
            SELECT story_id = @story AND chapter_id = @chapter AND revision = @revision
                   AND answer_log = CAST(@answers AS jsonb)
            FROM chapter_result WHERE player_id = @player AND run_id = @run;
            """))
        {
            AddRunParameters(existing);
            var matches = await existing.ExecuteScalarAsync(cancellationToken);
            if (matches is true)
                return;
            if (matches is false)
                throw new PlayerRequestException(409, "run_id_already_used");
        }

        if (request.revision != chapter.revision)
            throw new PlayerRequestException(409, "chapter_revision_mismatch");
        await CheckChapterAccess(connection, transaction, chapter, cancellationToken);

        var stats = ChapterRules.Evaluate(chapter, request.answers)
            ?? throw new PlayerRequestException(422, "invalid_chapter_route");
        await using var insert = ForChapter(connection, transaction, chapter, """
            INSERT INTO chapter_result (player_id, run_id, story_id, chapter_id, revision, answer_log, stats)
                VALUES (@player, @run, @story, @chapter, @revision, CAST(@answers AS jsonb), CAST(@stats AS jsonb));
            DELETE FROM chapter_checkpoint
                WHERE player_id = @player AND story_id = @story AND chapter_id = @chapter AND run_id = @run;
            """);
        AddRunParameters(insert);
        insert.Parameters.AddWithValue("stats", JsonSerializer.Serialize(stats, json));
        await insert.ExecuteNonQueryAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        void AddRunParameters(NpgsqlCommand command)
        {
            command.Parameters.AddWithValue("run", runId);
            command.Parameters.AddWithValue("revision", request.revision);
            command.Parameters.AddWithValue("answers", answerLog);
        }
    }

    private async Task CheckChapterAccess(NpgsqlConnection connection, NpgsqlTransaction transaction, PublishedChapter chapter,
        CancellationToken cancellationToken)
    {
        await CheckPrerequisites(connection, transaction, chapter, cancellationToken);
        if (chapter.price > 0 && !await OwnsChapter(connection, transaction, chapter, cancellationToken))
            throw new PlayerRequestException(409, "purchase_required");
    }

    private async Task CheckPrerequisites(NpgsqlConnection connection, NpgsqlTransaction transaction, PublishedChapter chapter,
        CancellationToken cancellationToken)
    {
        await using var command = Command(connection, transaction, """
            SELECT count(DISTINCT chapter_id)
            FROM chapter_result
            WHERE player_id = @player AND story_id = @story AND chapter_id = ANY(@required);
            """);
        command.Parameters.AddWithValue("story", chapter.storyId);
        command.Parameters.AddWithValue("required", chapter.prerequisites);
        if ((long)await command.ExecuteScalarAsync(cancellationToken) != chapter.prerequisites.Length)
            throw new PlayerRequestException(409, "previous_chapter_required");
    }

    private async Task<bool> OwnsChapter(NpgsqlConnection connection, NpgsqlTransaction transaction, PublishedChapter chapter,
        CancellationToken cancellationToken)
    {
        await using var command = ForChapter(connection, transaction, chapter, """
            SELECT EXISTS (SELECT 1 FROM chapter_purchase
                           WHERE player_id = @player AND story_id = @story AND chapter_id = @chapter);
            """);
        return (bool)await command.ExecuteScalarAsync(cancellationToken);
    }

    private async Task<int> LockPlayer(NpgsqlConnection connection, NpgsqlTransaction transaction, CancellationToken cancellationToken)
    {
        await using var command = Command(connection, transaction, "SELECT diamonds FROM players WHERE player_id = @player FOR UPDATE;");
        return (int)await command.ExecuteScalarAsync(cancellationToken);
    }

    private NpgsqlCommand Command(NpgsqlConnection connection, NpgsqlTransaction transaction, string sql)
    {
        var command = new NpgsqlCommand(sql, connection, transaction);
        command.Parameters.AddWithValue("player", playerId);
        return command;
    }

    private NpgsqlCommand ForChapter(NpgsqlConnection connection, NpgsqlTransaction transaction, PublishedChapter chapter, string sql)
    {
        var command = Command(connection, transaction, sql);
        command.Parameters.AddWithValue("story", chapter.storyId);
        command.Parameters.AddWithValue("chapter", chapter.chapterId);
        return command;
    }
}
