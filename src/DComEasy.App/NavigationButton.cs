using System.Drawing.Drawing2D;

namespace DComEasy.App;

internal enum NavigationGlyph
{
    None,
    Inspection,
    Configuration,
    Connection,
    Network,
    Monitoring,
}

internal sealed class NavigationButton : Button
{
    private readonly NavigationGlyph _glyph;
    private bool _selected;
    private bool _hovered;
    private bool _pressed;

    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal bool Selected
    {
        get => _selected;
        set
        {
            if (_selected == value) return;
            _selected = value;
            BackColor = value ? UiTheme.NavigationSelected : UiTheme.Sidebar;
            ForeColor = value ? UiTheme.NavigationText : UiTheme.Text;
            Invalidate();
        }
    }

    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal int CornerRadius => 9;

    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal Color EffectiveBackgroundColor => Selected ? UiTheme.NavigationSelected
        : _pressed ? UiTheme.Selection : _hovered ? UiTheme.SurfaceRaised : UiTheme.Sidebar;

    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal Color EffectiveForegroundColor => Selected ? UiTheme.NavigationText : UiTheme.Text;

    internal NavigationButton(string text, NavigationGlyph glyph = NavigationGlyph.None)
    {
        _glyph = glyph;
        Text = text;
        AccessibleName = text;
        Dock = DockStyle.Top;
        Height = 48;
        FlatStyle = FlatStyle.Flat;
        FlatAppearance.BorderSize = 0;
        FlatAppearance.MouseOverBackColor = UiTheme.SurfaceRaised;
        FlatAppearance.MouseDownBackColor = UiTheme.Selection;
        BackColor = UiTheme.Sidebar;
        ForeColor = UiTheme.Text;
        Font = UiTheme.CreateFont(11.5F, FontStyle.Bold, GraphicsUnit.Point);
        TextAlign = ContentAlignment.MiddleLeft;
        Padding = new Padding(56, 0, 10, 0);
        Cursor = Cursors.Hand;
        TabStop = true;
        UseVisualStyleBackColor = false;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        e.Graphics.Clear(UiTheme.Sidebar);

        var bounds = new RectangleF(9F, 3F, Math.Max(0, Width - 20F), Math.Max(0, Height - 6F));
        using var path = ThemedButton.CreateRoundedPath(bounds, CornerRadius);
        if (Selected)
        {
            using var shadow = new SolidBrush(Color.FromArgb(18, UiTheme.Accent));
            e.Graphics.TranslateTransform(0, 2);
            e.Graphics.FillPath(shadow, path);
            e.Graphics.TranslateTransform(0, -2);
        }
        using var background = new SolidBrush(EffectiveBackgroundColor);
        e.Graphics.FillPath(background, path);
        TextRenderer.DrawText(
            e.Graphics,
            Text,
            Font,
            new Rectangle(70, 0, Math.Max(0, Width - 82), Height),
            EffectiveForegroundColor,
            TextFormatFlags.Left |
            TextFormatFlags.VerticalCenter |
            TextFormatFlags.SingleLine |
            TextFormatFlags.EndEllipsis);

        DrawGlyph(e.Graphics, _glyph switch
        {
            NavigationGlyph.Connection => Color.FromArgb(0, 167, 183),
            NavigationGlyph.Monitoring => Color.FromArgb(102, 95, 240),
            NavigationGlyph.Network => Color.FromArgb(0, 136, 222),
            NavigationGlyph.Configuration when !Selected => UiTheme.MutedText,
            _ => UiTheme.Accent
        });

        if (Selected)
        {
            using var brush = new SolidBrush(UiTheme.Accent);
            e.Graphics.FillRectangle(brush, 9, 7, 3, Math.Max(0, Height - 14));
        }

    }

    private void DrawGlyph(Graphics graphics, Color color)
    {
        if (_glyph == NavigationGlyph.None) return;
        var icon = _glyph switch
        {
            NavigationGlyph.Inspection => AppIcon.Search,
            NavigationGlyph.Configuration => AppIcon.Settings,
            NavigationGlyph.Connection => AppIcon.Link,
            NavigationGlyph.Network => AppIcon.Network,
            NavigationGlyph.Monitoring => AppIcon.Chart,
            _ => AppIcon.None
        };
        AppIcons.Draw(graphics, icon, new Rectangle(28, 0, 28, Height), color,
            (int)Math.Round(24F * DeviceDpi / 96F));
    }

    protected override void OnMouseEnter(EventArgs e)
    {
        _hovered = true;
        Invalidate();
        base.OnMouseEnter(e);
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        _hovered = false;
        _pressed = false;
        Invalidate();
        base.OnMouseLeave(e);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        _pressed = true;
        Invalidate();
        base.OnMouseDown(e);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        _pressed = false;
        Invalidate();
        base.OnMouseUp(e);
    }
}
