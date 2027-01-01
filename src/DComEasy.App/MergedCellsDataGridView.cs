namespace DComEasy.App;

internal class MergedCellsDataGridView : TextSelectableDataGridView
{
    private readonly HashSet<string> _mergedColumnNames = new(StringComparer.Ordinal);
    private readonly HashSet<string> _verticalSeparatorColumnNames = new(StringComparer.Ordinal);

    public MergedCellsDataGridView()
    {
        DoubleBuffered = true;
    }

    internal void MergeColumn(string columnName)
    {
        _mergedColumnNames.Add(columnName);
        Columns[columnName]!.DefaultCellStyle.WrapMode = DataGridViewTriState.True;
    }

    internal void AddVerticalSeparatorAfter(string columnName) =>
        _verticalSeparatorColumnNames.Add(columnName);

    internal bool HasVerticalSeparatorAfter(string columnName) =>
        _verticalSeparatorColumnNames.Contains(columnName);

    protected override Rectangle GetTextBounds(DataGridViewCell cell)
    {
        if (!_mergedColumnNames.Contains(cell.OwningColumn!.Name)) return base.GetTextBounds(cell);
        var range = TextRange(cell);
        var bounds = Enumerable.Range(range.StartRow, range.EndRow - range.StartRow + 1)
            .Where(index => Rows[index].Displayed)
            .Select(index => GetUnclippedCellBounds(cell.ColumnIndex, index)).ToArray();
        var merged = MergedCellLayout.CombineBounds(bounds);
        // A partially displayed last row extends under the horizontal scrollbar.
        var bottom = HorizontalScrollBar.Visible ? HorizontalScrollBar.Top : ClientSize.Height;
        merged.Height = Math.Max(0, Math.Min(merged.Bottom, bottom) - merged.Top);
        return Rectangle.Inflate(merged, -4, 0);
    }

    private MergedCellRange TextRange(DataGridViewCell cell) => MergedCellLayout.FindRange(
        Rows.Cast<DataGridViewRow>().Select(row => Convert.ToString(row.Cells[cell.ColumnIndex].Value)).ToArray(), cell.RowIndex);

    protected override bool SameTextCell(DataGridViewCell first, DataGridViewCell second) => first == second
        || first.ColumnIndex == second.ColumnIndex && _mergedColumnNames.Contains(first.OwningColumn!.Name)
            && TextRange(first).StartRow == TextRange(second).StartRow;

    protected override bool ShouldDrawHorizontalGridLine(int columnIndex, int rowIndex)
    {
        if (!_mergedColumnNames.Contains(Columns[columnIndex].Name)) return true;
        var values = Rows.Cast<DataGridViewRow>()
            .Select(row => Convert.ToString(row.Cells[columnIndex].Value))
            .ToArray();
        var range = MergedCellLayout.FindRange(values, rowIndex);
        return !MergedCellLayout.SuppressBottomBorder(range, rowIndex);
    }

    protected override void OnCellPainting(DataGridViewCellPaintingEventArgs e)
    {
        if (e.ColumnIndex < 0
            || !_mergedColumnNames.Contains(Columns[e.ColumnIndex].Name))
        {
            base.OnCellPainting(e);
            DrawVerticalSeparator(e);
            return;
        }

        if (e.RowIndex < 0)
        {
            base.OnCellPainting(e);
            DrawVerticalSeparator(e);
            return;
        }

        var values = Rows.Cast<DataGridViewRow>()
            .Select(row => Convert.ToString(row.Cells[e.ColumnIndex].Value))
            .ToArray();
        var range = MergedCellLayout.FindRange(values, e.RowIndex);
        if (range.StartRow == range.EndRow)
        {
            base.OnCellPainting(e);
            DrawVerticalSeparator(e);
            return;
        }

        var graphics = e.Graphics;
        var cellStyle = e.CellStyle;
        if (graphics is null || cellStyle is null)
        {
            base.OnCellPainting(e);
            DrawVerticalSeparator(e);
            return;
        }

        e.Handled = true;
        var active = IsTextSelectionCell(this[e.ColumnIndex, e.RowIndex]);
        e.Paint(
            e.CellBounds,
            DataGridViewPaintParts.Background |
            (active ? DataGridViewPaintParts.None : DataGridViewPaintParts.SelectionBackground));

        DrawVerticalSeparator(e);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        foreach (var columnName in _mergedColumnNames)
        {
            var column = Columns[columnName];
            if (column is null || !column.Visible) continue;

            var values = Rows.Cast<DataGridViewRow>()
                .Select(row => Convert.ToString(row.Cells[column.Index].Value))
                .ToArray();
            for (var rowIndex = 0; rowIndex < values.Length;)
            {
                var range = MergedCellLayout.FindRange(values, rowIndex);
                if (range.EndRow > range.StartRow)
                {
                    DrawMergedText(e.Graphics, column.Index, range, values[rowIndex]);
                }

                rowIndex = range.EndRow + 1;
            }
        }
    }

    protected override void OnScroll(ScrollEventArgs e)
    {
        base.OnScroll(e);
        Invalidate();
    }

    private void DrawMergedText(
        Graphics graphics,
        int columnIndex,
        MergedCellRange range,
        string? text)
    {
        var visibleBounds = Enumerable.Range(range.StartRow, range.EndRow - range.StartRow + 1)
            .Where(index => Rows[index].Displayed)
            .Select(index => GetCellDisplayRectangle(columnIndex, index, cutOverflow: true))
            .Where(bounds => bounds.IntersectsWith(ClientRectangle))
            .ToArray();
        var mergedBounds = MergedCellLayout.CombineBounds(visibleBounds);
        if (mergedBounds.IsEmpty) return;

        DrawSelectableText(graphics, Rows[range.StartRow].Cells[columnIndex], mergedBounds);
    }

    private void DrawVerticalSeparator(DataGridViewCellPaintingEventArgs e)
    {
        if (e.ColumnIndex < 0
            || !_verticalSeparatorColumnNames.Contains(Columns[e.ColumnIndex].Name)
            || e.Graphics is null)
        {
            return;
        }

        using var separator = new Pen(UiTheme.GridLine);
        e.Graphics.DrawLine(
            separator,
            e.CellBounds.Right - 1,
            e.CellBounds.Top,
            e.CellBounds.Right - 1,
            e.CellBounds.Bottom - 1);
    }

}

internal sealed class EditableDcomPermissionGrid : MergedCellsDataGridView
{
    protected override void OnCellPainting(DataGridViewCellPaintingEventArgs e)
    {
        base.OnCellPainting(e);
        if (e.Handled || e.Graphics is null) return;

        e.Paint(e.ClipBounds, e.PaintParts & ~(
            DataGridViewPaintParts.Border |
            DataGridViewPaintParts.Focus));
        e.Handled = true;
    }

    protected override void OnGotFocus(EventArgs e)
    {
        base.OnGotFocus(e);
        Invalidate();
    }

    protected override void OnLostFocus(EventArgs e)
    {
        base.OnLostFocus(e);
        Invalidate();
    }
}
