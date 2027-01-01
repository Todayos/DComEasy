using System.Text.Json;
using DComEasy.App.Monitoring;
using DComEasy.Core.Monitoring;

internal static partial class Program
{
    private static void CheckMonitoringStorageRecovery(string root)
    {
        var directory = Path.Combine(root, "recovery");
        var store = new MonitoringEventStore(directory);
        var valid = SnapshotEvent();
        store.SaveSnapshot(valid);
        var variants = new Func<MonitoringEventIndexEntry, string>[]
        {
            index => JsonSerializer.Serialize(new { SchemaVersion = 999, Index = index }),
            _ => "{\"SchemaVersion\":1,\"Index\":null}",
            index => JsonSerializer.Serialize(new { SchemaVersion = 1, Index = index with { EventId = Guid.NewGuid() } }),
            _ => "{broken"
        };
        foreach (var variant in variants)
        {
            var broken = SnapshotEvent();
            store.SaveSnapshot(broken);
            var path = Path.Combine(directory, broken.EventId.ToString("N") + ".index.json");
            var content = variant(store.TryRead(broken.EventId)!.Index);
            File.WriteAllText(path, content);
            var errors = new List<Exception>();
            var history = store.ReadHistory(errors.Add);
            Check(history.Count == 1 && history[0].EventId == valid.EventId && errors.Count == 1,
                "invalid index must be reported while valid history remains readable");
            Check(File.ReadAllText(path) == content, "invalid index must retain its original evidence");
            File.Delete(path);
            File.Delete(Path.Combine(directory, broken.EventId.ToString("N") + ".snapshot.json"));
        }

    }

    private static void CheckOrphanHistoryRecovery(string root)
    {
        var directory = Path.Combine(root, "orphan-history");
        var store = new MonitoringEventStore(directory);
        var valid = SnapshotEvent();
        store.SaveSnapshot(valid);
        var orphan = SnapshotEvent();
        store.SaveSnapshot(orphan);
        var orphanIndex = Path.Combine(directory, orphan.EventId.ToString("N") + ".index.json");
        File.Delete(orphanIndex);
        var recovered = new MonitoringEventStore(directory).ReadHistory(error => throw error);
        Check(recovered.Any(entry => entry.EventId == orphan.EventId
                && entry.State == MonitoringEventState.PendingReport
                && entry.TriggeredAtUtc == orphan.Trigger.TriggeredAtUtc
                && entry.TaskName == orphan.TaskName && entry.PreTriggerIncomplete),
            "complete orphan snapshot must regain a pending history index with trigger metadata");
        Check(File.Exists(orphanIndex), "orphan recovery must persist its index across restarts");

        // Indexed samples are deliberately unreadable: history must only inspect their lightweight indices.
        File.WriteAllText(Path.Combine(directory, valid.EventId.ToString("N") + ".snapshot.json"), "{broken");
        Check(store.ReadHistory(error => throw error).Count == 2,
            "history recovery must not load samples for already indexed events");

        var wrongId = Guid.NewGuid();
        File.Copy(Path.Combine(directory, orphan.EventId.ToString("N") + ".snapshot.json"),
            Path.Combine(directory, wrongId.ToString("N") + ".snapshot.json"));
        var invalidErrors = new List<Exception>();
        Check(store.ReadHistory(invalidErrors.Add).Count == 2 && invalidErrors.Count == 1
              && !File.Exists(Path.Combine(directory, wrongId.ToString("N") + ".index.json")),
            "orphan recovery must reject snapshot identity mismatches without creating an index");
    }

    private static async Task CheckQueueStorageRecoveryAsync(string root)
    {
        await CheckQueueWithInvalidIndexAsync(root);
        await CheckOrphanQueueRecoveryAsync(root);
        await CheckRecoveredPdfRetryAsync(root);
        foreach (var csv in new[] { false, true })
            foreach (var truncated in new[] { false, true })
                await CheckUnregisteredOutputRecoveryAsync(root, csv, truncated);
    }

    private static async Task CheckQueueWithInvalidIndexAsync(string root)
    {
        var directory = Path.Combine(root, "invalid-index-queue");
        var store = new MonitoringEventStore(directory);
        var valid = SnapshotEvent() with { OutputDirectory = Path.Combine(root, "valid-index-output") };
        var broken = SnapshotEvent();
        store.SaveSnapshot(valid);
        store.SaveSnapshot(broken);
        File.WriteAllText(Path.Combine(directory, broken.EventId.ToString("N") + ".index.json"),
            JsonSerializer.Serialize(new { SchemaVersion = 999, Index = store.TryRead(broken.EventId)!.Index }));
        var errors = new System.Collections.Concurrent.ConcurrentQueue<Exception>();
        await using var queue = new MonitoringReportQueue(store, _ => "%PDF-complete"u8.ToArray(), _ => "complete,csv"u8.ToArray());
        queue.Error += errors.Enqueue;
        await queue.StartAsync();
        await WaitForAsync(() => store.TryRead(valid.EventId)?.Index.State == MonitoringEventState.Completed);
        Check(errors.Any(error => error is InvalidDataException),
            "invalid index must remain visible without blocking report startup or shutdown");
    }

    private static async Task CheckOrphanQueueRecoveryAsync(string root)
    {
        var directory = Path.Combine(root, "orphan-queue");
        var store = new MonitoringEventStore(directory);
        var snapshots = Enumerable.Range(0, 6).Select(_ => SnapshotEvent() with
            { OutputDirectory = Path.Combine(root, "orphan-output") }).ToArray();
        foreach (var snapshot in snapshots)
        {
            store.SaveSnapshot(snapshot);
            File.Delete(Path.Combine(directory, snapshot.EventId.ToString("N") + ".index.json"));
        }
        var failed = SnapshotEvent() with { OutputDirectory = Path.Combine(root, "failed-output") };
        store.SaveSnapshot(failed);
        store.MarkFailed(failed.EventId, "manual retry required");
        await using var queue = new MonitoringReportQueue(store, _ => "%PDF-complete"u8.ToArray(),
            _ => "complete,csv"u8.ToArray(), capacity: 1);
        await queue.StartAsync();
        await WaitForAsync(() => snapshots.All(snapshot => store.TryRead(snapshot.EventId)?.Index.State == MonitoringEventState.Completed));
        var history = store.ReadHistory(error => throw error);
        Check(history.Count == 7 && history.Single(entry => entry.EventId == failed.EventId).RetryCount == 1
              && store.TryRead(failed.EventId)!.Index.State == MonitoringEventState.Failed,
            "bounded restart recovery must process every orphan and leave failed reports for manual retry");
    }

    private static async Task CheckUnregisteredOutputRecoveryAsync(string root, bool csv, bool truncated)
    {
        var caseName = "unregistered-" + csv + "-" + truncated;
        var directory = Path.Combine(root, caseName);
        var store = new MonitoringEventStore(directory);
        var snapshot = SnapshotEvent() with { OutputDirectory = Path.Combine(root, caseName + "-output") };
        store.SaveSnapshot(snapshot);
        var paths = MonitoringOutputPath.CreateUnique(snapshot);
        var index = store.TryRead(snapshot.EventId)!.Index with { EventDirectory = paths.EventDirectory };
        if (csv)
        {
            File.WriteAllBytes(paths.PdfPath, "%PDF-registered"u8.ToArray());
            index = index with { PdfPath = paths.PdfPath, State = MonitoringEventState.PartiallyGenerated };
        }
        store.UpdateIndex(index);
        var unregistered = csv ? paths.CsvPath : paths.PdfPath;
        var original = truncated ? new byte[] { 1, 2 } : "previous full output or unrelated user file"u8.ToArray();
        File.WriteAllBytes(unregistered, original);
        await using (var queue = new MonitoringReportQueue(store,
            _ => "%PDF-regenerated-complete"u8.ToArray(), _ => "regenerated,complete,csv"u8.ToArray()))
        {
            await queue.StartAsync();
            await WaitForAsync(() => store.TryRead(snapshot.EventId)?.Index.State is MonitoringEventState.Completed or MonitoringEventState.Failed);
            var completed = store.TryRead(snapshot.EventId)!.Index;
            Check(completed.State == MonitoringEventState.Completed,
                "report published before index registration must recover instead of failing every retry");
            if (completed.State != MonitoringEventState.Completed) return;
            var published = csv ? completed.CsvPath! : completed.PdfPath!;
            var expected = csv ? "regenerated,complete,csv"u8.ToArray() : "%PDF-regenerated-complete"u8.ToArray();
            Check(File.ReadAllBytes(published).SequenceEqual(expected),
                "unregistered or truncated output must never be accepted as a complete report");
            Check(File.ReadAllBytes(unregistered).SequenceEqual(original),
                "recovery must preserve unknown existing files without overwriting user data");
            if (csv)
                Check(File.ReadAllBytes(completed.PdfPath!).SequenceEqual("%PDF-registered"u8.ToArray()),
                    "CSV recovery must preserve a previously registered PDF");
            Check(!Directory.EnumerateFiles(paths.EventDirectory, "*.tmp").Any(),
                "successful atomic publication must remove its temporary files");
        }
        await using var restarted = new MonitoringReportQueue(new MonitoringEventStore(directory),
            _ => throw new InvalidOperationException("completed PDF must not regenerate"),
            _ => throw new InvalidOperationException("completed CSV must not regenerate"));
        await restarted.StartAsync();
        await restarted.StopAsync();
        Check(store.TryRead(snapshot.EventId)!.Index.State == MonitoringEventState.Completed,
            "recovered output registration must survive a subsequent queue restart");
    }

    private static async Task CheckInitializationFailureCleanupAsync(string root)
    {
        const System.Reflection.BindingFlags flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
        var serviceType = typeof(MonitoringApplicationServices);
        var services = (MonitoringApplicationServices)Activator.CreateInstance(serviceType, flags, null,
            [new RefreshTestLauncher()], null)!;
        var store = new MonitoringEventStore(Path.Combine(root, "failed-init-events"));
        var queue = new MonitoringReportQueue(store, _ => [1], _ => [2]);
        serviceType.GetField("<EventStore>k__BackingField", flags)!.SetValue(services, store);
        serviceType.GetField("<TaskStore>k__BackingField", flags)!.SetValue(services,
            new MonitoringTaskStore(Path.Combine(root, "failed-init-tasks")));
        serviceType.GetField("<ReportQueue>k__BackingField", flags)!.SetValue(services, queue);
        var coordinator = (MonitoringCoordinator)serviceType.GetProperty("Coordinator", flags)!.GetValue(services)!;
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        try
        {
            try
            {
                await (Task)serviceType.GetMethod("InitializeAsync", flags)!.Invoke(services, [cancellation.Token])!;
                Check(false, "cancelled service initialization must report cancellation");
            }
            catch (OperationCanceledException) { }

            await services.DisposeAsync();
            Check(!queue.Enqueue(Guid.NewGuid()), "failed initialization cleanup must stop accepting report work");
            try
            {
                await coordinator.LoadAsync([], CancellationToken.None);
                Check(false, "failed initialization cleanup must dispose the coordinator");
            }
            catch (ObjectDisposedException) { }
            await services.DisposeAsync();
        }
        finally
        {
            await coordinator.DisposeAsync();
            await queue.StopAsync(drain: false);
        }
    }

    private static async Task CheckRecoveredPdfRetryAsync(string root)
    {
        var store = new MonitoringEventStore(Path.Combine(root, "recovered-pdf-retry"));
        var snapshot = SnapshotEvent() with { OutputDirectory = Path.Combine(root, "recovered-pdf-output") };
        store.SaveSnapshot(snapshot);
        var paths = MonitoringOutputPath.CreateUnique(snapshot);
        store.UpdateIndex(store.TryRead(snapshot.EventId)!.Index with { EventDirectory = paths.EventDirectory });
        File.WriteAllBytes(paths.PdfPath, "unknown prior output"u8.ToArray());
        var csvAttempts = 0;
        await using var queue = new MonitoringReportQueue(store, _ => "%PDF-complete-recovery"u8.ToArray(),
            _ => ++csvAttempts == 1 ? throw new IOException("CSV unavailable") : "complete,csv"u8.ToArray());
        await queue.StartAsync();
        await WaitForAsync(() => store.TryRead(snapshot.EventId)?.Index.State == MonitoringEventState.Failed);
        var partial = store.TryRead(snapshot.EventId)!.Index;
        Check(partial.PdfPath is not null && partial.PdfPath != paths.PdfPath
              && File.ReadAllBytes(partial.PdfPath).SequenceEqual("%PDF-complete-recovery"u8.ToArray()),
            "PDF recovery must register its fresh path before a subsequent CSV failure");
        await WaitForAsync(() => queue.Retry(snapshot.EventId));
        await WaitForAsync(() => store.TryRead(snapshot.EventId)?.Index.State == MonitoringEventState.Completed);
        var completed = store.TryRead(snapshot.EventId)!.Index;
        Check(completed.PdfPath == partial.PdfPath && completed.CsvPath == paths.CsvPath
              && File.ReadAllBytes(paths.PdfPath).SequenceEqual("unknown prior output"u8.ToArray()),
            "manual CSV retry must reuse the registered recovered PDF and preserve unknown prior output");
    }
}
