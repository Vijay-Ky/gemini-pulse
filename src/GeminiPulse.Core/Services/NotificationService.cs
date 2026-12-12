using GeminiPulse.Core.Models;

namespace GeminiPulse.Core.Services;

public sealed record QuotaNotification(string Title, string Message, string Category);

public sealed class NotificationService
{
    private readonly HashSet<string> _triggeredThresholds = [];
    private double? _lastFiveHourPct;
    private double? _lastWeeklyPct;
    private ConnectionState? _lastConnectionState;

    public List<QuotaNotification> Evaluate(QuotaSnapshot snapshot, AppSettings settings)
    {
        var notifications = new List<QuotaNotification>();
        if (!settings.NotificationsEnabled || snapshot.IsDemo || snapshot.IsStale)
            return notifications;

        // Connection lost notification
        if (_lastConnectionState == ConnectionState.Connected &&
            snapshot.ConnectionState != ConnectionState.Connected)
        {
            if (settings.NotifyOnConnectionLost)
            {
                notifications.Add(new QuotaNotification(
                    "Gemini Pulse — Connection Lost",
                    $"Antigravity connection status: {snapshot.ConnectionState}",
                    "connection"));
            }
        }
        _lastConnectionState = snapshot.ConnectionState;

        if (snapshot.ConnectionState != ConnectionState.Connected)
            return notifications;

        // Five-hour thresholds & reset
        if (snapshot.FiveHourBucket is { } fh)
        {
            var pct = fh.RemainingPercentage;
            if (settings.NotifyOnReset && _lastFiveHourPct is not null && pct - _lastFiveHourPct.Value > 20.0)
            {
                _triggeredThresholds.RemoveWhere(k => k.StartsWith("5h-", StringComparison.Ordinal));
                notifications.Add(new QuotaNotification(
                    "Gemini 5-Hour Quota Reset",
                    $"Your 5-hour Gemini quota has reset ({pct:F0}% remaining).",
                    "5h-reset"));
            }

            CheckThreshold(notifications, "5h-30", pct, 30.0, settings.NotifyFiveHour30,
                "Gemini 5-Hour Quota Low (≤30%)", $"5-hour limit is at {pct:F0}% remaining.");
            CheckThreshold(notifications, "5h-15", pct, 15.0, settings.NotifyFiveHour15,
                "Gemini 5-Hour Quota Critical (≤15%)", $"5-hour limit is at {pct:F0}% remaining.");
            CheckThreshold(notifications, "5h-5", pct, 5.0, settings.NotifyFiveHour5,
                "Gemini 5-Hour Quota Nearly Exhausted (≤5%)", $"Only {pct:F0}% of your 5-hour limit remains.");

            _lastFiveHourPct = pct;
        }

        // Weekly thresholds & reset
        if (snapshot.WeeklyBucket is { } wk)
        {
            var pct = wk.RemainingPercentage;
            if (settings.NotifyOnReset && _lastWeeklyPct is not null && pct - _lastWeeklyPct.Value > 20.0)
            {
                _triggeredThresholds.RemoveWhere(k => k.StartsWith("wk-", StringComparison.Ordinal));
                notifications.Add(new QuotaNotification(
                    "Gemini Weekly Quota Reset",
                    $"Your weekly Gemini quota has reset ({pct:F0}% remaining).",
                    "wk-reset"));
            }

            CheckThreshold(notifications, "wk-30", pct, 30.0, settings.NotifyWeekly30,
                "Gemini Weekly Quota Low (≤30%)", $"Weekly limit is at {pct:F0}% remaining.");
            CheckThreshold(notifications, "wk-15", pct, 15.0, settings.NotifyWeekly15,
                "Gemini Weekly Quota Critical (≤15%)", $"Weekly limit is at {pct:F0}% remaining.");
            CheckThreshold(notifications, "wk-5", pct, 5.0, settings.NotifyWeekly5,
                "Gemini Weekly Quota Nearly Exhausted (≤5%)", $"Only {pct:F0}% of your weekly limit remains.");

            _lastWeeklyPct = pct;
        }

        return notifications;
    }

    private void CheckThreshold(
        List<QuotaNotification> list,
        string key,
        double currentPct,
        double threshold,
        bool enabled,
        string title,
        string message)
    {
        if (!enabled) return;
        if (currentPct <= threshold)
        {
            if (_triggeredThresholds.Add(key))
                list.Add(new QuotaNotification(title, message, key));
        }
        else if (currentPct > threshold + 5.0)
        {
            _triggeredThresholds.Remove(key);
        }
    }
}
