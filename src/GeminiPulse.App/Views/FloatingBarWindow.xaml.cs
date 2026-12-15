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
    private readonly DispatcherTimer _visibilityCycleTimer;
    private QuotaSnapshot? _latestSnapshot;
    private DateTimeOffset _lastResetRefreshUtc = DateTimeOffset.MinValue;
    private double? _sessionStartFiveHourRem;
    private bool _isCycleHidden;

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
        _visibilityCycleTimer = new DispatcherTimer();
        _visibilityCycleTimer.Tick += (_, _) => OnVisibilityCycleTick();
        IsVisibleChanged += (_, _) =>
        {
            if (IsVisible && _isCycleHidden && _settingsService.Current.AutoHideCycleEnabled)
            {
                _isCycleHidden = false;
                _visibilityCycleTimer.Interval = TimeSpan.FromMinutes(Math.Clamp(_settingsService.Current.VisibleDurationMinutes, 1, 120));
                _visibilityCycleTimer.Start();
            }
        };
        Loaded += (_, _) => ApplySettings(_settingsService.Current);
    }

    private void UpdateCountdowns()
    {
        if (_latestSnapshot is null) return;
        var now = DateTimeOffset.UtcNow;
        var needsResetRefresh = false;

        if (_latestSnapshot.FiveHourBucket is { } fh)
        {
            FiveHourResetText.Text = $"Resets in {fh.FormatCountdown(now)}";
            if (fh.ResetTimeUtc is { } rt && rt <= now)
                needsResetRefresh = true;
        }
        if (_latestSnapshot.WeeklyBucket is { } wk)
        {
            WeeklyResetText.Text = $"Resets in {wk.FormatCountdown(now)}";
            if (wk.ResetTimeUtc is { } rt && rt <= now)
                needsResetRefresh = true;
        }

        if (needsResetRefresh && (now - _lastResetRefreshUtc) >= TimeSpan.FromSeconds(10))
        {
            _lastResetRefreshUtc = now;
            RefreshRequested?.Invoke(this, EventArgs.Empty);
        }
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
        ConfigureVisibilityCycle(settings);
        if (_latestSnapshot is not null)
            UpdateSnapshot(_latestSnapshot);
    }

    private void ApplyRandomNonIntrusivePosition()
    {
        var workArea = SystemParameters.WorkArea;
        UpdateLayout();
        var width = ActualWidth > 0 ? ActualWidth : Width;
        var height = ActualHeight > 0 ? ActualHeight : Height;
        const double margin = 12;

        // Pick a random edge/corner slot along top or bottom so it stays out of the center workspace.
        var slots = new (double left, double top)[]
        {
            (workArea.Left + margin, workArea.Top + 8),
            (workArea.Left + (workArea.Width - width) / 2.0, workArea.Top + 8),
            (workArea.Right - width - margin, workArea.Top + 8),
            (workArea.Left + margin, workArea.Bottom - height - 8),
            (workArea.Left + (workArea.Width - width) / 2.0, workArea.Bottom - height - 8),
            (workArea.Right - width - margin, workArea.Bottom - height - 8),
        };

        var (left, top) = slots[Random.Shared.Next(slots.Length)];
        Left = Math.Clamp(left, workArea.Left + 8, Math.Max(workArea.Left + 8, workArea.Right - width - 8));
        Top = Math.Clamp(top, workArea.Top + 8, Math.Max(workArea.Top + 8, workArea.Bottom - height - 8));
    }

    private void ConfigureVisibilityCycle(AppSettings settings)
    {
        _visibilityCycleTimer.Stop();
        if (!settings.AutoHideCycleEnabled)
        {
            if (_isCycleHidden)
            {
                _isCycleHidden = false;
                Show();
            }
            return;
        }

        _isCycleHidden = !IsVisible;
        var minutes = _isCycleHidden
            ? Math.Clamp(settings.HiddenDurationMinutes, 1, 120)
            : Math.Clamp(settings.VisibleDurationMinutes, 1, 120);
        _visibilityCycleTimer.Interval = TimeSpan.FromMinutes(minutes);
        _visibilityCycleTimer.Start();
    }

    private void OnVisibilityCycleTick()
    {
        var settings = _settingsService.Current;
        if (!settings.AutoHideCycleEnabled)
        {
            _visibilityCycleTimer.Stop();
            return;
        }

        if (_isCycleHidden)
        {
            _isCycleHidden = false;
            ApplyRandomNonIntrusivePosition();
            Show();
            _visibilityCycleTimer.Interval = TimeSpan.FromMinutes(Math.Clamp(settings.VisibleDurationMinutes, 1, 120));
        }
        else
        {
            _isCycleHidden = true;
            Hide();
            _visibilityCycleTimer.Interval = TimeSpan.FromMinutes(Math.Clamp(settings.HiddenDurationMinutes, 1, 120));
        }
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
            case BarPosition.Custom when settings.CustomLeft.HasValue && settings.CustomTop.HasValue:
                Left = settings.CustomLeft.Value;
                Top = settings.CustomTop.Value;
                ClampAndSnapToScreen();
                break;
        }
    }

    private void ClampAndSnapToScreen()
    {
        var vLeft = SystemParameters.VirtualScreenLeft;
        var vTop = SystemParameters.VirtualScreenTop;
        var vRight = vLeft + SystemParameters.VirtualScreenWidth;
        var vBottom = vTop + SystemParameters.VirtualScreenHeight;

        Left = Math.Clamp(Left, vLeft, Math.Max(vLeft, vRight - ActualWidth));
        Top = Math.Clamp(Top, vTop, Math.Max(vTop, vBottom - ActualHeight));

        var wa = SystemParameters.WorkArea;
        if (Math.Abs(Left - wa.Left) < 14) Left = wa.Left + 8;
        if (Math.Abs((Left + ActualWidth) - wa.Right) < 14) Left = wa.Right - ActualWidth - 8;
        if (Math.Abs(Top - wa.Top) < 14) Top = wa.Top + 8;
        if (Math.Abs((Top + ActualHeight) - wa.Bottom) < 14) Top = wa.Bottom - ActualHeight - 8;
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

            var fhPace = fh.GetPaceLabel(TimeSpan.FromHours(5), now);
            FiveHourRemainingText.Text = $"{rem:F0}% Remaining";
            FiveHourUsedText.Text = string.IsNullOrEmpty(fhPace) ? $" · {used:F0}% Used" : $" · {used:F0}% Used · {fhPace}";
            FiveHourResetText.Text = $"Resets in {fh.FormatCountdown(now)}";
            AnimateBarWidth(FiveHourBar, Math.Max(4, 151.0 * (rem / 100.0)));
            FiveHourBar.Background = brush;

            _sessionStartFiveHourRem ??= rem;
            if (rem > _sessionStartFiveHourRem.Value + 5.0)
                _sessionStartFiveHourRem = rem; // Reset baseline after quota reset

            var sessionUsed = _sessionStartFiveHourRem.Value - rem;
            Compact5HText.Text = sessionUsed >= 0.1
                ? $"5H {rem:F0}% (-{sessionUsed:F1}%)"
                : $"5H {rem:F0}%";
            Compact5HText.Foreground = brush;
            CompactBurnText.Visibility = Visibility.Collapsed;
            FiveHourCard.ToolTip = fh.ResetTimeUtc is not null
                ? $"Resets at {fh.ResetTimeUtc.Value.ToLocalTime():MMM dd, HH:mm}\n{fh.Description}"
                : fh.Description;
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

            var wkPace = wk.GetPaceLabel(TimeSpan.FromDays(7), now);
            WeeklyRemainingText.Text = $"{rem:F0}% Remaining";
            WeeklyUsedText.Text = string.IsNullOrEmpty(wkPace) ? $" · {used:F0}% Used" : $" · {used:F0}% Used · {wkPace}";
            WeeklyResetText.Text = $"Resets in {wk.FormatCountdown(now)}";
            AnimateBarWidth(WeeklyBar, Math.Max(4, 151.0 * (rem / 100.0)));
            WeeklyBar.Background = brush;

            CompactWeeklyText.Text = $"WEEK {rem:F0}%";
            CompactWeeklyText.Foreground = brush;
            WeeklyCard.ToolTip = wk.ResetTimeUtc is not null
                ? $"Resets at {wk.ResetTimeUtc.Value.ToLocalTime():MMM dd, HH:mm}\n{wk.Description}"
                : wk.Description;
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
            ClampAndSnapToScreen();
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

    private void GroupSwitchBtn_Click(object sender, RoutedEventArgs e) =>
        DetailsRequested?.Invoke(this, EventArgs.Empty);

    private void Track_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (_latestSnapshot is not null)
            UpdateSnapshot(_latestSnapshot);
    }
}
