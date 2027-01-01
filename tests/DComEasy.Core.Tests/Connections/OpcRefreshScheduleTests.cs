using DComEasy.Core.Connections;

namespace DComEasy.Core.Tests.Connections;

public sealed class OpcRefreshScheduleTests
{
    [Fact]
    public void Default_is_off_and_folder_intervals_are_inherited_by_later_loaded_descendants()
    {
        var schedule = new OpcRefreshSchedule();
        var parent = new OpcNode(0, null, "a/b", null) { BrowsePath = ["a/b"] };
        var point = new OpcNode(1, 0, "value", "opaque:id") { BrowsePath = ["a/b", "child"] };
        Assert.Empty(schedule.Due([point], DateTimeOffset.UnixEpoch));
        schedule.Set(parent, 5);
        Assert.Equal(5, schedule.Interval(point));
        Assert.Equal([point.ItemId!], schedule.Due([point], DateTimeOffset.UnixEpoch));
        schedule.Dispatch([point], DateTimeOffset.UnixEpoch);
        Assert.Empty(schedule.Due([point], DateTimeOffset.UnixEpoch.AddSeconds(4)));
        Assert.Single(schedule.Due([point], DateTimeOffset.UnixEpoch.AddSeconds(5)));
    }

    [Fact]
    public void Point_overrides_and_disabling_take_precedence_and_inherit_restores_parent_setting()
    {
        var schedule = new OpcRefreshSchedule();
        var parent = new OpcNode(0, null, "root", null) { BrowsePath = ["root"] };
        var point = new OpcNode(1, 0, "point", "point") { BrowsePath = ["root"] };
        schedule.Set(parent, 10);
        schedule.Set(point, 0);
        Assert.Empty(schedule.Due([point], DateTimeOffset.UtcNow));
        schedule.Set(point, 2);
        Assert.Equal(2, schedule.Interval(point));
        schedule.Set(point, null);
        Assert.Equal(10, schedule.Interval(point));
        schedule.Clear();
        Assert.Equal(0, schedule.Interval(point));
    }

    [Fact]
    public void Opaque_paths_are_not_split_on_separators_and_reads_are_bounded_and_deduplicated()
    {
        var schedule = new OpcRefreshSchedule();
        schedule.Set(new(0, null, "a/b", null) { BrowsePath = ["a/b"] }, 1);
        var other = new OpcNode(1, null, "item", "other") { BrowsePath = ["a", "b"] };
        Assert.Equal(0, schedule.Interval(other));
        var points = Enumerable.Range(0, 100).Select(i => new OpcNode(i, null, "p", i.ToString()) { BrowsePath = ["a/b"] }).ToArray();
        Assert.Equal(64, schedule.Due(points.Concat(points), DateTimeOffset.UtcNow).Count);
        schedule.Dispatch(points.Take(64), DateTimeOffset.UtcNow);
        Assert.Equal(36, schedule.Due(points, DateTimeOffset.UtcNow).Count);
    }

    [Fact]
    public void Fast_read_keeps_the_next_start_at_one_second()
    {
        var schedule = new OpcRefreshSchedule();
        var point = new OpcNode(0, null, "point", "point");
        schedule.Set(point, 1);
        var start = DateTimeOffset.UnixEpoch;

        schedule.Dispatch([point], start);

        // The read has returned at 0.1s; displaying its result must not delay the next slot.
        Assert.Empty(schedule.Due([point], start.AddMilliseconds(100)));
        Assert.Equal(["point"], schedule.Due([point], start.AddSeconds(1)));
    }

    [Fact]
    public void Late_dispatch_keeps_the_original_fixed_slots()
    {
        var schedule = new OpcRefreshSchedule();
        var point = new OpcNode(0, null, "point", "point");
        schedule.Set(point, 1);
        var start = DateTimeOffset.UnixEpoch;
        schedule.Dispatch([point], start);
        Assert.Equal(["point"], schedule.Due([point], start.AddMilliseconds(1040)));

        schedule.Dispatch([point], start.AddMilliseconds(1040));

        Assert.Empty(schedule.Due([point], start.AddMilliseconds(1999)));
        Assert.Equal(["point"], schedule.Due([point], start.AddSeconds(2)));
    }

    [Fact]
    public void Long_read_skips_missed_slots_without_replaying_a_burst()
    {
        var schedule = new OpcRefreshSchedule();
        var point = new OpcNode(0, null, "point", "point");
        schedule.Set(point, 1);
        var start = DateTimeOffset.UnixEpoch;
        schedule.Dispatch([point], start);
        Assert.Equal(["point"], schedule.Due([point], start.AddMilliseconds(3200)));

        schedule.Dispatch([point], start.AddMilliseconds(3200));

        Assert.Empty(schedule.Due([point], start.AddMilliseconds(3200)));
        Assert.Empty(schedule.Due([point], start.AddMilliseconds(3999)));
        Assert.Equal(["point"], schedule.Due([point], start.AddSeconds(4)));
    }

    [Fact]
    public void Querying_due_items_does_not_reserve_them_before_dispatch()
    {
        var schedule = new OpcRefreshSchedule();
        var point = new OpcNode(0, null, "point", "point");
        schedule.Set(point, 1);

        Assert.Equal(["point"], schedule.Due([point], DateTimeOffset.UnixEpoch));
        Assert.Equal(["point"], schedule.Due([point], DateTimeOffset.UnixEpoch.AddMilliseconds(100)));
    }

    [Fact]
    public void Changing_an_inherited_interval_resets_its_previous_deadline()
    {
        var schedule = new OpcRefreshSchedule();
        var folder = new OpcNode(0, null, "root", null) { BrowsePath = ["root"] };
        var point = new OpcNode(1, 0, "point", "point") { BrowsePath = ["root", "child"] };
        schedule.Set(folder, 10);
        schedule.Dispatch([point], DateTimeOffset.UnixEpoch);

        schedule.Set(folder, 2);

        Assert.Equal(["point"], schedule.Due([point], DateTimeOffset.UnixEpoch.AddSeconds(1)));
    }

    [Fact]
    public void Due_batches_keep_undispatched_items_ahead_of_overdue_previous_reads()
    {
        var schedule = new OpcRefreshSchedule();
        var folder = new OpcNode(0, null, "root", null) { BrowsePath = ["root"] };
        var points = Enumerable.Range(0, 100)
            .Select(i => new OpcNode(i, null, "point", i.ToString()) { BrowsePath = ["root"] }).ToArray();
        schedule.Set(folder, 1);
        var first = schedule.Due(points, DateTimeOffset.UnixEpoch);
        schedule.Dispatch(points.Where(point => first.Contains(point.ItemId!)), DateTimeOffset.UnixEpoch);

        var next = schedule.Due(points, DateTimeOffset.UnixEpoch.AddSeconds(3));

        Assert.Equal(64, next.Count);
        Assert.Equal(points.Skip(64).Select(point => point.ItemId!), next.Take(36));
    }

    [Fact]
    public void Disabling_and_reenabling_an_inherited_interval_discards_the_old_slot()
    {
        var schedule = new OpcRefreshSchedule();
        var folder = new OpcNode(0, null, "root", null) { BrowsePath = ["root"] };
        var point = new OpcNode(1, 0, "point", "point") { BrowsePath = ["root"] };
        schedule.Set(folder, 10);
        schedule.Dispatch([point], DateTimeOffset.UnixEpoch);

        schedule.Set(folder, 0);
        schedule.Set(folder, 10);

        Assert.Equal(["point"], schedule.Due([point], DateTimeOffset.UnixEpoch.AddSeconds(1)));
    }

    [Fact]
    public void Folder_change_preserves_a_points_explicit_interval_and_cadence()
    {
        var schedule = new OpcRefreshSchedule();
        var folder = new OpcNode(0, null, "root", null) { BrowsePath = ["root"] };
        var point = new OpcNode(1, 0, "point", "point") { BrowsePath = ["root"] };
        schedule.Set(folder, 10);
        schedule.Set(point, 2);
        schedule.Dispatch([point], DateTimeOffset.UnixEpoch);

        schedule.Set(folder, 1);

        Assert.Empty(schedule.Due([point], DateTimeOffset.UnixEpoch.AddSeconds(1)));
        Assert.Equal(["point"], schedule.Due([point], DateTimeOffset.UnixEpoch.AddSeconds(2)));
    }

    [Fact]
    public void Returning_to_inheritance_restarts_with_the_parent_interval()
    {
        var schedule = new OpcRefreshSchedule();
        var folder = new OpcNode(0, null, "root", null) { BrowsePath = ["root"] };
        var point = new OpcNode(1, 0, "point", "point") { BrowsePath = ["root"] };
        schedule.Set(folder, 2);
        schedule.Set(point, 10);
        schedule.Dispatch([point], DateTimeOffset.UnixEpoch);

        schedule.Set(point, null);
        var restarted = DateTimeOffset.UnixEpoch.AddSeconds(1);
        Assert.Equal(["point"], schedule.Due([point], restarted));
        schedule.Dispatch([point], restarted);

        Assert.Empty(schedule.Due([point], restarted.AddMilliseconds(1999)));
        Assert.Equal(["point"], schedule.Due([point], restarted.AddSeconds(2)));
    }

    [Fact]
    public void Each_point_keeps_its_own_fixed_interval_when_dispatched_together()
    {
        var schedule = new OpcRefreshSchedule();
        var fast = new OpcNode(0, null, "fast", "fast");
        var slow = new OpcNode(1, null, "slow", "slow");
        schedule.Set(fast, 1);
        schedule.Set(slow, 2);
        var start = DateTimeOffset.UnixEpoch;
        schedule.Dispatch([fast, slow], start);
        schedule.Dispatch([fast, slow], start.AddMilliseconds(2050));

        Assert.Equal(["fast"], schedule.Due([fast, slow], start.AddSeconds(3)));
        Assert.Equal(["fast", "slow"], schedule.Due([fast, slow], start.AddSeconds(4)));
    }
}
