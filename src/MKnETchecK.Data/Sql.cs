namespace MKnETchecK.Data;

/// <summary>Todas las sentencias SQL en un solo sitio (facilita revisarlas y probarlas).</summary>
internal static class Sql
{
    public const string CreateCheckers = """
        CREATE TABLE IF NOT EXISTS checkers (
            id TEXT PRIMARY KEY NOT NULL,
            sort_order INTEGER NOT NULL DEFAULT 0,
            json TEXT NOT NULL
        );
        """;
    public const string CreateSettings = """
        CREATE TABLE IF NOT EXISTS settings (
            key TEXT PRIMARY KEY NOT NULL,
            value TEXT NOT NULL
        );
        """;
    public const string CreateEvents = """
        CREATE TABLE IF NOT EXISTS events (
            id INTEGER PRIMARY KEY AUTOINCREMENT,
            checker_id TEXT NOT NULL,
            ts INTEGER NOT NULL,
            state INTEGER NOT NULL,
            response_ms REAL,
            error TEXT
        );
        """;
    public const string CreateEventsIndex = "CREATE INDEX IF NOT EXISTS ix_events_checker_ts ON events(checker_id, ts);";
    public const string CreateSamples = """
        CREATE TABLE IF NOT EXISTS samples (
            checker_id TEXT NOT NULL,
            minute INTEGER NOT NULL,
            ok INTEGER NOT NULL,
            fail INTEGER NOT NULL,
            sum_ms REAL NOT NULL,
            min_ms REAL,
            max_ms REAL,
            PRIMARY KEY (checker_id, minute)
        );
        """;

    public const string UpsertChecker = """
        INSERT INTO checkers (id, sort_order, json) VALUES (@id, @sort, @json)
        ON CONFLICT(id) DO UPDATE SET sort_order = excluded.sort_order, json = excluded.json;
        """;
    public const string SelectCheckers = "SELECT json FROM checkers ORDER BY sort_order, rowid;";
    public const string DeleteChecker = "DELETE FROM checkers WHERE id = @id;";
    public const string DeleteCheckerEvents = "DELETE FROM events WHERE checker_id = @id;";
    public const string DeleteCheckerSamples = "DELETE FROM samples WHERE checker_id = @id;";

    public const string UpsertSetting = """
        INSERT INTO settings (key, value) VALUES (@key, @value)
        ON CONFLICT(key) DO UPDATE SET value = excluded.value;
        """;
    public const string SelectSetting = "SELECT value FROM settings WHERE key = @key;";

    public const string InsertEvent = "INSERT INTO events (checker_id, ts, state, response_ms, error) VALUES (@id, @ts, @state, @ms, @err);";
    public const string SelectEvents = """
        SELECT ts, state, response_ms, error FROM events
        WHERE checker_id = @id AND ts >= @since
        ORDER BY ts DESC, id DESC LIMIT @limit;
        """;
    public const string SelectEventsAsc = """
        SELECT ts, state FROM events
        WHERE checker_id = @id AND ts >= @since
        ORDER BY ts ASC, id ASC;
        """;
    public const string SelectEventBefore = """
        SELECT ts, state FROM events WHERE checker_id = @id AND ts < @since ORDER BY ts DESC, id DESC LIMIT 1;
        """;
    public const string SelectLastEvent = "SELECT ts, state FROM events WHERE checker_id = @id ORDER BY ts DESC, id DESC LIMIT 1;";
    public const string SelectCheckersWithEvents = "SELECT DISTINCT checker_id FROM events;";
    public const string SelectLastSampleMinute = "SELECT MAX(minute) FROM samples WHERE checker_id = @id;";

    public const string UpsertSample = """
        INSERT INTO samples (checker_id, minute, ok, fail, sum_ms, min_ms, max_ms)
        VALUES (@id, @minute, @ok, @fail, @sum, @min, @max)
        ON CONFLICT(checker_id, minute) DO UPDATE SET
            ok = ok + excluded.ok,
            fail = fail + excluded.fail,
            sum_ms = sum_ms + excluded.sum_ms,
            min_ms = CASE WHEN excluded.min_ms IS NULL THEN min_ms WHEN min_ms IS NULL THEN excluded.min_ms ELSE MIN(min_ms, excluded.min_ms) END,
            max_ms = CASE WHEN excluded.max_ms IS NULL THEN max_ms WHEN max_ms IS NULL THEN excluded.max_ms ELSE MAX(max_ms, excluded.max_ms) END;
        """;
    public const string SelectAvailability = """
        SELECT COALESCE(SUM(ok),0), COALESCE(SUM(fail),0), COALESCE(SUM(sum_ms),0), MIN(min_ms), MAX(max_ms)
        FROM samples WHERE checker_id = @id AND minute >= @since;
        """;
    public const string SelectSamples = """
        SELECT minute, ok, fail, sum_ms, min_ms, max_ms FROM samples
        WHERE checker_id = @id AND minute >= @since ORDER BY minute ASC;
        """;

    public const string PurgeEvents = "DELETE FROM events WHERE ts < @cutoff;";
    public const string PurgeSamples = "DELETE FROM samples WHERE minute < @cutoffMinute;";
}
