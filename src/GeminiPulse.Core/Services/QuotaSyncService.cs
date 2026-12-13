using GeminiPulse.Core.Models;

namespace GeminiPulse.Core.Services;

public sealed class QuotaSyncService : IDisposable
{
    private readonly IQuotaProvider _liveProvider;
    private readonly DemoQuotaProvider _demoProvider;
    private readonly SettingsService _settingsService;
    private readonly HistoryService _historyService;
    private readonly NotificationService _notificationService;

    private CancellationTokenSource? _cts;
    private Task? _loopTask;
    private QuotaSnapshot? _lastValidSnapshot;

    public QuotaSnapshot? LatestSnapshot { get; private set; }

    public event EventHandler<QuotaSnapshot>? SnapshotUpdated;
    public event EventHandler<QuotaNotification>? NotificationRaised;

    public QuotaSyncService(
        IQuotaProvider liveProvider,
        DemoQuotaProvider demoProvider,
        SettingsService settingsService,
        HistoryService historyService,
        NotificationService notificationService)
    {
        _liveProvider = liveProvider;
        _demoProvider = demoProvider;
        _settingsService = settingsService;
        _historyService = historyService;
        _notificationService = notificationService;
    }

    public void Start()
    {
        if (_loopTask is not null) return;
        _cts = new CancellationTokenSource();
        _loopTask = RunLoopAsync(_cts.Token);
    }

    private async Task RunLoopAsync(CancellationToken ct)
    {
        await RefreshAsync(ct).ConfigureAwait(false);

        while (!ct.IsCancellationRequested)
        {
            var interval = Math.Clamp(_settingsService.Current.RefreshIntervalSeconds, 10, 3600);
            try
            {
                await Task.Delay(TimeSpan.FromSeconds(interval), ct).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                break;
            }

            if (_settingsService.Current.AutoSyncEnabled)
            {
                await RefreshAsync(ct).ConfigureAwait(false);
            }
        }
    }

    public async Task<QuotaSnapshot> RefreshAsync(CancellationToken ct = default)
    {
        var settings = _settingsService.Current;
        var provider = settings.DemoMode ? (IQuotaProvider)_demoProvider : _liveProvider;

        QuotaSnapshot snapshot;
        try
        {
            snapshot = await provider.GetQuotaAsync(ct).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            DiagnosticLog.Error("Quota refresh failed", ex);
            snapshot = new QuotaSnapshot
            {
                ConnectionState = ConnectionState.SyncError,
                ErrorMessage = ex.Message,
                RetrievedAtUtc = DateTimeOffset.UtcNow
            };
        }

        if (snapshot.ConnectionState is ConnectionState.Connected or ConnectionState.DemoMode)
        {
            if (!snapshot.IsDemo)
                _lastValidSnapshot = snapshot;
        }
        else if (_lastValidSnapshot is not null && !settings.DemoMode)
        {
            // Retain last known valid result but clearly label it as STALE
            snapshot = new QuotaSnapshot
            {
                ConnectionState = snapshot.ConnectionState,
                ErrorMessage = snapshot.ErrorMessage,
                PlanName = _lastValidSnapshot.PlanName,
                RetrievedAtUtc = _lastValidSnapshot.RetrievedAtUtc,
                IsStale = true,
                IsDemo = false,
                FiveHourBucket = _lastValidSnapshot.FiveHourBucket,
                WeeklyBucket = _lastValidSnapshot.WeeklyBucket,
                Groups = _lastValidSnapshot.Groups
            };
        }

        LatestSnapshot = snapshot;

        if (settings.HistoryEnabled && snapshot.ConnectionState == ConnectionState.Connected)
        {
            try { _historyService.RecordSnapshot(snapshot); } catch { /* non-fatal */ }
        }

        foreach (var n in _notificationService.Evaluate(snapshot, settings))
        {
            NotificationRaised?.Invoke(this, n);
        }

        SnapshotUpdated?.Invoke(this, snapshot);
        return snapshot;
    }

    public void Dispose()
    {
        _cts?.Cancel();
        _cts?.Dispose();
    }
}
