using DComEasy.App.Monitoring;
using DComEasy.Core.Monitoring;

namespace DComEasy.App;

public partial class MainForm
{
    private MonitoringPage _monitoringPage = null!;
    private MonitoringTaskStore _monitoringTaskStore = null!;
    private readonly MonitoringApplicationServices? _monitoringServices;
    private readonly SemaphoreSlim _monitoringChanges = new(1, 1);
    private int _monitoringRefreshQueued;
    private bool _monitoringReloading;
    private bool _monitoringCloseInProgress;
    private bool _monitoringShutdownComplete;
    private readonly HashSet<string> _monitoringReportedErrors = [];

    private async Task CloseMonitoringAsync()
    {
        if (_monitoringCloseInProgress || _monitoringServices is null) return;
        if (_monitoringServices.Coordinator.States.Any(state => state.DetectionState == MonitoringDetectionState.CollectingPostTrigger)
            && SelectableMessageDialog.Show(this, "有事件尚未完成触发后记录。退出将保存部分报告，标注后段不足；已落盘报告队列下次启动继续处理。是否退出？",
                "监测任务尚未完成", MessageBoxButtons.OKCancel, MessageBoxIcon.Warning) != DialogResult.OK) return;
        _monitoringCloseInProgress = true;
        _monitoringPage.Enabled = false;
        try
        {
            await _monitoringChanges.WaitAsync();
            try { await _monitoringServices.DisposeAsync(); }
            finally { _monitoringChanges.Release(); }
            _monitoringShutdownComplete = true; _exitRequested = true; Close();
        }
        catch (Exception exception) { ShowMonitoringError(exception); }
        finally { _monitoringCloseInProgress = false; if (!IsDisposed) _monitoringPage.Enabled = true; }
    }

    private Control BuildMonitoringPage()
    {
        _monitoringTaskStore = _monitoringServices?.TaskStore ?? new MonitoringTaskStore();
        var errors = new List<Exception>();
        _monitoringPage = new MonitoringPage(_monitoringTaskStore.Read(errors.Add), []);
        _monitoringPage.TrendRequirementErrorRequested = MonitoringTrendRequirementError;
        _monitoringPage.ConnectionSummaryRequested = MonitoringConnectionSummary;
        _monitoringPage.PointBrowserRequested = async (expected, token) =>
        {
            var context = await _presenter.GetMonitoringBrowseContextAsync(expected, token);
            if (context is null) throw new OperationCanceledException();
            return new(context.Server, (path, cancellation) => _presenter.BrowseMonitoringPointsAsync(context, path, cancellation));
        };
        _monitoringPage.SaveRequested += async definition => await SaveMonitoringTaskAsync(definition);
        _monitoringPage.RefreshRequested += async () => await ReloadMonitoringTasksAsync();
        _monitoringPage.DeleteRequested += async taskId =>
        {
            await _monitoringChanges.WaitAsync();
            MonitoringTaskDraft? removed = null;
            try
            {
                if (_monitoringServices is not null)
                {
                    await _monitoringServices.InitializeAsync();
                    removed = _monitoringServices.Coordinator.Definitions.FirstOrDefault(task => task.TaskId == taskId);
                    await _monitoringServices.Coordinator.RemoveTaskAsync(taskId, CancellationToken.None);
                }
                try { await Task.Run(() => _monitoringTaskStore.Delete(taskId)); }
                catch
                {
                    if (removed is not null && _monitoringServices is not null)
                        await _monitoringServices.Coordinator.AddTaskAsync(removed, CancellationToken.None);
                    throw;
                }
                await RefreshMonitoringTasksAsync();
            }
            catch (Exception exception) { ShowMonitoringError(exception); }
            finally { _monitoringChanges.Release(); }
        };
        if (_monitoringServices is not null)
        {
            _monitoringPage.TrendPreviewRequested = async (draft, token) =>
            {
                var context = await _presenter.GetMonitoringConnectionContextAsync(token);
                if (context is null) throw new InvalidOperationException(MonitoringUi.Text("请先配置有效的 OPC 连接和用户信息。"));
                return await _monitoringServices.CreateTrendPreviewAsync(draft, context, token);
            };
            _monitoringPage.ReleaseTrendPreviewRequested = _monitoringServices.ReleaseTrendPreviewAsync;
            _monitoringPage.Enabled = false;
            _monitoringPage.TrendDataRequested = taskId => _monitoringServices.Coordinator.GetRecentBatchesAsync(taskId);
            _monitoringPage.OpenReportFolderRequested += path => MonitoringUi.Open(this, path);
            _monitoringPage.RetryRequested = eventId =>
            {
                if (!_monitoringServices.Coordinator.PendingCaptures.Any(item => item.Capture.Event.EventId == eventId))
                    return _monitoringServices.ReportQueue.Retry(eventId);
                _ = RetryMonitoringCaptureAsync(eventId); return true;
            };
            _monitoringPage.StartDetectionRequested += async taskId =>
            {
                try
                {
                    await _monitoringServices.Coordinator.PrepareStartTaskAsync(taskId, async (draft, token) =>
                    {
                        if (MonitoringUi.StartRequirementError(draft) is { } requirement)
                            throw new InvalidOperationException(requirement);
                        // Reservation and immutable draft precede identity validation; capture UI inputs now.
                        var context = await _presenter.GetMonitoringConnectionContextAsync(token);
                        if (context is null) return null;
                        var definition = MonitoringValidation.Resolve(draft, context);
                        if (definition.TriggerRule is not null)
                            await Task.Run(() => CheckMonitoringOutputDirectory(definition.OutputDirectory), token);
                        return context;
                    }, CancellationToken.None);
                }
                catch (OperationCanceledException) { }
                catch (Exception exception) { ShowMonitoringError(exception); }
            };
            _monitoringPage.StopDetectionRequested += async taskId =>
            {
                try { await _monitoringServices.Coordinator.StopTaskAsync(taskId, CancellationToken.None); }
                catch (Exception exception) { ShowMonitoringError(exception); }
            };
            _monitoringServices.Coordinator.StateChanged += MonitoringStateChanged;
            _monitoringServices.Coordinator.CapturesChanged += MonitoringHistoryChanged;
            _monitoringServices.ReportQueue.HistoryChanged += MonitoringHistoryChanged;
            _monitoringServices.ReportQueue.Error += QueueMonitoringError;
            _monitoringServices.ReportError += QueueMonitoringError;
            Shown += InitializeMonitoringServices;
        }
        if (errors.Count > 0) Shown += (_, _) => ShowMonitoringError(new AggregateException("部分监测任务无法加载。", errors));
        // MainTabs is deliberately larger than its host to hide the native tab strip.
        // Unlike the existing workbench pages, monitoring has edge-docked controls:
        // fit them to the visible viewport, not to the partly clipped TabPage bounds.
        var host = new Panel { Dock = DockStyle.Fill, BackColor = UiTheme.Window };
        _monitoringPage.Dock = DockStyle.None;
        host.Controls.Add(_monitoringPage);
        void FitMonitoringViewport()
        {
            if (MainTabs.Parent is not { } viewport) return;
            var visible = host.RectangleToClient(viewport.RectangleToScreen(viewport.ClientRectangle));
            visible.Intersect(host.ClientRectangle);
            _monitoringPage.Bounds = visible;
        }
        host.Layout += (_, _) => FitMonitoringViewport();
        host.VisibleChanged += (_, _) => FitMonitoringViewport();
        return host;
    }

    private string MonitoringConnectionSummary() =>
        $"OPC: {HostTextBox.Text}:{PortTextBox.Text} / {ProgIdTextBox.Text} / {ClsidTextBox.Text}\r\n"
        + $"{MonitoringUi.Text("OPC 用户")}: {UserNameTextBox.Text}\r\n"
        + MonitoringUi.Text("连接和用户来自配置页及连接测试页，启动时固定本次运行配置。");

    private string? MonitoringTrendRequirementError(MonitoringTaskDraft draft) =>
        MonitoringValidation.CheckTrendPreview(draft, HostTextBox.Text, PortTextBox.Text,
            ProgIdTextBox.Text, ClsidTextBox.Text, UserNameTextBox.Text, PasswordTextBox.Text) switch
        {
            MonitoringTrendPreviewIssue.MissingPoints => MonitoringUi.Text("请先为任务添加点位。"),
            MonitoringTrendPreviewIssue.MissingHost => MonitoringUi.Text("请先在连接测试页填写 OPC 服务器地址。"),
            MonitoringTrendPreviewIssue.InvalidHost => MonitoringUi.Text("请在连接测试页填写有效的 OPC 服务器地址。"),
            MonitoringTrendPreviewIssue.InvalidPort => MonitoringUi.Text("请在连接测试页填写有效端口（1～65535）。"),
            MonitoringTrendPreviewIssue.MissingServerId => MonitoringUi.Text("请在连接测试页填写 ProgID 或 CLSID。"),
            MonitoringTrendPreviewIssue.InvalidServerId => MonitoringUi.Text("请在连接测试页填写有效的 ProgID。"),
            MonitoringTrendPreviewIssue.InvalidClsid => MonitoringUi.Text("请在连接测试页填写有效的 CLSID。"),
            MonitoringTrendPreviewIssue.MissingCredentials => MonitoringUi.Text("请先在配置页填写 OPC 用户名和密码。"),
            MonitoringTrendPreviewIssue.ServerMismatch => MonitoringUi.Text("当前 OPC 服务器与任务点位来源不一致，请在连接测试页切换到对应服务器。"),
            _ => null
        };

    private static void CheckMonitoringOutputDirectory(string directory)
    {
        if (string.IsNullOrWhiteSpace(directory)) throw new InvalidOperationException("请先设置报告输出目录。");
        Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, ".dcomeasy-write-check-" + Guid.NewGuid().ToString("N"));
        using var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None, 1, FileOptions.DeleteOnClose);
        stream.WriteByte(0); stream.Flush(true);
    }

    private async Task SaveMonitoringTaskAsync(MonitoringTaskDraft definition)
    {
        if (await TrySaveMonitoringTaskAsync(definition) is { } error) ShowMonitoringError(error);
    }

    private async Task<Exception?> TrySaveMonitoringTaskAsync(MonitoringTaskDraft definition,
        Func<MonitoringTaskDraft, MonitoringTaskDraft>? transform = null)
    {
        await _monitoringChanges.WaitAsync();
        MonitoringTaskDraft? original = null;
        var saved = false;
        try
        {
            if (_monitoringServices is not null) await _monitoringServices.InitializeAsync();
            var definitions = await Task.Run(() => _monitoringTaskStore.Read(exception => QueueMonitoringError(exception)));
            original = definitions.FirstOrDefault(task => task.TaskId == definition.TaskId);
            if (transform is not null)
                definition = transform(original ?? throw new InvalidOperationException("任务已删除，请重新选择。"));
            MonitoringOutputPath.ValidateConfiguration(definition, original, definitions);
            var state = _monitoringServices?.Coordinator.States.FirstOrDefault(item => item.TaskId == definition.TaskId);
            if (state?.CollectionState is MonitoringCollectionState.Collecting or MonitoringCollectionState.Starting or MonitoringCollectionState.Waiting)
                throw new InvalidOperationException("请先停止检测，再修改任务或点位。");
            await Task.Run(() => _monitoringTaskStore.Save(definition)); saved = true;
            if (_monitoringServices is not null)
            {
                if (original is null) await _monitoringServices.Coordinator.AddTaskAsync(definition, CancellationToken.None);
                else await _monitoringServices.Coordinator.UpdateTaskAsync(definition, CancellationToken.None);
            }
            await RefreshMonitoringTasksAsync(); _monitoringPage.SelectTask(definition.TaskId);
            return null;
        }
        catch (Exception exception)
        {
            if (saved)
            {
                try { await Task.Run(() => { if (original is null) _monitoringTaskStore.Delete(definition.TaskId); else _monitoringTaskStore.Save(original); }); }
                catch (Exception rollbackError) { exception = new AggregateException(exception, rollbackError); }
            }
            return exception;
        }
        finally { _monitoringChanges.Release(); }
    }

    private async Task RefreshMonitoringTasksAsync()
    {
        var tasks = _monitoringServices?.Coordinator.Definitions ?? await Task.Run(() => _monitoringTaskStore.Read(QueueMonitoringError));
        if (!IsDisposed) _monitoringPage.RefreshData(tasks, _monitoringServices?.Coordinator.States ?? []);
    }

    private async Task ReloadMonitoringTasksAsync()
    {
        if (_monitoringReloading || _monitoringCloseInProgress || _monitoringShutdownComplete) return;
        _monitoringReloading = true;
        try
        {
            await _monitoringChanges.WaitAsync();
            try
            {
                var errors = new List<Exception>();
                var diskTasks = await Task.Run(() => _monitoringTaskStore.Read(errors.Add));
                if (errors.Count > 0)
                    throw new AggregateException("任务文件读取失败；列表未同步，以免误移除任务。", errors);
                if (_monitoringServices is not null)
                {
                    await _monitoringServices.InitializeAsync();
                    await MonitoringTaskRefresh.SynchronizeAsync(diskTasks,
                        _monitoringServices.Coordinator, CancellationToken.None);
                }
                if (IsDisposed || Disposing) return;
                _monitoringPage.RefreshData(_monitoringServices?.Coordinator.Definitions ?? diskTasks,
                    _monitoringServices?.Coordinator.States ?? []);
                _monitoringPage.SetHistory(await ReadMonitoringHistoryAsync());
            }
            finally { _monitoringChanges.Release(); }
        }
        catch (Exception exception) { ShowMonitoringError(exception); }
        finally
        {
            _monitoringReloading = false;
        }
    }

    private async Task<IReadOnlyList<MonitoringEventIndexEntry>> ReadMonitoringHistoryAsync()
    {
        if (_monitoringServices is null) return [];
        var history = await Task.Run(() => _monitoringServices.EventStore.ReadHistory(QueueMonitoringError)
            .Where(entry => entry.State != MonitoringEventState.Completed
                || entry.PdfPath is { Length: > 0 } pdfPath && File.Exists(pdfPath)).ToArray());
        var pending = _monitoringServices.Coordinator.PendingCaptures.Select(item => new MonitoringEventIndexEntry(
            item.Capture.Event.EventId, item.Capture.Definition.TaskId,
            item.Error is null ? MonitoringEventState.PendingReport : MonitoringEventState.Failed,
            LastError: item.Error, TriggeredAtUtc: item.Capture.Event.TriggeredAtUtc,
            TaskName: item.Capture.Definition.Name, PreTriggerIncomplete: item.Capture.PreTriggerIncomplete,
            PostTriggerIncomplete: item.Capture.PostTriggerIncomplete));
        var active = _monitoringServices.Coordinator.ActiveEvents.Select(item => new MonitoringEventIndexEntry(
            item.Event.EventId, item.TaskId, MonitoringEventState.Collecting,
            TriggeredAtUtc: item.Event.TriggeredAtUtc, TaskName: item.TaskName,
            PreTriggerIncomplete: item.Event.ActualWindowStartUtc > item.Event.RequestedWindowStartUtc));
        return active.Concat(pending).Concat(history).DistinctBy(entry => entry.EventId).OrderByDescending(entry => entry.TriggeredAtUtc).ToArray();
    }

    private async Task RetryMonitoringCaptureAsync(Guid eventId)
    {
        try { await _monitoringServices!.Coordinator.RetryCaptureAsync(eventId); }
        catch (Exception exception) { ShowMonitoringError(exception); }
    }

    private async void InitializeMonitoringServices(object? sender, EventArgs e)
    {
        Shown -= InitializeMonitoringServices;
        try { await _monitoringServices!.InitializeAsync(); await RefreshMonitoringTasksAsync(); MonitoringHistoryChanged(); }
        catch (Exception exception) { ShowMonitoringError(exception); }
        finally { if (!IsDisposed && !Disposing) _monitoringPage.Enabled = true; }
    }

    private void MonitoringStateChanged(IReadOnlyList<MonitoringRunState> states)
    {
        if (!IsDisposed && !Disposing && IsHandleCreated && !InvokeRequired && _monitoringServices is not null)
        {
            _monitoringPage.RefreshData(_monitoringServices.Coordinator.Definitions, states);
            return;
        }
        if (IsDisposed || Disposing || !IsHandleCreated || Interlocked.Exchange(ref _monitoringRefreshQueued, 1) != 0) return;
        try
        {
            BeginInvoke(new Action(() =>
            {
                Interlocked.Exchange(ref _monitoringRefreshQueued, 0);
                if (!IsDisposed && !Disposing && _monitoringServices is not null)
                    _monitoringPage.RefreshData(_monitoringServices.Coordinator.Definitions, _monitoringServices.Coordinator.States);
            }));
        }
        catch (InvalidOperationException) { Interlocked.Exchange(ref _monitoringRefreshQueued, 0); }
    }

    private void MonitoringHistoryChanged()
    {
        if (IsDisposed || Disposing || !IsHandleCreated) return;
        try
        {
            BeginInvoke(new Action(async () =>
            {
                var history = await ReadMonitoringHistoryAsync();
                if (!IsDisposed && !Disposing) _monitoringPage.SetHistory(history);
            }));
        }
        catch (InvalidOperationException) { }
    }

    private void QueueMonitoringError(Exception exception)
    {
        if (IsDisposed || Disposing || !IsHandleCreated) return;
        lock (_monitoringReportedErrors)
            if (!_monitoringReportedErrors.Add(exception.ToString())) return;
        try { BeginInvoke(new Action(() => { if (!IsDisposed && !Disposing) ShowMonitoringError(exception); })); }
        catch (InvalidOperationException) { }
    }

    private void ShowMonitoringError(Exception exception)
    { if (!IsDisposed && !Disposing && !_monitoringShutdownComplete) MonitoringUi.Error(this, exception); }

    private void DisposeMonitoringServices()
    {
        if (_monitoringServices is null) return;
        _monitoringServices.Coordinator.StateChanged -= MonitoringStateChanged;
        _monitoringServices.Coordinator.CapturesChanged -= MonitoringHistoryChanged;
        _monitoringServices.ReportQueue.HistoryChanged -= MonitoringHistoryChanged;
        _monitoringServices.ReportQueue.Error -= QueueMonitoringError;
        _monitoringServices.ReportError -= QueueMonitoringError;
        _monitoringServices.DisposeAsync().AsTask().GetAwaiter().GetResult();
    }

    private void InitializeMonitoringContextMenus()
    {
        var nodeAdd = UiBindings.Bind(new ToolStripMenuItem { Name = "AddNodeToMonitoringTask" }, "Text",
            () => DComEasy.Core.Localization.UiText.Get("App.Monitoring.Add"));
        nodeAdd.Click += (_, _) =>
        {
            if (_opcQueryItem is { } queried) AddPointsToMonitoringTask([new MonitoringPoint(queried, queried)]);
            else if (OpcNodesTree.SelectedNode?.Tag is DComEasy.Core.Connections.OpcNode { ItemId: { } itemId } node)
                AddPointsToMonitoringTask([new MonitoringPoint(node.Name, itemId)]);
        };
        OpcNodesTree.ContextMenuStrip!.Items.Add(nodeAdd);
        OpcNodesTree.ContextMenuStrip.Opening += (_, _) => nodeAdd.Enabled = _opcQueryItem is not null
            || OpcNodesTree.SelectedNode?.Tag is DComEasy.Core.Connections.OpcNode { ItemId: not null };
        var monitorAdd = UiBindings.Bind(new ToolStripMenuItem { Name = "AddMonitorToMonitoringTask" }, "Text",
            () => DComEasy.Core.Localization.UiText.Get("App.Monitoring.Add"));
        monitorAdd.Click += (_, _) => AddPointsToMonitoringTask(OpcContextMonitors()
            .Where(node => node.ItemId is not null).Select(node => new MonitoringPoint(node.Name, node.ItemId!)).ToArray());
        OpcValueGrid.ContextMenuStrip!.Items.Add(monitorAdd);
        OpcValueGrid.ContextMenuStrip.Opening += (_, _) => monitorAdd.Enabled = OpcContextMonitors().Any(node => node.ItemId is not null);
    }

    private async void AddPointsToMonitoringTask(IReadOnlyList<MonitoringPoint> points)
    {
        if (points.Count == 0) return;
        try
        {
            _ = int.TryParse(PortTextBox.Text, out var port);
            var server = new MonitoringServer(HostTextBox.Text, port == 0 ? 135 : port, ProgIdTextBox.Text,
                Guid.TryParse(ClsidTextBox.Text, out var clsid) ? clsid : null);
            var tasks = await Task.Run(() => _monitoringTaskStore.Read(QueueMonitoringError));
            using var dialog = new AddToMonitoringTaskDialog(server, tasks, _monitoringServices?.Coordinator.States ?? []);
            if (dialog.ShowDialog(this) != DialogResult.OK) return;
            MonitoringTaskDraft? updated;
            if (dialog.CreateNew)
            {
                var seed = new MonitoringTaskDraft(Guid.NewGuid(), "新建监测任务",
                    points.DistinctBy(point => point.ItemId, StringComparer.Ordinal).ToArray(), 1, null, 30, 30, "", DateTimeOffset.UtcNow, server);
                using var creation = new MonitoringTaskCreationDialog(seed);
                if (creation.ShowDialog(this) != DialogResult.OK) return;
                updated = creation.Definition;
            }
            else
            {
                var errors = new List<Exception>(); var succeeded = 0;
                foreach (var task in dialog.SelectedTasks)
                {
                    var error = await TrySaveMonitoringTaskAsync(task, latest =>
                    {
                        if (latest.PointSourceServer is { } source && source.Identity != server.Identity)
                            throw new InvalidOperationException("任务服务器已变更，请重新选择。");
                        return latest with { Points = latest.Points.Concat(points).DistinctBy(point => point.ItemId, StringComparer.Ordinal).ToArray(), PointSourceServer = server };
                    });
                    if (error is null) succeeded++;
                    else errors.Add(new InvalidOperationException(task.Name, error));
                }
                if (errors.Count > 0) ShowMonitoringError(new AggregateException($"成功添加到 {succeeded} 个任务；{errors.Count} 个任务失败。", errors));
                return;
            }
            if (updated is not null) await SaveMonitoringTaskAsync(updated);
        }
        catch (Exception exception) { ShowMonitoringError(exception); }
    }
}
