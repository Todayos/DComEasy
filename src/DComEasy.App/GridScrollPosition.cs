namespace DComEasy.App;

/// <summary>Keep the user's viewport while a read-only refresh replaces rows.</summary>
internal sealed class GridScrollPosition(DataGridView grid) : IDisposable
{
    private readonly int _firstRow = grid.FirstDisplayedScrollingRowIndex;
    private readonly int _horizontalOffset = grid.HorizontalScrollingOffset;

    public void Dispose()
    {
        if (grid.IsDisposed) return;
        if (_firstRow >= 0 && grid.Rows.Count > 0)
            grid.FirstDisplayedScrollingRowIndex = Math.Min(_firstRow, grid.Rows.Count - 1);
        grid.HorizontalScrollingOffset = _horizontalOffset;
    }
}
