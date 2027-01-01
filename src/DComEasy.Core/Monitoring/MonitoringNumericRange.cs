namespace DComEasy.Core.Monitoring;

public readonly record struct MonitoringNumericRange(double Minimum, double Maximum)
{
    public static MonitoringNumericRange Create(double minimum, double maximum, double paddingFraction)
    {
        if (minimum == maximum)
        {
            var lower = minimum - 1;
            var upper = maximum + 1;
            if (lower < minimum && upper > maximum) return new(lower, upper);
            // Adding one cannot widen large doubles; use a representable relative margin.
            var margin = Math.Abs(minimum) * paddingFraction;
            return new(Math.Max(-double.MaxValue, minimum - margin),
                Math.Min(double.MaxValue, maximum + margin));
        }

        var span = maximum - minimum;
        var padding = double.IsFinite(span)
            ? span * paddingFraction
            : maximum * paddingFraction - minimum * paddingFraction;
        return new(Math.Max(-double.MaxValue, minimum - padding),
            Math.Min(double.MaxValue, maximum + padding));
    }

    public double Normalize(double value)
    {
        if (value <= Minimum) return 0;
        if (value >= Maximum) return 1;
        var span = Maximum - Minimum;
        // Halving before subtracting keeps the full finite double domain representable.
        return double.IsFinite(span)
            ? (value - Minimum) / span
            : (value / 2 - Minimum / 2) / (Maximum / 2 - Minimum / 2);
    }

    public double Interpolate(double fraction)
    {
        if (fraction <= 0) return Minimum;
        if (fraction >= 1) return Maximum;
        var span = Maximum - Minimum;
        return double.IsFinite(span)
            ? Minimum + span * fraction
            : Minimum * (1 - fraction) + Maximum * fraction;
    }
}
