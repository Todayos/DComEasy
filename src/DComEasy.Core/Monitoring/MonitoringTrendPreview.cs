namespace DComEasy.Core.Monitoring;

// An isolated acquisition owner: never changes stored task state or writes event reports.
public sealed class MonitoringTrendPreview : IAsyncDisposable
{
    private readonly MonitoringCoordinator _coordinator;
    private readonly Guid _taskId;
    private MonitoringTrendPreview(MonitoringCoordinator coordinator, Guid taskId)
    { _coordinator = coordinator; _taskId = taskId; }

    public static async Task<MonitoringTrendPreview> StartAsync(IMonitoringSessionLauncher launcher,
        MonitoringTaskDraft draft, MonitoringConnectionContext context, CancellationToken token)
    {
        var coordinator = new MonitoringCoordinator(launcher, new NoReports());
        var preview = new MonitoringTrendPreview(coordinator, draft.TaskId);
        try
        {
            await coordinator.AddTaskAsync(draft with { Trigger = null, OutputDirectory = "", PreTriggerSeconds = 0, PostTriggerSeconds = 0 }, token);
            await coordinator.StartTaskAsync(draft.TaskId, context, token);
            token.ThrowIfCancellationRequested();
            return preview;
        }
        catch { await preview.DisposeAsync(); throw; }
    }

    public Task<IReadOnlyList<MonitoringBatch>> ReadAsync()
    {
        var state = _coordinator.States.FirstOrDefault(state => state.TaskId == _taskId);
        if (state?.CollectionState == MonitoringCollectionState.Faulted)
            throw new InvalidOperationException(state.Error ?? "Trend preview acquisition failed.");
        return _coordinator.GetRecentBatchesAsync(_taskId);
    }

    public ValueTask DisposeAsync() => _coordinator.DisposeAsync();
    private sealed class NoReports : IMonitoringEventWriter
    {
        public Task WriteAsync(MonitoringEventCapture capture, CancellationToken token) =>
            throw new InvalidOperationException("Trend previews must never generate event reports.");
    }
}
