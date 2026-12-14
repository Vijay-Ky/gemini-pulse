using GeminiPulse.Core.Models;
using GeminiPulse.Core.Services;
using Xunit;

namespace GeminiPulse.Tests;

public sealed class QuotaTests
{
    private const string SampleLiveJson = """
        {
          "response": {
            "groups": [
              {
                "displayName": "Gemini Models",
                "description": "Models within this group: Gemini 4 Neon, Gemini 4 Carbon, Gemini 4 Hydrogen",
                "buckets": [
                  {
                    "bucketId": "gemini-weekly",
                    "displayName": "Weekly Limit Remaining",
                    "window": "weekly",
                    "remainingFraction": 0.64,
                    "resetTime": "2026-12-13T04:43:01Z"
                  },
                  {
                    "bucketId": "gemini-5h",
                    "displayName": "Five Hour Limit Remaining",
                    "window": "5h",
                    "remainingFraction": 0.82,
                    "resetTime": "2026-12-12T19:59:12Z"
                  }
                ]
              },
              {
                "displayName": "Claude and GPT models",
                "description": "Other models",
                "buckets": [
                  {
                    "bucketId": "3p-weekly",
                    "displayName": "Weekly Limit Remaining",
                    "window": "weekly",
                    "remainingFraction": 1.0
                  }
                ]
              }
            ]
          }
        }
        """;

    [Fact]
    public void RemainingAndConsumedPercentages_AreCalculatedAndClamped()
    {
        var bucket = new QuotaBucket { RemainingFraction = 0.82 };
        Assert.Equal(82.0, bucket.RemainingPercentage, 2);
        Assert.Equal(18.0, bucket.ConsumedPercentage, 2);

        var over = new QuotaBucket { RemainingFraction = 1.5 };
        Assert.Equal(100.0, over.RemainingPercentage);
        Assert.Equal(0.0, over.ConsumedPercentage);

        var under = new QuotaBucket { RemainingFraction = -0.2 };
        Assert.Equal(0.0, under.RemainingPercentage);
        Assert.Equal(100.0, under.ConsumedPercentage);
    }

    [Fact]
    public void ParseQuotaSummaryJson_ExtractsFiveHourAndWeeklyGeminiBuckets()
    {
        var snap = AntigravityQuotaProvider.ParseQuotaSummaryJson(SampleLiveJson, "Google AI Pro");

        Assert.Equal(ConnectionState.Connected, snap.ConnectionState);
        Assert.Equal("Google AI Pro", snap.PlanName);
        Assert.NotNull(snap.FiveHourBucket);
        Assert.NotNull(snap.WeeklyBucket);
        Assert.Equal(82.0, snap.FiveHourBucket!.RemainingPercentage, 2);
        Assert.Equal(18.0, snap.FiveHourBucket.ConsumedPercentage, 2);
        Assert.Equal(64.0, snap.WeeklyBucket!.RemainingPercentage, 2);
        Assert.Equal(36.0, snap.WeeklyBucket.ConsumedPercentage, 2);
        Assert.Equal(2, snap.Groups.Count);
        Assert.True(snap.Groups[0].IsGeminiGroup);
        Assert.False(snap.Groups[1].IsGeminiGroup);
    }

    [Fact]
    public void ResetCountdown_FormatsDaysHoursMinutesCorrectly()
    {
        var now = new DateTimeOffset(2026, 12, 12, 10, 0, 0, TimeSpan.Zero);
        var fh = new QuotaBucket { ResetTimeUtc = now.AddHours(2).AddMinutes(35) };
        var wk = new QuotaBucket { ResetTimeUtc = now.AddDays(3).AddHours(12) };

        Assert.Equal("02h 35m", fh.FormatCountdown(now));
        Assert.Equal("3d 12h", wk.FormatCountdown(now));
    }

    [Fact]
    public void NotificationService_FiresOncePerThresholdUntilReset()
    {
        var svc = new NotificationService();
        var settings = new AppSettings();
        var lowSnap = new QuotaSnapshot
        {
            ConnectionState = ConnectionState.Connected,
            FiveHourBucket = new QuotaBucket { RemainingFraction = 0.25 }
        };

        var first = svc.Evaluate(lowSnap, settings);
        Assert.Single(first);
        Assert.Equal("5h-30", first[0].Category);

        // Should not re-fire for same threshold
        var second = svc.Evaluate(lowSnap, settings);
        Assert.Empty(second);
    }

    [Fact]
    public void SettingsService_PersistsAndReloads()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), "GeminiPulseTests_" + Guid.NewGuid().ToString("N"));
        try
        {
            var svc = new SettingsService(tempDir);
            svc.Current.RefreshIntervalSeconds = 120;
            svc.Current.CompactMode = true;
            svc.Save();

            var reloaded = new SettingsService(tempDir);
            Assert.Equal(120, reloaded.Current.RefreshIntervalSeconds);
            Assert.True(reloaded.Current.CompactMode);
        }
        finally
        {
            if (Directory.Exists(tempDir))
                Directory.Delete(tempDir, recursive: true);
        }
    }

    [Fact]
    public void DiagnosticLog_RedactsCsrfTokens()
    {
        var input = "Request failed with x-codeium-csrf-token: secret-abc-123 and csrf_token=xyz987";
        var redacted = DiagnosticLog.RedactSensitive(input);

        Assert.DoesNotContain("secret-abc-123", redacted);
        Assert.DoesNotContain("xyz987", redacted);
        Assert.Contains("[REDACTED]", redacted);
    }

    [Fact]
    public async Task QuotaSyncService_FallsBackToLastValidSnapshotOnProviderError()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), "GeminiPulseSyncTests_" + Guid.NewGuid().ToString("N"));
        try
        {
            var settingsSvc = new SettingsService(tempDir);
            settingsSvc.Current.DemoMode = false;
            var historySvc = new HistoryService(tempDir);
            var notifSvc = new NotificationService();
            var stubProvider = new StubQuotaProvider();

            using var syncSvc = new QuotaSyncService(
                stubProvider, new DemoQuotaProvider(), settingsSvc, historySvc, notifSvc);

            // First call succeeds
            var first = await syncSvc.RefreshAsync();
            Assert.Equal(ConnectionState.Connected, first.ConnectionState);
            Assert.Equal(82.0, first.FiveHourBucket!.RemainingPercentage, 2);

            // Second call throws -> should preserve last valid snapshot data with SyncError state
            stubProvider.ShouldThrow = true;
            var second = await syncSvc.RefreshAsync();
            Assert.Equal(ConnectionState.SyncError, second.ConnectionState);
            Assert.NotNull(second.FiveHourBucket);
            Assert.Equal(82.0, second.FiveHourBucket!.RemainingPercentage, 2);
        }
        finally
        {
            if (Directory.Exists(tempDir))
                Directory.Delete(tempDir, recursive: true);
        }
    }

    private sealed class StubQuotaProvider : IQuotaProvider
    {
        public bool ShouldThrow { get; set; }

        public Task<QuotaSnapshot> GetQuotaAsync(CancellationToken ct = default)
        {
            if (ShouldThrow)
                throw new InvalidOperationException("Simulated network failure");

            return Task.FromResult(AntigravityQuotaProvider.ParseQuotaSummaryJson(SampleLiveJson, "Google AI Pro"));
        }
    }
}
