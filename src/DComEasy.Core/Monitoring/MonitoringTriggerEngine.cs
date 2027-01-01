using System.Globalization;

namespace DComEasy.Core.Monitoring;

public sealed record MonitoringEventSeed(
    Guid EventId,
    Guid RunId,
    DateTimeOffset TriggeredAtUtc,
    DateTimeOffset RequestedWindowStartUtc,
    DateTimeOffset ActualWindowStartUtc,
    DateTimeOffset WindowEndUtc,
    NumericTriggerRule Rule,
    MonitoringSample TriggerSample);

public sealed record MonitoringTriggerDecision(
    MonitoringEventSeed? NewEvent,
    IReadOnlyList<Guid> CompletedEventIds)
{
    public static MonitoringTriggerDecision None { get; } = new(null, []);
}

public sealed class MonitoringTriggerEngine
{
    private readonly TimeSpan _preTrigger;
    private readonly TimeSpan _postTrigger;
    private readonly List<MonitoringEventSeed> _activeEvents = [];
    private Guid? _runId;
    private DateTimeOffset _startedAtUtc;
    private NumericTriggerRule? _rule;
    private bool _armed;

    public MonitoringTriggerEngine(TimeSpan preTrigger, TimeSpan postTrigger)
    {
        if (preTrigger < TimeSpan.Zero) throw new ArgumentOutOfRangeException(nameof(preTrigger));
        if (postTrigger < TimeSpan.Zero) throw new ArgumentOutOfRangeException(nameof(postTrigger));
        _preTrigger = preTrigger;
        _postTrigger = postTrigger;
    }

    public IReadOnlyList<MonitoringEventSeed> ActiveEvents => _activeEvents;

    public void Start(Guid runId, DateTimeOffset startedAtUtc, NumericTriggerRule rule)
    {
        if (runId == Guid.Empty) throw new ArgumentException("Run identity cannot be empty.", nameof(runId));
        ArgumentNullException.ThrowIfNull(rule);
        _runId = runId;
        _startedAtUtc = startedAtUtc;
        _rule = rule;
        _armed = true;
        _activeEvents.Clear();
    }

    public IReadOnlyList<Guid> Stop()
    {
        var active = _activeEvents.Select(item => item.EventId).ToArray();
        _activeEvents.Clear();
        _runId = null;
        _rule = null;
        _armed = false;
        return active;
    }

    public MonitoringTriggerDecision Accept(MonitoringBatch batch)
    {
        ArgumentNullException.ThrowIfNull(batch);
        if (_runId is not { } runId || _rule is not { } rule || batch.RunId != runId)
            return MonitoringTriggerDecision.None;

        MonitoringEventSeed? created = null;
        var trigger = batch.Samples.FirstOrDefault(sample =>
            string.Equals(sample.ItemId, rule.ItemId, StringComparison.Ordinal));
        if (trigger is { IsUsable: true })
        {
            if (Matches(trigger, rule))
            {
                if (_armed)
                {
                    var requestedStart = trigger.SampledAtUtc - _preTrigger;
                    created = new MonitoringEventSeed(
                        Guid.NewGuid(),
                        runId,
                        trigger.SampledAtUtc,
                        requestedStart,
                        requestedStart < _startedAtUtc ? _startedAtUtc : requestedStart,
                        trigger.SampledAtUtc + _postTrigger,
                        rule,
                        trigger);
                    _activeEvents.Add(created);
                    _armed = false;
                }
            }
            else
            {
                _armed = true;
            }
        }

        var completed = _activeEvents
            .Where(item => batch.SampledAtUtc >= item.WindowEndUtc)
            .Select(item => item.EventId)
            .ToArray();
        if (completed.Length > 0)
            _activeEvents.RemoveAll(item => completed.Contains(item.EventId));
        return created is null && completed.Length == 0
            ? MonitoringTriggerDecision.None
            : new MonitoringTriggerDecision(created, completed);
    }

    public static bool Matches(MonitoringSample sample, NumericTriggerRule rule)
    {
        if (sample.ItemId != rule.ItemId || !sample.IsUsable || sample.NumericValue is not { } value) return false;
        var order = value.CompareTo(rule.Threshold);
        // Different counter values can round to the same plotting double. The OPC reader
        // also keeps the original invariant text, including in persisted event snapshots.
        if (order == 0 && sample.RawType is ("Int64" or "UInt64" or "Decimal")
            && decimal.TryParse(sample.DisplayValue, NumberStyles.Float, CultureInfo.InvariantCulture, out var original)
            && decimal.TryParse(rule.Threshold.ToString("R", CultureInfo.InvariantCulture),
                NumberStyles.Float, CultureInfo.InvariantCulture, out var threshold))
            order = original.CompareTo(threshold);

        return rule.Comparison switch
        {
            NumericComparison.LessThan => order < 0,
            NumericComparison.LessThanOrEqual => order <= 0,
            NumericComparison.GreaterThan => order > 0,
            NumericComparison.GreaterThanOrEqual => order >= 0,
            NumericComparison.Equal => order == 0,
            _ => false
        };
    }
}
