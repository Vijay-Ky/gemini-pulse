namespace GeminiPulse.Core.Models;

public sealed class AppSettings
{
    // General
    public bool LaunchOnStartup { get; set; } = false;
    public bool StartMinimized { get; set; } = false;
    public bool AlwaysOnTop { get; set; } = true;
    public bool CloseToTray { get; set; } = true;
    public bool AutoSyncEnabled { get; set; } = true;
    public bool AutoUpdateEnabled { get; set; } = true;
    public int UpdateCheckIntervalHours { get; set; } = 4;

    // Appearance
    public ThemeMode Theme { get; set; } = ThemeMode.Dark;
    public double Opacity { get; set; } = 0.94;
    public BarPosition Position { get; set; } = BarPosition.TopCenter;
    public double? CustomLeft { get; set; }
    public double? CustomTop { get; set; }
    public bool CompactMode { get; set; } = false;
    public bool ShowConsumedPercentage { get; set; } = true;
    public double WidgetScale { get; set; } = 1.0;
    public bool AutoHideCycleEnabled { get; set; } = true;
    public int VisibleDurationMinutes { get; set; } = 1;
    public int HiddenDurationMinutes { get; set; } = 5;

    // Refresh
    public int RefreshIntervalSeconds { get; set; } = 60;
    public bool AutoReconnect { get; set; } = true;

    // Notifications
    public bool NotificationsEnabled { get; set; } = true;
    public bool NotifyFiveHour30 { get; set; } = true;
    public bool NotifyFiveHour15 { get; set; } = true;
    public bool NotifyFiveHour5 { get; set; } = true;
    public bool NotifyWeekly30 { get; set; } = true;
    public bool NotifyWeekly15 { get; set; } = true;
    public bool NotifyWeekly5 { get; set; } = true;
    public bool NotifyOnReset { get; set; } = true;
    public bool NotifyOnConnectionLost { get; set; } = false;

    // Color thresholds (remaining %)
    public double GreenThreshold { get; set; } = 50.0;
    public double BlueThreshold { get; set; } = 31.0;
    public double AmberThreshold { get; set; } = 16.0;

    // Data & Diagnostics
    public bool HistoryEnabled { get; set; } = true;
    public bool DemoMode { get; set; } = false;
    public string GlobalHotkey { get; set; } = "Ctrl+Shift+G";
}
