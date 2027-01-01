using System.Drawing.Drawing2D;

namespace DComEasy.App;

internal sealed class ThemedRadioButton : RadioButton
{
    internal ThemedRadioButton()
    {
        AutoSize = true;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
    }

    public override Size GetPreferredSize(Size proposedSize)
    {
        var text = TextRenderer.MeasureText(Text, Font, Size.Empty,
            TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);
        return new Size(text.Width + 27, Math.Max(22, text.Height + 4));
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.Clear(Parent?.BackColor ?? BackColor);
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        var diameter = Math.Max(14, 16 * DeviceDpi / 96);
        var circle = new Rectangle(1, (Height - diameter) / 2, diameter, diameter);
        using var border = new Pen(Checked ? UiTheme.Accent : UiTheme.BorderStrong, 2F);
        using var surface = new SolidBrush(UiTheme.Surface);
        e.Graphics.FillEllipse(surface, circle);
        e.Graphics.DrawEllipse(border, circle);
        if (Checked)
        {
            var inset = Math.Max(4, diameter / 4);
            using var selected = new SolidBrush(UiTheme.Accent);
            e.Graphics.FillEllipse(selected, Rectangle.Inflate(circle, -inset, -inset));
        }

        var textBounds = new Rectangle(circle.Right + 7, 0, Math.Max(0, Width - circle.Right - 7), Height);
        using var textBrush = new SolidBrush(Enabled ? ForeColor : UiTheme.DisabledButtonText);
        using var textFormat = (StringFormat)StringFormat.GenericTypographic.Clone();
        textFormat.FormatFlags |= StringFormatFlags.NoWrap;
        textFormat.Alignment = StringAlignment.Near;
        textFormat.LineAlignment = StringAlignment.Center;
        textFormat.Trimming = StringTrimming.EllipsisCharacter;
        var state = e.Graphics.Save();
        try
        {
            e.Graphics.TextRenderingHint = UiTheme.TextRendering;
            e.Graphics.DrawString(Text, Font, textBrush, textBounds, textFormat);
        }
        finally { e.Graphics.Restore(state); }
        if (Focused && ShowFocusCues)
            ControlPaint.DrawFocusRectangle(e.Graphics, textBounds);
    }
}

internal sealed class ThemedCheckBoxColumn : DataGridViewCheckBoxColumn
{
    internal ThemedCheckBoxColumn() => CellTemplate = new ThemedCheckBoxCell();
}

internal sealed class ThemedCheckBoxCell : DataGridViewCheckBoxCell
{
    // Use the native checkbox click/commit path for the entire cell. This also
    // keeps center clicks from toggling twice and preserves read-only/keyboard behavior.
    protected override Rectangle GetContentBounds(Graphics graphics, DataGridViewCellStyle cellStyle, int rowIndex)
        => DataGridView is null || rowIndex < 0
            ? Rectangle.Empty
            : new Rectangle(Point.Empty, GetSize(rowIndex));

    protected override void Paint(
        Graphics graphics, Rectangle clipBounds, Rectangle cellBounds, int rowIndex,
        DataGridViewElementStates elementState, object? value, object? formattedValue,
        string? errorText, DataGridViewCellStyle cellStyle,
        DataGridViewAdvancedBorderStyle advancedBorderStyle, DataGridViewPaintParts paintParts)
    {
        base.Paint(graphics, clipBounds, cellBounds, rowIndex, elementState, value, formattedValue,
            errorText, cellStyle, advancedBorderStyle,
            paintParts & ~(DataGridViewPaintParts.ContentForeground |
                           DataGridViewPaintParts.ErrorIcon |
                           DataGridViewPaintParts.Focus |
                           DataGridViewPaintParts.Border));

        var boxSize = Math.Max(13, 13 * DataGridView!.DeviceDpi / 96);
        var box = new Rectangle(
            cellBounds.Left + (cellBounds.Width - boxSize) / 2,
            cellBounds.Top + (cellBounds.Height - boxSize) / 2,
            boxSize, boxSize);
        // DataGridView shares this Graphics with every following cell. Keep
        // antialiasing local to the rounded checkbox so background fills and
        // merged-cell edges continue to land on whole pixels.
        var graphicsState = graphics.Save();
        try
        {
            graphics.SmoothingMode = SmoothingMode.AntiAlias;
            var isChecked = value is true;
            using var fill = new SolidBrush(isChecked ? UiTheme.Accent : UiTheme.Surface);
            using var border = new Pen(isChecked ? UiTheme.Accent : UiTheme.BorderStrong, 1.6F);
            using var boxPath = ThemedButton.CreateRoundedPath(box, Math.Max(2, boxSize / 5));
            graphics.FillPath(fill, boxPath);
            graphics.DrawPath(border, boxPath);
            if (isChecked)
            {
                using var check = new Pen(Color.White, 2F)
                {
                    StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round
                };
                graphics.DrawLines(check,
                [
                    new PointF(box.Left + box.Width * .23F, box.Top + box.Height * .52F),
                    new PointF(box.Left + box.Width * .43F, box.Top + box.Height * .72F),
                    new PointF(box.Left + box.Width * .78F, box.Top + box.Height * .30F)
                ]);
            }
        }
        finally
        {
            graphics.Restore(graphicsState);
        }
    }
}
