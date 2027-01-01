using System.Diagnostics;
using DComEasy.App.Monitoring;
using DComEasy.Core.Monitoring;

internal static partial class Program
{
    private static async Task CheckMonitoringReportQueueAsync()
    {
        var root = Path.Combine(Path.GetTempPath(), "DComEasy-monitoring-queue-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            CheckOutputPaths(root);
            await CheckQueueAsync(root);
            await CheckReportLanguageAsync(root);
            await CheckMissingSnapshotAsync(root);
            await CheckSmallQueueAsync(root);
            await CheckQueueStorageRecoveryAsync(root);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    private static async Task CheckReportLanguageAsync(string root)
    {
        var store = new MonitoringEventStore(Path.Combine(root, "language"));
        var snapshot = MonitoringReportSnapshot() with { OutputDirectory = Path.Combine(root, "localized") };
        store.SaveSnapshot(snapshot);
        var index = store.TryRead(snapshot.EventId)!.Index;
        store.UpdateIndex(index with { State = MonitoringEventState.PartiallyGenerated, ReportLanguage = "en-US" });
        await using var queue = new MonitoringReportQueue(store, _ => "%PDF"u8.ToArray());
        await queue.StartAsync();
        await WaitForAsync(() => store.TryRead(snapshot.EventId)?.Index.State == MonitoringEventState.Completed);
        var completed = store.TryRead(snapshot.EventId)!.Index;
        Check(completed.ReportLanguage == "en-US" && File.ReadLines(completed.CsvPath!).First().StartsWith("Round ID,"),
            "resuming an English report must retain its language even with a Chinese interface");
    }

    private static async Task CheckMissingSnapshotAsync(string root)
    {
        foreach (var state in new[] { MonitoringEventState.PendingReport, MonitoringEventState.PartiallyGenerated })
        {
            var store = new MonitoringEventStore(Path.Combine(root, "missing-" + state));
            var snapshot = MonitoringReportSnapshot() with { OutputDirectory = Path.Combine(root, "restored") };
            store.UpdateIndex(new(snapshot.EventId, snapshot.TaskId, state));
            await using var queue = new MonitoringReportQueue(store, _ => "%PDF"u8.ToArray());
            var first = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            queue.HistoryChanged += () => first.TrySetResult();
            await queue.StartAsync();
            await first.Task.WaitAsync(TimeSpan.FromSeconds(5));
            var failed = store.ReadHistory(error => throw error).Single();
            Check(failed.State == MonitoringEventState.Failed && failed.RetryCount == 1
                && !string.IsNullOrWhiteSpace(failed.LastError), "missing snapshots must fail once instead of looping");

            store.SaveSnapshot(snapshot);
            Check(queue.Retry(snapshot.EventId), "a recovered snapshot must allow manual retry");
            await WaitForAsync(() => store.TryRead(snapshot.EventId)?.Index.State == MonitoringEventState.Completed);
        }
    }

    private static async Task CheckSmallQueueAsync(string root)
    {
        var store = new MonitoringEventStore(Path.Combine(root, "small-queue"));
        var events = Enumerable.Range(0, 6).Select(index => MonitoringReportSnapshot() with
        { EventId = Guid.NewGuid(), Trigger = MonitoringReportSnapshot().Trigger with
            { TriggeredAtUtc = MonitoringReportSnapshot().Trigger.TriggeredAtUtc.AddSeconds(index) },
            OutputDirectory = Path.Combine(root, "small-reports") }).ToArray();
        foreach (var snapshot in events) store.SaveSnapshot(snapshot);
        await using var queue = new MonitoringReportQueue(store,
            _ => "%PDF"u8.ToArray(), _ => "csv"u8.ToArray(), capacity: 1);
        await queue.StartAsync();
        await WaitForAsync(() => events.All(snapshot =>
            store.TryRead(snapshot.EventId)?.Index.State == DComEasy.Core.Monitoring.MonitoringEventState.Completed));
        Check(store.ReadHistory(_ => { }).Count == 6, "completed reports must remain visible in history");
    }

    private static void CheckOutputPaths(string root)
    {
        var snapshot = MonitoringReportSnapshot() with
        {
            TaskName = " CON<>:\\/?*... ",
            OutputDirectory = root
        };
        var first = MonitoringOutputPath.CreateUnique(snapshot);
        Check(Directory.Exists(first.EventDirectory), "output path creation must reserve the event directory");
        Check(Path.GetFullPath(first.EventDirectory).StartsWith(Path.GetFullPath(root) + Path.DirectorySeparatorChar,
                StringComparison.OrdinalIgnoreCase),
            "sanitized output path must remain below the selected root");
        Check(!Path.GetFileName(Path.GetDirectoryName(first.EventDirectory)!).Equals("CON", StringComparison.OrdinalIgnoreCase),
            "Windows reserved task names must be sanitized");
        var localTrigger = snapshot.Trigger.TriggeredAtUtc.ToLocalTime();
        Check(Path.GetFileName(first.EventDirectory) == localTrigger.ToString("yyyy-MM-dd_HH-mm-ss", System.Globalization.CultureInfo.InvariantCulture),
            "event directory must use the local trigger time without a millisecond suffix when unused");
        var second = MonitoringOutputPath.CreateUnique(snapshot);
        Check(Path.GetFileName(second.EventDirectory) == localTrigger.ToString("yyyy-MM-dd_HH-mm-ss-fff", System.Globalization.CultureInfo.InvariantCulture),
            "an occupied event second must add milliseconds without overwriting the first archive");
        var third = MonitoringOutputPath.CreateUnique(snapshot);
        Check(Path.GetFileName(third.EventDirectory) == Path.GetFileName(second.EventDirectory) + "-2"
              && Directory.Exists(first.EventDirectory) && Directory.Exists(second.EventDirectory),
            "the same millisecond must receive a unique sequence suffix without overwriting earlier archives");
        Check(!Directory.EnumerateFiles(root, ".*", SearchOption.AllDirectories).Any(),
            "creating archive directories must not leave ownership or reservation files");
        var task = new MonitoringTaskDraft(snapshot.TaskId, snapshot.TaskName, snapshot.Points, 1, null, 60, 60, root, DateTimeOffset.UtcNow);
        MonitoringOutputPath.ValidateConfiguration(task, task, [task]);
        try
        {
            MonitoringOutputPath.ValidateConfiguration(task with { TaskId = Guid.NewGuid() }, null, [task]);
            Check(false, "another task must not adopt an occupied archive directory during configuration");
        }
        catch (IOException) { }
        try
        {
            MonitoringOutputPath.ValidateConfiguration(task, null, []);
            Check(false, "configuring a new archive must reject an existing directory even without task ownership markers");
        }
        catch (IOException) { }

        var empty = MonitoringOutputPath.SanitizeSegment(" ... ");
        var longName = MonitoringOutputPath.SanitizeSegment(new string('测', 300));
        Check(!string.IsNullOrWhiteSpace(empty) && empty is not "." and not "..",
            "empty or trailing-dot segments must receive a safe name");
        Check(longName.Length <= 80, "long path segments must be bounded");
    }

    private static async Task CheckQueueAsync(string root)
    {
        var storeDirectory = Path.Combine(root, "store");
        var outputDirectory = Path.Combine(root, "reports");
        var store = new MonitoringEventStore(storeDirectory);
        var snapshot = MonitoringReportSnapshot() with { OutputDirectory = outputDirectory };
        var releasePdf = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var pdfEntered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var csvAttempts = 0;
        await using (var queue = new MonitoringReportQueue(store,
            pdfRenderer: _ =>
            {
                pdfEntered.TrySetResult();
                releasePdf.Task.GetAwaiter().GetResult();
                return "%PDF-test"u8.ToArray();
            },
            csvRenderer: _ => ++csvAttempts == 1
                ? throw new IOException("CSV locked: complete diagnostic")
                : "csv"u8.ToArray()))
        {
            await queue.StartAsync();
            store.SaveSnapshot(snapshot);
            var timer = Stopwatch.StartNew();
            Check(queue.Enqueue(snapshot.EventId), "pending event must be accepted by the report queue");
            Check(timer.Elapsed < TimeSpan.FromMilliseconds(100), "enqueue must not wait for report rendering");
            await pdfEntered.Task.WaitAsync(TimeSpan.FromSeconds(5));
            releasePdf.TrySetResult();
            await WaitForAsync(() => store.TryRead(snapshot.EventId)?.Index.State == DComEasy.Core.Monitoring.MonitoringEventState.Failed);

            var partial = store.TryRead(snapshot.EventId)!;
            Check(partial.Index.PdfPath is { } pdf && File.Exists(pdf),
                "a successful PDF must remain available when CSV generation fails");
            Check(partial.Index.CsvPath is null && partial.Index.LastError!.Contains("complete diagnostic"),
                "partial generation must persist the complete failure and missing file state");
            var pdfBytes = File.ReadAllBytes(partial.Index.PdfPath!);

            Check(queue.Retry(snapshot.EventId), "failed event must be accepted for retry");
            await WaitForAsync(() => store.TryRead(snapshot.EventId)?.Index.State == DComEasy.Core.Monitoring.MonitoringEventState.Completed);
            var completed = store.TryRead(snapshot.EventId)!;
            Check(File.ReadAllBytes(completed.Index.PdfPath!).SequenceEqual(pdfBytes),
                "retry must not overwrite an already completed report file");
            Check(completed.Index.CsvPath is { } csv && File.Exists(csv),
                "event completes only after both report files exist");
        }

        var restartSnapshot = MonitoringReportSnapshot() with
        {
            EventId = Guid.NewGuid(),
            Trigger = snapshot.Trigger with { TriggeredAtUtc = snapshot.Trigger.TriggeredAtUtc.AddSeconds(1) },
            OutputDirectory = outputDirectory
        };
        store.SaveSnapshot(restartSnapshot);
        await using var restarted = new MonitoringReportQueue(store,
            pdfRenderer: _ => "%PDF-restart"u8.ToArray(), csvRenderer: _ => "csv"u8.ToArray());
        await restarted.StartAsync();
        await WaitForAsync(() => store.TryRead(restartSnapshot.EventId)?.Index.State == DComEasy.Core.Monitoring.MonitoringEventState.Completed);
        Check(store.TryRead(restartSnapshot.EventId)!.Index.GeneratedAtUtc is not null,
            "queue startup must resume pending snapshots and record completion time");
    }

    private static async Task WaitForAsync(Func<bool> condition)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(8));
        while (!condition())
        {
            await Task.Delay(20, timeout.Token);
        }
    }
}
