namespace DComEasy.App;

internal readonly record struct ScrollThumbBounds(int Offset, int Length);

internal static class SlimScrollBarLayout
{
    internal static ScrollThumbBounds ThumbBounds(
        int trackLength,
        int totalRows,
        int visibleRows,
        int firstVisibleRow,
        int minimumThumbLength)
    {
        trackLength = Math.Max(0, trackLength);
        totalRows = Math.Max(0, totalRows);
        visibleRows = Math.Clamp(visibleRows, 0, totalRows);
        if (trackLength == 0 || totalRows <= visibleRows)
            return new ScrollThumbBounds(0, trackLength);

        var thumbLength = Math.Clamp(
            (int)Math.Round(trackLength * visibleRows / (double)totalRows),
            Math.Min(minimumThumbLength, trackLength),
            trackLength);
        var availableTravel = trackLength - thumbLength;
        var maximumFirstRow = totalRows - visibleRows;
        var clampedFirstRow = Math.Clamp(firstVisibleRow, 0, maximumFirstRow);
        var offset = maximumFirstRow == 0
            ? 0
            : (int)Math.Round(availableTravel * clampedFirstRow / (double)maximumFirstRow);
        return new ScrollThumbBounds(offset, thumbLength);
    }

    internal static int FirstVisibleRow(
        int thumbTop,
        int trackLength,
        int thumbLength,
        int totalRows,
        int visibleRows)
    {
        var availableTravel = Math.Max(0, trackLength - thumbLength);
        var maximumFirstRow = Math.Max(0, totalRows - visibleRows);
        if (availableTravel == 0 || maximumFirstRow == 0) return 0;
        var clampedTop = Math.Clamp(thumbTop, 0, availableTravel);
        return (int)Math.Round(maximumFirstRow * clampedTop / (double)availableTravel);
    }
}
