using System.Diagnostics;
using LoadShedWatch.Core;

namespace LoadShedWatch.Service;

public class Worker : BackgroundService
{
    private readonly ILogger<Worker> _log;
    private Storage _db = new();
    private string _bootId = SystemInfo.BootId();
    private string _sessionId = "";

    public Worker(ILogger<Worker> log) => _log = log;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        _db.EnsureDb();
        var now = DateTime.UtcNow;
        _bootId = SystemInfo.BootId();

        // Read history BEFORE writing anything new.
        var lastHb = _db.LastHeartbeat();
        var lastMarker = _db.LastMarker();

        var hints = ReadEventLogHints(lastHb?.Utc);
        var (cls, isLoss, conf, ev) = Classifier.Classify(lastMarker, lastHb, _bootId, now, hints);

        if (isLoss && lastHb != null)
        {
            var gap = now - lastHb.Value.Utc;
            var est = lastHb.Value.Utc.AddSeconds(30);
            var kind = OutageKinds.FromGap(gap);
            _db.InsertPowerEvent(est, lastHb.Value.Utc, gap.TotalMinutes, kind, conf,
                $"{ev} | clean={hints.CleanShutdown} dirty={hints.DirtyShutdown} kp41={hints.KernelPower41} sleep={hints.Sleep}");
            _log.LogWarning("Power loss detected: est {Est} gap {Gap:F0}min kind {Kind}", est, gap.TotalMinutes, kind);
        }

        _sessionId = _db.StartSession(_bootId, now);
        _db.WriteMarker(StateKinds.Start, now, _bootId);
        _db.ClassifySession(_sessionId, StateKinds.Start, cls);
        MaybePrune();
        MaybeBackup();

        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(1));
        try
        {
            while (await timer.WaitForNextTickAsync(stoppingToken))
                _db.WriteHeartbeat(DateTime.UtcNow, _bootId, _sessionId);
        }
        catch (OperationCanceledException) { }
    }

    public override Task StopAsync(CancellationToken ct)
    {
        try { _db.WriteMarker(StateKinds.ServiceStop, DateTime.UtcNow, _bootId); } catch { }
        return base.StopAsync(ct);
    }

    private void MaybePrune()
    {
        try
        {
            var last = _db.GetMeta("last_prune");
            if (last == null || (DateTime.UtcNow - DateTime.Parse(last)).TotalDays > 7)
            {
                _db.Prune(30);
                _db.SetMeta("last_prune", DateTime.UtcNow.ToString("o"));
            }
        }
        catch (Exception ex) { _log.LogWarning(ex, "prune failed"); }
    }

    // Weekly snapshot beside the live DB. Updates/reinstalls never touch these.
    private void MaybeBackup()
    {
        try
        {
            var last = _db.GetMeta("last_backup");
            if (last != null && (DateTime.UtcNow - DateTime.Parse(last)).TotalDays <= 7) return;
            var dir = Path.Combine(Path.GetDirectoryName(_db.DbPath)!, "backups");
            _db.Backup(Path.Combine(dir, $"data-{DateTime.UtcNow:yyyyMMdd-HHmm}.db"));
            foreach (var old in Directory.GetFiles(dir, "data-*.db").OrderDescending().Skip(4))
                try { File.Delete(old); } catch { }
            _db.SetMeta("last_backup", DateTime.UtcNow.ToString("o"));
        }
        catch (Exception ex) { _log.LogWarning(ex, "backup failed"); }
    }

    // Second witness: Windows System log since last heartbeat.
    private static Classifier.Hints ReadEventLogHints(DateTime? sinceUtc)
    {
        bool clean = false, dirty = false, kp41 = false, sleep = false;
        try
        {
            using var log = new EventLog("System");
            var since = (sinceUtc ?? DateTime.UtcNow.AddDays(-1)).ToLocalTime();
            // Walk from newest; stop when older than gap start. Cap scan for boot speed.
            int scanned = 0;
            for (int i = log.Entries.Count - 1; i >= 0 && scanned < 2000; i--, scanned++)
            {
                var e = log.Entries[i];
                if (e.TimeGenerated < since) break;
                // EventID, not InstanceId: the high severity bit makes 1074 read as 2147484722.
#pragma warning disable CS0618 // EventID obsolete, but InstanceId is unusable (severity bit set).
                switch (e.EventID)
#pragma warning restore CS0618
                {
                    case 6006: case 1074: clean = true; break;
                    case 6008: dirty = true; break;
                    case 41 when e.Source.Contains("Kernel-Power"): kp41 = true; break;
                    case 42: case 107: sleep = true; break;
                }
                if (clean && dirty && kp41 && sleep) break;
            }
        }
        catch { /* LocalService may lack access — classifier degrades gracefully */ }
        return new Classifier.Hints(clean, dirty, kp41, sleep);
    }
}
