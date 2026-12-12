using GeminiPulse.Core.Models;

namespace GeminiPulse.Core.Services;

public sealed class DemoQuotaProvider : IQuotaProvider
{
    public Task<QuotaSnapshot> GetQuotaAsync(CancellationToken cancellationToken = default)
    {
        var now = DateTimeOffset.UtcNow;
        var fiveHour = new QuotaBucket
        {
            BucketId = "gemini-5h-demo",
            DisplayName = "Five Hour Limit Remaining (Demo)",
            Description = "Demo mode sample data — not live quota.",
            Window = "5h",
            RemainingFraction = 0.82,
            ResetTimeUtc = now.AddHours(2).AddMinutes(35)
        };

        var weekly = new QuotaBucket
        {
            BucketId = "gemini-weekly-demo",
            DisplayName = "Weekly Limit Remaining (Demo)",
            Description = "Demo mode sample data — not live quota.",
            Window = "weekly",
            RemainingFraction = 0.64,
            ResetTimeUtc = now.AddDays(3).AddHours(12)
        };

        var groups = new List<QuotaGroup>
        {
            new()
            {
                DisplayName = "Gemini Models (Demo)",
                Description = "Gemini 4 Neon, Gemini 4 Carbon, Gemini 4 Hydrogen",
                IsGeminiGroup = true,
                Buckets = [weekly, fiveHour]
            },
            new()
            {
                DisplayName = "Other Models (Demo)",
                Description = "Third-party models",
                IsGeminiGroup = false,
                Buckets =
                [
                    new QuotaBucket
                    {
                        BucketId = "3p-weekly-demo",
                        DisplayName = "Weekly Limit Remaining",
                        Window = "weekly",
                        RemainingFraction = 1.0
                    }
                ]
            }
        };

        return Task.FromResult(new QuotaSnapshot
        {
            ConnectionState = ConnectionState.DemoMode,
            PlanName = "Google AI Pro (Demo)",
            RetrievedAtUtc = now,
            IsDemo = true,
            FiveHourBucket = fiveHour,
            WeeklyBucket = weekly,
            Groups = groups
        });
    }
}
