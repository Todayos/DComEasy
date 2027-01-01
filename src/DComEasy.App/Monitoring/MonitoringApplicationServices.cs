using DComEasy.Core.Monitoring;

namespace DComEasy.App.Monitoring;

public sealed class MonitoringApplicationServices : IAsyncDisposable
{
    private Task? _initialization;
    private bool _disposed;
    private bool _closingPreviews;
    private readonly IMonitoringSessionLauncher _launcher;
    private readonly HashSet<MonitoringTrendPreview> _previews = [];

    internal MonitoringApplicationServices(IMonitoringSessionLauncher launcher)
    {
        _launcher = launcher;
        TaskStore = new MonitoringTaskStore();
        EventStore = new MonitoringEventStore();
        ReportQueue = new MonitoringReportQueue(EventStore);
        Coordinator = new MonitoringCoordinator(launcher, new StoredEventWriter(EventStore, ReportQueue));
    }

    internal MonitoringTaskStore TaskStore { get; }
    internal MonitoringEventStore EventStore { get; }
    internal MonitoringReportQueue ReportQueue { get; }
    internal MonitoringCoordinator Coordinator { get; }

    internal Task InitializeAsync(CancellationToken cancellationToken = default) =>
        _initialization ??= InitializeCoreAsync(cancellationToken);

    private async Task InitializeCoreAsync(CancellationToken cancellationToken)
    {
        await ReportQueue.StartAsync().ConfigureAwait(false);
        var definitions = await Task.Run(() => TaskStore.Read(exception => ReportError?.Invoke(exception)), cancellationToken).ConfigureAwait(false);
        await Coordinator.LoadAsync(definitions, cancellationToken).ConfigureAwait(false);
    }

    internal event Action<Exception>? ReportError;

    internal async Task<MonitoringTrendPreview> CreateTrendPreviewAsync(MonitoringTaskDraft draft,
        MonitoringConnectionContext context, CancellationToken token)
    {
        lock (_previews) ObjectDisposedException.ThrowIf(_disposed || _closingPreviews, this);
        var preview = await MonitoringTrendPreview.StartAsync(_launcher, draft, context, token);
        lock (_previews)
        {
            if (!_disposed && !_closingPreviews) { _previews.Add(preview); return preview; }
        }
        await preview.DisposeAsync(); throw new ObjectDisposedException(nameof(MonitoringApplicationServices));
    }
    internal async ValueTask ReleaseTrendPreviewAsync(MonitoringTrendPreview preview)
    {
        await preview.DisposeAsync();
        lock (_previews) _previews.Remove(preview);
    }

    public async ValueTask DisposeAsync()
    {
        if (_disposed) return;
        MonitoringTrendPreview[] previews;
        lock (_previews) { _closingPreviews = true; previews = _previews.ToArray(); _previews.Clear(); }
        foreach (var preview in previews) await preview.DisposeAsync();
        if (_initialization is not null)
        {
            try { await _initialization.ConfigureAwait(false); }
            catch { /* Initialization errors are reported by the initialization caller; still release resources. */ }
        }
        await Coordinator.DisposeAsync().ConfigureAwait(false);
        await ReportQueue.StopAsync(drain: false).ConfigureAwait(false);
        _disposed = true;
    }


    private sealed class StoredEventWriter(MonitoringEventStore store, MonitoringReportQueue queue)
        : IMonitoringEventWriter
    {
        public Task WriteAsync(MonitoringEventCapture capture, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var definition = capture.Definition;
            var snapshot = new MonitoringEventSnapshot(capture.Event.EventId, definition.TaskId, capture.RunId,
                definition.Name, definition.Server, definition.Points, definition.SamplingIntervalSeconds,
                capture.DetectionStartedAtUtc, capture.Event, capture.ActualStartUtc, capture.ActualEndUtc,
                capture.PreTriggerIncomplete, capture.PostTriggerIncomplete, capture.Batches, definition.OutputDirectory);
            return Task.Run(() => { store.SaveSnapshot(snapshot); queue.Enqueue(snapshot.EventId); }, cancellationToken);
        }
    }
}
