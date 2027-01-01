using System.Drawing.Drawing2D;

namespace DComEasy.App;

/// <summary>An auxiliary sidebar action, aligned with the language selector.</summary>
internal sealed class SidebarContactButton : Button
{
    private bool _hovered;

    internal SidebarContactButton()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
            ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        Font = UiTheme.BodyFont();
        ForeColor = UiTheme.Text;
        BackColor = UiTheme.Sidebar;
        FlatStyle = FlatStyle.Flat;
        FlatAppearance.BorderSize = 0;
        Cursor = Cursors.Hand;
        UseVisualStyleBackColor = false;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var graphics = e.Graphics;
        graphics.SmoothingMode = SmoothingMode.AntiAlias;
        graphics.Clear(Parent?.BackColor ?? UiTheme.Sidebar);
        using var shape = ThemedButton.CreateRoundedPath(
            new RectangleF(.5F, .5F, Math.Max(0, Width - 1F), Math.Max(0, Height - 1F)), Scale(7));
        var keyboardFocus = Focused && ShowFocusCues;
        if (_hovered || keyboardFocus)
        {
            using var fill = new SolidBrush(UiTheme.SurfaceRaised);
            graphics.FillPath(fill, shape);
        }
        if (keyboardFocus)
        {
            using var outline = new Pen(UiTheme.BorderStrong);
            graphics.DrawPath(outline, shape);
        }

        using var pen = new Pen(UiTheme.Accent, 1.55F * DeviceDpi / 96F);
        var icon = new Rectangle(Scale(11), (Height - Scale(12)) / 2, Scale(16), Scale(12));
        graphics.DrawRectangle(pen, icon);
        graphics.DrawLines(pen, [new Point(icon.Left, icon.Top),
            new Point(icon.Left + icon.Width / 2, icon.Top + icon.Height / 2), new Point(icon.Right, icon.Top)]);
        TextRenderer.DrawText(graphics, Text, Font,
            new Rectangle(Scale(36), 0, Math.Max(0, Width - Scale(68)), Height),
            Enabled ? UiTheme.Text : UiTheme.DisabledButtonText,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine |
            TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
        var x = Width - Scale(14);
        var y = Height / 2;
        graphics.DrawLines(pen, [new Point(x - Scale(2), y - Scale(4)),
            new Point(x + Scale(2), y), new Point(x - Scale(2), y + Scale(4))]);
    }

    protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); _hovered = true; Invalidate(); }
    protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); _hovered = false; Invalidate(); }
    protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
    protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }
    private int Scale(int value) => (int)Math.Round(value * DeviceDpi / 96d);
}
