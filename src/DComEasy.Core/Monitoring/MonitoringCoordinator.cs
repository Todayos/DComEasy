using DComEasy.Core.Common;
using DComEasy.Core.Users;
namespace DComEasy.Core.Monitoring;

public interface IMonitoringSessionLauncher
{
    Task<IMonitoringSession> StartAsync(
        LocalCredential credential,
        SidValue expectedSid,
        MonitoringTaskDefinition definition,
        CancellationToken cancellationToken);
}

public sealed record MonitoringEventCapture(
    MonitoringTaskDefinition Definition,
    Guid RunId,
    DateTimeOffset DetectionStartedAtUtc,
    MonitoringEventSeed Event,
    DateTimeOffset ActualStartUtc,
    DateTimeOffset ActualEndUtc,
    bool PreTriggerIncomplete,
    bool PostTriggerIncomplete,
    IReadOnlyList<MonitoringBatch> Batches);

public interface IMonitoringEventWriter
{
    Task WriteAsync(MonitoringEventCapture capture, CancellationToken cancellationToken);
}

public sealed record PendingMonitoringCapture(MonitoringEventCapture Capture, string? Error, bool Writing);

public interface IMonitoringClock
{
    DateTimeOffset UtcNow { get; }
    Task DelayAsync(TimeSpan delay, CancellationToken cancellationToken);
}

public sealed class SystemMonitoringClock : IMonitoringClock
{
    public DateTimeOffset UtcNow => DateTimeOffset.UtcNow;
    public Task DelayAsync(TimeSpan delay, CancellationToken cancellationToken) => Task.Delay(delay, cancellationToken);
}

public sealed class MonitoringCoordinator : IAsyncDisposable
{
    private const int MaximumRunningTasks = 8;
    private const int MaximumFailedCaptures = 32;
    private readonly IMonitoringSessionLauncher _launcher;
    private readonly IMonitoringEventWriter _events;
    private readonly IMonitoringClock _clock;
    private readonly object _sync = new();
    private readonly Dictionary<Guid, MonitoringTaskDraft> _definitions = [];
    private readonly Dictionary<Guid, StartRequest> _pendingStarts = [];
    private readonly Dictionary<Guid, StartPreparation> _preparingStarts = [];
    private readonly Dictionary<Guid, Runtime> _runtimes = [];
    private readonly Dictionary<Guid, MonitoringRunState> _states = [];
    private readonly Queue<Guid> _waiting = [];
    private readonly CancellationTokenSource _lifetime = new();
    private readonly SemaphoreSlim _promotion = new(1, 1);
    private readonly Dictionary<Guid, CaptureWrite> _captures = [];
    private readonly Dictionary<Guid, MonitoringActiveEvent> _activeEvents = [];
    private readonly SemaphoreSlim _operations = new(1, 1);
    private bool _disposed;
    private bool _shuttingDown;

    public MonitoringCoordinator(
        IMonitoringSessionLauncher launcher,
        IMonitoringEventWriter events,
        IMonitoringClock? clock = null)
    {
        _launcher = launcher ?? throw new ArgumentNullException(nameof(launcher));
        _events = events ?? throw new ArgumentNullException(nameof(events));
        _clock = clock ?? new SystemMonitoringClock();
    }

    public event Action<IReadOnlyList<MonitoringRunState>>? StateChanged;
    public event Action? CapturesChanged;

    public IReadOnlyList<PendingMonitoringCapture> PendingCaptures
    {
        get { lock (_sync) return _captures.Values.Select(write =>
            new PendingMonitoringCapture(write.Capture, write.Error?.ToString(), !write.Task.IsCompleted)).ToArray(); }
    }

    public IReadOnlyList<MonitoringActiveEvent> ActiveEvents
    { get { lock (_sync) return _activeEvents.Values.ToArray(); } }

    public async Task RetryCaptureAsync(Guid eventId)
    {
        CaptureWrite write;
        lock (_sync)
        {
            if (!_captures.TryGetValue(eventId, out write!)) return;
            if (!write.Task.IsCompleted) return;
            write.Error = null;
            write.Task = Task.Run(() => PersistCaptureAsync(write));
        }
        await write.Task.ConfigureAwait(false);
        if (write.Error is not null) throw write.Error;
    }

    public IReadOnlyList<MonitoringRunState> States
    {
        get { lock (_sync) return _states.Values.OrderBy(item => _definitions[item.TaskId].CreatedAtUtc).ToArray(); }
    }

    public IReadOnlyList<MonitoringTaskDraft> Definitions
    {
        get { lock (_sync) return _definitions.Values.OrderBy(item => item.CreatedAtUtc).ToArray(); }
    }

    public async Task<IReadOnlyList<MonitoringBatch>> GetRecentBatchesAsync(Guid taskId,
        CancellationToken cancellationToken = default)
    {
        Runtime? runtime;
        lock (_sync)
            _runtimes.TryGetValue(taskId, out runtime);
        if (runtime is null) return [];
        await runtime.Gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try { return runtime.Buffer.Batches.ToArray(); }
        finally { runtime.Gate.Release(); }
    }

    public Task AddTaskAsync(MonitoringTaskDraft definition, CancellationToken cancellationToken) =>
        ManageAsync(() => AddTaskCoreAsync(definition, cancellationToken));

    private Task AddTaskCoreAsync(MonitoringTaskDraft definition, CancellationToken cancellationToken)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        lock (_sync)
        {
            cancellationToken.ThrowIfCancellationRequested();
            MonitoringValidation.ValidateDraft(definition, _definitions.Values.ToArray());
            if (_definitions.ContainsKey(definition.TaskId)) throw new ArgumentException("Task already exists.", nameof(definition));
            _definitions.Add(definition.TaskId, definition);
            _states.Add(definition.TaskId, InitialState(definition.TaskId));
        }
        Publish();
        return Task.CompletedTask;
    }

    public Task LoadAsync(IReadOnlyList<MonitoringTaskDraft> definitions, CancellationToken cancellationToken) =>
        ManageAsync(() => LoadCoreAsync(definitions, cancellationToken));

    private Task LoadCoreAsync(
        IReadOnlyList<MonitoringTaskDraft> definitions,
        CancellationToken cancellationToken)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(definitions);
        cancellationToken.ThrowIfCancellationRequested();
        var accepted = new List<MonitoringTaskDraft>();
        foreach (var definition in definitions)
        {
            MonitoringValidation.ValidateDraft(definition, accepted);
            accepted.Add(definition);
        }

        foreach (var definition in accepted)
        {
            lock (_sync)
            {
                _definitions.Add(definition.TaskId, definition);
                _states.Add(definition.TaskId, InitialState(definition.TaskId));
            }
        }
        Publish();
        return Task.CompletedTask;
    }

    public Task UpdateTaskAsync(MonitoringTaskDraft definition, CancellationToken cancellationToken) =>
        ManageAsync(() => UpdateTaskCoreAsync(definition, cancellationToken));

    private Task UpdateTaskCoreAsync(MonitoringTaskDraft definition, CancellationToken cancellationToken)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        lock (_sync)
        {
            var existing = _definitions.Values.Where(item => item.TaskId != definition.TaskId).ToArray();
            cancellationToken.ThrowIfCancellationRequested();
            MonitoringValidation.ValidateDraft(definition, existing);
            if (!_definitions.ContainsKey(definition.TaskId)) throw new KeyNotFoundException();
            EnsureEditable(definition.TaskId);
            _definitions[definition.TaskId] = definition;
        }
        Publish();
        return Task.CompletedTask;
    }

    public Task RemoveTaskAsync(Guid taskId, CancellationToken cancellationToken) =>
        ManageAsync(() => RemoveTaskCoreAsync(taskId, cancellationToken));

    private async Task RemoveTaskCoreAsync(Guid taskId, CancellationToken cancellationToken)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        Runtime? runtime;
        lock (_sync)
        {
            EnsureEditable(taskId);
            _runtimes.TryGetValue(taskId, out runtime);
        }
        if (runtime is not null) await StopRuntimeAsync(runtime).ConfigureAwait(false);
        lock (_sync)
        {
            _runtimes.Remove(taskId);
            _definitions.Remove(taskId);
            _states.Remove(taskId);
        }
        Publish();
        await PromoteWaitingAsync(cancellationToken).ConfigureAwait(false);
    }

    private async Task ManageAsync(Func<Task> action)
    {
        await _operations.WaitAsync().ConfigureAwait(false);
        try { ObjectDisposedException.ThrowIf(_disposed, this); await action().ConfigureAwait(false); }
        finally { _operations.Release(); }
    }

    private void EnsureEditable(Guid taskId)
    {
        if (_states.TryGetValue(taskId, out var state) && state.CollectionState is
            MonitoringCollectionState.Waiting or MonitoringCollectionState.Starting or MonitoringCollectionState.Collecting)
            throw new InvalidOperationException("请先停止任务，再修改或删除。尚未完成的事件将保存为部分报告。");
        if (_captures.Values.Any(write => write.Capture.Definition.TaskId == taskId))
            throw new InvalidOperationException("事件数据尚未保存，请先等待保存完成或在事件记录中重试失败事件。");
    }

    public Task StartTaskAsync(Guid taskId, MonitoringConnectionContext context, CancellationToken cancellationToken) =>
        PrepareStartTaskAsync(taskId, (_, _) => Task.FromResult<MonitoringConnectionContext?>(context), cancellationToken);

    // Reservation happens synchronously, before identity validation or output checks can yield.
    public Task PrepareStartTaskAsync(Guid taskId,
        Func<MonitoringTaskDraft, CancellationToken, Task<MonitoringConnectionContext?>> prepare,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(prepare);
        StartPreparation preparation;
        lock (_sync)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            EnsureEditable(taskId);
            var draft = _definitions.TryGetValue(taskId, out var found) ? found : throw new KeyNotFoundException();
            preparation = new(draft with { Points = draft.Points.ToArray() }, _states[taskId],
                CancellationTokenSource.CreateLinkedTokenSource(_lifetime.Token, cancellationToken));
            _preparingStarts.Add(taskId, preparation);
            _states[taskId] = _states[taskId] with { CollectionState = MonitoringCollectionState.Starting, Error = null };
        }
        Publish();
        return PrepareStartCoreAsync(taskId, preparation, prepare, cancellationToken);
    }

    private async Task PrepareStartCoreAsync(Guid taskId, StartPreparation preparation,
        Func<MonitoringTaskDraft, CancellationToken, Task<MonitoringConnectionContext?>> prepare,
        CancellationToken cancellationToken)
    {
        var token = preparation.Cancellation.Token;
        try
        {
            var context = await prepare(preparation.Draft, token).WaitAsync(token).ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
            if (context is null) return;
            var definition = MonitoringValidation.Resolve(preparation.Draft, context);
            await ManageAsync(async () =>
            {
                token.ThrowIfCancellationRequested();
                Runtime? previous;
                lock (_sync) _runtimes.TryGetValue(taskId, out previous);
                if (previous is not null) await StopRuntimeAsync(previous).ConfigureAwait(false);
                lock (_sync)
                {
                    token.ThrowIfCancellationRequested();
                    _runtimes.Remove(taskId);
                    _preparingStarts.Remove(taskId);
                    _pendingStarts.Add(taskId, new StartRequest(definition, context,
                        CancellationTokenSource.CreateLinkedTokenSource(_lifetime.Token, cancellationToken)));
                    _waiting.Enqueue(taskId);
                    _states[taskId] = InitialState(taskId) with { CollectionState = MonitoringCollectionState.Waiting };
                }
                Publish();
                await PromoteWaitingAsync(_lifetime.Token).ConfigureAwait(false);
            }).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            lock (_sync)
                if (_states.TryGetValue(taskId, out var state) && state.CollectionState == MonitoringCollectionState.Starting)
                    _states[taskId] = state with { CollectionState = MonitoringCollectionState.Stopped };
            throw;
        }
        catch (Exception exception)
        {
            // A failed preflight is not a failed acquisition run; keep the prior state and its timestamps.
            lock (_sync)
                if (_preparingStarts.TryGetValue(taskId, out var current) && ReferenceEquals(current, preparation)
                    && _states.TryGetValue(taskId, out var state) && state.CollectionState == MonitoringCollectionState.Starting)
                    _states[taskId] = preparation.PreviousState with { Error = exception.ToString() };
            throw;
        }
        finally
        {
            lock (_sync)
            {
                if (_preparingStarts.Remove(taskId) && _states.TryGetValue(taskId, out var state)
                    && state.CollectionState == MonitoringCollectionState.Starting)
                    _states[taskId] = preparation.PreviousState;
                preparation.Cancellation.Dispose();
            }
            Publish();
        }
    }

    public Task StopTaskAsync(Guid taskId, CancellationToken cancellationToken)
    {
        // Cancel a connecting child before waiting for serialized management operations.
        lock (_sync)
        {
            if (_preparingStarts.TryGetValue(taskId, out var preparation)) preparation.Cancellation.Cancel();
            if (_pendingStarts.TryGetValue(taskId, out var request)) request.Cancellation.Cancel();
        }
        return ManageAsync(() => StopTaskCoreAsync(taskId, cancellationToken));
    }

    private async Task StopTaskCoreAsync(Guid taskId, CancellationToken cancellationToken)
    {
        Runtime? runtime;
        lock (_sync)
        {
            if (_preparingStarts.TryGetValue(taskId, out var preparation)) preparation.Cancellation.Cancel();
            if (_pendingStarts.TryGetValue(taskId, out var request) && !request.Promoting)
            { _pendingStarts.Remove(taskId); request.Cancellation.Dispose(); }
            _runtimes.TryGetValue(taskId, out runtime);
            if (!_states.ContainsKey(taskId)) return;
            if (runtime is null)
                _states[taskId] = _states[taskId] with
                { CollectionState = MonitoringCollectionState.Stopped, DetectionState = MonitoringDetectionState.Stopped };
        }
        if (runtime is not null)
        {
            await runtime.Gate.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                foreach (var seed in runtime.Seeds.Values.ToArray())
                    QueueCapture(runtime, seed, _clock.UtcNow, postIncomplete: _clock.UtcNow < seed.WindowEndUtc);
                runtime.Seeds.Clear(); runtime.Engine.Stop(); runtime.RunId = null;
                SetState(runtime.State with { RunId = null, CollectionState = MonitoringCollectionState.Stopped,
                    DetectionState = MonitoringDetectionState.Stopped }, runtime);
            }
            finally { runtime.Gate.Release(); }
            await StopRuntimeAsync(runtime).ConfigureAwait(false);
        }
        Publish();
        await PromoteWaitingAsync(_lifetime.Token).ConfigureAwait(false);
        try { await FlushCapturesAsync(taskId).ConfigureAwait(false); }
        catch (Exception exception)
        {
            lock (_sync) _states[taskId] = _states[taskId] with { Error = exception.ToString() };
            Publish(); throw;
        }
    }

    private async Task PromoteWaitingAsync(CancellationToken cancellationToken)
    {
        if (_shuttingDown) return;
        await _promotion.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            while (true)
            {
                Guid taskId;
                StartRequest request;
                lock (_sync)
                {
                    if (_runtimes.Values.Count(runtime => runtime.State.CollectionState == MonitoringCollectionState.Collecting)
                        >= MaximumRunningTasks || _waiting.Count == 0) return;
                    taskId = _waiting.Dequeue();
                    if (!_pendingStarts.TryGetValue(taskId, out request!)) continue;
                    request.Promoting = true;
                    _states[taskId] = _states[taskId] with { CollectionState = MonitoringCollectionState.Starting, Error = null };
                }
                Publish();
                try
                {
                    request.Cancellation.Token.ThrowIfCancellationRequested();
                    var context = request.Context;
                    var session = await _launcher.StartAsync(context.Credential, context.Sid, request.Definition,
                        request.Cancellation.Token).ConfigureAwait(false);
                    if (request.Cancellation.IsCancellationRequested)
                    {
                        await session.DisposeAsync().ConfigureAwait(false);
                        request.Cancellation.Token.ThrowIfCancellationRequested();
                    }
                    var runtime = new Runtime(request.Definition, session, _lifetime.Token);
                    runtime.RunId = Guid.NewGuid();
                    runtime.DetectionStartedAtUtc = _clock.UtcNow;
                    if (request.Definition.TriggerRule is { } rule)
                        runtime.Engine.Start(runtime.RunId.Value, runtime.DetectionStartedAtUtc.Value, rule);
                    runtime.State = runtime.State with { RunId = runtime.RunId,
                        TaskStartedAtUtc = runtime.DetectionStartedAtUtc,
                        DetectionStartedAtUtc = request.Definition.TriggerRule is null ? null : runtime.DetectionStartedAtUtc,
                        DetectionState = request.Definition.TriggerRule is null ? MonitoringDetectionState.NotStarted : MonitoringDetectionState.Detecting };
                    lock (_sync)
                    {
                        _runtimes[taskId] = runtime;
                        _states[taskId] = runtime.State;
                    }
                    Publish();
                    runtime.Loop = RunAsync(runtime);
                }
                catch (OperationCanceledException) when (request.Cancellation.IsCancellationRequested)
                {
                    lock (_sync) _states[taskId] = _states[taskId] with { CollectionState = MonitoringCollectionState.Stopped };
                    Publish();
                }
                catch (Exception exception) when (exception is not OperationCanceledException)
                {
                    lock (_sync)
                        _states[taskId] = _states[taskId] with
                        {
                            CollectionState = MonitoringCollectionState.Faulted,
                            Error = exception.ToString()
                        };
                    Publish();
                }
                finally
                {
                    lock (_sync) { _pendingStarts.Remove(taskId); request.Cancellation.Dispose(); }
                }
            }
        }
        finally { _promotion.Release(); }
    }

    private async Task RunAsync(Runtime runtime)
    {
        var nextDue = _clock.UtcNow;
        try
        {
            while (!runtime.Cancellation.IsCancellationRequested)
            {
                var started = _clock.UtcNow;
                var roundId = ++runtime.RoundId;
                var batch = await runtime.Session.ReadAsync(roundId, started, runtime.Cancellation.Token)
                    .ConfigureAwait(false);
                await runtime.Gate.WaitAsync(runtime.Cancellation.Token).ConfigureAwait(false);
                try
                {
                    if (runtime.RunId is { } runId && started >= runtime.DetectionStartedAtUtc)
                        batch = batch with { RunId = runId };
                    runtime.Buffer.Append(batch);
                    var errors = batch.Samples.Where(sample => !string.IsNullOrEmpty(sample.Error))
                        .Select(sample => $"{sample.ItemId}: {sample.Error}").ToArray();
                    lock (_sync)
                        errors = errors.Concat(_captures.Values.Where(write => write.Capture.Definition.TaskId == runtime.Definition.TaskId
                            && write.Error is not null).Select(write => write.Error!.ToString())).ToArray();
                    var state = runtime.State with { LastSampledAtUtc = batch.SampledAtUtc,
                        Error = errors.Length == 0 ? null : string.Join(System.Environment.NewLine, errors) };
                    int failedCaptures;
                    lock (_sync) failedCaptures = _captures.Values.Count(write =>
                        write.Capture.Definition.TaskId == runtime.Definition.TaskId && write.Error is not null);
                    if (runtime.RunId is not null && failedCaptures >= MaximumFailedCaptures)
                    {
                        // Retain every already-triggered event, but stop creating unbounded in-memory failures.
                        foreach (var seed in runtime.Seeds.Values)
                            QueueCapture(runtime, seed, batch.SampledAtUtc, postIncomplete: true);
                        runtime.Seeds.Clear(); runtime.Engine.Stop(); runtime.RunId = null;
                        runtime.DetectionStartedAtUtc = null;
                        state = state with { RunId = null, DetectionState = MonitoringDetectionState.Stopped };
                    }
                    if (failedCaptures >= MaximumFailedCaptures)
                        state = state with { Error = "事件快照连续保存失败，已停止检测以限制内存占用；采集继续。所有已触发事件仍保留，请在事件记录中重试。\n" + state.Error };
                    if (runtime.RunId is not null && runtime.Definition.TriggerRule is not null)
                    {
                        var decision = runtime.Engine.Accept(batch);
                        if (decision.NewEvent is { } seed)
                        {
                            runtime.Seeds.Add(seed.EventId, seed);
                            lock (_sync) _activeEvents.Add(seed.EventId,
                                new MonitoringActiveEvent(runtime.Definition.TaskId, runtime.Definition.Name, seed));
                            CapturesChanged?.Invoke();
                            state = state with
                            {
                                LastTriggeredAtUtc = seed.TriggeredAtUtc,
                                DetectionState = MonitoringDetectionState.CollectingPostTrigger
                            };
                        }
                        foreach (var eventId in decision.CompletedEventIds)
                            if (runtime.Seeds.TryGetValue(eventId, out var completedSeed))
                            {
                                QueueCapture(runtime, completedSeed, completedSeed.WindowEndUtc, postIncomplete: false,
                                    completingBatch: batch);
                                runtime.Seeds.Remove(eventId);
                            }
                        if (runtime.Engine.ActiveEvents.Count == 0)
                            state = state with { DetectionState = MonitoringDetectionState.Detecting };
                    }
                    var retention = TimeSpan.FromSeconds(runtime.Definition.TriggerRule is null
                        ? 900 : Math.Max(300, runtime.Definition.PreTriggerSeconds
                            + runtime.Definition.SamplingIntervalSeconds));
                    runtime.Buffer.Trim(batch.SampledAtUtc, retention,
                        runtime.Engine.ActiveEvents.Select(seed => new TimeRange(seed.ActualWindowStartUtc, seed.WindowEndUtc)).ToArray());
                    SetState(state, runtime);
                }
                finally { runtime.Gate.Release(); }

                var interval = TimeSpan.FromSeconds(runtime.Definition.SamplingIntervalSeconds);
                do { nextDue += interval; } while (nextDue <= _clock.UtcNow);
                await _clock.DelayAsync(nextDue - _clock.UtcNow, runtime.Cancellation.Token).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) when (runtime.Cancellation.IsCancellationRequested)
        {
        }
        catch (Exception exception)
        {
            await runtime.Gate.WaitAsync().ConfigureAwait(false);
            try
            {
                foreach (var seed in runtime.Seeds.Values.ToArray())
                    QueueCapture(runtime, seed, _clock.UtcNow, postIncomplete: _clock.UtcNow < seed.WindowEndUtc);
                runtime.Seeds.Clear(); runtime.Engine.Stop(); runtime.RunId = null;
                SetState(runtime.State with
                {
                    RunId = null,
                    CollectionState = runtime.Cancellation.IsCancellationRequested
                        ? MonitoringCollectionState.Stopped : MonitoringCollectionState.Faulted,
                    DetectionState = MonitoringDetectionState.Stopped,
                    Error = exception.ToString()
                }, runtime);
            }
            finally { runtime.Gate.Release(); }
        }
        finally
        {
            await runtime.Session.DisposeAsync().ConfigureAwait(false);
            if (runtime.State.CollectionState == MonitoringCollectionState.Faulted && !_lifetime.IsCancellationRequested)
                await PromoteWaitingAsync(_lifetime.Token).ConfigureAwait(false);
        }
    }

    private void QueueCapture(Runtime runtime, MonitoringEventSeed seed,
        DateTimeOffset actualEndUtc, bool postIncomplete, MonitoringBatch? completingBatch = null)
    {
        var end = actualEndUtc < seed.WindowEndUtc ? actualEndUtc : seed.WindowEndUtc;
        var batches = runtime.Buffer.Window(seed.ActualWindowStartUtc, end, seed.RunId);
        var actualStart = batches.Count == 0 ? seed.TriggeredAtUtc : batches[0].SampledAtUtc;
        var actualEnd = batches.Count == 0 ? seed.TriggeredAtUtc : batches[^1].SampledAtUtc;
        var interval = TimeSpan.FromSeconds(runtime.Definition.SamplingIntervalSeconds);
        // Only a successful boundary read confirms coverage, even when the prior sample was recent.
        var continuousPostBoundary = completingBatch is { } completed
            && completed.SampledAtUtc - actualEnd <= interval * 1.5
            && runtime.Definition.Points.All(point => completed.Samples.Any(sample =>
                string.Equals(sample.ItemId, point.ItemId, StringComparison.Ordinal)
                && string.IsNullOrEmpty(sample.Error) && (sample.Quality & 0xC0) == 0xC0));
        var capture = new MonitoringEventCapture(runtime.Definition, seed.RunId,
            runtime.DetectionStartedAtUtc!.Value, seed, actualStart, actualEnd,
            runtime.DetectionStartedAtUtc.Value > seed.RequestedWindowStartUtc
                || actualStart > seed.RequestedWindowStartUtc + interval,
            postIncomplete || (seed.WindowEndUtc > seed.TriggeredAtUtc && !continuousPostBoundary),
            batches);
        lock (_sync)
        {
            var write = new CaptureWrite(capture);
            _activeEvents.Remove(seed.EventId);
            _captures.Add(seed.EventId, write);
            write.Task = Task.Run(() => PersistCaptureAsync(write));
        }
        CapturesChanged?.Invoke();
    }

    private async Task PersistCaptureAsync(CaptureWrite write)
    {
        try
        {
            await _events.WriteAsync(write.Capture, CancellationToken.None).ConfigureAwait(false);
            lock (_sync) _captures.Remove(write.Capture.Event.EventId);
        }
        catch (Exception exception) { lock (_sync) write.Error = exception; }
        finally { CapturesChanged?.Invoke(); }
    }

    private async Task FlushCapturesAsync(Guid? taskId = null)
    {
        CaptureWrite[] writes;
        lock (_sync) writes = _captures.Values.Where(write => taskId is null || write.Capture.Definition.TaskId == taskId).ToArray();
        await Task.WhenAll(writes.Select(write => write.Task)).ConfigureAwait(false);
        var errors = writes.Where(write => write.Error is not null).Select(write => write.Error!).ToArray();
        if (errors.Length > 0) throw new AggregateException("事件快照保存失败；数据仍保留在内存，请在事件记录中重试后再退出。", errors);
    }

    private async Task StopRuntimeAsync(Runtime runtime)
    {
        if (runtime.Stopped) return;
        runtime.Stopped = true;
        runtime.Cancellation.Cancel();
        if (runtime.Loop is not null)
        {
            try { await runtime.Loop.ConfigureAwait(false); }
            catch (OperationCanceledException) { }
        }
        else await runtime.Session.DisposeAsync().ConfigureAwait(false);
        runtime.Cancellation.Dispose();
    }

    private void SetState(MonitoringRunState state, Runtime runtime)
    {
        runtime.State = state;
        lock (_sync) _states[state.TaskId] = state;
        Publish();
    }

    private void Publish() => StateChanged?.Invoke(States);

    private static MonitoringRunState InitialState(Guid taskId) => new(taskId, null,
        MonitoringCollectionState.NotStarted, MonitoringDetectionState.NotStarted,
        null, null, null, null);

    public async ValueTask DisposeAsync()
    {
        lock (_sync)
        {
            foreach (var request in _pendingStarts.Values) request.Cancellation.Cancel();
            foreach (var preparation in _preparingStarts.Values) preparation.Cancellation.Cancel();
        }
        await _operations.WaitAsync().ConfigureAwait(false);
        try
        {
            if (_disposed) return;
            _shuttingDown = true;
            var active = States.Where(state => state.CollectionState is MonitoringCollectionState.Collecting
                or MonitoringCollectionState.Faulted or MonitoringCollectionState.Waiting or MonitoringCollectionState.Starting).Select(state => state.TaskId).ToArray();
            foreach (var taskId in active) await StopTaskCoreAsync(taskId, CancellationToken.None).ConfigureAwait(false);
            await FlushCapturesAsync().ConfigureAwait(false);
            _disposed = true;
            _lifetime.Cancel();
            Runtime[] runtimes;
            lock (_sync) runtimes = _runtimes.Values.ToArray();
            var errors = new List<Exception>();
            foreach (var runtime in runtimes)
            {
                try { await StopRuntimeAsync(runtime).ConfigureAwait(false); }
                catch (Exception exception) { errors.Add(exception); }
            }
            _lifetime.Dispose();
            if (errors.Count > 0) throw new AggregateException("监测会话清理失败。", errors);
        }
        finally { _shuttingDown = false; _operations.Release(); }
    }

    private sealed class Runtime
    {
        internal Runtime(MonitoringTaskDefinition definition, IMonitoringSession session, CancellationToken lifetime)
        {
            Definition = definition;
            Session = session;
            Cancellation = CancellationTokenSource.CreateLinkedTokenSource(lifetime);
            Engine = new MonitoringTriggerEngine(TimeSpan.FromSeconds(definition.PreTriggerSeconds),
                TimeSpan.FromSeconds(definition.PostTriggerSeconds));
            // Bound memory while covering even the largest supported 64-point, 1-second window.
            Buffer = new MonitoringSampleBuffer(BufferCapacity(definition));
            State = new MonitoringRunState(definition.TaskId, null, MonitoringCollectionState.Collecting,
                MonitoringDetectionState.NotStarted, null, null, null, null);
        }

        internal static int BufferCapacity(MonitoringTaskDefinition definition) =>
            Math.Max(MonitoringSampleBuffer.DefaultMaximumSamples,
                definition.Points.Count * ((definition.PreTriggerSeconds + definition.PostTriggerSeconds)
                    / definition.SamplingIntervalSeconds + 3));
        internal MonitoringTaskDefinition Definition { get; set; }
        internal IMonitoringSession Session { get; }
        internal CancellationTokenSource Cancellation { get; }
        internal SemaphoreSlim Gate { get; } = new(1, 1);
        internal MonitoringTriggerEngine Engine { get; set; }
        internal MonitoringSampleBuffer Buffer { get; set; }
        internal Dictionary<Guid, MonitoringEventSeed> Seeds { get; } = [];
        internal MonitoringRunState State { get; set; }
        internal Guid? RunId { get; set; }
        internal DateTimeOffset? DetectionStartedAtUtc { get; set; }
        internal long RoundId { get; set; }
        internal Task? Loop { get; set; }
        internal bool Stopped { get; set; }
    }

    private sealed record StartRequest(MonitoringTaskDefinition Definition, MonitoringConnectionContext Context,
        CancellationTokenSource Cancellation)
    { internal bool Promoting { get; set; } }

    private sealed record StartPreparation(MonitoringTaskDraft Draft, MonitoringRunState PreviousState,
        CancellationTokenSource Cancellation);

    private sealed class CaptureWrite(MonitoringEventCapture capture)
    {
        internal MonitoringEventCapture Capture { get; } = capture;
        internal Task Task { get; set; } = Task.CompletedTask;
        internal Exception? Error { get; set; }
    }
}

public sealed record MonitoringActiveEvent(Guid TaskId, string TaskName, MonitoringEventSeed Event);
