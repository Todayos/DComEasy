namespace DComEasy.App;

public partial class MainForm
{
    private DataGridViewRow? _protocolDragRow;
    private Point _protocolDragStart;
    private Point _protocolDragPosition;
    private bool _protocolDragging;
    private int _protocolDropIndex = -1;
    private Bitmap? _protocolDragImage;
    private Rectangle _protocolDragSourceBounds;

    private void InitializeProtocolDragging()
    {
        ProtocolsGrid.MouseDown += (_, e) =>
        {
            ClearProtocolDrag();
            if (_isBusy || e.Button != MouseButtons.Left || (ModifierKeys & (Keys.Control | Keys.Shift)) != 0) return;
            var hit = ProtocolsGrid.HitTest(e.X, e.Y);
            // The enabled checkbox is exclusively for selection, never a drag handle.
            if (hit.RowIndex < 0 || hit.ColumnIndex < 0
                || ProtocolsGrid.Columns[hit.ColumnIndex].Name == "ProtocolSelected") return;
            _protocolDragRow = ProtocolsGrid.Rows[hit.RowIndex];
            _protocolDragStart = e.Location;
        };
        ProtocolsGrid.MouseMove += (_, e) =>
        {
            if (_protocolDragRow is null || _isBusy || e.Button != MouseButtons.Left) return;
            var threshold = SystemInformation.DragSize;
            if (!_protocolDragging && Math.Abs(e.X - _protocolDragStart.X) < threshold.Width / 2
                && Math.Abs(e.Y - _protocolDragStart.Y) < threshold.Height / 2) return;
            if (!_protocolDragging) CaptureProtocolDragRow();
            _protocolDragging = true;
            _protocolDragPosition = e.Location;
            ProtocolsGrid.Capture = true;
            _protocolDropIndex = ProtocolDropIndex(e.Location);
            ProtocolsGrid.Cursor = _protocolDropIndex < 0 ? Cursors.No : Cursors.SizeNS;
            ProtocolsGrid.Invalidate();
        };
        ProtocolsGrid.MouseUp += (_, e) =>
        {
            var row = _protocolDragRow;
            var insertion = _protocolDragging && e.Button == MouseButtons.Left
                ? ProtocolDropIndex(e.Location) : -1;
            ClearProtocolDrag();
            if (row is null || insertion < 0) return;
            MoveProtocol(row, insertion > row.Index ? insertion - 1 : insertion);
        };
        ProtocolsGrid.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Escape) ClearProtocolDrag();
        };
        ProtocolsGrid.Leave += (_, _) => ClearProtocolDrag();
        Deactivate += (_, _) => ClearProtocolDrag();
        Disposed += (_, _) => { _protocolDragImage?.Dispose(); _protocolDragImage = null; };
        ProtocolsGrid.Paint += (_, e) =>
        {
            if (!_protocolDragging || _protocolDragRow is null || _protocolDragRow.Index < 0) return;
            var paintState = e.Graphics.Save();
            e.Graphics.SetClip(new Rectangle(0, ProtocolsGrid.ColumnHeadersHeight,
                ProtocolsGrid.ClientSize.Width, Math.Max(0, ProtocolsGrid.ClientSize.Height - ProtocolsGrid.ColumnHeadersHeight)),
                System.Drawing.Drawing2D.CombineMode.Intersect);
            var source = ProtocolsGrid.GetRowDisplayRectangle(_protocolDragRow.Index, true);
            using (var dim = new SolidBrush(Color.FromArgb(195, UiTheme.Surface)))
                e.Graphics.FillRectangle(dim, source);
            DrawProtocolDragRow(e.Graphics);
            e.Graphics.Restore(paintState);
        };
    }

    private void CaptureProtocolDragRow()
    {
        _protocolDragImage?.Dispose();
        _protocolDragImage = null;
        if (_protocolDragRow is null) return;
        var source = Rectangle.Intersect(
            ProtocolsGrid.GetRowDisplayRectangle(_protocolDragRow.Index, true), ProtocolsGrid.ClientRectangle);
        if (source.Width <= 0 || source.Height <= 0) return;
        // Capture once before enabling the overlay, preserving all cells, widths,
        // checkbox appearance and text exactly as displayed in the original row.
        using var gridImage = new Bitmap(ProtocolsGrid.Width, ProtocolsGrid.Height);
        ProtocolsGrid.DrawToBitmap(gridImage, ProtocolsGrid.ClientRectangle);
        _protocolDragImage = gridImage.Clone(source, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        _protocolDragSourceBounds = source;
    }

    private void DrawProtocolDragRow(Graphics graphics)
    {
        if (_protocolDragImage is null) return;
        var bounds = _protocolDragSourceBounds;
        // Retain the grab offset rather than snapping a separate card beside the pointer.
        bounds.Offset(_protocolDragPosition.X - _protocolDragStart.X,
            _protocolDragPosition.Y - _protocolDragStart.Y);
        var shadowBounds = bounds;
        var scale = DeviceDpi / 96f;
        shadowBounds.Offset((int)Math.Round(3 * scale), (int)Math.Round(5 * scale));
        using var shadow = new SolidBrush(Color.FromArgb(140, Color.Black));
        graphics.FillRectangle(shadow, shadowBounds);
        using var opacity = new System.Drawing.Imaging.ImageAttributes();
        opacity.SetColorMatrix(new System.Drawing.Imaging.ColorMatrix { Matrix33 = .82f });
        graphics.DrawImage(_protocolDragImage, bounds, 0, 0, _protocolDragImage.Width,
            _protocolDragImage.Height, GraphicsUnit.Pixel, opacity);
    }

    private int ProtocolDropIndex(Point point)
    {
        if (!ProtocolsGrid.ClientRectangle.Contains(point) || point.Y < ProtocolsGrid.ColumnHeadersHeight) return -1;
        var hit = ProtocolsGrid.HitTest(point.X, point.Y);
        if (hit.RowIndex >= 0)
        {
            var row = ProtocolsGrid.GetRowDisplayRectangle(hit.RowIndex, true);
            return hit.RowIndex + (point.Y >= row.Top + row.Height / 2 ? 1 : 0);
        }
        // Empty space below the rows means append; headers and scrollbars are not drop targets.
        return hit.Type == DataGridViewHitTestType.None ? ProtocolsGrid.Rows.Count : -1;
    }

    private void ClearProtocolDrag()
    {
        _protocolDragImage?.Dispose();
        _protocolDragImage = null;
        _protocolDragRow = null;
        _protocolDragging = false;
        _protocolDropIndex = -1;
        ProtocolsGrid.Capture = false;
        ProtocolsGrid.Cursor = Cursors.Default;
        ProtocolsGrid.Invalidate();
    }
}

internal sealed class ProtocolDataGridView : TextSelectableDataGridView
{
    internal ProtocolDataGridView()
    {
        DoubleBuffered = true;
        SelectTextOnMouseDown = false;
    }
}
