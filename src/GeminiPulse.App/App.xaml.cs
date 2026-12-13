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
            });
        };

        SetupTrayIcon();

        if (!_settingsService.Current.StartMinimized)
            _barWindow.Show();

        _hotkeyHelper = new GlobalHotkeyHelper();
        _hotkeyHelper.Register(_barWindow, ToggleBarVisibility);

        _syncService.Start();
    }

    private void SetupTrayIcon()
    {
        var menu = new ContextMenuStrip();
        menu.Items.Add("Show Gemini Pulse", null, (_, _) => ShowBar());
        menu.Items.Add("Refresh Usage", null, async (_, _) =>
        {
            if (_syncService is not null) await _syncService.RefreshAsync();
        });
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
        var win = new SettingsWindow(_settingsService, _historyService);
        if (win.ShowDialog() == true && _syncService is not null)
            _ = _syncService.RefreshAsync();
    }

    private void ApplyTheme(GeminiPulse.Core.Models.ThemeMode theme)
    {
        var isLight = theme == GeminiPulse.Core.Models.ThemeMode.Light;
        var uri = new Uri(isLight ? "Themes/LightTheme.xaml" : "Themes/DarkTheme.xaml", UriKind.Relative);
        Resources.MergedDictionaries.Clear();
        Resources.MergedDictionaries.Add(new ResourceDictionary { Source = uri });
    }

    private void ExitApp()
    {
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
