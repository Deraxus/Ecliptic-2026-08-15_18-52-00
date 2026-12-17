using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Ecliptic.PlayerData;
using Ecliptic.PlayerServer;
using Npgsql;

string Setting(string name) => Environment.GetEnvironmentVariable(name)
    ?? throw new InvalidOperationException($"{name} is required.");

var token = Setting("ECLIPTIC_DEV_TOKEN");
if (token.Length < 32)
    throw new InvalidOperationException("The development token must be random and at least 32 characters long.");

var port = int.Parse(Environment.GetEnvironmentVariable("ECLIPTIC_DEV_PORT") ?? "5087");
var playerId = Guid.Parse(Setting("ECLIPTIC_DEV_PLAYER"));
var json = new JsonSerializerOptions(JsonSerializerDefaults.Web) { IncludeFields = true };
var published = JsonSerializer.Deserialize<ChapterCatalogDocument>(await File.ReadAllTextAsync(Setting("ECLIPTIC_CATALOG")), json);
var rules = new ChapterRules(published);
await using var database = NpgsqlDataSource.Create(Setting("ECLIPTIC_DB"));
var store = new PlayerStore(database, playerId, json);
await store.Initialize(CancellationToken.None);

var builder = WebApplication.CreateBuilder(args);
builder.WebHost.ConfigureKestrel(options =>
{
    options.Listen(System.Net.IPAddress.Loopback, port);
    options.Limits.MaxRequestBodySize = 32 * 1024;
});
builder.Services.ConfigureHttpJsonOptions(options => options.SerializerOptions.IncludeFields = true);
var app = builder.Build();

var credential = Encoding.UTF8.GetBytes("Bearer " + token);
app.Use(async (context, next) =>
{
    if (!CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(context.Request.Headers.Authorization.ToString()), credential))
    {
        context.Response.StatusCode = 401;
        return;
    }

    try
    {
        await next(context);
    }
    catch (PlayerRequestException exception)
    {
        context.Response.StatusCode = exception.Status;
        await context.Response.WriteAsJsonAsync(new { error = exception.Message });
    }
});

app.MapGet("/v1/me", store.ReadProfile);
app.MapPost("/v1/chapters/purchase", async (ChapterPurchase request, CancellationToken cancellationToken) =>
{
    await store.Purchase(FindChapter(request.storyId, request.chapterId), request.expectedPrice, cancellationToken);
    return await store.ReadProfile(cancellationToken);
});
app.MapPost("/v1/chapters/complete", async (ChapterCompletion request, CancellationToken cancellationToken) =>
{
    if (!Guid.TryParseExact(request.runId, "N", out var runId) || runId == Guid.Empty ||
        string.IsNullOrEmpty(request.revision) || request.answers == null || request.answers.Length > 512)
        throw new PlayerRequestException(400, "invalid_completion");

    await store.Complete(FindChapter(request.storyId, request.chapterId), request, runId, cancellationToken);
    return await store.ReadProfile(cancellationToken);
});
app.MapPut("/v1/chapters/checkpoint", async (ChapterCheckpoint request, CancellationToken cancellationToken) =>
{
    if (!Guid.TryParseExact(request.runId, "N", out var runId) || runId == Guid.Empty ||
        string.IsNullOrEmpty(request.revision) || request.frame < ChapterCheckpoint.Epigraph ||
        request.position < 0 || request.answers == null || request.answers.Length > 512)
        throw new PlayerRequestException(400, "invalid_checkpoint");

    await store.SaveCheckpoint(FindChapter(request.storyId, request.chapterId), request, runId, cancellationToken);
    return await store.ReadProfile(cancellationToken);
});
await app.RunAsync();

PublishedChapter FindChapter(string storyId, string chapterId) =>
    rules.Find(storyId, chapterId) ?? throw new PlayerRequestException(404, "chapter_not_found");
