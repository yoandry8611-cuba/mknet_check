using MKnETchecK.Core.Models;

namespace MKnETchecK.Data;

public sealed record HistoryEvent(DateTime TimeUtc, CheckerState State, double? ResponseMs, string? Error);

public sealed record AvailabilityStats(long Ok, long Fail, double? AvgMs, double? MinMs, double? MaxMs)
{
    public long Total => Ok + Fail;
    public double? AvailabilityPercent => Total == 0 ? null : Math.Round(100.0 * Ok / Total, 3);
}

public sealed record UptimeSummary(double ActiveSeconds, double InactiveSeconds, int Outages)
{
    public double? AvailabilityPercent => (ActiveSeconds + InactiveSeconds) <= 0 ? null : Math.Round(100.0 * ActiveSeconds / (ActiveSeconds + InactiveSeconds), 3);
}

public sealed record SampleBucket(DateTime MinuteUtc, long Ok, long Fail, double SumMs, double? MinMs, double? MaxMs);
