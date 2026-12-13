using System.Drawing;
using System.Windows;
using System.Windows.Forms;
using GeminiPulse.App.Helpers;
using GeminiPulse.App.Views;
using GeminiPulse.Core.Models;
using GeminiPulse.Core.Services;
using Application = System.Windows.Application;

namespace GeminiPulse.App;

public partial class App : Application
{
    private Mutex? _singleInstanceMutex;
    private SettingsService? _settingsService;
    private HistoryService? _historyService;
    private AntigravityQuotaProvider? _liveProvider;
    private QuotaSyncService? _syncService;
    private UpdateService? _updateService;
    private int _isApplyingUpdate;
    private FloatingBarWindow? _barWindow;
    private DetailsWindow? _detailsWindow;
    private NotifyIcon? _trayIcon;
    private GlobalHotkeyHelper? _hotkeyHelper;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        _singleInstanceMutex = new Mutex(true, "GeminiPulse_SingleInstance_Mutex", out var createdNew);
        if (!createdNew)
        {
            Shutdown();
            return;
        }

        _settingsService = new SettingsService();
        _historyService = new HistoryService();
        _liveProvider = new AntigravityQuotaProvider();
        var demoProvider = new DemoQuotaProvider();
        var notifService = new NotificationService();

        _syncService = new QuotaSyncService(
            _liveProvider, demoProvider, _settingsService, _historyService, notifService);
        _updateService = new UpdateService();
        _updateService.UpdateFound += (_, update) => _ = ApplyUpdateAsync(update, interactive: false);

        ApplyTheme(_settingsService.Current.Theme);

        _barWindow = new FloatingBarWindow(_settingsService);
        _barWindow.RefreshRequested += async (_, _) => await _syncService.RefreshAsync();
        _barWindow.DetailsRequested += (_, _) => ShowDetails();
        _barWindow.SettingsRequested += (_, _) => ShowSettings();
        _barWindow.HideRequested += (_, _) => _barWindow.Hide();

        _syncService.SnapshotUpdated += (_, snap) =>
        {
            Dispatcher.Invoke(() =>
            {
                _barWindow?.UpdateSnapshot(snap);
                if (_detailsWindow?.IsVisible == true)
                    _detailsWindow.UpdateSnapshot(snap);
            });
        };

        _syncService.NotificationRaised += (_, notif) =>
        {
            Dispatcher.Invoke(() =>
            {
                _trayIcon?.ShowBalloonTip(4000, notif.Title, notif.Message, ToolTipIcon.Info);
            });
        };

        _settingsService.SettingsChanged += (_, s) =>
        {
            Dispatcher.Invoke(() =>
            {
                ApplyTheme(s.Theme);
                StartupHelper.SetStartupEnabled(s.LaunchOnStartup);
                _barWindow?.ApplySettings(s);
                ConfigureAutoUpdate(s);
            });
        };

        SetupTrayIcon();

        if (!_settingsService.Current.StartMinimized)
            _barWindow.Show();

        _hotkeyHelper = new GlobalHotkeyHelper();
        _hotkeyHelper.Register(_barWindow, ToggleBarVisibility);

        _syncService.Start();
        ConfigureAutoUpdate(_settingsService.Current);
    }

    private void SetupTrayIcon()
    {
        var menu = new ContextMenuStrip();
        menu.Items.Add("Show Gemini Pulse", null, (_, _) => ShowBar());
        menu.Items.Add("Refresh Usage", null, async (_, _) =>
        {
            if (_syncService is not null) await _syncService.RefreshAsync();
        });
        menu.Items.Add("Check for Updates", null, async (_, _) => await CheckForUpdatesInteractiveAsync());
        menu.Items.Add("Settings", null, (_, _) => ShowSettings());
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Exit", null, (_, _) => ExitApp());

        var iconPath = System.IO.Path.Combine(AppContext.BaseDirectory, "Assets", "app.ico");
        var trayIcon = System.IO.File.Exists(iconPath)
            ? new Icon(iconPath)
            : SystemIcons.Application;

        _trayIcon = new NotifyIcon
        {
            Icon = trayIcon,
            Text = "Gemini Pulse — Your AI Quota. Always in Sight.",
            Visible = true,
            ContextMenuStrip = menu
        };
        _trayIcon.DoubleClick += (_, _) => ToggleBarVisibility();
    }

    private void ToggleBarVisibility()
    {
        if (_barWindow is null) return;
        if (_barWindow.IsVisible)
            _barWindow.Hide();
        else
            ShowBar();
    }

    private void ShowBar()
    {
        if (_barWindow is null) return;
        _barWindow.Show();
        if (_syncService is not null)
            _ = _syncService.RefreshAsync();
    }

    private void ShowDetails()
    {
        if (_historyService is null || _syncService is null) return;
        if (_detailsWindow is null || !_detailsWindow.IsLoaded)
        {
            _detailsWindow = new DetailsWindow(_historyService);
            _detailsWindow.RefreshRequested += async (_, _) => await _syncService.RefreshAsync();
        }
        if (_syncService.LatestSnapshot is not null)
            _detailsWindow.UpdateSnapshot(_syncService.LatestSnapshot);
        _detailsWindow.Show();
        _detailsWindow.Activate();
    }

    private void ShowSettings()
    {
        if (_settingsService is null || _historyService is null) return;
        var win = new SettingsWindow(
            _settingsService,
            _historyService,
            _updateService,
            update => ApplyUpdateAsync(update, interactive: true));
        if (win.ShowDialog() == true && _syncService is not null)
            _ = _syncService.RefreshAsync();
    }

    private void ConfigureAutoUpdate(AppSettings settings)
    {
        if (_updateService is null) return;

        if (settings.AutoUpdateEnabled)
        {
            var interval = TimeSpan.FromHours(Math.Clamp(settings.UpdateCheckIntervalHours, 1, 168));
            _updateService.StartPeriodicChecks(TimeSpan.FromSeconds(15), interval);
        }
        else
        {
            _updateService.StopPeriodicChecks();
        }
    }

    private async Task CheckForUpdatesInteractiveAsync()
    {
        if (_updateService is null) return;

        var result = await _updateService.CheckForUpdateAsync();
        if (result.UpdateAvailable)
        {
            var answer = System.Windows.MessageBox.Show(
                $"Gemini Pulse v{result.LatestVersion?.ToString(3)} is available (current: v{result.CurrentVersion.ToString(3)}).\n\nDownload and install the update now?",
                "Gemini Pulse Update",
                MessageBoxButton.YesNo,
                MessageBoxImage.Information);

            if (answer == MessageBoxResult.Yes)
                await ApplyUpdateAsync(result, interactive: true);
        }
        else if (!string.IsNullOrWhiteSpace(result.ErrorMessage))
        {
            Dispatcher.Invoke(() =>
                _trayIcon?.ShowBalloonTip(4000, "Gemini Pulse", $"Update check failed: {result.ErrorMessage}", ToolTipIcon.Warning));
        }
        else
        {
            Dispatcher.Invoke(() =>
                _trayIcon?.ShowBalloonTip(3000, "Gemini Pulse", $"You're up to date (v{result.CurrentVersion.ToString(3)}).", ToolTipIcon.Info));
        }
    }

    private async Task ApplyUpdateAsync(UpdateCheckResult update, bool interactive)
    {
        if (_updateService is null || !update.UpdateAvailable)
            return;

        if (Interlocked.CompareExchange(ref _isApplyingUpdate, 1, 0) != 0)
            return;

        try
        {
            var versionLabel = update.LatestVersion?.ToString(3) ?? update.TagName ?? "latest";
            Dispatcher.Invoke(() =>
                _trayIcon?.ShowBalloonTip(4000, "Updating Gemini Pulse", $"Downloading v{versionLabel} in the background...", ToolTipIcon.Info));

            var installerPath = await _updateService.DownloadInstallerAsync(update);

            Dispatcher.Invoke(() =>
                _trayIcon?.ShowBalloonTip(3000, "Installing Update", $"Applying Gemini Pulse v{versionLabel} and restarting...", ToolTipIcon.Info));

            if (UpdateService.LaunchSilentInstaller(installerPath))
            {
                Dispatcher.Invoke(ExitApp);
                return;
            }
        }
        catch (Exception ex)
        {
            if (interactive)
            {
                Dispatcher.Invoke(() =>
                    System.Windows.MessageBox.Show(
                        $"Failed to install update: {ex.Message}",
                        "Gemini Pulse Update",
                        MessageBoxButton.OK,
                        MessageBoxImage.Warning));
            }
        }
        finally
        {
            Interlocked.Exchange(ref _isApplyingUpdate, 0);
        }
    }

    private void ApplyTheme(GeminiPulse.Core.Models.ThemeMode theme)
    {
        var isLight = theme switch
        {
            GeminiPulse.Core.Models.ThemeMode.Light => true,
            GeminiPulse.Core.Models.ThemeMode.System => IsWindowsLightTheme(),
            _ => false
        };
        var uri = new Uri(isLight ? "Themes/LightTheme.xaml" : "Themes/DarkTheme.xaml", UriKind.Relative);
        Resources.MergedDictionaries.Clear();
        Resources.MergedDictionaries.Add(new ResourceDictionary { Source = uri });
    }

    private static bool IsWindowsLightTheme()
    {
        try
        {
            using var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(
                @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            return key?.GetValue("AppsUseLightTheme") is int val && val == 1;
        }
        catch
        {
            return false;
        }
    }

    private void ExitApp()
    {
        _updateService?.Dispose();
        _hotkeyHelper?.Dispose();
        _syncService?.Dispose();
        _liveProvider?.Dispose();
        if (_trayIcon is not null)
        {
            _trayIcon.Visible = false;
            _trayIcon.Dispose();
        }
        _singleInstanceMutex?.ReleaseMutex();
        _singleInstanceMutex?.Dispose();
        Shutdown();
    }
}
