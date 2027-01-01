namespace DComEasy.App;

/// <summary>Size columns for the viewport, never for transient row/scrollbar changes.</summary>
internal sealed class StableGridColumns
{
    private readonly DataGridView _grid;
    private readonly HashSet<string> _fixedColumns;
    private bool _arranging;
    internal (string FixedColumn, string DonorColumn, int BaselineWidth)? ExtraFixedWidthSource { get; set; }

    internal StableGridColumns(DataGridView grid, params string[] fixedColumns)
    {
        _grid = grid;
        _fixedColumns = new HashSet<string>(fixedColumns, StringComparer.Ordinal);
        grid.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.None;
        grid.SizeChanged += (_, _) => Arrange();
        Arrange();
    }

    internal void Arrange()
    {
        if (_arranging || _grid.IsDisposed) return;
        var columns = _grid.Columns.Cast<DataGridViewColumn>().Where(column => column.Visible).ToArray();
        if (columns.Length == 0) return;
        _arranging = true;
        try
        {
            // Reserve a permanent scrollbar gutter so adding/removing rows cannot shift headers.
            var available = Math.Max(0, _grid.ClientSize.Width - SystemInformation.VerticalScrollBarWidth
                - (_grid.RowHeadersVisible ? _grid.RowHeadersWidth : 0) - 2);
            var remaining = Math.Max(0, available - columns.Sum(column => column.MinimumWidth));
            var expanding = columns.Where(column => !_fixedColumns.Contains(column.Name)).ToArray();
            var totalWeight = expanding.Sum(column => (double)column.FillWeight);
            var transfer = 0;
            string? donor = null;
            if (ExtraFixedWidthSource is { } source)
            {
                var fixedColumn = columns.First(c => c.Name == source.FixedColumn);
                var donorColumn = expanding.First(c => c.Name == source.DonorColumn);
                var extraWidth = Math.Max(0, fixedColumn.MinimumWidth - source.BaselineWidth);
                // At a readable viewport, take the added scope width only from
                // the explanation's surplus. Narrow windows retain all minimums.
                if ((remaining + extraWidth) * donorColumn.FillWeight / totalWeight >= extraWidth)
                {
                    transfer = extraWidth;
                    donor = donorColumn.Name;
                    remaining += transfer;
                }
            }
            foreach (var column in columns.Where(column => _fixedColumns.Contains(column.Name)))
                column.Width = column.MinimumWidth;
            var assigned = 0;
            for (var index = 0; index < expanding.Length; index++)
            {
                var column = expanding[index];
                var extra = index == expanding.Length - 1 ? remaining - assigned
                    : (int)Math.Floor(remaining * column.FillWeight / totalWeight);
                column.Width = column.MinimumWidth + extra - (column.Name == donor ? transfer : 0);
                assigned += extra;
            }
        }
        finally { _arranging = false; }
    }
}
