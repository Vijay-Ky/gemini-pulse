using System.IO;
using System.Windows;
using GeminiPulse.Core.Models;
using GeminiPulse.Core.Services;
using MessageBox = System.Windows.MessageBox;
using SaveFileDialog = Microsoft.Win32.SaveFileDialog;

namespace GeminiPulse.App.Views;

public partial class SettingsWindow : Window
{
    private readonly SettingsService _settingsService;
    private readonly HistoryService _historyService;
    private readonly UpdateService? _updateService;
    private readonly Func<UpdateCheckResult, Task>? _applyUpdateAsync;

    public SettingsWindow(
        SettingsService settingsService,
        HistoryService historyService,
        UpdateService? updateService = null,
        Func<UpdateCheckResult, Task>? applyUpdateAsync = null)
    {
        InitializeComponent();
        _settingsService = settingsService;
        _historyService = historyService;
        _updateService = updateService;
        _applyUpdateAsync = applyUpdateAsync;
        TxtVersion.Text = $"GEMINI PULSE v{UpdateService.GetEntryAssemblyVersion().ToString(3)}";
        LoadFromSettings(_settingsService.Current);
    }

    private void LoadFromSettings(AppSettings s)
    {
        ChkStartup.IsChecked = s.LaunchOnStartup;
        ChkStartMin.IsChecked = s.StartMinimized;
        ChkAlwaysOnTop.IsChecked = s.AlwaysOnTop;
        ChkCloseToTray.IsChecked = s.CloseToTray;
        ChkAutoSync.IsChecked = s.AutoSyncEnabled;
        ChkAutoUpdate.IsChecked = s.AutoUpdateEnabled;

        CmbTheme.SelectedIndex = (int)s.Theme;
        CmbPosition.SelectedIndex = (int)s.Position;
        SldOpacity.Value = s.Opacity;
        ChkCompact.IsChecked = s.CompactMode;
        ChkShowUsed.IsChecked = s.ShowConsumedPercentage;
        ChkAutoHideCycle.IsChecked = s.AutoHideCycleEnabled;
        TxtVisibleMinutes.Text = s.VisibleDurationMinutes.ToString();
        TxtHiddenMinutes.Text = s.HiddenDurationMinutes.ToString();

        TxtRefreshSec.Text = s.RefreshIntervalSeconds.ToString();
        ChkAutoReconnect.IsChecked = s.AutoReconnect;

        ChkNotifEnabled.IsChecked = s.NotificationsEnabled;
        ChkFh30.IsChecked = s.NotifyFiveHour30;
        ChkFh15.IsChecked = s.NotifyFiveHour15;
        ChkFh5.IsChecked = s.NotifyFiveHour5;
        ChkWk30.IsChecked = s.NotifyWeekly30;
        ChkWk15.IsChecked = s.NotifyWeekly15;
        ChkWk5.IsChecked = s.NotifyWeekly5;
        ChkResetNotif.IsChecked = s.NotifyOnReset;
        ChkConnLostNotif.IsChecked = s.NotifyOnConnectionLost;

        ChkHistoryEnabled.IsChecked = s.HistoryEnabled;
        ChkDemoMode.IsChecked = s.DemoMode;
    }

    private void SaveBtn_Click(object sender, RoutedEventArgs e)
    {
        var s = _settingsService.Current;
        s.LaunchOnStartup = ChkStartup.IsChecked == true;
        s.StartMinimized = ChkStartMin.IsChecked == true;
        s.AlwaysOnTop = ChkAlwaysOnTop.IsChecked == true;
        s.CloseToTray = ChkCloseToTray.IsChecked == true;
        s.AutoSyncEnabled = ChkAutoSync.IsChecked == true;
        s.AutoUpdateEnabled = ChkAutoUpdate.IsChecked == true;

        s.Theme = (GeminiPulse.Core.Models.ThemeMode)Math.Max(0, CmbTheme.SelectedIndex);
        s.Position = (BarPosition)Math.Max(0, CmbPosition.SelectedIndex);
        s.Opacity = SldOpacity.Value;
        s.CompactMode = ChkCompact.IsChecked == true;
        s.ShowConsumedPercentage = ChkShowUsed.IsChecked == true;
        s.AutoHideCycleEnabled = ChkAutoHideCycle.IsChecked == true;
        if (int.TryParse(TxtVisibleMinutes.Text, out var visMin))
            s.VisibleDurationMinutes = Math.Clamp(visMin, 1, 120);
        if (int.TryParse(TxtHiddenMinutes.Text, out var hidMin))
            s.HiddenDurationMinutes = Math.Clamp(hidMin, 1, 120);

        if (int.TryParse(TxtRefreshSec.Text, out var sec))
            s.RefreshIntervalSeconds = Math.Clamp(sec, 10, 3600);
        s.AutoReconnect = ChkAutoReconnect.IsChecked == true;

        s.NotificationsEnabled = ChkNotifEnabled.IsChecked == true;
        s.NotifyFiveHour30 = ChkFh30.IsChecked == true;
        s.NotifyFiveHour15 = ChkFh15.IsChecked == true;
        s.NotifyFiveHour5 = ChkFh5.IsChecked == true;
        s.NotifyWeekly30 = ChkWk30.IsChecked == true;
        s.NotifyWeekly15 = ChkWk15.IsChecked == true;
        s.NotifyWeekly5 = ChkWk5.IsChecked == true;
        s.NotifyOnReset = ChkResetNotif.IsChecked == true;
        s.NotifyOnConnectionLost = ChkConnLostNotif.IsChecked == true;

        s.HistoryEnabled = ChkHistoryEnabled.IsChecked == true;
        s.DemoMode = ChkDemoMode.IsChecked == true;

        _settingsService.Save(s);
        DialogResult = true;
        Close();
    }

    private void CancelBtn_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
        Close();
    }

    private void ExportBtn_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new SaveFileDialog
        {
            Filter = "CSV files (*.csv)|*.csv",
            FileName = $"gemini-pulse-history-{DateTime.Now:yyyyMMdd}.csv"
        };
        if (dlg.ShowDialog() == true)
        {
            var csv = _historyService.ExportCsv(DateTimeOffset.UtcNow.AddDays(-30));
            File.WriteAllText(dlg.FileName, csv);
            MessageBox.Show("History exported successfully.", "Gemini Pulse", MessageBoxButton.OK, MessageBoxImage.Information);
        }
    }

    private void ClearHistoryBtn_Click(object sender, RoutedEventArgs e)
    {
        _historyService.ClearHistory();
        MessageBox.Show("Local usage history cleared.", "Gemini Pulse", MessageBoxButton.OK, MessageBoxImage.Information);
    }

    private async void CheckUpdatesBtn_Click(object sender, RoutedEventArgs e)
    {
        if (_updateService is null)
        {
            UpdateStatusText.Text = "Update service is not available.";
            return;
        }

        BtnCheckUpdates.IsEnabled = false;
        UpdateStatusText.Text = "Checking GitHub releases for updates...";
        try
        {
            var result = await _updateService.CheckForUpdateAsync();
            if (result.UpdateAvailable)
            {
                var latest = result.LatestVersion?.ToString(3) ?? result.TagName ?? "latest";
                UpdateStatusText.Text = $"Update available: v{latest}";
                var answer = MessageBox.Show(
                    $"Gemini Pulse v{latest} is available (current: v{result.CurrentVersion.ToString(3)}).\n\nDownload and install now?",
                    "Gemini Pulse Update",
                    MessageBoxButton.YesNo,
                    MessageBoxImage.Information);

                if (answer == MessageBoxResult.Yes && _applyUpdateAsync is not null)
                {
                    UpdateStatusText.Text = $"Downloading and installing v{latest}...";
                    await _applyUpdateAsync(result);
                }
            }
            else if (!string.IsNullOrWhiteSpace(result.ErrorMessage))
            {
                UpdateStatusText.Text = $"Update check failed: {result.ErrorMessage}";
            }
            else
            {
                UpdateStatusText.Text = $"You are on the latest version (v{result.CurrentVersion.ToString(3)}).";
            }
        }
        finally
        {
            BtnCheckUpdates.IsEnabled = true;
        }
    }

    private void DiagBtn_Click(object sender, RoutedEventArgs e)
    {
        var res = AntigravityProcessDiscovery.Discover();
        DiagText.Text = res.Status == DiscoveryStatus.Found && res.Endpoint is not null
            ? $"Connected to PID {res.Endpoint.ProcessId} | HTTPS:{res.Endpoint.HttpsPort} | Version: {res.Endpoint.LsVersion ?? "unknown"}"
            : $"Status: {res.Status} — {res.Message}";
    }
}
