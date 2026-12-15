namespace LoadShedWatch.Core;

// One file for all small types — keeps it easy to find.
public static class StateKinds
{
    public const string Start = "START";
    public const string Heartbeat = "HEARTBEAT";
    public const string ServiceStop = "SERVICE_STOP";
    public const string CleanShutdown = "CLEAN_SHUTDOWN";
    public const string SleepPending = "SLEEP_PENDING";
    public const string Resume = "RESUME";
}

public static class Classifications
{
    public const string Normal = "Normal";
    public const string Sleep = "Sleep";
    public const string UnexpectedPowerLoss = "UnexpectedPowerLoss";
    public const string ServiceFailure = "ServiceFailure";
    public const string Unknown = "Unknown";
}

// User asked for 2 outage styles: short blips (2-10 min) vs long cuts (~1 hour).
// Outage is outage, but we tag each event so charts can split them.
public static class OutageKinds
{
    public const string Short = "Short"; // gap < 20 min
    public const string Long = "Long";   // gap >= 20 min
    public const string Unknown = "Unknown";

    public static string FromGap(TimeSpan gap)
        => gap.TotalMinutes < 20 ? Short : Long;
}

public sealed record PowerEventRow(
    long Id,
    DateTime EstLossUtc,
    DateTime LastHeartbeatUtc,
    double GapMinutes,
    string OutageKind,
    string Confidence,
    string Evidence);

public sealed record HourStat(
    int Hour,
    int Events,
    double ObservedHours,
    double RatePerHour);

public sealed record RiskWindow(
    int Hour,
    double Probability, // 0..1 conditional on PC being on
    string OutageKind,
    string Confidence);
