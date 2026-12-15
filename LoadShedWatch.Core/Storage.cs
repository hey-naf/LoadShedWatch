using Microsoft.Data.Sqlite;

namespace LoadShedWatch.Core;

public static class SystemInfo
{
    public static long TickMs() => Environment.TickCount64;
    // Stable per boot, no WMI needed: now minus uptime.
    public static DateTime BootUtc()
        => DateTime.UtcNow - TimeSpan.FromMilliseconds(Environment.TickCount64);
    public static string BootId()
        => BootUtc().ToString("yyyyMMddHHmmss");
}

public sealed class Storage : IDisposable
{
    private readonly string _dbPath;
    public string DbPath => _dbPath;

    public Storage(string? dbPath = null)
    {
        _dbPath = dbPath ?? DefaultPath();
        Directory.CreateDirectory(Path.GetDirectoryName(_dbPath)!);
    }

    public static string DefaultPath()
        => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
            "LoadShedWatch", "data.db");

    private SqliteConnection Open(bool fullSync)
    {
        var c = new SqliteConnection($"Data Source={_dbPath}");
        c.Open();
        using var p = c.CreateCommand();
        p.CommandText = "PRAGMA journal_mode=WAL; PRAGMA "
            + (fullSync ? "synchronous=FULL;" : "synchronous=NORMAL;");
        p.ExecuteNonQuery();
        return c;
    }

    public void EnsureDb()
    {
        using var c = Open(fullSync: true);
        using var t = c.BeginTransaction();
        using var cmd = c.CreateCommand();
        cmd.Transaction = (SqliteTransaction)t;
        cmd.CommandText = """
            CREATE TABLE IF NOT EXISTS heartbeat(utc_ts TEXT PRIMARY KEY, boot_id TEXT, tick_ms INTEGER, session_id TEXT);
            CREATE TABLE IF NOT EXISTS state_change(id INTEGER PRIMARY KEY AUTOINCREMENT, utc_ts TEXT, kind TEXT, boot_id TEXT);
            CREATE TABLE IF NOT EXISTS session(id TEXT PRIMARY KEY, boot_id TEXT, start_utc TEXT, end_kind TEXT, classification TEXT);
            CREATE TABLE IF NOT EXISTS power_event(id INTEGER PRIMARY KEY AUTOINCREMENT, est_loss_utc TEXT, last_heartbeat_utc TEXT, gap_min REAL, outage_kind TEXT, confidence TEXT, evidence_json TEXT);
            CREATE TABLE IF NOT EXISTS meta(key TEXT PRIMARY KEY, value TEXT);
            INSERT OR IGNORE INTO meta(key,value) VALUES('schema_version','1');
            CREATE INDEX IF NOT EXISTS idx_hb_time ON heartbeat(utc_ts);
            CREATE INDEX IF NOT EXISTS idx_evt_time ON power_event(est_loss_utc);
            """;
        cmd.ExecuteNonQuery();
        t.Commit();
    }

    // Heartbeats are cheap: NORMAL sync.
    public void WriteHeartbeat(DateTime utc, string bootId, string sessionId)
    {
        using var c = Open(fullSync: false);
        using var cmd = c.CreateCommand();
        cmd.CommandText = "INSERT OR IGNORE INTO heartbeat VALUES($t,$b,$tick,$s)";
        cmd.Parameters.AddWithValue("$t", utc.ToString("o"));
        cmd.Parameters.AddWithValue("$b", bootId);
        cmd.Parameters.AddWithValue("$tick", SystemInfo.TickMs());
        cmd.Parameters.AddWithValue("$s", sessionId);
        cmd.ExecuteNonQuery();
    }

    // Markers are critical: FULL sync + transaction.
    public void WriteMarker(string kind, DateTime utc, string bootId)
    {
        using var c = Open(fullSync: true);
        using var tx = c.BeginTransaction();
        using var cmd = c.CreateCommand();
        cmd.Transaction = (SqliteTransaction)tx;
        cmd.CommandText = "INSERT INTO state_change(utc_ts,kind,boot_id) VALUES($t,$k,$b)";
        cmd.Parameters.AddWithValue("$t", utc.ToString("o"));
        cmd.Parameters.AddWithValue("$k", kind);
        cmd.Parameters.AddWithValue("$b", bootId);
        cmd.ExecuteNonQuery();
        tx.Commit();
    }

    public string StartSession(string bootId, DateTime utc)
    {
        var id = Guid.NewGuid().ToString("N");
        using var c = Open(fullSync: true);
        using var cmd = c.CreateCommand();
        cmd.CommandText = "INSERT INTO session VALUES($id,$b,$t,NULL,NULL)";
        cmd.Parameters.AddWithValue("$id", id);
        cmd.Parameters.AddWithValue("$b", bootId);
        cmd.Parameters.AddWithValue("$t", utc.ToString("o"));
        cmd.ExecuteNonQuery();
        SetMeta("last_boot_id", bootId);
        return id;
    }

    public void ClassifySession(string sessionId, string endKind, string classification)
    {
        using var c = Open(fullSync: true);
        using var cmd = c.CreateCommand();
        cmd.CommandText = "UPDATE session SET end_kind=$e, classification=$cl WHERE id=$id";
        cmd.Parameters.AddWithValue("$e", endKind);
        cmd.Parameters.AddWithValue("$cl", classification);
        cmd.Parameters.AddWithValue("$id", sessionId);
        cmd.ExecuteNonQuery();
    }

    public void SetMeta(string k, string v)
    {
        using var c = Open(fullSync: false);
        using var cmd = c.CreateCommand();
        cmd.CommandText = "INSERT INTO meta(key,value) VALUES($k,$v) ON CONFLICT(key) DO UPDATE SET value=$v";
        cmd.Parameters.AddWithValue("$k", k);
        cmd.Parameters.AddWithValue("$v", v);
        cmd.ExecuteNonQuery();
    }

    public string? GetMeta(string k)
    {
        using var c = Open(fullSync: false);
        using var cmd = c.CreateCommand();
        cmd.CommandText = "SELECT value FROM meta WHERE key=$k";
        cmd.Parameters.AddWithValue("$k", k);
        return cmd.ExecuteScalar() as string;
    }

    public (DateTime Utc, string BootId)? LastHeartbeat()
    {
        using var c = Open(fullSync: false);
        using var cmd = c.CreateCommand();
        cmd.CommandText = "SELECT utc_ts, boot_id FROM heartbeat ORDER BY utc_ts DESC LIMIT 1";
        using var r = cmd.ExecuteReader();
        return r.Read() ? (DateTime.Parse((string)r["utc_ts"]).ToUniversalTime(), (string)r["boot_id"]) : null;
    }

    public (DateTime Utc, string Kind, string BootId)? LastMarker()
    {
        using var c = Open(fullSync: false);
        using var cmd = c.CreateCommand();
        cmd.CommandText = "SELECT utc_ts, kind, boot_id FROM state_change ORDER BY id DESC LIMIT 1";
        using var r = cmd.ExecuteReader();
        return r.Read()
            ? (DateTime.Parse((string)r["utc_ts"]).ToUniversalTime(), (string)r["kind"], (string)r["boot_id"])
            : null;
    }

    public long InsertPowerEvent(DateTime estLoss, DateTime lastHb, double gapMin, string kind, string conf, string evidence)
    {
        using var c = Open(fullSync: true);
        using var cmd = c.CreateCommand();
        cmd.CommandText = "INSERT INTO power_event(est_loss_utc,last_heartbeat_utc,gap_min,outage_kind,confidence,evidence_json) VALUES($e,$h,$g,$k,$cf,$ev); SELECT last_insert_rowid();";
        cmd.Parameters.AddWithValue("$e", estLoss.ToString("o"));
        cmd.Parameters.AddWithValue("$h", lastHb.ToString("o"));
        cmd.Parameters.AddWithValue("$g", gapMin);
        cmd.Parameters.AddWithValue("$k", kind);
        cmd.Parameters.AddWithValue("$cf", conf);
        cmd.Parameters.AddWithValue("$ev", evidence);
        return (long)(cmd.ExecuteScalar() ?? 0L);
    }

    public List<PowerEventRow> ListEvents(int limit = 500)
    {
        var out_ = new List<PowerEventRow>();
        using var c = Open(fullSync: false);
        using var cmd = c.CreateCommand();
        cmd.CommandText = "SELECT id,est_loss_utc,last_heartbeat_utc,gap_min,outage_kind,confidence,evidence_json FROM power_event ORDER BY est_loss_utc DESC LIMIT $l";
        cmd.Parameters.AddWithValue("$l", limit);
        using var r = cmd.ExecuteReader();
        while (r.Read())
            out_.Add(new PowerEventRow(r.GetInt64(0), DateTime.Parse(r.GetString(1)).ToUniversalTime(),
                DateTime.Parse(r.GetString(2)).ToUniversalTime(), r.GetDouble(3),
                r.GetString(4), r.GetString(5), r.GetString(6)));
        return out_;
    }

    // Exposure: minutes we actually watched, grouped per hour. Heartbeats = proof PC was on.
    public Dictionary<int, double> ObservedHoursByHour()
    {
        var d = Enumerable.Range(0, 24).ToDictionary(h => h, _ => 0.0);
        using var c = Open(fullSync: false);
        using var cmd = c.CreateCommand();
        // Each heartbeat ~= 1 observed minute.
        cmd.CommandText = "SELECT CAST(strftime('%H', utc_ts) AS INT) h, COUNT(*) n FROM heartbeat GROUP BY h";
        using var r = cmd.ExecuteReader();
        while (r.Read()) d[r.GetInt32(0)] = r.GetInt32(1) / 60.0;
        return d;
    }

    public Dictionary<int, int> EventCountByHour(string? outageKind = null)
    {
        var d = Enumerable.Range(0, 24).ToDictionary(h => h, _ => 0);
        using var c = Open(fullSync: false);
        using var cmd = c.CreateCommand();
        cmd.CommandText = "SELECT CAST(strftime('%H', est_loss_utc) AS INT) h, COUNT(*) FROM power_event"
            + (outageKind == null ? " GROUP BY h" : " WHERE outage_kind=$k GROUP BY h");
        if (outageKind != null) cmd.Parameters.AddWithValue("$k", outageKind);
        using var r = cmd.ExecuteReader();
        while (r.Read()) d[r.GetInt32(0)] = r.GetInt32(1);
        return d;
    }

    public void Prune(int keepDays = 30)
    {
        using var c = Open(fullSync: true);
        using var cmd = c.CreateCommand();
        cmd.CommandText = "DELETE FROM heartbeat WHERE utc_ts < datetime('now', $cut); PRAGMA wal_checkpoint(TRUNCATE);";
        cmd.Parameters.AddWithValue("$cut", $"-{keepDays} days");
        cmd.ExecuteNonQuery();
    }

    public void DeletePowerEvent(long id)
    {
        using var c = Open(fullSync: true);
        using var cmd = c.CreateCommand();
        cmd.CommandText = "DELETE FROM power_event WHERE id=$id";
        cmd.Parameters.AddWithValue("$id", id);
        cmd.ExecuteNonQuery();
    }

    // Consistent snapshot even mid-write (WAL-safe). History survives updates/reinstalls.
    public void Backup(string destPath)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(destPath)!);
        using var c = Open(fullSync: true);
        using var cmd = c.CreateCommand();
        cmd.CommandText = $"VACUUM INTO '{destPath.Replace("'", "''")}'";
        cmd.ExecuteNonQuery();
    }

    public void Dispose() { }
}
