namespace DComEasy.App;

using System.Drawing;

internal readonly record struct MergedCellRange(int StartRow, int EndRow);

internal static class MergedCellLayout
{
    internal static MergedCellRange FindRange(
        IReadOnlyList<string?> values,
        int rowIndex)
    {
        ArgumentNullException.ThrowIfNull(values);
        if ((uint)rowIndex >= (uint)values.Count)
            throw new ArgumentOutOfRangeException(nameof(rowIndex));

        var value = values[rowIndex];
        if (string.IsNullOrEmpty(value)) return new MergedCellRange(rowIndex, rowIndex);

        var start = rowIndex;
        while (start > 0 && string.Equals(values[start - 1], value, StringComparison.Ordinal))
        {
            start--;
        }

        var end = rowIndex;
        while (end + 1 < values.Count && string.Equals(values[end + 1], value, StringComparison.Ordinal))
        {
            end++;
        }

        return new MergedCellRange(start, end);
    }

    internal static Rectangle CombineBounds(IReadOnlyCollection<Rectangle> bounds)
    {
        ArgumentNullException.ThrowIfNull(bounds);
        var result = Rectangle.Empty;
        foreach (var rectangle in bounds.Where(rectangle => rectangle.Width > 0 && rectangle.Height > 0))
        {
            result = result.IsEmpty ? rectangle : Rectangle.Union(result, rectangle);
        }

        return result;
    }

    internal static bool SuppressBottomBorder(
        MergedCellRange range,
        int rowIndex) =>
        rowIndex >= range.StartRow && rowIndex < range.EndRow;

    internal static bool SuppressTopBorder(
        MergedCellRange range,
        int rowIndex) =>
        rowIndex > range.StartRow && rowIndex <= range.EndRow;

    internal static (int StartX, int EndX) InternalBorderSpan(Rectangle cellBounds) =>
        (cellBounds.Left, Math.Max(cellBounds.Left, cellBounds.Right - 1));

}
