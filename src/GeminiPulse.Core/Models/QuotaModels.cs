namespace GeminiPulse.Core.Models;

public sealed class QuotaBucket
{
    public string BucketId { get; init; } = string.Empty;
    public string DisplayName { get; init; } = string.Empty;
    public string Description { get; init; } = string.Empty;
    public string Window { get; init; } = string.Empty; // "5h", "weekly", etc.
    public double RemainingFraction { get; init; }
    public DateTimeOffset? ResetTimeUtc { get; init; }

    public double RemainingPercentage => Math.Clamp(RemainingFraction * 100.0, 0.0, 100.0);
    public double ConsumedPercentage => Math.Clamp(100.0 - RemainingPercentage, 0.0, 100.0);

    public TimeSpan? TimeUntilReset(DateTimeOffset nowUtc)
    {
        if (ResetTimeUtc is null) return null;
        var diff = ResetTimeUtc.Value - nowUtc;
        return diff > TimeSpan.Zero ? diff : TimeSpan.Zero;
    }

    public string FormatCountdown(DateTimeOffset nowUtc)
    {
        var diff = TimeUntilReset(nowUtc);
        if (diff is null) return "Unknown";
        if (diff.Value <= TimeSpan.Zero) return "Resetting...";
        if (diff.Value.TotalDays >= 1)
            return $"{(int)diff.Value.TotalDays}d {diff.Value.Hours:D2}h";
        if (diff.Value.TotalHours >= 1)
            return $"{(int)diff.Value.TotalHours:D2}h {diff.Value.Minutes:D2}m";
        return $"{diff.Value.Minutes:D2}m {diff.Value.Seconds:D2}s";
    }

    public string GetPaceLabel(TimeSpan windowDuration, DateTimeOffset nowUtc)
    {
        var remTime = TimeUntilReset(nowUtc);
        if (remTime is null || windowDuration <= TimeSpan.Zero) return "";
        var expectedRemaining = Math.Clamp(remTime.Value.TotalSeconds / windowDuration.TotalSeconds, 0.0, 1.0);
        return RemainingFraction >= expectedRemaining - 0.05 ? "On pace" : "High burn";
    }
}

public sealed class QuotaGroup
{
    public string DisplayName { get; init; } = string.Empty;
    public string Description { get; init; } = string.Empty;
    public bool IsGeminiGroup { get; init; }
    public List<QuotaBucket> Buckets { get; init; } = [];
}

public sealed class QuotaSnapshot
{
    public ConnectionState ConnectionState { get; init; }
    public string? ErrorMessage { get; init; }
    public string? PlanName { get; init; }
    public string? UserEmail { get; init; }
    public string? ProfilePictureUrl { get; init; }
    public DateTimeOffset RetrievedAtUtc { get; init; } = DateTimeOffset.UtcNow;
    public bool IsStale { get; init; }
    public bool IsDemo { get; init; }

    public QuotaBucket? FiveHourBucket { get; init; }
    public QuotaBucket? WeeklyBucket { get; init; }
    public List<QuotaGroup> Groups { get; init; } = [];

    public static StatusColorLevel GetColorLevel(double? remainingPct, AppSettings settings)
    {
        if (remainingPct is null) return StatusColorLevel.Unknown;
        var val = remainingPct.Value;
        if (val > settings.GreenThreshold) return StatusColorLevel.Green;
        if (val >= settings.BlueThreshold) return StatusColorLevel.Blue;
        if (val >= settings.AmberThreshold) return StatusColorLevel.Amber;
        return StatusColorLevel.Red;
    }
}
