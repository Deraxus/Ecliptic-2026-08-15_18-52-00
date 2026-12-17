CREATE TABLE IF NOT EXISTS players (
    player_id uuid PRIMARY KEY,
    diamonds integer NOT NULL CHECK (diamonds >= 0)
);

CREATE TABLE IF NOT EXISTS chapter_purchase (
    player_id uuid NOT NULL REFERENCES players(player_id),
    story_id text NOT NULL,
    chapter_id text NOT NULL,
    price integer NOT NULL CHECK (price > 0),
    purchased_at timestamptz NOT NULL DEFAULT now(),
    PRIMARY KEY (player_id, story_id, chapter_id)
);

CREATE TABLE IF NOT EXISTS diamond_entry (
    entry_id bigint GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    player_id uuid NOT NULL REFERENCES players(player_id),
    delta integer NOT NULL CHECK (delta <> 0),
    reason text NOT NULL,
    story_id text,
    chapter_id text,
    created_at timestamptz NOT NULL DEFAULT now(),
    UNIQUE (player_id, story_id, chapter_id),
    FOREIGN KEY (player_id, story_id, chapter_id) REFERENCES chapter_purchase(player_id, story_id, chapter_id)
);

CREATE TABLE IF NOT EXISTS chapter_result (
    result_order bigint GENERATED ALWAYS AS IDENTITY,
    player_id uuid NOT NULL REFERENCES players(player_id),
    run_id uuid NOT NULL,
    story_id text NOT NULL,
    chapter_id text NOT NULL,
    revision text NOT NULL,
    answer_log jsonb NOT NULL,
    stats jsonb NOT NULL,
    completed_at timestamptz NOT NULL DEFAULT now(),
    PRIMARY KEY (player_id, run_id)
);

CREATE INDEX IF NOT EXISTS chapter_result_latest
    ON chapter_result (player_id, story_id, chapter_id, result_order DESC);

CREATE TABLE IF NOT EXISTS chapter_checkpoint (
    player_id uuid NOT NULL REFERENCES players(player_id),
    story_id text NOT NULL,
    chapter_id text NOT NULL,
    run_id uuid NOT NULL,
    revision text NOT NULL,
    frame integer NOT NULL CHECK (frame >= -2),
    position integer NOT NULL CHECK (position >= 0),
    answer_log jsonb NOT NULL,
    PRIMARY KEY (player_id, story_id, chapter_id)
);
