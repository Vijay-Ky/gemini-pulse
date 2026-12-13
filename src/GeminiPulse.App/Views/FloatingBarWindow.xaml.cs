using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using GeminiPulse.Core.Models;
using GeminiPulse.Core.Services;
using Brush = System.Windows.Media.Brush;

namespace GeminiPulse.App.Views;

public partial class FloatingBarWindow : Window
{
    private readonly SettingsService _settingsService;
    private readonly DispatcherTimer _countdownTimer;
    private QuotaSnapshot? _latestSnapshot;

    public event EventHandler? RefreshRequested;
    public event EventHandler? DetailsRequested;
    public event EventHandler? SettingsRequested;
    public event EventHandler? HideRequested;

    public FloatingBarWindow(SettingsService settingsService)
    {
        InitializeComponent();
        _settingsService = settingsService;
        _countdownTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _countdownTimer.Tick += (_, _) => UpdateCountdowns();
        _countdownTimer.Start();
        Loaded += (_, _) => ApplySettings(_settingsService.Current);
    }

    private void UpdateCountdowns()
    {
        if (_latestSnapshot is null) return;
        var now = DateTimeOffset.UtcNow;
        if (_latestSnapshot.FiveHourBucket is { } fh)
            FiveHourResetText.Text = $"Resets in {fh.FormatCountdown(now)}";
        if (_latestSnapshot.WeeklyBucket is { } wk)
            WeeklyResetText.Text = $"Resets in {wk.FormatCountdown(now)}";
    }

    public void ApplySettings(AppSettings settings)
    {
        Topmost = settings.AlwaysOnTop;
        RootBorder.Opacity = Math.Clamp(settings.Opacity, 0.35, 1.0);

        ExpandedPanel.Visibility = settings.CompactMode ? Visibility.Collapsed : Visibility.Visible;
        CompactPanel.Visibility = settings.CompactMode ? Visibility.Visible : Visibility.Collapsed;
        FiveHourUsedText.Visibility = settings.ShowConsumedPercentage ? Visibility.Visible : Visibility.Collapsed;
        WeeklyUsedText.Visibility = settings.ShowConsumedPercentage ? Visibility.Visible : Visibility.Collapsed;

        ApplyPosition(settings);
        if (_latestSnapshot is not null)
            UpdateSnapshot(_latestSnapshot);
    }

    private void ApplyPosition(AppSettings settings)
    {
        var workArea = SystemParameters.WorkArea;
        UpdateLayout();

        switch (settings.Position)
        {
            case BarPosition.TopCenter:
                Left = workArea.Left + (workArea.Width - ActualWidth) / 2.0;
                Top = workArea.Top + 8;
                break;
            case BarPosition.TopLeft:
                Left = workArea.Left + 12;
                Top = workArea.Top + 8;
                break;
            case BarPosition.TopRight:
                Left = workArea.Right - ActualWidth - 12;
                Top = workArea.Top + 8;
                break;
            case BarPosition.BottomCenter:
                Left = workArea.Left + (workArea.Width - ActualWidth) / 2.0;
                Top = workArea.Bottom - ActualHeight - 8;
                break;
            case BarPosition.Custom when !double.IsNaN(settings.CustomLeft) && !double.IsNaN(settings.CustomTop):
                Left = settings.CustomLeft;
                Top = settings.CustomTop;
                break;
        }
    }

    public void UpdateSnapshot(QuotaSnapshot snapshot)
    {
        _latestSnapshot = snapshot;
        var settings = _settingsService.Current;
        var now = DateTimeOffset.UtcNow;

        // Status indicator
        var (statusLabel, statusBrush) = snapshot.ConnectionState switch
        {
            ConnectionState.Connected when snapshot.IsStale => ("STALE", GetBrush("AccentAmberBrush")),
            ConnectionState.Connected => ("Connected", GetBrush("AccentGreenBrush")),
            ConnectionState.DemoMode => ("DEMO", GetBrush("AccentPurpleBrush")),
            ConnectionState.AntigravityNotRunning => ("Not Running", GetBrush("AccentRedBrush")),
            ConnectionState.AuthenticationUnavailable => ("Auth Needed", GetBrush("AccentAmberBrush")),
            _ => ("Sync Error", GetBrush("AccentRedBrush"))
        };

        StatusDot.Fill = statusBrush;
        StatusText.Text = statusLabel;
        CompactStatusDot.Fill = statusBrush;
        CompactStatusText.Text = snapshot.ConnectionState == ConnectionState.Connected && !snapshot.IsStale
            ? "LIVE"
            : statusLabel.ToUpperInvariant();

        // Profile picture & email
        if (!string.IsNullOrWhiteSpace(snapshot.UserEmail))
        {
            UserEmailText.Text = snapshot.UserEmail;
            UserEmailText.Visibility = Visibility.Visible;
        }
        else
        {
            UserEmailText.Visibility = Visibility.Collapsed;
        }

        var bmp = LoadAvatarImage(snapshot.ProfilePictureUrl);
        if (bmp is not null)
        {
            ExpandedAvatarBrush.ImageSource = bmp;
            CompactAvatarBrush.ImageSource = bmp;
            ExpandedAvatarEllipse.Visibility = Visibility.Visible;
            CompactAvatarEllipse.Visibility = Visibility.Visible;
        }
        else
        {
            ExpandedAvatarEllipse.Visibility = Visibility.Collapsed;
            CompactAvatarEllipse.Visibility = Visibility.Collapsed;
        }

        // 5-Hour
        if (snapshot.FiveHourBucket is { } fh)
        {
            var rem = fh.RemainingPercentage;
            var used = fh.ConsumedPercentage;
            var brush = GetLevelBrush(QuotaSnapshot.GetColorLevel(rem, settings));

            FiveHourRemainingText.Text = $"{rem:F0}% Remaining";
            FiveHourUsedText.Text = $" · {used:F0}% Used";
            FiveHourResetText.Text = $"Resets in {fh.FormatCountdown(now)}";
            AnimateBarWidth(FiveHourBar, Math.Max(4, 151.0 * (rem / 100.0)));
            FiveHourBar.Background = brush;

            Compact5HText.Text = $"5H {rem:F0}%";
            Compact5HText.Foreground = brush;
        }
        else
        {
            FiveHourRemainingText.Text = "--% Remaining";
            FiveHourUsedText.Text = " · --% Used";
            FiveHourResetText.Text = "Unavailable";
            FiveHourBar.Width = 0;
            Compact5HText.Text = "5H --%";
        }

        // Weekly
        if (snapshot.WeeklyBucket is { } wk)
        {
            var rem = wk.RemainingPercentage;
            var used = wk.ConsumedPercentage;
            var brush = GetLevelBrush(QuotaSnapshot.GetColorLevel(rem, settings));

            WeeklyRemainingText.Text = $"{rem:F0}% Remaining";
            WeeklyUsedText.Text = $" · {used:F0}% Used";
            WeeklyResetText.Text = $"Resets in {wk.FormatCountdown(now)}";
            AnimateBarWidth(WeeklyBar, Math.Max(4, 151.0 * (rem / 100.0)));
            WeeklyBar.Background = brush;

            CompactWeeklyText.Text = $"WEEK {rem:F0}%";
            CompactWeeklyText.Foreground = brush;
        }
        else
        {
            WeeklyRemainingText.Text = "--% Remaining";
            WeeklyUsedText.Text = " · --% Used";
            WeeklyResetText.Text = "Unavailable";
            WeeklyBar.Width = 0;
            CompactWeeklyText.Text = "WEEK --%";
        }

        var localTime = snapshot.RetrievedAtUtc.ToLocalTime();
        LastUpdatedText.Text = snapshot.IsStale
            ? $"STALE · {localTime:HH:mm:ss}"
            : $"Updated {localTime:HH:mm:ss}";
    }

    private static void AnimateBarWidth(FrameworkElement bar, double targetWidth)
    {
        var anim = new DoubleAnimation(targetWidth, TimeSpan.FromMilliseconds(350))
        {
            EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut }
        };
        bar.BeginAnimation(WidthProperty, anim);
    }

    private static BitmapImage? LoadAvatarImage(string? url)
    {
        if (string.IsNullOrWhiteSpace(url)) return null;
        try
        {
            if (url.StartsWith("data:", StringComparison.OrdinalIgnoreCase))
            {
                var commaIdx = url.IndexOf(',');
                if (commaIdx < 0) return null;
                var bytes = Convert.FromBase64String(url[(commaIdx + 1)..]);
                using var ms = new System.IO.MemoryStream(bytes);
                var bmp = new BitmapImage();
                bmp.BeginInit();
                bmp.CacheOption = BitmapCacheOption.OnLoad;
                bmp.StreamSource = ms;
                bmp.EndInit();
                bmp.Freeze();
                return bmp;
            }

            if (Uri.TryCreate(url, UriKind.Absolute, out var uri))
                return new BitmapImage(uri);
        }
        catch
        {
            // Ignore invalid image data
        }
        return null;
    }

    private Brush GetLevelBrush(StatusColorLevel level) => level switch
    {
        StatusColorLevel.Green => GetBrush("AccentGreenBrush"),
        StatusColorLevel.Blue => GetBrush("AccentBlueBrush"),
        StatusColorLevel.Amber => GetBrush("AccentAmberBrush"),
        StatusColorLevel.Red => GetBrush("AccentRedBrush"),
        _ => GetBrush("TextMutedBrush")
    };

    private Brush GetBrush(string key) =>
        (Brush)FindResource(key);

    private void Window_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ButtonState == MouseButtonState.Pressed)
        {
            DragMove();
            _settingsService.Current.Position = BarPosition.Custom;
            _settingsService.Current.CustomLeft = Left;
            _settingsService.Current.CustomTop = Top;
            _settingsService.Save();
        }
    }

    private void Card_MouseLeftButtonUp(object sender, MouseButtonEventArgs e) =>
        DetailsRequested?.Invoke(this, EventArgs.Empty);

    private void RefreshBtn_Click(object sender, RoutedEventArgs e) =>
        RefreshRequested?.Invoke(this, EventArgs.Empty);

    private void ToggleCompactBtn_Click(object sender, RoutedEventArgs e)
    {
        _settingsService.Current.CompactMode = !_settingsService.Current.CompactMode;
        _settingsService.Save();
        ApplySettings(_settingsService.Current);
    }

    private void DetailsBtn_Click(object sender, RoutedEventArgs e) =>
        DetailsRequested?.Invoke(this, EventArgs.Empty);

    private void SettingsBtn_Click(object sender, RoutedEventArgs e) =>
        SettingsRequested?.Invoke(this, EventArgs.Empty);

    private void HideBtn_Click(object sender, RoutedEventArgs e) =>
        HideRequested?.Invoke(this, EventArgs.Empty);
}
