namespace GeminiPulse.Core.Models;

public sealed class UsageHistoryEntry
{
    public long Id { get; init; }
    public DateTimeOffset TimestampUtc { get; init; }
    public double? FiveHourRemainingPct { get; init; }
    public double? WeeklyRemainingPct { get; init; }
    public DateTimeOffset? FiveHourResetUtc { get; init; }
    public DateTimeOffset? WeeklyResetUtc { get; init; }
    public string ConnectionState { get; init; } = string.Empty;
    public string? PlanName { get; init; }
}
