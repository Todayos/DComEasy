using DComEasy.Core.Monitoring;
using DComEasy.Core.Users;
using DComEasy.Core.Common;

namespace DComEasy.Core.Tests.Monitoring;

public sealed class MonitoringCoordinatorTests
{
    [Fact]
    public async Task Create_load_update_do_not_launch_sessions()
    {
        var launcher = new SessionLauncher();
        await using var coordinator = Coordinator(launcher, new ManualMonitoringClock());
        var task = Draft();
        await coordinator.LoadAsync([task], default);
        await coordinator.UpdateTaskAsync(task with { Name = "updated" }, default);
        await coordinator.AddTaskAsync(Draft() with { Points = [], Trigger = null, PointSourceServer = null }, default);
        Assert.Empty(launcher.StartedTaskIds);
        Assert.All(coordinator.States, state => Assert.Equal(MonitoringCollectionState.NotStarted, state.CollectionState));
    }

    [Fact]
    public async Task Start_without_rule_collects_only()
    {
        var launcher = new SessionLauncher(sampleValue: .5); var clock = new ManualMonitoringClock(); var writer = new EventWriter();
        await using var coordinator = Coordinator(launcher, clock, writer);
        var task = Draft() with { Trigger = null, OutputDirectory = "" };
        await coordinator.AddTaskAsync(task, default);
        await coordinator.StartTaskAsync(task.TaskId, Context(task), default);
        Assert.NotEmpty(await coordinator.GetRecentBatchesAsync(task.TaskId));
        Assert.Equal(MonitoringDetectionState.NotStarted, coordinator.States.Single().DetectionState);
        Assert.Empty(writer.Events); Assert.Empty(coordinator.ActiveEvents);
    }

    [Fact]
    public async Task Rule_task_retains_five_minutes_of_recent_trend_samples()
    {
        var launcher = new SessionLauncher(); var clock = new ManualMonitoringClock();
        await using var coordinator = Coordinator(launcher, clock);
        var task = Draft() with { SamplingIntervalSeconds = 60, PreTriggerSeconds = 30,
            PostTriggerSeconds = 0 };
        await coordinator.AddTaskAsync(task, default);
        await coordinator.StartTaskAsync(task.TaskId, Context(task), default);
        var first = Assert.Single(await coordinator.GetRecentBatchesAsync(task.TaskId)).SampledAtUtc;
        var session = launcher.Session(task.TaskId);
        for (var round = 2; round <= 7; round++)
        {
            await clock.WaitForScheduledDelayAsync();
            clock.Advance(TimeSpan.FromMinutes(1));
            await session.WaitForReadsAsync(round);
            await WaitUntilAsync(() => coordinator.States.Single().LastSampledAtUtc == clock.UtcNow);
        }
        var recent = await coordinator.GetRecentBatchesAsync(task.TaskId);
        Assert.Equal(6, recent.Count);
        Assert.Equal(first.AddMinutes(1), recent[0].SampledAtUtc);
        Assert.Equal(first.AddMinutes(6), recent[^1].SampledAtUtc);
    }

    [Theory]
    [InlineData("Points", false)]
    [InlineData("Points", true)]
    [InlineData("Trigger", false)]
    [InlineData("Trigger", true)]
    [InlineData("OutputDirectory", false)]
    [InlineData("OutputDirectory", true)]
    public async Task Invalid_start_conditions_restore_prior_state_without_starting_a_run(string parameter, bool restart)
    {
        var launcher = new SessionLauncher(); var clock = new ManualMonitoringClock();
        await using var coordinator = Coordinator(launcher, clock);
        var task = Draft() with { Trigger = null };
        await coordinator.AddTaskAsync(task, default);
        Session? priorSession = null;
        if (restart)
        {
            await coordinator.StartTaskAsync(task.TaskId, Context(task), default);
            priorSession = launcher.Session(task.TaskId);
            await coordinator.StopTaskAsync(task.TaskId, default);
            clock.Advance(TimeSpan.FromSeconds(10));
        }
        var invalid = parameter switch
        {
            "Points" => task with { Points = [] },
            "Trigger" => task with { Trigger = new(true, "A", NumericComparison.LessThan, null) },
            _ => task with { Trigger = new(true, "A", NumericComparison.LessThan, 1), OutputDirectory = "" }
        };
        await coordinator.UpdateTaskAsync(invalid, default);
        var before = Assert.Single(coordinator.States);
        var samples = await coordinator.GetRecentBatchesAsync(task.TaskId);
        var error = await Assert.ThrowsAsync<ArgumentException>(() => coordinator.StartTaskAsync(task.TaskId, Context(invalid), default));
        Assert.Equal(parameter, error.ParamName);
        var after = Assert.Single(coordinator.States);
        Assert.Equal(before, after with { Error = before.Error });
        Assert.Contains(error.Message, after.Error);
        Assert.Equal(samples, await coordinator.GetRecentBatchesAsync(task.TaskId));
        if (restart) Assert.Same(priorSession, launcher.Session(task.TaskId));
        else Assert.Empty(launcher.StartedTaskIds);
        await coordinator.UpdateTaskAsync(task, default);
        await coordinator.StartTaskAsync(task.TaskId, Context(task), default);
        Assert.Equal(MonitoringCollectionState.Collecting, coordinator.States.Single().CollectionState);
        Assert.Equal(clock.UtcNow, coordinator.States.Single().TaskStartedAtUtc);
    }

    [Fact]
    public async Task Preparation_failure_preserves_stopped_state_and_copyable_error()
    {
        var launcher = new SessionLauncher(); var clock = new ManualMonitoringClock();
        await using var coordinator = Coordinator(launcher, clock);
        var task = Draft() with { Trigger = null };
        await coordinator.AddTaskAsync(task, default);
        await coordinator.StartTaskAsync(task.TaskId, Context(task), default);
        await coordinator.StopTaskAsync(task.TaskId, default);
        var before = coordinator.States.Single();
        var priorSession = launcher.Session(task.TaskId);
        await Assert.ThrowsAsync<IOException>(() => coordinator.PrepareStartTaskAsync(task.TaskId,
            (_, _) => Task.FromException<MonitoringConnectionContext?>(new IOException("Report folder is not writable: full detail")), default));
        var after = coordinator.States.Single();
        Assert.Equal(before, after with { Error = before.Error });
        Assert.Contains("Report folder is not writable: full detail", after.Error);
        Assert.Same(priorSession, launcher.Session(task.TaskId));
    }

    [Fact]
    public async Task Task_start_time_is_recorded_without_a_rule_and_changes_only_on_restart()
    {
        var clock = new ManualMonitoringClock();
        await using var coordinator = Coordinator(new SessionLauncher(), clock);
        var task = Draft() with { Trigger = null, OutputDirectory = "" };
        await coordinator.AddTaskAsync(task, default);
        Assert.Null(coordinator.States.Single().TaskStartedAtUtc);
        var firstStart = clock.UtcNow;
        await coordinator.StartTaskAsync(task.TaskId, Context(task), default);
        Assert.Equal(firstStart, coordinator.States.Single().TaskStartedAtUtc);
        Assert.Null(coordinator.States.Single().DetectionStartedAtUtc);
        clock.Advance(TimeSpan.FromSeconds(5));
        await coordinator.StopTaskAsync(task.TaskId, default);
        Assert.Equal(firstStart, coordinator.States.Single().TaskStartedAtUtc);
        await coordinator.StartTaskAsync(task.TaskId, Context(task), default);
        Assert.Equal(clock.UtcNow, coordinator.States.Single().TaskStartedAtUtc);
        Assert.NotEqual(firstStart, coordinator.States.Single().TaskStartedAtUtc);
    }

    [Fact]
    public async Task Start_with_rule_detects_first_sample()
    {
        var launcher = new SessionLauncher(sampleValue: .5); var clock = new ManualMonitoringClock(); var writer = new EventWriter();
        await using var coordinator = Coordinator(launcher, clock, writer);
        var task = Draft() with { PostTriggerSeconds = 0 };
        await coordinator.AddTaskAsync(task, default);
        await coordinator.StartTaskAsync(task.TaskId, Context(task), default);
        await WaitUntilAsync(() => writer.Events.Count == 1);
        var capture = Assert.Single(writer.Events);
        Assert.Equal(clock.UtcNow, capture.Event.TriggeredAtUtc);
        Assert.Equal(clock.UtcNow, capture.DetectionStartedAtUtc);
        Assert.True(capture.PreTriggerIncomplete); Assert.False(capture.PostTriggerIncomplete);
        Assert.Single(capture.Batches);
    }

    [Fact]
    public async Task Running_task_cannot_be_restarted_updated_or_removed()
    {
        var launcher = new SessionLauncher(); await using var coordinator = Coordinator(launcher, new ManualMonitoringClock());
        var task = Draft() with { Trigger = null };
        await coordinator.AddTaskAsync(task, default); await coordinator.StartTaskAsync(task.TaskId, Context(task), default);
        await Assert.ThrowsAsync<InvalidOperationException>(() => coordinator.StartTaskAsync(task.TaskId, Context(task), default));
        await Assert.ThrowsAsync<InvalidOperationException>(() => coordinator.UpdateTaskAsync(task with { Name = "changed" }, default));
        await Assert.ThrowsAsync<InvalidOperationException>(() => coordinator.RemoveTaskAsync(task.TaskId, default));
        Assert.Equal(task, coordinator.Definitions.Single());
    }

    [Fact]
    public async Task Stop_ends_reads_and_retains_view_data()
    {
        var launcher = new SessionLauncher(); var clock = new ManualMonitoringClock();
        await using var coordinator = Coordinator(launcher, clock);
        var task = Draft(); await coordinator.AddTaskAsync(task, default);
        await coordinator.StartTaskAsync(task.TaskId, Context(task), default);
        var session = launcher.Session(task.TaskId); var started = coordinator.States.Single().DetectionStartedAtUtc;
        await coordinator.StopTaskAsync(task.TaskId, default);
        clock.Advance(TimeSpan.FromSeconds(10));
        Assert.Equal(1, session.ReadCalls); Assert.True(session.Disposed);
        Assert.Single(await coordinator.GetRecentBatchesAsync(task.TaskId));
        Assert.Equal(MonitoringCollectionState.Stopped, coordinator.States.Single().CollectionState);
        Assert.Equal(started, coordinator.States.Single().DetectionStartedAtUtc);
    }

    [Fact]
    public async Task Restart_uses_fresh_buffer_and_run_time()
    {
        var launcher = new SessionLauncher(); var clock = new ManualMonitoringClock();
        await using var coordinator = Coordinator(launcher, clock);
        var task = Draft(); await coordinator.AddTaskAsync(task, default);
        await coordinator.StartTaskAsync(task.TaskId, Context(task), default);
        var firstRun = coordinator.States.Single().RunId;
        await coordinator.StopTaskAsync(task.TaskId, default);
        clock.Advance(TimeSpan.FromSeconds(10));
        await coordinator.StartTaskAsync(task.TaskId, Context(task), default);
        var batch = Assert.Single(await coordinator.GetRecentBatchesAsync(task.TaskId));
        Assert.NotEqual(firstRun, batch.RunId); Assert.Equal(clock.UtcNow, batch.SampledAtUtc);
        Assert.Equal(clock.UtcNow, coordinator.States.Single().DetectionStartedAtUtc);
    }

    [Fact]
    public async Task Queued_start_keeps_its_connection_snapshot()
    {
        var launcher = new SessionLauncher(); var clock = new ManualMonitoringClock();
        await using var coordinator = Coordinator(launcher, clock);
        var tasks = Enumerable.Range(0, 9).Select(_ => Draft() with { Trigger = null }).ToArray();
        await coordinator.LoadAsync(tasks, default);
        foreach (var task in tasks.Take(8)) await coordinator.StartTaskAsync(task.TaskId, Context(task), default);
        var queued = tasks[8]; var context = Context(queued) with { Credential = new("current-user", "current-password") };
        await coordinator.StartTaskAsync(queued.TaskId, context, default);
        Assert.Equal(8, launcher.StartedTaskIds.Count);
        Assert.Equal(MonitoringCollectionState.Waiting, coordinator.States.Single(state => state.TaskId == queued.TaskId).CollectionState);
        context = context with { Credential = new("later-user", "different") };
        await coordinator.StopTaskAsync(tasks[0].TaskId, default);
        Assert.Equal("current-user", launcher.Credentials[queued.TaskId].UserName);
        Assert.Equal("current-password", launcher.Credentials[queued.TaskId].Password);
    }

    [Fact]
    public async Task Stop_cancels_queued_task()
    {
        var launcher = new SessionLauncher(); await using var coordinator = Coordinator(launcher, new ManualMonitoringClock());
        var tasks = Enumerable.Range(0, 9).Select(_ => Draft() with { Trigger = null }).ToArray();
        await coordinator.LoadAsync(tasks, default);
        foreach (var task in tasks) await coordinator.StartTaskAsync(task.TaskId, Context(task), default);
        await coordinator.StopTaskAsync(tasks[8].TaskId, default);
        await coordinator.StopTaskAsync(tasks[0].TaskId, default);
        Assert.DoesNotContain(tasks[8].TaskId, launcher.StartedTaskIds);
        Assert.Equal(MonitoringCollectionState.Stopped, coordinator.States.Single(state => state.TaskId == tasks[8].TaskId).CollectionState);
    }

    [Fact]
    public async Task Slow_read_never_overlaps_and_missed_intervals_are_not_replayed()
    {
        var clock = new ManualMonitoringClock(); var launcher = new SessionLauncher(blockFirstRead: true);
        await using var coordinator = Coordinator(launcher, clock);
        var task = Draft(); await coordinator.AddTaskAsync(task, default);
        await coordinator.StartTaskAsync(task.TaskId, Context(task), default);
        var session = launcher.Session(task.TaskId);
        clock.Advance(TimeSpan.FromSeconds(10)); Assert.Equal(1, session.ReadCalls);
        session.ReleaseFirstRead(); await session.FirstReadCompleted.Task.WaitAsync(TimeSpan.FromSeconds(2));
        await WaitUntilAsync(() => coordinator.States.Single().LastSampledAtUtc is not null);
        await Task.Delay(30); Assert.Equal(1, session.ReadCalls);
        clock.Advance(TimeSpan.FromSeconds(1)); await session.WaitForReadsAsync(2);
        Assert.Equal(1, session.MaximumConcurrentReads);
    }

    [Fact]
    public async Task Slow_event_persistence_does_not_block_following_sample_rounds()
    {
        var clock = new ManualMonitoringClock(); var launcher = new SessionLauncher(sampleValue: .5); var writer = new BlockingWriter();
        await using var coordinator = new MonitoringCoordinator(launcher, writer, clock);
        var task = Draft() with { PostTriggerSeconds = 0 }; await coordinator.AddTaskAsync(task, default);
        try
        {
            await coordinator.StartTaskAsync(task.TaskId, Context(task), default);
            await writer.Entered.Task.WaitAsync(TimeSpan.FromSeconds(2));
            clock.Advance(TimeSpan.FromSeconds(1)); await launcher.Session(task.TaskId).WaitForReadsAsync(2);
            Assert.Single(coordinator.PendingCaptures);
        }
        finally { writer.Release.TrySetResult(); }
        await coordinator.StopTaskAsync(task.TaskId, default); Assert.Empty(coordinator.PendingCaptures);
    }

    [Fact]
    public async Task Stop_with_failed_capture_does_not_drop_samples()
    {
        var clock = new ManualMonitoringClock(); var launcher = new SessionLauncher(sampleValue: .5); var writer = new FailingWriter();
        await using var coordinator = new MonitoringCoordinator(launcher, writer, clock);
        var task = Draft(); await coordinator.AddTaskAsync(task, default);
        await coordinator.StartTaskAsync(task.TaskId, Context(task), default);
        await WaitUntilAsync(() => coordinator.ActiveEvents.Count == 1);
        await Assert.ThrowsAsync<AggregateException>(() => coordinator.StopTaskAsync(task.TaskId, default));
        Assert.True(launcher.Session(task.TaskId).Disposed);
        var pending = Assert.Single(coordinator.PendingCaptures); Assert.NotEmpty(pending.Capture.Batches);
        Assert.True(pending.Capture.PostTriggerIncomplete);
        await Assert.ThrowsAsync<InvalidOperationException>(() => coordinator.StartTaskAsync(task.TaskId, Context(task), default));
        await Assert.ThrowsAsync<InvalidOperationException>(() => coordinator.RemoveTaskAsync(task.TaskId, default));
        writer.Fail = false; await coordinator.RetryCaptureAsync(pending.Capture.Event.EventId);
        Assert.Empty(coordinator.PendingCaptures);
    }

    [Fact]
    public async Task Restored_value_rearms_independent_overlapping_events()
    {
        var clock = new ManualMonitoringClock(); var launcher = new SessionLauncher(sampleValue: .5); var writer = new EventWriter();
        await using var coordinator = Coordinator(launcher, clock, writer);
        var task = Draft(); await coordinator.AddTaskAsync(task, default); await coordinator.StartTaskAsync(task.TaskId, Context(task), default);
        var session = launcher.Session(task.TaskId);
        clock.Advance(TimeSpan.FromSeconds(1)); await session.WaitForReadsAsync(2);
        await WaitUntilAsync(() => coordinator.States.Single().LastSampledAtUtc == clock.UtcNow);
        Assert.Single(coordinator.ActiveEvents);
        session.NextValue = 1; clock.Advance(TimeSpan.FromSeconds(1)); await session.WaitForReadsAsync(3);
        await WaitUntilAsync(() => coordinator.States.Single().LastSampledAtUtc == clock.UtcNow);
        session.NextValue = .9; clock.Advance(TimeSpan.FromSeconds(1)); await session.WaitForReadsAsync(4);
        await WaitUntilAsync(() => coordinator.ActiveEvents.Count == 2);
        await coordinator.StopTaskAsync(task.TaskId, default);
        Assert.Equal(2, writer.Events.Count); Assert.All(writer.Events, capture => Assert.True(capture.PostTriggerIncomplete));
    }

    [Fact]
    public async Task Normal_read_jitter_does_not_mark_a_completed_post_window_as_short()
    {
        var clock = new ManualMonitoringClock(); var launcher = new SessionLauncher(sampleValue: .5); var writer = new EventWriter();
        await using var coordinator = Coordinator(launcher, clock, writer);
        var task = Draft() with { PostTriggerSeconds = 1 }; await coordinator.AddTaskAsync(task, default);
        await coordinator.StartTaskAsync(task.TaskId, Context(task), default);
        var session = launcher.Session(task.TaskId); session.SampleOffset = TimeSpan.FromMilliseconds(1);
        clock.Advance(TimeSpan.FromSeconds(1)); await session.WaitForReadsAsync(2);
        await WaitUntilAsync(() => writer.Events.Count == 1);
        var capture = Assert.Single(writer.Events);
        Assert.False(capture.PostTriggerIncomplete); Assert.All(capture.Batches, batch => Assert.True(batch.SampledAtUtc <= capture.Event.WindowEndUtc));
    }

    [Fact]
    public async Task Real_one_hertz_jitter_preserves_a_complete_post_window()
    {
        var clock = new ManualMonitoringClock();
        clock.Advance(new DateTimeOffset(2026, 10, 26, 5, 46, 10, TimeSpan.Zero) - clock.UtcNow);
        var launcher = new SessionLauncher(blockFirstRead: true, sampleValue: .5); var writer = new EventWriter();
        await using var coordinator = Coordinator(launcher, clock, writer);
        var task = Draft() with { PostTriggerSeconds = 3 }; await coordinator.AddTaskAsync(task, default);
        await coordinator.StartTaskAsync(task.TaskId, Context(task), default);
        var session = launcher.Session(task.TaskId);
        session.SampleOffset = TimeSpan.FromTicks(7_742_309);
        session.ReleaseFirstRead();
        await clock.WaitForScheduledDelayAsync();
        var triggeredAt = Assert.Single(coordinator.ActiveEvents).Event.TriggeredAtUtc;
        Assert.Equal("2026-10-26T05:46:10.7742309+00:00", triggeredAt.ToString("O"));

        session.SampleOffset = TimeSpan.FromTicks(7_608_142);
        for (var round = 2; round <= 3; round++)
        {
            await clock.WaitForScheduledDelayAsync();
            clock.Advance(TimeSpan.FromSeconds(1));
            await session.WaitForReadsAsync(round);
            await WaitUntilAsync(() => coordinator.States.Single().LastSampledAtUtc == clock.UtcNow + session.SampleOffset);
        }
        await clock.WaitForScheduledDelayAsync();
        session.SampleOffset = TimeSpan.FromTicks(7_750_000);
        clock.Advance(TimeSpan.FromSeconds(1));
        await session.WaitForReadsAsync(4);
        await WaitUntilAsync(() => writer.Events.Count == 1);
        var capture = Assert.Single(writer.Events);
        Assert.Equal(triggeredAt.AddSeconds(3), capture.Event.WindowEndUtc);
        Assert.Equal("2026-10-26T05:46:12.7608142+00:00", capture.ActualEndUtc.ToString("O"));
        Assert.Equal(TimeSpan.FromTicks(10_134_167), capture.Event.WindowEndUtc - capture.ActualEndUtc);
        Assert.False(capture.PostTriggerIncomplete);
        Assert.Equal(3, capture.Batches.Count);
        Assert.All(capture.Batches, batch => Assert.True(batch.SampledAtUtc <= capture.Event.WindowEndUtc));
        await coordinator.StopTaskAsync(task.TaskId, default);
        Assert.Single(writer.Events);
    }

    [Theory]
    [InlineData(1, 1400, false)]
    [InlineData(1, 1600, true)]
    [InlineData(1, 2000, true)]
    [InlineData(2, 2800, false)]
    [InlineData(2, 3200, true)]
    public async Task Completed_post_window_distinguishes_boundary_jitter_from_missing_tail(
        int intervalSeconds, int tailMilliseconds, bool incomplete)
    {
        var clock = new ManualMonitoringClock(); var launcher = new SessionLauncher(sampleValue: .5); var writer = new EventWriter();
        await using var coordinator = Coordinator(launcher, clock, writer);
        var task = Draft() with { SamplingIntervalSeconds = intervalSeconds, PostTriggerSeconds = 3 * intervalSeconds };
        await coordinator.AddTaskAsync(task, default);
        await coordinator.StartTaskAsync(task.TaskId, Context(task), default);
        var session = launcher.Session(task.TaskId);
        await clock.WaitForScheduledDelayAsync();
        session.SampleOffset = TimeSpan.FromSeconds(2 * intervalSeconds) - TimeSpan.FromMilliseconds(tailMilliseconds);
        clock.Advance(TimeSpan.FromSeconds(intervalSeconds));
        await session.WaitForReadsAsync(2);
        await clock.WaitForScheduledDelayAsync();
        session.SampleOffset = TimeSpan.Zero;
        clock.Advance(TimeSpan.FromSeconds(2 * intervalSeconds + .1));
        await session.WaitForReadsAsync(3);
        await WaitUntilAsync(() => writer.Events.Count == 1);
        var capture = Assert.Single(writer.Events);
        Assert.Equal(incomplete, capture.PostTriggerIncomplete);
        Assert.Equal(TimeSpan.FromMilliseconds(tailMilliseconds), capture.Event.WindowEndUtc - capture.ActualEndUtc);
        Assert.Equal(2, capture.Batches.Count);
        Assert.All(capture.Batches, batch => Assert.True(batch.SampledAtUtc <= capture.Event.WindowEndUtc));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Missing_cross_boundary_round_keeps_post_window_incomplete(bool failReadAfterWindow)
    {
        var clock = new ManualMonitoringClock(); var launcher = new SessionLauncher(blockFirstRead: true, sampleValue: .5);
        var writer = new EventWriter();
        await using var coordinator = Coordinator(launcher, clock, writer);
        var task = Draft() with { PostTriggerSeconds = 3 };
        await coordinator.AddTaskAsync(task, default);
        await coordinator.StartTaskAsync(task.TaskId, Context(task), default);
        var session = launcher.Session(task.TaskId);
        session.SampleOffset = TimeSpan.FromMilliseconds(400);
        session.ReleaseFirstRead();
        await clock.WaitForScheduledDelayAsync();
        session.SampleOffset = TimeSpan.Zero;
        for (var round = 2; round <= 3; round++)
        {
            await clock.WaitForScheduledDelayAsync();
            clock.Advance(TimeSpan.FromSeconds(1));
            await session.WaitForReadsAsync(round);
        }
        await clock.WaitForScheduledDelayAsync();
        session.FailReads = failReadAfterWindow;
        clock.Advance(TimeSpan.FromSeconds(2));
        await session.WaitForReadsAsync(4);
        await WaitUntilAsync(() => writer.Events.Count == 1);
        var capture = Assert.Single(writer.Events);
        Assert.Equal(new[] { 0, 600, 1600 }, capture.Batches
            .Select(batch => (int)(batch.SampledAtUtc - capture.Event.TriggeredAtUtc).TotalMilliseconds));
        Assert.Equal(TimeSpan.FromMilliseconds(1400), capture.Event.WindowEndUtc - capture.ActualEndUtc);
        Assert.True(capture.PostTriggerIncomplete);
        Assert.All(capture.Batches, batch => Assert.True(batch.SampledAtUtc <= capture.Event.WindowEndUtc));
    }

    [Theory]
    [InlineData("Error", true)]
    [InlineData("BadQuality", true)]
    [InlineData("MissingPoint", true)]
    [InlineData("GoodNonNumeric", false)]
    public async Task Boundary_tolerance_requires_a_complete_good_batch(string completingBatchKind, bool incomplete)
    {
        var clock = new ManualMonitoringClock(); var launcher = new SessionLauncher(blockFirstRead: true, sampleValue: .5);
        var writer = new EventWriter();
        await using var coordinator = Coordinator(launcher, clock, writer);
        var task = Draft() with { Points = [new("A", "A"), new("B", "B")], PostTriggerSeconds = 3 };
        await coordinator.AddTaskAsync(task, default);
        await coordinator.StartTaskAsync(task.TaskId, Context(task), default);
        var session = launcher.Session(task.TaskId);
        session.SampleOffset = TimeSpan.FromMilliseconds(400);
        session.SamplesFactory = sample => Samples(sample, "GoodNonNumeric");
        session.ReleaseFirstRead();
        await clock.WaitForScheduledDelayAsync();
        session.SampleOffset = TimeSpan.Zero;
        for (var round = 2; round <= 3; round++)
        {
            await clock.WaitForScheduledDelayAsync();
            clock.Advance(TimeSpan.FromSeconds(1));
            await session.WaitForReadsAsync(round);
        }
        await clock.WaitForScheduledDelayAsync();
        session.SampleOffset = TimeSpan.FromMilliseconds(500);
        session.SamplesFactory = sample => Samples(sample, completingBatchKind);
        clock.Advance(TimeSpan.FromSeconds(1));
        await session.WaitForReadsAsync(4);
        await WaitUntilAsync(() => writer.Events.Count == 1);
        var capture = Assert.Single(writer.Events);
        Assert.Equal(TimeSpan.FromMilliseconds(1400), capture.Event.WindowEndUtc - capture.ActualEndUtc);
        Assert.Equal(incomplete, capture.PostTriggerIncomplete);
        Assert.Equal(3, capture.Batches.Count);
        Assert.All(capture.Batches, batch => Assert.True(batch.SampledAtUtc <= capture.Event.WindowEndUtc));

        static IReadOnlyList<MonitoringSample> Samples(MonitoringSample sample, string kind)
        {
            var date = sample with { ItemId = "B", DisplayValue = "2026-10-26T05:46:10Z",
                RawType = "DateTime", NumericValue = null };
            return kind switch
            {
                "Error" => [sample, date with { Error = "OPC read failed" }],
                "BadQuality" => [sample, date with { Quality = 0 }],
                "MissingPoint" => [sample],
                _ => [sample, date]
            };
        }
    }

    [Theory]
    [InlineData("Error", 0, true)]
    [InlineData("BadQuality", 1, true)]
    [InlineData("MissingPoint", 1, true)]
    [InlineData("Disconnected", 0, true)]
    [InlineData("Good", 0, false)]
    public async Task Recent_sample_cannot_mask_a_failed_boundary_read(string outcome, int lastOffsetMs, bool incomplete)
    {
        var clock = new ManualMonitoringClock();
        var launcher = new SessionLauncher(sampleValue: .5);
        var writer = new EventWriter();
        await using var coordinator = Coordinator(launcher, clock, writer);
        var task = Draft() with { PostTriggerSeconds = 3 };
        await coordinator.AddTaskAsync(task, default);
        await coordinator.StartTaskAsync(task.TaskId, Context(task), default);
        var session = launcher.Session(task.TaskId);
        for (var second = 1; second <= 2; second++)
        {
            await clock.WaitForScheduledDelayAsync();
            session.SampleOffset = TimeSpan.FromMilliseconds(second == 2 ? lastOffsetMs : 0);
            clock.Advance(TimeSpan.FromSeconds(1));
        }
        await clock.WaitForScheduledDelayAsync();
        session.FailReads = outcome == "Disconnected";
        session.SampleOffset = TimeSpan.Zero;
        session.SamplesFactory = sample => outcome switch
        {
            "Error" => [sample with { Error = "read failed" }],
            "BadQuality" => [sample with { Quality = 0 }],
            "MissingPoint" => [],
            _ => [sample]
        };
        clock.Advance(TimeSpan.FromMilliseconds(1100));
        await WaitUntilAsync(() => writer.Events.Count == 1);
        var capture = Assert.Single(writer.Events);
        Assert.Equal(incomplete, capture.PostTriggerIncomplete);
        Assert.Equal(3, capture.Batches.Count);
    }

    [Fact]
    public async Task Stop_before_post_window_end_remains_incomplete_despite_recent_sample()
    {
        var clock = new ManualMonitoringClock(); var launcher = new SessionLauncher(sampleValue: .5); var writer = new EventWriter();
        await using var coordinator = Coordinator(launcher, clock, writer);
        var task = Draft() with { PostTriggerSeconds = 3 }; await coordinator.AddTaskAsync(task, default);
        await coordinator.StartTaskAsync(task.TaskId, Context(task), default);
        var session = launcher.Session(task.TaskId);
        for (var round = 2; round <= 3; round++)
        {
            await clock.WaitForScheduledDelayAsync();
            clock.Advance(TimeSpan.FromSeconds(1));
            await session.WaitForReadsAsync(round);
        }
        await clock.WaitForScheduledDelayAsync();
        clock.Advance(TimeSpan.FromMilliseconds(900));
        await coordinator.StopTaskAsync(task.TaskId, default);
        var capture = Assert.Single(writer.Events);
        Assert.Equal(TimeSpan.FromSeconds(1), capture.Event.WindowEndUtc - capture.ActualEndUtc);
        Assert.True(capture.PostTriggerIncomplete);
    }

    [Fact]
    public async Task Zero_second_post_window_completes_with_its_trigger_sample()
    {
        var clock = new ManualMonitoringClock(); var launcher = new SessionLauncher(blockFirstRead: true, sampleValue: .5);
        var writer = new EventWriter();
        await using var coordinator = Coordinator(launcher, clock, writer);
        var task = Draft() with { PreTriggerSeconds = 0, PostTriggerSeconds = 0 };
        await coordinator.AddTaskAsync(task, default);
        await coordinator.StartTaskAsync(task.TaskId, Context(task), default);
        var session = launcher.Session(task.TaskId);
        session.SampleOffset = TimeSpan.FromMilliseconds(774);
        session.ReleaseFirstRead();
        await WaitUntilAsync(() => writer.Events.Count == 1);
        var capture = Assert.Single(writer.Events);
        Assert.Equal(capture.Event.TriggeredAtUtc, capture.ActualStartUtc);
        Assert.Equal(capture.Event.TriggeredAtUtc, capture.ActualEndUtc);
        Assert.False(capture.PreTriggerIncomplete); Assert.False(capture.PostTriggerIncomplete);
        Assert.Single(capture.Batches);
    }

    [Fact]
    public async Task Removing_stopped_task_releases_retained_data()
    {
        var launcher = new SessionLauncher(); await using var coordinator = Coordinator(launcher, new ManualMonitoringClock());
        var task = Draft(); await coordinator.AddTaskAsync(task, default);
        await coordinator.StartTaskAsync(task.TaskId, Context(task), default); await coordinator.StopTaskAsync(task.TaskId, default);
        await coordinator.RemoveTaskAsync(task.TaskId, default);
        Assert.Empty(coordinator.Definitions); Assert.Empty(coordinator.States);
        Assert.Empty(await coordinator.GetRecentBatchesAsync(task.TaskId));
    }

    [Fact]
    public async Task Coordinator_disposal_persists_partial_event_and_disposes_sessions()
    {
        var clock = new ManualMonitoringClock(); var launcher = new SessionLauncher(sampleValue: .5); var writer = new EventWriter();
        var coordinator = Coordinator(launcher, clock, writer); var task = Draft();
        await coordinator.AddTaskAsync(task, default); await coordinator.StartTaskAsync(task.TaskId, Context(task), default);
        await coordinator.DisposeAsync();
        Assert.True(launcher.Session(task.TaskId).Disposed);
        Assert.True(Assert.Single(writer.Events).PostTriggerIncomplete);
    }

    [Fact]
    public async Task Disposal_does_not_promote_queued_start_requests()
    {
        var launcher = new SessionLauncher(); var coordinator = Coordinator(launcher, new ManualMonitoringClock());
        var tasks = Enumerable.Range(0, 9).Select(_ => Draft() with { Trigger = null }).ToArray();
        await coordinator.LoadAsync(tasks, default);
        foreach (var task in tasks) await coordinator.StartTaskAsync(task.TaskId, Context(task), default);
        await coordinator.DisposeAsync();
        Assert.DoesNotContain(tasks[8].TaskId, launcher.StartedTaskIds);
    }

    [Fact]
    public async Task Start_preparation_locks_configuration_before_await_and_uses_one_snapshot()
    {
        var launcher = new SessionLauncher(); await using var coordinator = Coordinator(launcher, new ManualMonitoringClock());
        var task = Draft() with { Trigger = null }; await coordinator.AddTaskAsync(task, default);
        var release = new TaskCompletionSource<MonitoringConnectionContext?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var operation = coordinator.PrepareStartTaskAsync(task.TaskId, (draft, _) =>
        { Assert.Equal(task.OutputDirectory, draft.OutputDirectory); return release.Task; }, default);
        Assert.Equal(MonitoringCollectionState.Starting, coordinator.States.Single().CollectionState);
        await Assert.ThrowsAsync<InvalidOperationException>(() => coordinator.UpdateTaskAsync(task with { OutputDirectory = "unchecked" }, default));
        await Assert.ThrowsAsync<InvalidOperationException>(() => coordinator.RemoveTaskAsync(task.TaskId, default));
        await Assert.ThrowsAsync<InvalidOperationException>(() => coordinator.StartTaskAsync(task.TaskId, Context(task), default));
        release.SetResult(Context(task)); await operation;
        Assert.Equal(task.OutputDirectory, launcher.Session(task.TaskId).Definition.OutputDirectory);
    }

    [Fact]
    public async Task Stop_cancels_preparation_even_when_identity_lookup_has_not_finished()
    {
        var launcher = new SessionLauncher(); await using var coordinator = Coordinator(launcher, new ManualMonitoringClock());
        var task = Draft(); await coordinator.AddTaskAsync(task, default);
        var release = new TaskCompletionSource<MonitoringConnectionContext?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var operation = coordinator.PrepareStartTaskAsync(task.TaskId, (_, _) => release.Task, default);
        await coordinator.StopTaskAsync(task.TaskId, default);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => operation);
        release.SetResult(Context(task));
        Assert.Empty(launcher.StartedTaskIds);
        Assert.Equal(MonitoringCollectionState.Stopped, coordinator.States.Single().CollectionState);
        await coordinator.UpdateTaskAsync(task with { Name = "editable-after-stop" }, default);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Read_failure_preserves_active_event_before_restart_or_delete(bool restart)
    {
        var clock = new ManualMonitoringClock(); var launcher = new SessionLauncher(sampleValue: .5); var writer = new EventWriter();
        await using var coordinator = Coordinator(launcher, clock, writer);
        var task = Draft(); await coordinator.AddTaskAsync(task, default);
        await coordinator.StartTaskAsync(task.TaskId, Context(task), default);
        launcher.Session(task.TaskId).FailReads = true;
        clock.Advance(TimeSpan.FromSeconds(1));
        await WaitUntilAsync(() => coordinator.States.Single().CollectionState == MonitoringCollectionState.Faulted);
        await WaitUntilAsync(() => coordinator.PendingCaptures.Count == 0);
        if (restart) await coordinator.StartTaskAsync(task.TaskId, Context(task), default);
        else await coordinator.RemoveTaskAsync(task.TaskId, default);
        var capture = Assert.Single(writer.Events);
        Assert.True(capture.PostTriggerIncomplete); Assert.NotEmpty(capture.Batches);
        Assert.DoesNotContain(coordinator.ActiveEvents, item => item.Event.EventId == capture.Event.EventId);
    }

    [Fact]
    public async Task Repeated_snapshot_failures_stop_new_detection_but_keep_collection_and_all_events()
    {
        var clock = new ManualMonitoringClock(); var launcher = new SessionLauncher(sampleValue: .5); var writer = new FailingWriter();
        await using var coordinator = new MonitoringCoordinator(launcher, writer, clock);
        var task = Draft() with { PostTriggerSeconds = 0 }; await coordinator.AddTaskAsync(task, default);
        await coordinator.StartTaskAsync(task.TaskId, Context(task), default);
        await WaitUntilAsync(() => coordinator.PendingCaptures.Count(item => item.Error is not null) == 1);
        var session = launcher.Session(task.TaskId);
        for (var round = 2; round <= 65; round++)
        {
            session.NextValue = round % 2 == 0 ? 2 : .5;
            clock.Advance(TimeSpan.FromSeconds(1)); await session.WaitForReadsAsync(round);
            await WaitUntilAsync(() => coordinator.States.Single().LastSampledAtUtc == clock.UtcNow);
            if (round % 2 == 1 && round < 64)
                await WaitUntilAsync(() => coordinator.PendingCaptures.Count(item => item.Error is not null) == (round + 1) / 2);
        }
        Assert.Equal(32, coordinator.PendingCaptures.Count);
        Assert.Equal(MonitoringDetectionState.Stopped, coordinator.States.Single().DetectionState);
        Assert.Equal(MonitoringCollectionState.Collecting, coordinator.States.Single().CollectionState);
        Assert.Contains("限制内存", coordinator.States.Single().Error);
        writer.Fail = false;
        foreach (var capture in coordinator.PendingCaptures) await coordinator.RetryCaptureAsync(capture.Capture.Event.EventId);
    }

    private sealed class BlockingWriter : IMonitoringEventWriter
    {
        internal TaskCompletionSource Entered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public async Task WriteAsync(MonitoringEventCapture capture, CancellationToken cancellationToken)
        { Entered.TrySetResult(); await Release.Task; }
    }

    private sealed class FailingWriter : IMonitoringEventWriter
    {
        internal bool Fail = true;
        public Task WriteAsync(MonitoringEventCapture capture, CancellationToken cancellationToken) =>
            Fail ? Task.FromException(new IOException("snapshot disk failure")) : Task.CompletedTask;
    }

    private static MonitoringCoordinator Coordinator(SessionLauncher launcher, ManualMonitoringClock clock,
        EventWriter? writer = null) => new(launcher, writer ?? new EventWriter(), clock);
    private static MonitoringTaskDraft Draft() => MonitoringTaskDraft.FromDefinition(Definition());
    private static MonitoringConnectionContext Context(MonitoringTaskDraft task) => new(task.PointSourceServer!,
        new("opc-user", "secret"), SidValue.Parse("S-1-5-21-1-2-3-1001"));

    private static MonitoringTaskDefinition Definition() => new(
        Guid.NewGuid(), "任务-" + Guid.NewGuid().ToString("N"),
        new MonitoringServer("server", 135, "Vendor.Server", Guid.NewGuid()),
        [new MonitoringPoint("A", "A")], 1,
        new NumericTriggerRule("A", NumericComparison.LessThan, 1), 60, 60,
        "D:\\Reports", "opc-user", DateTimeOffset.UtcNow);

    private static async Task WaitUntilAsync(Func<bool> condition)
    {
        var stop = DateTime.UtcNow.AddSeconds(2);
        while (!condition() && DateTime.UtcNow < stop) await Task.Delay(10);
        Assert.True(condition());
    }

    private sealed class EventWriter : IMonitoringEventWriter
    {
        public System.Collections.Concurrent.ConcurrentQueue<MonitoringEventCapture> Events { get; } = [];
        public Task WriteAsync(MonitoringEventCapture capture, CancellationToken cancellationToken)
        {
            Events.Enqueue(capture);
            return Task.CompletedTask;
        }
    }

    private sealed class SessionLauncher(bool blockFirstRead = false, double sampleValue = 2) : IMonitoringSessionLauncher
    {
        private readonly Dictionary<Guid, Session> _sessions = [];
        public Dictionary<Guid, LocalCredential> Credentials { get; } = [];
        public IReadOnlyCollection<Guid> StartedTaskIds { get { lock (_sessions) return _sessions.Keys.ToArray(); } }

        public Task<IMonitoringSession> StartAsync(LocalCredential credential, SidValue expectedSid,
            MonitoringTaskDefinition definition, CancellationToken cancellationToken)
        {
            lock (_sessions)
            {
                var session = new Session(definition, blockFirstRead, sampleValue);
                _sessions[definition.TaskId] = session;
                Credentials[definition.TaskId] = credential;
                return Task.FromResult<IMonitoringSession>(session);
            }
        }

        public Session Session(Guid taskId) { lock (_sessions) return _sessions[taskId]; }
    }

    private sealed class Session(MonitoringTaskDefinition definition, bool blockFirstRead, double sampleValue) : IMonitoringSession
    {
        public MonitoringTaskDefinition Definition { get; } = definition;
        public double NextValue { get; set; } = sampleValue;
        public TimeSpan SampleOffset { get; set; }
        public bool FailReads { get; set; }
        public Func<MonitoringSample, IReadOnlyList<MonitoringSample>>? SamplesFactory { get; set; }
        private readonly TaskCompletionSource _firstRelease = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private int _concurrent;
        public int ReadCalls { get; private set; }
        public int MaximumConcurrentReads { get; private set; }
        public bool Disposed { get; private set; }
        public TaskCompletionSource FirstReadCompleted { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public async Task<MonitoringBatch> ReadAsync(long roundId, DateTimeOffset roundStartedAtUtc,
            CancellationToken cancellationToken)
        {
            ReadCalls++;
            var concurrent = Interlocked.Increment(ref _concurrent);
            MaximumConcurrentReads = Math.Max(MaximumConcurrentReads, concurrent);
            try
            {
                if (FailReads) throw new IOException("OPC session disconnected");
                if (blockFirstRead && ReadCalls == 1) await _firstRelease.Task.WaitAsync(cancellationToken);
                var sampledAt = roundStartedAtUtc + SampleOffset;
                var sample = new MonitoringSample(roundId, roundStartedAtUtc, sampledAt,
                    "A", NextValue.ToString(System.Globalization.CultureInfo.InvariantCulture), "Double",
                    NextValue, 0xC0, sampledAt, null);
                return new MonitoringBatch(Definition.TaskId, null, roundId, roundStartedAtUtc,
                    sampledAt, SamplesFactory?.Invoke(sample) ?? [sample]);
            }
            finally
            {
                Interlocked.Decrement(ref _concurrent);
                if (ReadCalls == 1) FirstReadCompleted.TrySetResult();
            }
        }

        public void ReleaseFirstRead() => _firstRelease.TrySetResult();

        public async Task WaitForReadsAsync(int count)
        {
            await WaitUntilAsync(() => ReadCalls >= count);
        }

        public ValueTask DisposeAsync()
        {
            Disposed = true;
            _firstRelease.TrySetCanceled();
            return ValueTask.CompletedTask;
        }
    }

    private sealed class ManualMonitoringClock : IMonitoringClock
    {
        private readonly List<(DateTimeOffset Due, TaskCompletionSource Completion)> _waiters = [];
        public DateTimeOffset UtcNow { get; private set; } = new(2026, 10, 10, 0, 0, 0, TimeSpan.Zero);

        public Task WaitForScheduledDelayAsync() => WaitUntilAsync(() =>
        {
            lock (_waiters) return _waiters.Count > 0;
        });

        public Task DelayAsync(TimeSpan delay, CancellationToken cancellationToken)
        {
            if (delay <= TimeSpan.Zero) return Task.CompletedTask;
            var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            cancellationToken.Register(() => completion.TrySetCanceled(cancellationToken));
            lock (_waiters) _waiters.Add((UtcNow + delay, completion));
            return completion.Task;
        }

        public void Advance(TimeSpan amount)
        {
            UtcNow += amount;
            lock (_waiters)
                foreach (var waiter in _waiters.Where(item => item.Due <= UtcNow).ToArray())
                {
                    _waiters.Remove(waiter);
                    waiter.Completion.TrySetResult();
                }
        }
    }
}
