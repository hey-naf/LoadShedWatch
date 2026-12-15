namespace LoadShedWatch.Core;

// Decides: was that gap a real power cut, or just shutdown / sleep / crash?
// Plain rule: no goodbye-note + PC actually rebooted + gap big = power cut.
public static class Classifier
{
    public sealed record Hints(bool CleanShutdown, bool DirtyShutdown, bool KernelPower41, bool Sleep);

    public static (string Classification, bool IsPowerLoss, string Confidence, string Evidence) Classify(
        (DateTime Utc, string Kind, string BootId)? lastMarker,
        (DateTime Utc, string BootId)? lastHeartbeat,
        string currentBootId, DateTime nowUtc, Hints hints)
    {
        if (lastHeartbeat == null)
            return (Classifications.Unknown, false, "low", "first-run, no history");

        var gap = nowUtc - lastHeartbeat.Value.Utc;
        if (gap.TotalMinutes < 3)
        {
            // Quick restart / service wobble — too short to call it a cut.
            if (lastMarker != null && lastMarker.Value.BootId == currentBootId)
                return (Classifications.ServiceFailure, false, "medium", "same-boot restart");
            return (Classifications.Normal, false, "medium", $"short-gap {gap.TotalMinutes:F1}min");
        }

        // Same boot id = service crashed, Windows never rebooted.
        if (lastMarker != null && lastMarker.Value.BootId == currentBootId)
            return (Classifications.ServiceFailure, false, "high", "boot-id unchanged");

        // Clean goodbye note + Windows says clean = normal shutdown/restart.
        if (lastMarker != null && (lastMarker.Value.Kind == StateKinds.CleanShutdown
            || lastMarker.Value.Kind == StateKinds.ServiceStop) && hints.CleanShutdown && !hints.DirtyShutdown)
            return (Classifications.Normal, false, "high", "clean-marker + eventlog 6006/1074");

        // Windows slept here — not a cut.
        if (hints.Sleep)
            return (Classifications.Sleep, false, "high", "eventlog sleep 42/resume 107");

        // Real reboot with no goodbye = cut. Confidence from second witness.
        if (hints.KernelPower41 || hints.DirtyShutdown)
            return (Classifications.UnexpectedPowerLoss, true, "high", "event 41/6008, no clean marker");
        return (Classifications.UnexpectedPowerLoss, true, "medium", $"gap {gap.TotalMinutes:F0}min, reboot, no marker");
    }
}

public static class Analyzer
{
    public static List<HourStat> BuildHourStats(Storage db, string? outageKind = null)
    {
        var obs = db.ObservedHoursByHour();
        var cnt = db.EventCountByHour(outageKind);
        return Enumerable.Range(0, 24).Select(h =>
        {
            var o = obs[h];
            // Laplace +1 smoothing avoids scary 100% from 1 event in 1 hour watched.
            var rate = o < 0.5 ? 0 : (cnt[h] + 0.5) / (o + 4.0);
            return new HourStat(h, cnt[h], Math.Round(o, 1), Math.Clamp(rate, 0, 1));
        }).ToList();
    }

    public static string Level(double p) => p >= 0.35 ? "High" : p >= 0.15 ? "Medium" : "Low";

    // Next risky hour later today (local time) with enough evidence.
    public static RiskWindow? FindNextAlert(Storage db, string? outageKind = null)
    {
        var stats = BuildHourStats(db, outageKind);
        var nowH = DateTime.Now.Hour;
        foreach (var s in stats.Where(s => s.Hour > nowH).OrderBy(s => s.Hour))
        {
            if (s.ObservedHours >= 2 && s.Probability() >= 0.15 && s.Events >= 1)
                return new RiskWindow(s.Hour, s.RatePerHour, outageKind ?? "All",
                    s.ObservedHours < 5 ? "low" : "medium");
        }
        return null;
    }

    public static double Probability(this HourStat s) => s.RatePerHour;
}
