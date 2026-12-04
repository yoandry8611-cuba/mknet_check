using System.Text.Json;
using Microsoft.Data.Sqlite;
using MKnETchecK.Core.Models;

namespace MKnETchecK.Data;

/// <summary>Almacenamiento local SQLite: chequeadores, ajustes, historial de cambios de estado y muestras agregadas por minuto.</summary>
public sealed class DataStore : IDisposable
{
    public const int SchemaVersion = 1;
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = false, PropertyNameCaseInsensitive = true };
    private readonly SqliteConnection _db;
    private readonly object _gate = new();

    public string DatabasePath { get; }

    public DataStore(string databasePath)
    {
        DatabasePath = databasePath;
        var dir = Path.GetDirectoryName(databasePath);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        _db = new SqliteConnection("Data Source=" + databasePath);
        _db.Open();
        Initialize();
    }

    private void Initialize()
    {
        lock (_gate)
        {
            Exec("PRAGMA journal_mode=WAL;");
            Exec("PRAGMA synchronous=NORMAL;");
            Exec(Sql.CreateCheckers); Exec(Sql.CreateSettings); Exec(Sql.CreateEvents); Exec(Sql.CreateEventsIndex); Exec(Sql.CreateSamples);
            var v = Convert.ToInt32(Scalar("PRAGMA user_version;") ?? 0);
            // Migraciones futuras: if (v < 2) { ...; v = 2; }  (las tablas actuales nunca se borran al actualizar)
            if (v < SchemaVersion) Exec($"PRAGMA user_version={SchemaVersion};");
        }
    }

    // ---------------- Chequeadores ----------------
    public List<CheckerConfig> LoadCheckers()
    {
        lock (_gate)
        {
            var list = new List<CheckerConfig>();
            using var cmd = _db.CreateCommand(); cmd.CommandText = Sql.SelectCheckers;
            using var r = cmd.ExecuteReader();
            while (r.Read())
            {
                try { var c = JsonSerializer.Deserialize<CheckerConfig>(r.GetString(0), Json); if (c != null) list.Add(c); }
                catch { /* un registro corrupto no debe impedir arrancar */ }
            }
            return list;
        }
    }

    public void SaveChecker(CheckerConfig c)
    {
        lock (_gate) UpsertChecker(c);
    }

    public void SaveCheckers(IEnumerable<CheckerConfig> all)
    {
        lock (_gate)
        {
            using var tx = _db.BeginTransaction();
            foreach (var c in all) UpsertChecker(c, tx);
            tx.Commit();
        }
    }

    private void UpsertChecker(CheckerConfig c, SqliteTransaction? tx = null)
    {
        using var cmd = _db.CreateCommand(); cmd.Transaction = tx; cmd.CommandText = Sql.UpsertChecker;
        cmd.Parameters.AddWithValue("@id", c.Id); cmd.Parameters.AddWithValue("@sort", c.SortOrder);
        cmd.Parameters.AddWithValue("@json", JsonSerializer.Serialize(c, Json));
        cmd.ExecuteNonQuery();
    }

    public void DeleteChecker(string id)
    {
        lock (_gate)
        {
            using var tx = _db.BeginTransaction();
            foreach (var sql in new[] { Sql.DeleteChecker, Sql.DeleteCheckerEvents, Sql.DeleteCheckerSamples })
            { using var cmd = _db.CreateCommand(); cmd.Transaction = tx; cmd.CommandText = sql; cmd.Parameters.AddWithValue("@id", id); cmd.ExecuteNonQuery(); }
            tx.Commit();
        }
    }

    // ---------------- Ajustes ----------------
    public AppSettings LoadSettings()
    {
        lock (_gate)
        {
            using var cmd = _db.CreateCommand(); cmd.CommandText = Sql.SelectSetting; cmd.Parameters.AddWithValue("@key", "app");
            var v = cmd.ExecuteScalar() as string;
            if (string.IsNullOrWhiteSpace(v)) return new AppSettings();
            try { return JsonSerializer.Deserialize<AppSettings>(v, Json) ?? new AppSettings(); } catch { return new AppSettings(); }
        }
    }

    public void SaveSettings(AppSettings s)
    {
        lock (_gate)
        {
            using var cmd = _db.CreateCommand(); cmd.CommandText = Sql.UpsertSetting;
            cmd.Parameters.AddWithValue("@key", "app"); cmd.Parameters.AddWithValue("@value", JsonSerializer.Serialize(s, Json));
            cmd.ExecuteNonQuery();
        }
    }

    // ---------------- Historial ----------------
    public void AddEvent(string id, DateTime utc, CheckerState state, double? ms, string? error)
    {
        lock (_gate)
        {
            using var cmd = _db.CreateCommand(); cmd.CommandText = Sql.InsertEvent;
            cmd.Parameters.AddWithValue("@id", id); cmd.Parameters.AddWithValue("@ts", ToMs(utc)); cmd.Parameters.AddWithValue("@state", (int)state);
            cmd.Parameters.AddWithValue("@ms", (object?)ms ?? DBNull.Value); cmd.Parameters.AddWithValue("@err", (object?)error ?? DBNull.Value);
            cmd.ExecuteNonQuery();
        }
    }

    public List<HistoryEvent> GetEvents(string id, int limit = 1000, DateTime? sinceUtc = null)
    {
        lock (_gate)
        {
            var list = new List<HistoryEvent>();
            using var cmd = _db.CreateCommand(); cmd.CommandText = Sql.SelectEvents;
            cmd.Parameters.AddWithValue("@id", id); cmd.Parameters.AddWithValue("@since", sinceUtc.HasValue ? ToMs(sinceUtc.Value) : 0L); cmd.Parameters.AddWithValue("@limit", limit);
            using var r = cmd.ExecuteReader();
            while (r.Read())
                list.Add(new HistoryEvent(FromMs(r.GetInt64(0)), (CheckerState)r.GetInt32(1), r.IsDBNull(2) ? null : r.GetDouble(2), r.IsDBNull(3) ? null : r.GetString(3)));
            return list;
        }
    }

    public (DateTime timeUtc, CheckerState state)? GetLastEvent(string id)
    {
        lock (_gate)
        {
            using var cmd = _db.CreateCommand(); cmd.CommandText = Sql.SelectLastEvent; cmd.Parameters.AddWithValue("@id", id);
            using var r = cmd.ExecuteReader();
            return r.Read() ? (FromMs(r.GetInt64(0)), (CheckerState)r.GetInt32(1)) : null;
        }
    }

    public void AddSamples(IEnumerable<(string id, SampleBucket b)> buckets)
    {
        lock (_gate)
        {
            using var tx = _db.BeginTransaction();
            foreach (var (id, b) in buckets)
            {
                using var cmd = _db.CreateCommand(); cmd.Transaction = tx; cmd.CommandText = Sql.UpsertSample;
                cmd.Parameters.AddWithValue("@id", id); cmd.Parameters.AddWithValue("@minute", ToMs(b.MinuteUtc) / 60000);
                cmd.Parameters.AddWithValue("@ok", b.Ok); cmd.Parameters.AddWithValue("@fail", b.Fail); cmd.Parameters.AddWithValue("@sum", b.SumMs);
                cmd.Parameters.AddWithValue("@min", (object?)b.MinMs ?? DBNull.Value); cmd.Parameters.AddWithValue("@max", (object?)b.MaxMs ?? DBNull.Value);
                cmd.ExecuteNonQuery();
            }
            tx.Commit();
        }
    }

    public AvailabilityStats GetAvailability(string id, DateTime? sinceUtc = null)
    {
        lock (_gate)
        {
            using var cmd = _db.CreateCommand(); cmd.CommandText = Sql.SelectAvailability;
            cmd.Parameters.AddWithValue("@id", id); cmd.Parameters.AddWithValue("@since", sinceUtc.HasValue ? ToMs(sinceUtc.Value) / 60000 : 0L);
            using var r = cmd.ExecuteReader();
            if (!r.Read()) return new AvailabilityStats(0, 0, null, null, null);
            long ok = r.GetInt64(0), fail = r.GetInt64(1); double sum = r.GetDouble(2);
            return new AvailabilityStats(ok, fail, ok > 0 ? sum / ok : null, r.IsDBNull(3) ? null : r.GetDouble(3), r.IsDBNull(4) ? null : r.GetDouble(4));
        }
    }

    public List<SampleBucket> GetSamples(string id, DateTime? sinceUtc = null)
    {
        lock (_gate)
        {
            var list = new List<SampleBucket>();
            using var cmd = _db.CreateCommand(); cmd.CommandText = Sql.SelectSamples;
            cmd.Parameters.AddWithValue("@id", id); cmd.Parameters.AddWithValue("@since", sinceUtc.HasValue ? ToMs(sinceUtc.Value) / 60000 : 0L);
            using var r = cmd.ExecuteReader();
            while (r.Read())
                list.Add(new SampleBucket(FromMs(r.GetInt64(0) * 60000), r.GetInt64(1), r.GetInt64(2), r.GetDouble(3), r.IsDBNull(4) ? null : r.GetDouble(4), r.IsDBNull(5) ? null : r.GetDouble(5)));
            return list;
        }
    }

    /// <summary>Tiempo total en ACTIVO / INACTIVO calculado a partir de los cambios de estado. PAUSADO no cuenta.</summary>
    public UptimeSummary GetUptime(string id, DateTime? sinceUtc, DateTime nowUtc)
    {
        List<(long ts, CheckerState st)> ev = new();
        lock (_gate)
        {
            long since = sinceUtc.HasValue ? ToMs(sinceUtc.Value) : 0;
            if (sinceUtc.HasValue)
            {
                using var b = _db.CreateCommand(); b.CommandText = Sql.SelectEventBefore; b.Parameters.AddWithValue("@id", id); b.Parameters.AddWithValue("@since", since);
                using var br = b.ExecuteReader();
                if (br.Read()) ev.Add((since, (CheckerState)br.GetInt32(1)));
            }
            using var cmd = _db.CreateCommand(); cmd.CommandText = Sql.SelectEventsAsc; cmd.Parameters.AddWithValue("@id", id); cmd.Parameters.AddWithValue("@since", since);
            using var r = cmd.ExecuteReader();
            while (r.Read()) ev.Add((r.GetInt64(0), (CheckerState)r.GetInt32(1)));
        }
        return ComputeUptime(ev, ToMs(nowUtc));
    }

    /// <summary>Lógica pura (testeable) de cálculo de disponibilidad por intervalos.</summary>
    public static UptimeSummary ComputeUptime(IReadOnlyList<(long ts, CheckerState st)> ev, long nowMs)
    {
        double active = 0, inactive = 0; int outages = 0;
        for (int i = 0; i < ev.Count; i++)
        {
            long end = i + 1 < ev.Count ? ev[i + 1].ts : nowMs;
            double secs = Math.Max(0, (end - ev[i].ts) / 1000.0);
            if (ev[i].st == CheckerState.Active) active += secs;
            else if (ev[i].st == CheckerState.Inactive) { inactive += secs; if (i == 0 || ev[i - 1].st != CheckerState.Inactive) outages++; }
        }
        return new UptimeSummary(active, inactive, outages);
    }

    public void ClearHistory(string id)
    {
        lock (_gate)
        {
            foreach (var sql in new[] { Sql.DeleteCheckerEvents, Sql.DeleteCheckerSamples })
            { using var cmd = _db.CreateCommand(); cmd.CommandText = sql; cmd.Parameters.AddWithValue("@id", id); cmd.ExecuteNonQuery(); }
        }
    }

    public void Purge(int retentionDays)
    {
        if (retentionDays <= 0) return;
        var cutoff = DateTime.UtcNow.AddDays(-retentionDays);
        lock (_gate)
        {
            using (var c1 = _db.CreateCommand()) { c1.CommandText = Sql.PurgeEvents; c1.Parameters.AddWithValue("@cutoff", ToMs(cutoff)); c1.ExecuteNonQuery(); }
            using (var c2 = _db.CreateCommand()) { c2.CommandText = Sql.PurgeSamples; c2.Parameters.AddWithValue("@cutoffMinute", ToMs(cutoff) / 60000); c2.ExecuteNonQuery(); }
        }
    }

    /// <summary>Tras un cierre inesperado (apagón, kill) los intervalos quedarían "abiertos". Los cerramos en la última muestra conocida.</summary>
    public void RecoverOpenIntervals()
    {
        List<string> ids = new();
        lock (_gate)
        {
            using var cmd = _db.CreateCommand(); cmd.CommandText = Sql.SelectCheckersWithEvents;
            using var r = cmd.ExecuteReader();
            while (r.Read()) ids.Add(r.GetString(0));
        }
        foreach (var id in ids)
        {
            var last = GetLastEvent(id);
            if (last == null || last.Value.state == CheckerState.Paused) continue;
            DateTime end = last.Value.timeUtc;
            lock (_gate)
            {
                using var cmd = _db.CreateCommand(); cmd.CommandText = Sql.SelectLastSampleMinute; cmd.Parameters.AddWithValue("@id", id);
                var o = cmd.ExecuteScalar();
                if (o != null && o != DBNull.Value) end = FromMs((Convert.ToInt64(o) + 1) * 60000);
            }
            if (end < last.Value.timeUtc) end = last.Value.timeUtc;
            AddEvent(id, end, CheckerState.Paused, null, "Cierre inesperado de la aplicación");
        }
    }

    // ---------------- Utilidades ----------------
    public static long ToMs(DateTime utc) => new DateTimeOffset(DateTime.SpecifyKind(utc, DateTimeKind.Utc)).ToUnixTimeMilliseconds();
    public static DateTime FromMs(long ms) => DateTimeOffset.FromUnixTimeMilliseconds(ms).UtcDateTime;

    private void Exec(string sql) { using var c = _db.CreateCommand(); c.CommandText = sql; c.ExecuteNonQuery(); }
    private object? Scalar(string sql) { using var c = _db.CreateCommand(); c.CommandText = sql; return c.ExecuteScalar(); }

    public void Dispose() { lock (_gate) { try { Exec("PRAGMA wal_checkpoint(TRUNCATE);"); } catch { } _db.Dispose(); } }
}
