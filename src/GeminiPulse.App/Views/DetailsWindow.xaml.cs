using System.Windows;
using GeminiPulse.Core.Models;
using GeminiPulse.Core.Services;

namespace GeminiPulse.App.Views;

public partial class DetailsWindow : Window
{
    private readonly HistoryService _historyService;
    public event EventHandler? RefreshRequested;

    public DetailsWindow(HistoryService historyService)
    {
        InitializeComponent();
        _historyService = historyService;
    }

    public void UpdateSnapshot(QuotaSnapshot snapshot)
    {
        var now = DateTimeOffset.UtcNow;
        PlanText.Text = snapshot.PlanName ?? "Unknown";
        ConnText.Text = snapshot.IsStale ? $"{snapshot.ConnectionState} (STALE)" : snapshot.ConnectionState.ToString();
        SyncText.Text = snapshot.RetrievedAtUtc.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss");

        var geminiGroups = snapshot.Groups.Where(g => g.IsGeminiGroup).ToList();
        var otherGroups = snapshot.Groups.Where(g => !g.IsGeminiGroup).ToList();
        EntriesCountText.Text = geminiGroups.Sum(g => g.Buckets.Count).ToString();

        if (snapshot.FiveHourBucket is { } fh)
        {
            Overview5HText.Text = $"{fh.RemainingPercentage:F1}% Remaining";
            FhDetailPct.Text = $"{fh.RemainingPercentage:F1}% Remaining · {fh.ConsumedPercentage:F1}% Used";
            FhProgress.Value = fh.RemainingPercentage;
            FhResetDate.Text = fh.ResetTimeUtc is not null
                ? $"Reset: {fh.ResetTimeUtc.Value.ToLocalTime():yyyy-MM-dd HH:mm}"
                : "Reset: Unknown";
            FhCountdown.Text = $"Countdown: {fh.FormatCountdown(now)}";
        }
        else
        {
            Overview5HText.Text = "Unavailable";
            FhDetailPct.Text = "--% Remaining · --% Used";
            FhProgress.Value = 0;
        }

        if (snapshot.WeeklyBucket is { } wk)
        {
            OverviewWeeklyText.Text = $"{wk.RemainingPercentage:F1}% Remaining";
            WkDetailPct.Text = $"{wk.RemainingPercentage:F1}% Remaining · {wk.ConsumedPercentage:F1}% Used";
            WkProgress.Value = wk.RemainingPercentage;
            WkResetDate.Text = wk.ResetTimeUtc is not null
                ? $"Reset: {wk.ResetTimeUtc.Value.ToLocalTime():yyyy-MM-dd HH:mm}"
                : "Reset: Unknown";
            WkCountdown.Text = $"Countdown: {wk.FormatCountdown(now)}";
        }
        else
        {
            OverviewWeeklyText.Text = "Unavailable";
            WkDetailPct.Text = "--% Remaining · --% Used";
            WkProgress.Value = 0;
        }

        GeminiGroupsList.ItemsSource = geminiGroups;
        OtherGroupsList.ItemsSource = otherGroups;
        OtherModelsHeader.Visibility = otherGroups.Count > 0 ? Visibility.Visible : Visibility.Collapsed;

        try
        {
            var today = _historyService.GetEntriesSince(DateTimeOffset.UtcNow.Date);
            var week = _historyService.GetEntriesSince(DateTimeOffset.UtcNow.AddDays(-7));
            HistorySummaryText.Text = $"Recorded samples — Today: {today.Count} | Last 7 days: {week.Count}";
            DrawTrendSparkline(today);
        }
        catch
        {
            HistorySummaryText.Text = "History unavailable.";
        }
    }

    private void DrawTrendSparkline(List<UsageHistoryEntry> entries)
    {
        TrendCanvas.Children.Clear();
        if (entries.Count < 2) return;

        var width = TrendCanvas.ActualWidth > 20 ? TrendCanvas.ActualWidth : 660.0;
        var height = 60.0;

        var fhLine = new System.Windows.Shapes.Polyline
        {
            Stroke = (System.Windows.Media.Brush)FindResource("AccentGreenBrush"),
            StrokeThickness = 2
        };
        var wkLine = new System.Windows.Shapes.Polyline
        {
            Stroke = (System.Windows.Media.Brush)FindResource("AccentBlueBrush"),
            StrokeThickness = 2
        };

        for (int i = 0; i < entries.Count; i++)
        {
            double x = (double)i / (entries.Count - 1) * width;
            if (entries[i].FiveHourRemainingPct is { } fh)
                fhLine.Points.Add(new System.Windows.Point(x, height - (fh / 100.0 * height)));
            if (entries[i].WeeklyRemainingPct is { } wk)
                wkLine.Points.Add(new System.Windows.Point(x, height - (wk / 100.0 * height)));
        }

        TrendCanvas.Children.Add(wkLine);
        TrendCanvas.Children.Add(fhLine);
    }

    private void RefreshBtn_Click(object sender, RoutedEventArgs e) =>
        RefreshRequested?.Invoke(this, EventArgs.Empty);
}
