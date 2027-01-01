using DComEasy.Core.Monitoring;

namespace DComEasy.Core.Tests.Monitoring;

public sealed class MonitoringNumericRangeTests
{
    public static TheoryData<double, double> ExtremeRanges => new()
    {
        { -double.MaxValue, 1 }, { 0, double.MaxValue }, { -double.MaxValue, double.MaxValue },
        { double.MaxValue, double.MaxValue }, { -double.MaxValue, -double.MaxValue },
        { 1e300, 1e300 }, { double.MaxValue * .99, double.MaxValue },
        { 0, double.Epsilon }, { -double.Epsilon, double.Epsilon }
    };

    [Theory]
    [MemberData(nameof(ExtremeRanges))]
    public void Extreme_finite_ranges_keep_finite_ordered_ticks_and_coordinates(double minimum, double maximum)
    {
        foreach (var padding in new[] { .05, .08 })
        {
            var range = MonitoringNumericRange.Create(minimum, maximum, padding);
            Assert.True(double.IsFinite(range.Minimum) && double.IsFinite(range.Maximum));
            Assert.True(range.Minimum < range.Maximum);
            Assert.True(range.Minimum <= minimum && range.Maximum >= maximum);
            Assert.InRange(range.Normalize(minimum), 0, 1);
            Assert.InRange(range.Normalize(maximum), 0, 1);
            var ticks = Enumerable.Range(0, 5).Select(tick => range.Interpolate(tick / 4D)).ToArray();
            Assert.All(ticks, tick => Assert.True(double.IsFinite(tick)));
            Assert.Equal(range.Minimum, ticks[0]);
            Assert.Equal(range.Maximum, ticks[^1]);
            Assert.True(ticks.SequenceEqual(ticks.Order()));
            Assert.All(ticks, tick => Assert.InRange(range.Normalize(tick), 0, 1));
        }
    }

    [Theory]
    [InlineData(.05, -.05, 1.05)]
    [InlineData(.08, -.08, 1.08)]
    public void Ordinary_binary_range_preserves_existing_padding(double padding, double minimum, double maximum)
    {
        var range = MonitoringNumericRange.Create(0, 1, padding);
        Assert.Equal(minimum, range.Minimum);
        Assert.Equal(maximum, range.Maximum);
        Assert.Equal(.5, range.Normalize(.5), 12);
        Assert.Equal(.5, range.Interpolate(.5), 12);
    }

    [Fact]
    public void Full_finite_span_keeps_the_center_and_quarters_in_the_correct_positions()
    {
        var range = MonitoringNumericRange.Create(-double.MaxValue, double.MaxValue, .08);
        Assert.Equal(.5, range.Normalize(0));
        Assert.Equal(.25, range.Normalize(-double.MaxValue / 2), 12);
        Assert.Equal(.75, range.Normalize(double.MaxValue / 2), 12);
        Assert.Equal(0, range.Interpolate(.5));
        Assert.Equal(-.5, range.Interpolate(.25) / double.MaxValue, 12);
        Assert.Equal(.5, range.Interpolate(.75) / double.MaxValue, 12);
    }

    [Theory]
    [InlineData(0, -1, 1)]
    [InlineData(10, 9, 11)]
    [InlineData(-10, -11, -9)]
    public void Ordinary_equal_values_keep_the_existing_unit_margin(double value, double minimum, double maximum)
    {
        var range = MonitoringNumericRange.Create(value, value, .05);
        Assert.Equal(minimum, range.Minimum);
        Assert.Equal(maximum, range.Maximum);
        Assert.Equal(.5, range.Normalize(value));
    }
}
