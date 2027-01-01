using System.Text.Json;
using DComEasy.Core.Monitoring;

namespace DComEasy.Core.Tests.Monitoring;

public sealed class MonitoringTriggerEngineTests
{
    private readonly Guid _taskId = Guid.NewGuid();
    private readonly Guid _runId = Guid.NewGuid();
    private readonly DateTimeOffset _started = new(2026, 10, 10, 1, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData("Int64", "9007199254740993", 9007199254740992d, NumericComparison.GreaterThan, true)]
    [InlineData("Int64", "9007199254740993", 9007199254740992d, NumericComparison.Equal, false)]
    [InlineData("Int64", "-9007199254740993", -9007199254740992d, NumericComparison.LessThan, true)]
    [InlineData("UInt64", "18446744073709551615", 18446744073709551616d, NumericComparison.LessThan, true)]
    [InlineData("Decimal", "1.00000000000000000001", 1d, NumericComparison.GreaterThan, true)]
    public void Rounded_plot_value_must_not_change_threshold_decision(string type, string original,
        double threshold, NumericComparison comparison, bool expected)
    {
        var engine = Engine();
        engine.Start(_runId, _started, new("A", comparison, threshold));
        var batch = Batch(1, threshold);
        var sample = batch.Samples[0] with { RawType = type, DisplayValue = original };
        Assert.Equal(expected, engine.Accept(batch with { Samples = [sample] }).NewEvent is not null);
    }

    [Fact]
    public void First_valid_matching_sample_triggers_and_sustained_match_does_not_repeat()
    {
        var engine = Engine();
        engine.Start(_runId, _started, new("A", NumericComparison.LessThan, 1));

        var first = engine.Accept(Batch(1, 0.8));
        var sustained = engine.Accept(Batch(2, 0.6));

        Assert.NotNull(first.NewEvent);
        Assert.Equal(_runId, first.NewEvent!.RunId);
        Assert.Equal(_started.AddSeconds(1), first.NewEvent.TriggeredAtUtc);
        Assert.Equal(_started, first.NewEvent.ActualWindowStartUtc);
        Assert.Equal(_started.AddSeconds(61), first.NewEvent.WindowEndUtc);
        Assert.Null(sustained.NewEvent);
    }

    [Fact]
    public void Valid_recovery_rearms_and_can_create_an_overlapping_event()
    {
        var engine = Engine();
        engine.Start(_runId, _started, new("A", NumericComparison.LessThan, 1));
        var first = engine.Accept(Batch(1, 0.8)).NewEvent!;

        Assert.Null(engine.Accept(Batch(2, 1.0)).NewEvent);
        var second = engine.Accept(Batch(3, 0.9)).NewEvent!;

        Assert.NotEqual(first.EventId, second.EventId);
        Assert.Equal(2, engine.ActiveEvents.Count);
        var completion = engine.Accept(Batch(61, 0.8));
        Assert.Contains(first.EventId, completion.CompletedEventIds);
        Assert.DoesNotContain(second.EventId, completion.CompletedEventIds);
    }

    [Fact]
    public void Bad_quality_and_read_errors_neither_trigger_nor_rearm()
    {
        var engine = Engine();
        engine.Start(_runId, _started, new("A", NumericComparison.LessThan, 1));

        Assert.Null(engine.Accept(Batch(1, 0.8, quality: 0x40)).NewEvent);
        Assert.Null(engine.Accept(Batch(2, 0.8, error: "failed")).NewEvent);
        Assert.NotNull(engine.Accept(Batch(3, 0.8)).NewEvent);
        Assert.Null(engine.Accept(Batch(4, 1.2, quality: 0x40)).NewEvent);
        Assert.Null(engine.Accept(Batch(5, 0.7)).NewEvent);
    }

    [Theory]
    [InlineData(NumericComparison.Equal, 1.0, true)]
    [InlineData(NumericComparison.Equal, 1.0000001, false)]
    [InlineData(NumericComparison.Equal, 0.9999999, false)]
    [InlineData(NumericComparison.LessThan, 1.0, false)]
    [InlineData(NumericComparison.LessThanOrEqual, 1.0, true)]
    [InlineData(NumericComparison.GreaterThan, 1.0, false)]
    [InlineData(NumericComparison.GreaterThanOrEqual, 1.0, true)]
    public void Comparison_boundaries_are_exact(NumericComparison comparison, double value, bool expected)
    {
        var engine = Engine();
        engine.Start(_runId, _started, new("A", comparison, 1));

        Assert.Equal(expected, engine.Accept(Batch(1, value)).NewEvent is not null);
    }

    [Theory]
    [InlineData(1.0, true)]
    [InlineData(0.9999999999999999, false)]
    [InlineData(1.0000000000000002, false)]
    public void Equality_matches_only_the_exact_numeric_threshold(double value, bool expected)
    {
        var engine = Engine();
        engine.Start(_runId, _started, new("A", EqualityComparison(), 1));

        Assert.Equal(expected, engine.Accept(Batch(1, value)).NewEvent is not null);
    }

    [Fact]
    public void Sustained_equality_does_not_repeat_a_trigger()
    {
        var engine = Engine();
        engine.Start(_runId, _started, new("A", EqualityComparison(), 1));

        Assert.NotNull(engine.Accept(Batch(1, 1)).NewEvent);
        Assert.Null(engine.Accept(Batch(2, 1)).NewEvent);
        Assert.Null(engine.Accept(Batch(3, 1)).NewEvent);
        Assert.Single(engine.ActiveEvents);
    }

    [Theory]
    [InlineData(0.9999999999999999)]
    [InlineData(1.0000000000000002)]
    public void A_valid_unequal_sample_rearms_equality(double unequalValue)
    {
        var engine = Engine();
        engine.Start(_runId, _started, new("A", EqualityComparison(), 1));
        var first = engine.Accept(Batch(1, 1)).NewEvent;

        Assert.NotNull(first);
        Assert.Null(engine.Accept(Batch(2, unequalValue)).NewEvent);
        var second = engine.Accept(Batch(3, 1)).NewEvent;

        Assert.NotNull(second);
        Assert.NotEqual(first!.EventId, second!.EventId);
    }

    [Theory]
    [InlineData(0x00, null)]
    [InlineData(0x40, null)]
    [InlineData(0xC0, "failed")]
    public void Invalid_quality_or_read_errors_neither_trigger_nor_rearm_equality(int quality, string? error)
    {
        var engine = Engine();
        engine.Start(_runId, _started, new("A", EqualityComparison(), 1));

        Assert.Null(engine.Accept(Batch(1, 1, quality, error)).NewEvent);
        Assert.NotNull(engine.Accept(Batch(2, 1)).NewEvent);
        Assert.Null(engine.Accept(Batch(3, 2, quality, error)).NewEvent);
        Assert.Null(engine.Accept(Batch(4, 1)).NewEvent);
        Assert.Single(engine.ActiveEvents);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    public void Unusable_numeric_samples_do_not_rearm_equality(double? value)
    {
        var engine = Engine();
        engine.Start(_runId, _started, new("A", EqualityComparison(), 1));
        Assert.NotNull(engine.Accept(Batch(1, 1)).NewEvent);
        var invalid = Batch(2, 2);
        invalid = invalid with { Samples = [invalid.Samples[0] with { NumericValue = value }] };

        Assert.Null(engine.Accept(invalid).NewEvent);
        Assert.Null(engine.Accept(Batch(3, 1)).NewEvent);
        Assert.Single(engine.ActiveEvents);
    }

    [Theory]
    [InlineData(0, 0.5, true)]
    [InlineData(0, 1.0, false)]
    [InlineData(1, 0.5, true)]
    [InlineData(1, 1.0, true)]
    [InlineData(1, 1.5, false)]
    [InlineData(2, 1.0, false)]
    [InlineData(2, 1.5, true)]
    [InlineData(3, 0.5, false)]
    [InlineData(3, 1.0, true)]
    [InlineData(3, 1.5, true)]
    [InlineData(4, 0.5, false)]
    [InlineData(4, 1.0, true)]
    [InlineData(4, 1.5, false)]
    public void Persisted_numeric_comparisons_keep_their_trigger_meaning(int comparison, double value, bool expected)
    {
        var rule = JsonSerializer.Deserialize<NumericTriggerRule>(
            $$"""{"ItemId":"A","Comparison":{{comparison}},"Threshold":1}""")!;
        var engine = Engine();
        engine.Start(_runId, _started, rule);

        Assert.Equal(expected, engine.Accept(Batch(1, value)).NewEvent is not null);
    }

    [Fact]
    public void Invalid_samples_do_not_rearm_after_a_trigger_but_valid_nonmatch_does()
    {
        var engine = Engine();
        engine.Start(_runId, _started, new("A", NumericComparison.LessThan, 1));
        Assert.NotNull(engine.Accept(Batch(1, 0.8)).NewEvent);

        engine.Accept(Batch(2, 2, error: "failed"));
        Assert.Null(engine.Accept(Batch(3, 0.8)).NewEvent);
        engine.Accept(Batch(4, 2));
        Assert.NotNull(engine.Accept(Batch(5, 0.8)).NewEvent);
    }

    [Fact]
    public void Stop_and_restart_isolates_runs_and_rearms_the_first_sample()
    {
        var engine = Engine();
        engine.Start(_runId, _started, new("A", NumericComparison.LessThan, 1));
        var oldEvent = engine.Accept(Batch(1, 0.8)).NewEvent!;
        Assert.Equal([oldEvent.EventId], engine.Stop());

        var nextRun = Guid.NewGuid();
        engine.Start(nextRun, _started.AddMinutes(5), new("A", NumericComparison.LessThan, 1));
        var next = engine.Accept(Batch(301, 0.8, runId: nextRun)).NewEvent!;

        Assert.Equal(nextRun, next.RunId);
        Assert.Equal(_started.AddMinutes(5), next.ActualWindowStartUtc);
    }

    [Fact]
    public void Samples_from_another_run_or_without_the_trigger_point_are_ignored()
    {
        var engine = Engine();
        engine.Start(_runId, _started, new("A", NumericComparison.LessThan, 1));

        Assert.Null(engine.Accept(Batch(1, 0.8, runId: Guid.NewGuid())).NewEvent);
        Assert.Null(engine.Accept(Batch(2, 0.8, itemId: "B")).NewEvent);
    }

    private MonitoringTriggerEngine Engine() => new(TimeSpan.FromSeconds(60), TimeSpan.FromSeconds(60));

    private static NumericComparison EqualityComparison()
    {
        Assert.True(Enum.TryParse<NumericComparison>("Equal", out var comparison), "Numeric equality must be available as a trigger comparison.");
        return comparison;
    }

    private MonitoringBatch Batch(long seconds, double value, int quality = 0xC0, string? error = null,
        Guid? runId = null, string itemId = "A")
    {
        var at = _started.AddSeconds(seconds);
        var sample = new MonitoringSample(seconds, at, at, itemId, value.ToString(), "VT_R8", value,
            quality, at, error);
        return new(_taskId, runId ?? _runId, seconds, at, at, [sample]);
    }
}
