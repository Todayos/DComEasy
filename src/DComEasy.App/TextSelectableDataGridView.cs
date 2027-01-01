using System.Globalization;
using DComEasy.Core.Localization;

namespace DComEasy.App;

// Text is painted in place. Selecting it never creates an editor or changes the cell value.
internal class TextSelectableDataGridView : DataGridView
{
    private DataGridViewCell? _textCell;
    private string _text = string.Empty;
    private readonly List<Glyph> _glyphs = [];
    private int _anchor;
    private int _end;
    private bool _draggingText;
    private DataGridViewCell? _pressedGuide;
    private Point _pressPoint;
    internal DataGridViewCell? HoveredSuggestion { get; private set; }
    private sealed record Glyph(int Start, int Length, RectangleF Bounds);

    internal TextSelectableDataGridView() => DoubleBuffered = true;

    [System.ComponentModel.DefaultValue(true)]
    internal bool SelectTextOnMouseDown { get; set; } = true;

    public override DataObject? GetClipboardContent()
    {
        if (_textCell is null || _anchor == _end) return base.GetClipboardContent();
        var content = new DataObject();
        content.SetText(_text.Substring(Math.Min(_anchor, _end), Math.Abs(_end - _anchor)), TextDataFormat.UnicodeText);
        return content;
    }

    internal bool SelectAllText()
    {
        if (_textCell is null) return false;
        _anchor = 0;
        _end = _text.Length;
        Invalidate();
        return true;
    }

    internal static bool IsSuggestion(DataGridViewCell cell) =>
        cell.Tag is GuideTopic && cell.OwningColumn?.Name is "InspectionDetail" or "NetworkDetail";

    internal static void AttachGuide(DataGridViewCell cell, GuideTopic? topic)
    {
        if (topic is null)
        {
            if (cell.Tag is GuideTopic)
            {
                cell.Tag = null;
                cell.Style.Padding = Padding.Empty;
                cell.ToolTipText = "";
            }
            return;
        }
        cell.Tag = topic;
        if (IsSuggestion(cell))
        {
            if (string.IsNullOrWhiteSpace(Convert.ToString(cell.Value)))
                cell.Value = UiText.Get($"App.Guide.{topic}.Title");
            cell.ToolTipText = UiText.Get("App.Guide.Click");
            return;
        }
        var style = cell.InheritedStyle;
        var padding = cell.OwningColumn!.InheritedStyle!.Padding;
        padding.Right += TextRenderer.MeasureText(UiText.Get("App.Guide.View"), style.Font).Width + 6;
        cell.Style.Padding = padding;
        var shortcut = UiText.Get("App.Guide.Shortcut");
        cell.ToolTipText = cell.Value is string { Length: > 0 } value ? value + Environment.NewLine + shortcut : shortcut;
    }

    private Rectangle GuideBounds(DataGridViewCell cell, Graphics? graphics = null)
    {
        if (IsSuggestion(cell))
        {
            var text = GetTextBounds(cell);
            if (text.Width <= 0 || text.Height <= 0) return Rectangle.Empty;
            using var measure = graphics is null ? CreateGraphics() : null;
            var size = (graphics ?? measure!).MeasureString(Convert.ToString(cell.FormattedValue),
                cell.InheritedStyle.Font!, int.MaxValue, StringFormat.GenericTypographic);
            var end = text.Left + Math.Min(text.Width, (int)Math.Ceiling(size.Width));
            var padding = LogicalToDeviceUnits(4);
            return Rectangle.FromLTRB(text.Left - padding, text.Top, end + padding, text.Bottom);
        }
        var bounds = GetUnclippedCellBounds(cell.ColumnIndex, cell.RowIndex);
        var inset = cell.OwningColumn!.InheritedStyle!.Padding.Right;
        var width = cell.Style.Padding.Right - inset;
        var height = Math.Min(bounds.Height, LogicalToDeviceUnits(26));
        return new Rectangle(bounds.Right - inset - width, bounds.Top + (bounds.Height - height) / 2, width, height);
    }

    private DataGridViewCell? GuideAt(Point point)
    {
        var hit = HitTest(point.X, point.Y);
        return hit.Type == DataGridViewHitTestType.Cell && this[hit.ColumnIndex, hit.RowIndex] is { Tag: GuideTopic } cell
            && GuideBounds(cell).Contains(point) ? cell : null;
    }

    protected override bool ProcessDialogKey(Keys keyData)
    {
        if (keyData != Keys.Enter || CurrentCell?.Tag is not GuideTopic topic) return base.ProcessDialogKey(keyData);
        TroubleshootingDialog.Open(this, topic);
        return true;
    }

    protected override bool ProcessDataGridViewKey(KeyEventArgs e) =>
        e.KeyData == Keys.Enter && CurrentCell?.Tag is GuideTopic
            ? ProcessDialogKey(e.KeyData) : base.ProcessDataGridViewKey(e);

    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Left && ModifierKeys == Keys.None && GuideAt(e.Location) is { } link)
        {
            _pressedGuide = link;
            _pressPoint = e.Location;
            Capture = true;
            return;
        }
        if (e.Button == MouseButtons.Right && _textCell is not null)
        {
            var hit = HitTest(e.X, e.Y);
            if (hit.RowIndex >= 0 && hit.ColumnIndex >= 0 && SameTextCell(this[hit.ColumnIndex, hit.RowIndex], _textCell))
            {
                base.OnMouseDown(e);
                return;
            }
        }
        ClearTextSelection();
        if (SelectTextOnMouseDown && BeginTextSelection(e)) return;
        base.OnMouseDown(e);
    }

    protected override void OnMouseDoubleClick(MouseEventArgs e)
    {
        if (!SelectTextOnMouseDown && BeginTextSelection(e)) return;
        base.OnMouseDoubleClick(e);
    }

    private bool BeginTextSelection(MouseEventArgs e)
    {
        if (e.Button != MouseButtons.Left || ModifierKeys != Keys.None) return false;
        var hit = HitTest(e.X, e.Y);
        if (hit.RowIndex < 0 || hit.ColumnIndex < 0
            || this[hit.ColumnIndex, hit.RowIndex] is not DataGridViewTextBoxCell { ReadOnly: true } cell) return false;
        var value = Convert.ToString(cell.FormattedValue);
        if (string.IsNullOrEmpty(value)) return false;
        Focus();
        CurrentCell = cell;
        ClearSelection();
        cell.Selected = true;
        _textCell = cell;
        _text = value;
        using var graphics = CreateGraphics();
        MeasureGlyphs(graphics, cell);
        _anchor = _end = HitCharacter(e.Location);
        _draggingText = true;
        Cursor = Cursors.IBeam;
        Capture = true;
        Invalidate();
        return true;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (_pressedGuide is { } pressed && IsSuggestion(pressed) && e.Button == MouseButtons.Left
            && (Math.Abs(e.X - _pressPoint.X) > SystemInformation.DragSize.Width / 2
                || Math.Abs(e.Y - _pressPoint.Y) > SystemInformation.DragSize.Height / 2))
        {
            _pressedGuide = null;
            SetHoveredSuggestion(null);
            ClearTextSelection();
            BeginTextSelection(new MouseEventArgs(MouseButtons.Left, 1, _pressPoint.X, _pressPoint.Y, 0));
        }
        if (_draggingText && e.Button == MouseButtons.Left)
        {
            _end = HitCharacter(e.Location);
            Invalidate();
            return;
        }
        var guide = GuideAt(e.Location);
        SetHoveredSuggestion(guide is not null && IsSuggestion(guide) ? guide : null);
        if (guide is not null)
        {
            base.OnMouseMove(e);
            Cursor = Cursors.Hand;
            return;
        }
        if (Cursor == Cursors.Hand) Cursor = Cursors.Default;
        if (SelectTextOnMouseDown)
        {
            var hit = HitTest(e.X, e.Y);
            Cursor = hit.RowIndex >= 0 && hit.ColumnIndex >= 0
                && this[hit.ColumnIndex, hit.RowIndex] is DataGridViewTextBoxCell { ReadOnly: true }
                ? Cursors.IBeam : Cursors.Default;
        }
        base.OnMouseMove(e);
    }

    private void SetHoveredSuggestion(DataGridViewCell? cell)
    {
        if (HoveredSuggestion == cell) return;
        if (HoveredSuggestion?.DataGridView == this) InvalidateCell(HoveredSuggestion);
        HoveredSuggestion = cell;
        if (cell is not null) InvalidateCell(cell);
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        SetHoveredSuggestion(null);
        if (Cursor == Cursors.Hand) Cursor = Cursors.Default;
        base.OnMouseLeave(e);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        if (_pressedGuide is { } link && e.Button == MouseButtons.Left)
        {
            _pressedGuide = null;
            Capture = false;
            if (GuideAt(e.Location) == link && link.Tag is GuideTopic topic)
                TroubleshootingDialog.Open(this, topic);
            return;
        }
        if (_draggingText && e.Button == MouseButtons.Left)
        {
            _end = HitCharacter(e.Location);
            _draggingText = false;
            Capture = false;
            Invalidate();
            return;
        }
        base.OnMouseUp(e);
    }

    protected override void OnMouseCaptureChanged(EventArgs e)
    {
        if (!Capture) { _draggingText = false; _pressedGuide = null; }
        base.OnMouseCaptureChanged(e);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.KeyData == (Keys.Control | Keys.A) && SelectAllText())
        {
            e.SuppressKeyPress = true;
            return;
        }
        if (e.KeyCode == Keys.Escape || (e.KeyCode is Keys.Left or Keys.Right or Keys.Up or Keys.Down)) ClearTextSelection();
        base.OnKeyDown(e);
    }

    protected virtual bool SameTextCell(DataGridViewCell first, DataGridViewCell second) => first == second;

    protected virtual bool ShouldDrawHorizontalGridLine(int columnIndex, int rowIndex) => true;

    protected bool IsTextSelectionCell(DataGridViewCell cell) => _textCell is not null && SameTextCell(cell, _textCell);

    protected virtual Rectangle GetTextBounds(DataGridViewCell cell)
    {
        var bounds = GetUnclippedCellBounds(cell.ColumnIndex, cell.RowIndex);
        var padding = cell.InheritedStyle.Padding;
        return Rectangle.FromLTRB(bounds.Left + padding.Left, bounds.Top + padding.Top,
            bounds.Right - padding.Right, bounds.Bottom - padding.Bottom);
    }

    protected Rectangle GetUnclippedCellBounds(int columnIndex, int rowIndex)
    {
        var column = GetColumnDisplayRectangle(columnIndex, false);
        var row = GetRowDisplayRectangle(rowIndex, false);
        if (column.IsEmpty || row.IsEmpty) return Rectangle.Empty;
        // WinForms removes the hidden leading part of the first scrolling column
        // even with cutOverflow=false. Text layout must retain that original extent.
        if (columnIndex == FirstDisplayedScrollingColumnIndex)
        {
            var hidden = FirstDisplayedScrollingColumnHiddenWidth;
            if (RightToLeft != RightToLeft.Yes) column.X -= hidden;
            column.Width += hidden;
        }
        return new Rectangle(column.X, row.Y, column.Width, row.Height);
    }

    private static StringFormat TextFormat(DataGridViewCellStyle style)
    {
        var format = (StringFormat)StringFormat.GenericTypographic.Clone();
        format.FormatFlags |= StringFormatFlags.MeasureTrailingSpaces;
        if (style.WrapMode != DataGridViewTriState.True) format.FormatFlags |= StringFormatFlags.NoWrap;
        format.Trimming = StringTrimming.EllipsisCharacter;
        format.Alignment = style.Alignment switch
        {
            DataGridViewContentAlignment.TopCenter or DataGridViewContentAlignment.MiddleCenter or DataGridViewContentAlignment.BottomCenter => StringAlignment.Center,
            DataGridViewContentAlignment.TopRight or DataGridViewContentAlignment.MiddleRight or DataGridViewContentAlignment.BottomRight => StringAlignment.Far,
            _ => StringAlignment.Near
        };
        format.LineAlignment = style.Alignment switch
        {
            DataGridViewContentAlignment.MiddleLeft or DataGridViewContentAlignment.MiddleCenter or DataGridViewContentAlignment.MiddleRight => StringAlignment.Center,
            DataGridViewContentAlignment.BottomLeft or DataGridViewContentAlignment.BottomCenter or DataGridViewContentAlignment.BottomRight => StringAlignment.Far,
            _ => StringAlignment.Near
        };
        return format;
    }

    protected override void OnCellPainting(DataGridViewCellPaintingEventArgs e)
    {
        base.OnCellPainting(e);
        if (e.Handled || e.RowIndex < 0 || e.ColumnIndex < 0 || e.Graphics is null
            || this[e.ColumnIndex, e.RowIndex] is not DataGridViewTextBoxCell { ReadOnly: true } cell) return;
        var parts = e.PaintParts & ~(DataGridViewPaintParts.ContentForeground |
                                     DataGridViewPaintParts.Focus |
                                     DataGridViewPaintParts.Border);
        if (IsTextSelectionCell(cell))
            parts &= ~(DataGridViewPaintParts.SelectionBackground | DataGridViewPaintParts.Focus);
        var state = e.Graphics.Save();
        var clip = Rectangle.Intersect(e.ClipBounds,
            GetCellDisplayRectangle(e.ColumnIndex, e.RowIndex, cutOverflow: true));
        e.Graphics.SetClip(clip, System.Drawing.Drawing2D.CombineMode.Intersect);
        e.Paint(e.ClipBounds, parts);
        DrawSelectableText(e.Graphics, cell, clip);
        if (cell.Tag is GuideTopic && !IsSuggestion(cell))
        {
            using var font = new Font(cell.InheritedStyle.Font!, FontStyle.Bold);
            TextRenderer.DrawText(e.Graphics, UiText.Get("App.Guide.View"), font, GuideBounds(cell),
                UiTheme.Accent, TextFormatFlags.VerticalCenter | TextFormatFlags.Right |
                TextFormatFlags.SingleLine | TextFormatFlags.PreserveGraphicsClipping);
        }
        e.Graphics.Restore(state);
        e.Handled = true;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        DrawThemeGridLines(e.Graphics);
    }

    private void DrawThemeGridLines(Graphics graphics)
    {
        var columns = Columns.Cast<DataGridViewColumn>()
            .Where(column => column.Visible)
            .OrderBy(column => column.DisplayIndex)
            .Select(column => (column.Index, Bounds: GetColumnDisplayRectangle(column.Index, cutOverflow: true)))
            .Where(item => item.Bounds.Width > 0)
            .ToArray();
        if (columns.Length == 0) return;

        var rows = Rows.Cast<DataGridViewRow>()
            .Where(row => row.Visible && row.Displayed)
            .Select(row => (row.Index, Bounds: GetRowDisplayRectangle(row.Index, cutOverflow: true)))
            .Where(item => item.Bounds.Height > 0)
            .ToArray();
        var top = ColumnHeadersVisible ? 0 : rows.FirstOrDefault().Bounds.Top;
        var bottom = rows.Length == 0
            ? Math.Max(top, ColumnHeadersHeight - 1)
            : rows.Max(item => item.Bounds.Bottom - 1);
        var left = columns.Min(item => item.Bounds.Left);
        var right = columns.Max(item => item.Bounds.Right - 1);

        var state = graphics.Save();
        graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.None;
        using var line = new Pen(UiTheme.GridLine);
        if (ColumnHeadersVisible)
        {
            graphics.DrawLine(line, left, 0, right, 0);
            graphics.DrawLine(line, left, ColumnHeadersHeight - 1, right, ColumnHeadersHeight - 1);
        }
        graphics.DrawLine(line, left, top, left, bottom);
        foreach (var column in columns)
            graphics.DrawLine(line, column.Bounds.Right - 1, top, column.Bounds.Right - 1, bottom);

        foreach (var row in rows)
        foreach (var column in columns)
        {
            if (!ShouldDrawHorizontalGridLine(column.Index, row.Index)) continue;
            var cell = GetCellDisplayRectangle(column.Index, row.Index, cutOverflow: true);
            if (cell.Width <= 0 || cell.Height <= 0) continue;
            graphics.DrawLine(line, cell.Left, cell.Bottom - 1, cell.Right - 1, cell.Bottom - 1);
        }
        graphics.Restore(state);
    }

    protected void DrawSelectableText(Graphics graphics, DataGridViewCell cell, Rectangle clipBounds)
    {
        var bounds = GetTextBounds(cell);
        if (bounds.Width <= 0 || bounds.Height <= 0) return;
        var style = cell.InheritedStyle;
        var active = IsTextSelectionCell(cell);
        var state = graphics.Save();
        graphics.TextRenderingHint = UiTheme.TextRendering;
        var color = cell.Selected && !active ? style.SelectionForeColor : style.ForeColor;
        if (IsSuggestion(cell))
        {
            var hover = HoveredSuggestion == cell;
            color = hover ? UiTheme.PrimaryPressed : UiTheme.Accent;
            if (hover)
            {
                graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                using var path = ThemedButton.CreateRoundedPath(GuideBounds(cell, graphics), LogicalToDeviceUnits(5));
                using var fill = new SolidBrush(UiTheme.SecondaryHover);
                graphics.FillPath(fill, path);
            }
        }
        // Layout uses the full cell, but paint must stay inside the invalidated,
        // visible area. Repainting text over retained scroll pixels darkens/duplicates it.
        graphics.SetClip(Rectangle.Intersect(bounds, clipBounds), System.Drawing.Drawing2D.CombineMode.Intersect);
        if (active && _anchor != _end)
        {
            using var highlight = new SolidBrush(style.BackColor == UiTheme.Selection
                ? ControlPaint.Dark(UiTheme.Selection, 0.12f) : UiTheme.Selection);
            foreach (var glyph in _glyphs.Where(glyph => glyph.Start < Math.Max(_anchor, _end)
                && glyph.Start + glyph.Length > Math.Min(_anchor, _end)))
                graphics.FillRectangle(highlight, glyph.Bounds);
        }
        using var format = TextFormat(style);
        using var foreground = new SolidBrush(color);
        graphics.DrawString(Convert.ToString(cell.FormattedValue), style.Font!, foreground, bounds, format);
        graphics.Restore(state);
    }

    private void MeasureGlyphs(Graphics graphics, DataGridViewCell cell)
    {
        _glyphs.Clear();
        var bounds = GetTextBounds(cell);
        if (bounds.Width <= 0 || bounds.Height <= 0) return;
        var elements = StringInfo.ParseCombiningCharacters(_text);
        var state = graphics.Save();
        try
        {
            graphics.TextRenderingHint = UiTheme.TextRendering;
            using var format = TextFormat(cell.InheritedStyle);
            // GDI+ accepts up to 32 character ranges per measurement.
            for (var offset = 0; offset < elements.Length; offset += 32)
            {
                var ranges = Enumerable.Range(offset, Math.Min(32, elements.Length - offset))
                    .Select(index => new CharacterRange(elements[index],
                        (index + 1 < elements.Length ? elements[index + 1] : _text.Length) - elements[index])).ToArray();
                format.SetMeasurableCharacterRanges(ranges);
                var regions = graphics.MeasureCharacterRanges(_text, cell.InheritedStyle.Font!, bounds, format);
                for (var index = 0; index < regions.Length; index++)
                {
                    using var region = regions[index];
                    var rectangle = RectangleF.Intersect(bounds, region.GetBounds(graphics));
                    if (rectangle.Width > 0 && rectangle.Height > 0)
                        _glyphs.Add(new(ranges[index].First, ranges[index].Length, rectangle));
                }
            }
        }
        finally { graphics.Restore(state); }
    }

    private int HitCharacter(Point point)
    {
        if (_glyphs.Count == 0) return 0;
        // Choose the nearest displayed line first, then the nearest character edge on it.
        var glyph = _glyphs.MinBy(glyph =>
        {
            var bounds = glyph.Bounds;
            var dy = Math.Max(bounds.Top - point.Y, Math.Max(point.Y - bounds.Bottom, 0));
            var dx = Math.Max(bounds.Left - point.X, Math.Max(point.X - bounds.Right, 0));
            return dy * 10000 + dx;
        })!;
        return point.X < glyph.Bounds.Left + glyph.Bounds.Width / 2 ? glyph.Start : glyph.Start + glyph.Length;
    }

    private void ClearTextSelection()
    {
        var hadSelection = _textCell is not null;
        _textCell = null;
        _text = string.Empty;
        _glyphs.Clear();
        _anchor = _end = 0;
        if (_draggingText) { _draggingText = false; Capture = false; }
        if (hadSelection) Invalidate();
    }

    protected override void OnScroll(ScrollEventArgs e)
    {
        SetHoveredSuggestion(null);
        ClearTextSelection();
        base.OnScroll(e);
        Invalidate();
    }
    protected override void OnColumnWidthChanged(DataGridViewColumnEventArgs e) { ClearTextSelection(); base.OnColumnWidthChanged(e); }
    protected override void OnRowHeightChanged(DataGridViewRowEventArgs e) { ClearTextSelection(); base.OnRowHeightChanged(e); }
    protected override void OnSizeChanged(EventArgs e) { ClearTextSelection(); base.OnSizeChanged(e); }
    protected override void OnRowsRemoved(DataGridViewRowsRemovedEventArgs e)
    {
        SetHoveredSuggestion(null);
        ClearTextSelection();
        base.OnRowsRemoved(e);
    }
    protected override void OnLeave(EventArgs e) { ClearTextSelection(); base.OnLeave(e); }
    protected override void OnCurrentCellChanged(EventArgs e)
    {
        if (_textCell != CurrentCell) ClearTextSelection();
        base.OnCurrentCellChanged(e);
    }
    protected override void OnCellValueChanged(DataGridViewCellEventArgs e)
    {
        if (_textCell is { } cell && e.RowIndex == cell.RowIndex && e.ColumnIndex == cell.ColumnIndex) ClearTextSelection();
        base.OnCellValueChanged(e);
    }
}
