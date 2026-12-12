namespace GeminiPulse.Core.Models;

public enum ConnectionState
{
    Connected,
    AntigravityNotRunning,
    AuthenticationUnavailable,
    QuotaServiceUnavailable,
    SyncError,
    DemoMode
}

public enum StatusColorLevel
{
    Green,
    Blue,
    Amber,
    Red,
    Unknown
}

public enum ThemeMode
{
    Dark,
    Light,
    System
}

public enum BarPosition
{
    TopCenter,
    TopLeft,
    TopRight,
    BottomCenter,
    Custom
}
