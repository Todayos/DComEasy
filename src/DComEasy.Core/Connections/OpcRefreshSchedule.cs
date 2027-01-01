using System.Text.Json;

namespace DComEasy.Core.Connections;

/// <summary>Session-only intervals. Folder settings apply to loaded and subsequently loaded descendants.</summary>
public sealed class OpcRefreshSchedule
{
    private readonly Dictionary<string, int> _intervals = new(StringComparer.Ordinal);
    private sealed record RefreshSlot(OpcNode Node, int Seconds, DateTimeOffset NextDue);

    private readonly Dictionary<string, RefreshSlot> _slots = new(StringComparer.Ordinal);

    public void Set(OpcNode node, int? seconds)
    {
        if (seconds is < 0 or > 3600) throw new ArgumentOutOfRangeException(nameof(seconds));
        if (seconds is null) _intervals.Remove(Key(node));
        else _intervals[Key(node)] = seconds.Value;
        if (node.ItemId is { } item) _slots.Remove(item);
        foreach (var entry in _slots.Where(entry => Interval(entry.Value.Node) != entry.Value.Seconds).ToArray())
            _slots.Remove(entry.Key);
    }

    public int? ExplicitInterval(OpcNode node) => _intervals.TryGetValue(Key(node), out var seconds) ? seconds : null;

    public int Interval(OpcNode node)
    {
        if (_intervals.TryGetValue(Key(node), out var seconds)) return seconds;
        for (var length = node.BrowsePath.Count; length >= 0; length--)
            if (_intervals.TryGetValue(PathKey(node.BrowsePath.Take(length)), out seconds)) return seconds;
        return 0;
    }

    public IReadOnlyList<string> Due(IEnumerable<OpcNode> nodes, DateTimeOffset now)
    {
        if (!_intervals.Values.Any(seconds => seconds > 0)) return [];
        return nodes.Where(node => node.ItemId is not null)
            .Select(node => (Node: node, Seconds: Interval(node)))
            .Where(item => item.Seconds > 0)
            .Select(item => (item.Node, NextDue: _slots.TryGetValue(item.Node.ItemId!, out var slot)
                && slot.Seconds == item.Seconds ? slot.NextDue : DateTimeOffset.MinValue))
            .Where(item => item.NextDue <= now)
            .OrderBy(item => item.NextDue)
            .Select(item => item.Node.ItemId!).Distinct(StringComparer.Ordinal).Take(64).ToArray();
    }

    /// <summary>Advance only dispatched reads; completion and result rendering do not move the fixed slots.</summary>
    public void Dispatch(IEnumerable<OpcNode> nodes, DateTimeOffset now)
    {
        foreach (var node in nodes)
        {
            if (node.ItemId is not { } id) continue;
            var seconds = Interval(node);
            if (seconds <= 0) { _slots.Remove(id); continue; }
            var interval = TimeSpan.FromSeconds(seconds);
            var next = now + interval;
            if (_slots.TryGetValue(id, out var slot) && slot.Seconds == seconds)
            {
                next = slot.NextDue;
                if (next <= now)
                {
                    // Skip elapsed slots in one step, retaining the cadence anchored at the first dispatch.
                    var elapsedSlots = (now - next).Ticks / interval.Ticks + 1;
                    next = next.AddTicks(elapsedSlots * interval.Ticks);
                }
            }
            _slots[id] = new(node, seconds, next);
        }
    }

    public void Clear() { _intervals.Clear(); _slots.Clear(); }
    private static string Key(OpcNode node) => node.ItemId is { } id ? "item:" + id : PathKey(node.BrowsePath);
    private static string PathKey(IEnumerable<string> path) => "path:" + JsonSerializer.Serialize(path);
}
