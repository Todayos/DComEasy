using DComEasy.App.Monitoring;
using DComEasy.Core.Common;
using DComEasy.Core.Monitoring;
using DComEasy.Core.Users;

internal static partial class Program
{
    private static void CheckMonitoringTrendPreviewUi()
    {
        var snapshot = MonitoringReportSnapshot();
        var draft = MonitoringTaskDraft.FromDefinition(Definition(snapshot.TaskId, "live preview"));
        var context = new MonitoringConnectionContext(draft.PointSourceServer!, new LocalCredential("preview-user", "secret"),
            SidValue.Parse("S-1-5-21-1-2-3-1001"));
        using var host = new Form { Size = new Size(1000, 700) };
        using var page = new MonitoringPage([draft], []); host.Controls.Add(page); host.Show();
        var starts = 0;
        typeof(MonitoringPage).GetEvent("StartDetectionRequested", PrivateInstance)!.GetAddMethod(true)!
            .Invoke(page, [new Action<Guid>(_ => starts++)]);
        var launcher = new PreviewUiLauncher();
        Func<MonitoringTaskDraft, CancellationToken, Task<MonitoringTrendPreview>> preview = (task, token) =>
            MonitoringTrendPreview.StartAsync(launcher, task, context, token);
        typeof(MonitoringPage).GetProperty("TrendPreviewRequested", PrivateInstance)!.SetValue(page, preview);
        var realReads = 0;
        Func<Guid, Task<IReadOnlyList<MonitoringBatch>>> read = _ => { realReads++; return Task.FromResult(snapshot.Batches); };
        typeof(MonitoringPage).GetProperty("TrendDataRequested", PrivateInstance)!.SetValue(page, read);
        var requirement = typeof(MonitoringPage).GetProperty("TrendRequirementErrorRequested", PrivateInstance);
        Check(requirement is not null, "trend opening must ask for a preflight configuration error");
        requirement?.SetValue(page, (Func<MonitoringTaskDraft, string?>)(_ => "请先填写服务器地址。"));
        string? preflightMessage = null;
        using (var notice = new System.Windows.Forms.Timer { Interval = 20 })
        {
            notice.Tick += (_, _) =>
            {
                var dialog = Application.OpenForms.Cast<Form>()
                    .FirstOrDefault(form => form.GetType().Name == "SelectableMessageDialog");
                if (dialog is null) return;
                preflightMessage = Descendants(dialog).OfType<RichTextBox>().First().Text;
                notice.Stop(); dialog.Close();
            };
            notice.Start();
            typeof(MonitoringPage).GetMethod("ShowTrend", PrivateInstance)!.Invoke(page, [draft]);
            notice.Stop();
        }
        var premature = Application.OpenForms.Cast<Form>()
            .FirstOrDefault(form => form.GetType().Name == "MonitoringTrendWindow");
        Check(preflightMessage == "请先填写服务器地址。" && premature is null,
            "missing basic connection settings must show a selectable reason before opening an empty trend window");
        if (premature is not null) { premature.Close(); PumpMonitoringPreview(() => premature.IsDisposed); }
        requirement?.SetValue(page, null);
        var area = Screen.FromControl(host).WorkingArea;
        host.Location = new Point(area.Left + (area.Width - host.Width) * 2 / 3,
            area.Top + (area.Height - host.Height) / 3);
        typeof(MonitoringPage).GetMethod("ShowTrend", PrivateInstance)!.Invoke(page, [draft]);
        var window = Application.OpenForms.Cast<Form>().Single(form => form.GetType().Name == "MonitoringTrendWindow");
        PumpMonitoringPreview(() => Field<DataGridView>(window, "_samples").Rows.Count > 0);
        var expected = new Point(
            Math.Clamp(host.Left + (host.Width - window.Width) / 2, area.Left, Math.Max(area.Left, area.Right - window.Width)),
            Math.Clamp(host.Top + (host.Height - window.Height) / 2, area.Top, Math.Max(area.Top, area.Bottom - window.Height)));
        Check(window.Owner == host && window.Location == expected,
            $"trend must open centered over its owner: expected {expected}, got {window.Location}");
        window.Location = area.Location;
        typeof(MonitoringPage).GetMethod("ShowTrend", PrivateInstance)!.Invoke(page, [draft]);
        Check(window.Location == area.Location, "reactivating a trend must preserve its manually chosen position");
        Check(starts == 0 && launcher.Sessions.Count == 1 && realReads == 0,
            "opening idle task trends must acquire samples without starting detection or reading a stale task buffer");
        Check(launcher.Sessions.Single().Definition.TriggerRule is null,
            "temporary trend acquisition must not create reports even when the task has a trigger rule");
        var state = new MonitoringRunState(draft.TaskId, Guid.NewGuid(), MonitoringCollectionState.Collecting,
            MonitoringDetectionState.Detecting, DateTimeOffset.UtcNow, null, null, null);
        Field<Button>(window, "_pause").PerformClick();
        page.RefreshData([draft], [state]);
        var refresh = (Task)window.GetType().GetMethod("RefreshAsync", PrivateInstance)!.Invoke(window, null)!;
        PumpMonitoringPreview(() => refresh.IsCompleted);
        Check(launcher.Sessions.Single().Disposed && realReads > 0 && launcher.Sessions.Count == 1,
            "running tasks must reuse task samples and stop the independent preview session");
        Field<Button>(window, "_pause").PerformClick();
        page.RefreshData([draft], []);
        refresh = (Task)window.GetType().GetMethod("RefreshAsync", PrivateInstance)!.Invoke(window, null)!;
        PumpMonitoringPreview(() => refresh.IsCompleted && launcher.Sessions.Count == 2);
        launcher.Sessions.Last().FailReads = true;
        PumpMonitoringPreview(() => launcher.Sessions.Last().Disposed);
        refresh = (Task)window.GetType().GetMethod("RefreshAsync", PrivateInstance)!.Invoke(window, null)!;
        PumpMonitoringPreview(() => refresh.IsCompleted);
        Field<Button>(window, "_retryPreview").PerformClick();
        PumpMonitoringPreview(() => launcher.Sessions.Count == 3);
        Check(launcher.Sessions.Count == 3, "retrying faulted preview acquisition must replace its failed session");
        window.Close(); PumpMonitoringPreview(() => window.IsDisposed);
        Check(launcher.Sessions.All(session => session.Disposed) && starts == 0,
            "closing a preview must dispose temporary sessions without changing task start state");
        using var delayed = (Form)Activator.CreateInstance(window.GetType(), PrivateInstance, null,
            [draft, null, Array.Empty<MonitoringBatch>(), null], null)!;
        var delivery = new TaskCompletionSource<MonitoringTrendPreview>(TaskCreationOptions.RunContinuationsAsynchronously);
        Func<MonitoringTaskDraft, CancellationToken, Task<MonitoringTrendPreview>> delayedPreview = (_, _) => delivery.Task;
        delayed.GetType().GetProperty("PreviewRequested", PrivateInstance)!.SetValue(delayed, delayedPreview);
        delayed.Show(host); Application.DoEvents();
        delayed.Dispose();
        var creating = MonitoringTrendPreview.StartAsync(launcher, draft, context, CancellationToken.None);
        PumpMonitoringPreview(() => creating.IsCompleted);
        var latePreview = creating.GetAwaiter().GetResult();
        delivery.SetResult(latePreview);
        PumpMonitoringPreview(() => launcher.Sessions.Last().Disposed);
        Check(launcher.Sessions.Last().Disposed, "a late preview result after direct window disposal must not leak its acquisition session");
        var cleanup = latePreview.DisposeAsync().AsTask(); PumpMonitoringPreview(() => cleanup.IsCompleted);
        host.Close();
    }
    private static void PumpMonitoringPreview(Func<bool> complete)
    {
        var deadline = DateTime.UtcNow.AddSeconds(5);
        while (!complete() && DateTime.UtcNow < deadline) { Application.DoEvents(); Thread.Sleep(10); }
        Check(complete(), "preview transition must complete within the bounded UI validation wait");
    }
    private sealed class PreviewUiLauncher : IMonitoringSessionLauncher
    {
        internal List<PreviewUiSession> Sessions { get; } = [];
        public Task<IMonitoringSession> StartAsync(LocalCredential credential, SidValue sid, MonitoringTaskDefinition definition, CancellationToken token)
        {
            var session = new PreviewUiSession(definition); lock (Sessions) Sessions.Add(session);
            return Task.FromResult<IMonitoringSession>(session);
        }
    }
    private sealed class PreviewUiSession(MonitoringTaskDefinition definition) : IMonitoringSession
    {
        internal MonitoringTaskDefinition Definition { get; } = definition;
        internal bool Disposed { get; private set; }
        internal bool FailReads { get; set; }
        public Task<MonitoringBatch> ReadAsync(long round, DateTimeOffset at, CancellationToken token) => FailReads
            ? Task.FromException<MonitoringBatch>(new IOException("Preview read failed: complete detail")) : Task.FromResult(
            new MonitoringBatch(Definition.TaskId, Guid.NewGuid(), round, at, at, Definition.Points.Select(point =>
                new MonitoringSample(round, at, at, point.ItemId, ".5", "Double", .5, 0xC0, at, null)).ToArray()));
        public ValueTask DisposeAsync() { Disposed = true; return ValueTask.CompletedTask; }
    }
}
