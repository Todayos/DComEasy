using System.Text.Json;
using DComEasy.App.Monitoring;
using DComEasy.Core.Monitoring;

internal static partial class Program
{
    private static void CheckMonitoringStorage()
    {
        var root = Path.Combine(Path.GetTempPath(), "DComEasy.MonitoringStorageTests");
        if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
        Directory.CreateDirectory(root);
        try
        {
            CheckTaskStore(Path.Combine(root, "tasks"));
            CheckInvalidTaskShapes(Path.Combine(root, "invalid-shapes"));
            CheckEventStore(Path.Combine(root, "events"));
            CheckMonitoringStorageRecovery(root);
            CheckOrphanHistoryRecovery(root);
            Task.Run(() => CheckInitializationFailureCleanupAsync(root)).GetAwaiter().GetResult();
            CheckTaskRefreshAsync(Path.Combine(root, "refresh-tasks")).GetAwaiter().GetResult();
        }
        finally
        {
            if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
        }
    }

    private static void CheckInvalidTaskShapes(string directory)
    {
        var store = new MonitoringTaskStore(directory);
        var valid = MonitoringTaskDraft.FromDefinition(Definition(Guid.NewGuid(), "Valid"));
        store.Save(valid);
        var path = Path.Combine(directory, "invalid.json");
        foreach (var json in new[] { "[]", "null", "{\"SchemaVersion\":\"3\",\"Task\":{}}", "{\"SchemaVersion\":3,\"Task\":[]}" })
        {
            File.WriteAllText(path, json);
            var errors = new List<Exception>();
            var tasks = store.Read(errors.Add);
            Check(tasks.Count == 1 && tasks[0].TaskId == valid.TaskId && errors.Count == 1,
                "wrong JSON shapes must report one bad file without blocking the remaining tasks");
            Check(File.ReadAllText(path) == json, "a rejected task file must be left intact");
        }
    }

    private static void CheckTaskStore(string directory)
    {
        var first = MonitoringTaskDraft.FromDefinition(Definition(Guid.NewGuid(), "任务一"));
        var second = MonitoringTaskDraft.FromDefinition(Definition(Guid.NewGuid(), "任务二"));
        var errors = new List<Exception>();
        var store = new MonitoringTaskStore(directory);
        store.Save(first);
        store.Save(second);

        var firstPath = Path.Combine(directory, first.TaskId.ToString("N") + ".json");
        using (var document = JsonDocument.Parse(File.ReadAllText(firstPath)))
            Check(document.RootElement.GetProperty("SchemaVersion").GetInt32() == 3,
                "task file must carry schema version 3");
        Check(store.Read(errors.Add).Select(item => item.TaskId).Order().SequenceEqual(
                new[] { first.TaskId, second.TaskId }.Order()),
            "task store must round-trip every task");

        try
        {
            store.Save(MonitoringTaskDraft.FromDefinition(Definition(Guid.NewGuid(), "  任务一  ")));
            Check(false, "task store must reject duplicate names ignoring case and whitespace");
        }
        catch (ArgumentException exception)
        {
            Check(exception.ParamName == "Name", "duplicate task error must identify Name");
        }

        var before = File.ReadAllBytes(firstPath);
        using (var locked = new FileStream(firstPath, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            try
            {
                store.Save(first with { SamplingIntervalSeconds = 2 });
                Check(false, "locked task destination must report save failure");
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                // Expected on Windows: replacement cannot overwrite a file locked without sharing.
            }
        }
        Check(File.ReadAllBytes(firstPath).SequenceEqual(before),
            "failed task replacement must preserve prior content");

        File.WriteAllText(Path.Combine(directory, "broken.json"), "{broken");
        var readable = store.Read(errors.Add);
        Check(readable.Count == 2 && errors.Count == 1,
            "one corrupt task file must be reported without hiding valid tasks");

        store.Delete(first.TaskId);
        Check(!File.Exists(firstPath) && File.Exists(Path.Combine(directory, second.TaskId.ToString("N") + ".json")),
            "delete must remove only the exact task identity");

        store.Delete(second.TaskId);
        File.Delete(Path.Combine(directory, "broken.json")); errors.Clear();
        var empty = new MonitoringTaskDraft(Guid.NewGuid(), "空任务", [], 1, null, 60, 60, "", DateTimeOffset.UtcNow);
        store.Save(empty);
        var reloaded = store.Read(errors.Add).Single();
        Check(reloaded.TaskId == empty.TaskId && reloaded.Points.Count == 0 && reloaded.PointSourceServer is null,
            "empty draft must round-trip without connection or points");
        store.Delete(empty.TaskId);
        var legacy = Definition(Guid.NewGuid(), "旧任务");
        var legacyPath = Path.Combine(directory, legacy.TaskId.ToString("N") + ".json");
        File.WriteAllText(legacyPath, JsonSerializer.Serialize(new { SchemaVersion = 1, Task = legacy }));
        var legacyBytes = File.ReadAllBytes(legacyPath);
        var migrated = store.Read(errors.Add).Single();
        Check(migrated.TaskId == legacy.TaskId && migrated.Points.SequenceEqual(legacy.Points)
              && migrated.OutputDirectory == legacy.OutputDirectory && migrated.Trigger?.Threshold == 1,
            "legacy migration must preserve task identity, points and report settings");
        Check(File.ReadAllBytes(legacyPath).SequenceEqual(legacyBytes), "reading must not rewrite legacy source");
        File.WriteAllText(legacyPath, JsonSerializer.Serialize(new { SchemaVersion = 2,
            Task = migrated with { PreTriggerSeconds = 3600, PostTriggerSeconds = 120 } }));
        var oldDraftBytes = File.ReadAllBytes(legacyPath);
        var bounded = store.Read(errors.Add).Single();
        Check(bounded.PreTriggerSeconds == 60 && bounded.PostTriggerSeconds == 60
              && bounded.TaskId == migrated.TaskId && File.ReadAllBytes(legacyPath).SequenceEqual(oldDraftBytes),
            "old long windows must load within the new limit without losing tasks or rewriting their source");
        File.WriteAllText(legacyPath, JsonSerializer.Serialize(new { SchemaVersion = 999, Task = legacy }));
        var unsupportedBytes = File.ReadAllBytes(legacyPath);
        Check(store.Read(errors.Add).Count == 0 && errors.Count == 1
              && File.ReadAllBytes(legacyPath).SequenceEqual(unsupportedBytes),
            "unknown schema must report an error without overwriting source");
    }

    private static void CheckEventStore(string directory)
    {
        var snapshot = SnapshotEvent();
        var errors = new List<Exception>();
        var store = new MonitoringEventStore(directory);
        store.SaveSnapshot(snapshot);
        Check(store.ReadHistory(errors.Add).Single().TriggeredAtUtc == snapshot.Trigger.TriggeredAtUtc,
            "event history must expose trigger metadata without loading sample snapshots");
        store.MarkFailed(snapshot.EventId, "disk failed: full detail");

        var afterRestart = new MonitoringEventStore(directory).ReadPending(errors.Add);
        var failed = afterRestart.Single(item => item.Snapshot.EventId == snapshot.EventId);
        Check(failed.Index.State == MonitoringEventState.Failed
              && failed.Index.LastError == "disk failed: full detail"
              && failed.Index.RetryCount == 1,
            "failed event must remain pending with complete retry information after restart");

        var second = SnapshotEvent();
        store.SaveSnapshot(second);
        File.WriteAllText(Path.Combine(directory, "broken.snapshot.json"), "not-json");
        var pending = store.ReadPending(errors.Add);
        Check(pending.Select(item => item.Snapshot.EventId).Order().SequenceEqual(
                new[] { snapshot.EventId, second.EventId }.Order()) && errors.Count == 1,
            "one corrupt event snapshot must not hide other pending events");

        var completed = failed.Index with
        {
            State = MonitoringEventState.Completed,
            PdfPath = "report.pdf",
            CsvPath = "data.csv",
            GeneratedAtUtc = DateTimeOffset.UtcNow,
            LastError = null
        };
        store.MarkCompleted(completed);
        Check(store.ReadPending(_ => { }).All(item => item.Snapshot.EventId != snapshot.EventId),
            "completed events must not be returned as pending work");
    }

    private static async Task CheckTaskRefreshAsync(string directory)
    {
        var synchronizer = typeof(MonitoringTaskStore).Assembly
            .GetType("DComEasy.App.Monitoring.MonitoringTaskRefresh")?
            .GetMethod("SynchronizeAsync", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic);
        Check(synchronizer is not null, "task refresh must reconcile disk records with the live coordinator");
        if (synchronizer is null) return;

        var removed = MonitoringTaskDraft.FromDefinition(Definition(Guid.NewGuid(), "移除项"));
        var changed = MonitoringTaskDraft.FromDefinition(Definition(Guid.NewGuid(), "修改项"));
        var added = MonitoringTaskDraft.FromDefinition(Definition(Guid.NewGuid(), "新增项"));
        var store = new MonitoringTaskStore(directory);
        store.Save(removed); store.Save(changed);
        await using var coordinator = new MonitoringCoordinator(new RefreshTestLauncher(), new RefreshTestWriter());
        await coordinator.LoadAsync(store.Read(_ => { }), CancellationToken.None);
        File.Delete(Path.Combine(directory, removed.TaskId.ToString("N") + ".json"));
        store.Save(changed with { SamplingIntervalSeconds = 3 });
        store.Save(added);

        async Task Synchronize()
        {
            var disk = store.Read(error => throw error);
            await (Task)synchronizer.Invoke(null, [disk, coordinator, CancellationToken.None])!;
        }
        await Synchronize();
        Check(coordinator.Definitions.Select(task => task.TaskId).Order().SequenceEqual(
                new[] { changed.TaskId, added.TaskId }.Order())
              && coordinator.Definitions.Single(task => task.TaskId == changed.TaskId).SamplingIntervalSeconds == 3,
            "refresh must remove deleted records, update edited records and add new records without starting them");

        var preparation = coordinator.PrepareStartTaskAsync(added.TaskId,
            async (_, token) => { await Task.Delay(Timeout.InfiniteTimeSpan, token); return null; }, CancellationToken.None);
        File.Delete(Path.Combine(directory, added.TaskId.ToString("N") + ".json"));
        await Synchronize();
        Check(coordinator.Definitions.Any(task => task.TaskId == added.TaskId)
              && coordinator.States.Single(state => state.TaskId == added.TaskId).CollectionState == MonitoringCollectionState.Starting,
            "refresh must not interrupt an active task whose record was removed outside the app");
        await coordinator.StopTaskAsync(added.TaskId, CancellationToken.None);
        try { await preparation; } catch (OperationCanceledException) { }
        await Synchronize();
        Check(coordinator.Definitions.All(task => task.TaskId != added.TaskId),
            "a stopped task with an externally deleted record must disappear on the next refresh");
    }

    private sealed class RefreshTestLauncher : IMonitoringSessionLauncher
    {
        public Task<IMonitoringSession> StartAsync(DComEasy.Core.Users.LocalCredential credential,
            DComEasy.Core.Common.SidValue expectedSid, MonitoringTaskDefinition definition, CancellationToken cancellationToken) =>
            throw new InvalidOperationException("Refresh must not launch acquisition.");
    }

    private sealed class RefreshTestWriter : IMonitoringEventWriter
    {
        public Task WriteAsync(MonitoringEventCapture capture, CancellationToken cancellationToken) => Task.CompletedTask;
    }

    private static MonitoringTaskDefinition Definition(Guid id, string name) => new(
        id, name, new MonitoringServer("server", 135, "Vendor.Server", Guid.NewGuid()),
        [new MonitoringPoint("A", "A")], 1,
        new NumericTriggerRule("A", NumericComparison.LessThan, 1), 60, 60,
        "D:\\Reports", "opc-user", DateTimeOffset.UtcNow);

    private static MonitoringEventSnapshot SnapshotEvent()
    {
        var task = Definition(Guid.NewGuid(), "任务-" + Guid.NewGuid().ToString("N"));
        var runId = Guid.NewGuid();
        var at = new DateTimeOffset(2026, 10, 10, 2, 0, 0, TimeSpan.Zero);
        var sample = new MonitoringSample(1, at, at, "A", "0.8", "VT_R8", 0.8, 0xC0, at, null);
        var trigger = new MonitoringEventSeed(Guid.NewGuid(), runId, at, at.AddMinutes(-1), at.AddSeconds(-20),
            at.AddMinutes(1), task.TriggerRule!, sample);
        var batch = new MonitoringBatch(task.TaskId, runId, 1, at, at, [sample]);
        return new MonitoringEventSnapshot(trigger.EventId, task.TaskId, runId, task.Name, task.Server,
            task.Points, task.SamplingIntervalSeconds, at.AddSeconds(-20), trigger, at.AddSeconds(-20),
            at.AddMinutes(1), true, false, [batch], task.OutputDirectory);
    }
}
