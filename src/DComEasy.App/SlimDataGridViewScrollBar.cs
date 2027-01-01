using System.Drawing.Drawing2D;

namespace DComEasy.App;

internal sealed class SlimDataGridViewScrollBar : Control
{
    private readonly DataGridView _grid;
    private bool _dragging;
    private bool _hoveringThumb;
    private int _dragOffset;
    private int _wheelDelta;

    internal SlimDataGridViewScrollBar(DataGridView grid)
    {
        _grid = grid;
        AccessibleRole = AccessibleRole.ScrollBar;
        BackColor = UiTheme.Surface;
        Cursor = Cursors.Hand;
        Dock = DockStyle.Fill;
        Margin = Padding.Empty;
        MinimumSize = new Size(10, 0);
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                 ControlStyles.ResizeRedraw | ControlStyles.UserPaint, true);

        _grid.Scroll += (_, _) => Invalidate();
        _grid.RowsAdded += (_, _) => Invalidate();
        _grid.RowsRemoved += (_, _) => Invalidate();
        _grid.SizeChanged += (_, _) => Invalidate();
        _grid.RowHeightChanged += (_, _) => Invalidate();
        _grid.MouseWheel += GridMouseWheel;
    }

    private int TotalRows => _grid.Rows.GetRowCount(DataGridViewElementStates.Visible);

    private int VisibleRows
    {
        get
        {
            if (!_grid.IsHandleCreated || TotalRows == 0) return TotalRows;
            return Math.Clamp(_grid.DisplayedRowCount(includePartialRow: false), 1, TotalRows);
        }
    }

    private int FirstVisibleRow
    {
        get
        {
            if (TotalRows == 0) return 0;
            try { return Math.Max(0, _grid.FirstDisplayedScrollingRowIndex); }
            catch (InvalidOperationException) { return 0; }
        }
    }

    private Rectangle TrackBounds
    {
        get
        {
            var trackWidth = Math.Max(4, 6 * DeviceDpi / 96);
            return new Rectangle((Width - trackWidth) / 2, 2, trackWidth, Math.Max(0, Height - 4));
        }
    }

    private Rectangle ThumbBounds
    {
        get
        {
            var track = TrackBounds;
            var layout = SlimScrollBarLayout.ThumbBounds(
                track.Height, TotalRows, VisibleRows, FirstVisibleRow, Math.Max(20, 24 * DeviceDpi / 96));
            return new Rectangle(track.X, track.Y + layout.Offset, track.Width, layout.Length);
        }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        var track = TrackBounds;
        if (track.Width <= 0 || track.Height <= 0) return;

        using var trackPath = ThemedButton.CreateRoundedPath(track, Math.Max(1, track.Width / 2));
        using var trackBrush = new SolidBrush(UiTheme.SurfaceRaised);
        e.Graphics.FillPath(trackBrush, trackPath);

        if (TotalRows <= VisibleRows) return;
        var thumb = ThumbBounds;
        using var thumbPath = ThemedButton.CreateRoundedPath(thumb, Math.Max(1, thumb.Width / 2));
        using var thumbBrush = new SolidBrush(_dragging
            ? UiTheme.MutedText
            : _hoveringThumb ? UiTheme.FaintText : UiTheme.BorderStrong);
        e.Graphics.FillPath(thumbBrush, thumbPath);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left || TotalRows <= VisibleRows) return;
        var thumb = ThumbBounds;
        if (thumb.Contains(e.Location))
        {
            _dragOffset = e.Y - thumb.Top;
        }
        else
        {
            _dragOffset = thumb.Height / 2;
            ScrollToThumbTop(e.Y - _dragOffset);
        }
        _dragging = true;
        Capture = true;
        Invalidate();
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (_dragging)
        {
            ScrollToThumbTop(e.Y - _dragOffset);
            return;
        }
        var hovering = ThumbBounds.Contains(e.Location) && TotalRows > VisibleRows;
        if (hovering == _hoveringThumb) return;
        _hoveringThumb = hovering;
        Invalidate();
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        if (_dragging || !_hoveringThumb) return;
        _hoveringThumb = false;
        Invalidate();
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (e.Button != MouseButtons.Left || !_dragging) return;
        _dragging = false;
        Capture = false;
        Invalidate();
    }

    protected override void OnMouseCaptureChanged(EventArgs e)
    {
        if (!Capture) _dragging = false;
        base.OnMouseCaptureChanged(e);
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        base.OnMouseWheel(e);
        ScrollWheel(e);
    }

    private void GridMouseWheel(object? sender, MouseEventArgs e) => ScrollWheel(e);

    private void ScrollWheel(MouseEventArgs e)
    {
        if (e is HandledMouseEventArgs handled) handled.Handled = true;
        if (TotalRows <= VisibleRows) return;
        var lines = SystemInformation.MouseWheelScrollLines;
        if (lines == 0) return;
        _wheelDelta += e.Delta;
        var notches = _wheelDelta / SystemInformation.MouseWheelScrollDelta;
        _wheelDelta %= SystemInformation.MouseWheelScrollDelta;
        var step = lines < 0 ? VisibleRows : lines;
        SetFirstVisibleRow(FirstVisibleRow - notches * step);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) _grid.MouseWheel -= GridMouseWheel;
        base.Dispose(disposing);
    }

    private void ScrollToThumbTop(int thumbTop)
    {
        var track = TrackBounds;
        var thumb = ThumbBounds;
        SetFirstVisibleRow(SlimScrollBarLayout.FirstVisibleRow(
            thumbTop - track.Top, track.Height, thumb.Height, TotalRows, VisibleRows));
    }

    private void SetFirstVisibleRow(int requestedRow)
    {
        if (TotalRows == 0) return;
        var maximum = Math.Max(0, TotalRows - VisibleRows);
        var rowIndex = Math.Clamp(requestedRow, 0, maximum);
        try
        {
            _grid.FirstDisplayedScrollingRowIndex = rowIndex;
        }
        catch (InvalidOperationException)
        {
            return;
        }
        Invalidate();
    }
}

internal static class SlimDataGridViewHost
{
    internal static TableLayoutPanel Create(DataGridView grid)
    {
        // Keep horizontal overflow support where the caller needs it, but always
        // replace the native vertical bar with the shared slim implementation.
        grid.ScrollBars = grid.ScrollBars is ScrollBars.Both or ScrollBars.Horizontal
            ? ScrollBars.Horizontal
            : ScrollBars.None;
        var host = new TableLayoutPanel
        {
            Name = $"{grid.Name}SlimScrollHost",
            BackColor = UiTheme.Surface,
            ColumnCount = 2,
            Dock = DockStyle.Fill,
            Margin = Padding.Empty,
            Padding = Padding.Empty,
            RowCount = 1
        };
        host.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        host.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 12F));
        host.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
        host.Controls.Add(grid, 0, 0);
        host.Controls.Add(new SlimDataGridViewScrollBar(grid)
        {
            Name = $"{grid.Name}SlimScrollBar"
        }, 1, 0);
        return host;
    }
}
