using System.Drawing.Drawing2D;

namespace DComEasy.App;

internal enum ThemedButtonKind
{
    Secondary,
    Primary,
    DialogPrimary,
    DialogClose,
    Destructive,
    Export,
    Input,
    Refresh,
    Ghost,
    IconAction,
    Command,
    Header
}

internal enum ThemedButtonIcon
{
    None,
    Clear,
    ShowPassword,
    HidePassword,
    Play,
    Document,
    Preview,
    Plus,
    Shield,
    RefreshText,
    Folder,
    Copy,
    Trash,
    Undo,
    ConfigurationTemplate,
    Pause,
    Stop
}

internal sealed class ThemedButton : Button
{
    private bool _hovered;
    private bool _pressed;
    private bool _iconOnly;
    private int _cornerRadius = 8;
    private ThemedButtonKind _kind;
    private ThemedButtonIcon _icon;
    private int _glyphSize = 16;
    private bool _selected;

    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal int CornerRadius
    {
        get => _cornerRadius;
        set
        {
            _cornerRadius = Math.Max(1, value);
            Invalidate();
        }
    }

    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal ThemedButtonKind Kind
    {
        get => _kind;
        set
        {
            _kind = value;
            Invalidate();
        }
    }

    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal bool IconOnly
    {
        get => _iconOnly;
        set
        {
            _iconOnly = value;
            Invalidate();
        }
    }

    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal ThemedButtonIcon Icon
    {
        get => _icon;
        set
        {
            _icon = value;
            Invalidate();
        }
    }

    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal int GlyphSize
    {
        get => _glyphSize;
        set { _glyphSize = Math.Max(1, value); Invalidate(); }
    }

    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal bool Selected
    {
        get => _selected;
        set
        {
            _selected = value;
            Invalidate();
        }
    }

    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal Color EffectiveBackgroundColor => ResolveColors().Background;

    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal Color EffectiveForegroundColor => ResolveColors().Foreground;

    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal Color EffectiveBorderColor => ResolveColors().Border;

    internal ThemedButton()
    {
        SetStyle(
            ControlStyles.AllPaintingInWmPaint |
            ControlStyles.OptimizedDoubleBuffer |
            ControlStyles.ResizeRedraw |
            ControlStyles.UserPaint,
            true);
        FlatStyle = FlatStyle.Flat;
        FlatAppearance.BorderSize = 0;
        UseVisualStyleBackColor = false;
    }

    public override Size GetPreferredSize(Size proposedSize)
    {
        var preferred = base.GetPreferredSize(proposedSize);
        if (IconOnly || Icon == ThemedButtonIcon.None || string.IsNullOrEmpty(Text)) return preferred;

        var textWidth = TextRenderer.MeasureText(
            Text,
            Font,
            Size.Empty,
            TextFormatFlags.SingleLine |
                (Kind == ThemedButtonKind.Header ? TextFormatFlags.NoPadding : TextFormatFlags.Default)).Width;
        var contentWidth = Kind == ThemedButtonKind.Header
            ? textWidth + (int)Math.Round(26F * DeviceDpi / 96F)
            : textWidth + 42;
        return new Size(Math.Max(preferred.Width, contentWidth), preferred.Height);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        if (Width <= 1 || Height <= 1)
        {
            base.OnPaint(e);
            return;
        }

        var colors = ResolveColors();
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        e.Graphics.Clear(Parent?.BackColor ?? UiTheme.Window);

        using Brush background = Enabled && !_hovered && !_pressed
            && Kind is ThemedButtonKind.Primary or ThemedButtonKind.DialogPrimary
            ? new LinearGradientBrush(ClientRectangle, Color.FromArgb(61, 135, 252), UiTheme.Accent, 90F)
            : new SolidBrush(colors.Background);
        using var border = new Pen(colors.Border, 1F);
        if (Kind == ThemedButtonKind.Header)
        {
            e.Graphics.FillRectangle(background, ClientRectangle);
            e.Graphics.DrawRectangle(border, 0, 0, Math.Max(0, Width - 1), Math.Max(0, Height - 1));
        }
        else
        {
            using var path = CreateRoundedPath(
                new RectangleF(0, 0, Math.Max(0, Width - 1F), Math.Max(0, Height - 1F)),
                CornerRadius);
            e.Graphics.FillPath(background, path);
            if (Kind is not (ThemedButtonKind.Refresh or ThemedButtonKind.Ghost or ThemedButtonKind.IconAction))
                e.Graphics.DrawPath(border, path);
        }

        if (Kind == ThemedButtonKind.DialogClose)
        {
            var scale = DeviceDpi / 96F;
            var centerX = (Width - 1) / 2F;
            var centerY = (Height - 1) / 2F;
            var halfSize = 6F * scale;
            using var iconPen = new Pen(colors.Foreground, 2F * scale)
            {
                StartCap = LineCap.Round,
                EndCap = LineCap.Round
            };
            e.Graphics.DrawLine(iconPen, centerX - halfSize, centerY - halfSize,
                centerX + halfSize, centerY + halfSize);
            e.Graphics.DrawLine(iconPen, centerX + halfSize, centerY - halfSize,
                centerX - halfSize, centerY + halfSize);
        }
        else if (Kind == ThemedButtonKind.Refresh)
        {
            var scale = DeviceDpi / 96F * 0.8F;
            var x = (Width - 1) / 2F;
            var y = (Height - 1) / 2F;
            using var pen = new Pen(colors.Foreground, 1.6F * scale)
            {
                StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round
            };
            e.Graphics.DrawArc(pen, x - 7 * scale, y - 7 * scale, 14 * scale, 14 * scale, 180, 135);
            e.Graphics.DrawLine(pen, x + 4.95F * scale, y - 4.95F * scale, x + 7 * scale, y - 3 * scale);
            e.Graphics.DrawLines(pen, new PointF[]
            {
                new(x + 7 * scale, y - 8 * scale), new(x + 7 * scale, y - 3 * scale),
                new(x + 2 * scale, y - 3 * scale)
            });
            e.Graphics.DrawArc(pen, x - 7 * scale, y - 7 * scale, 14 * scale, 14 * scale, 0, 135);
            e.Graphics.DrawLine(pen, x - 4.95F * scale, y + 4.95F * scale, x - 7 * scale, y + 3 * scale);
            e.Graphics.DrawLines(pen, new PointF[]
            {
                new(x - 7 * scale, y + 8 * scale), new(x - 7 * scale, y + 3 * scale),
                new(x - 2 * scale, y + 3 * scale)
            });
        }
        else if (Kind == ThemedButtonKind.Export)
        {
            var scale = DeviceDpi / 96F;
            var x = (Width - 1) / 2F;
            var y = (Height - 1) / 2F;
            using var pen = new Pen(colors.Foreground, 1.8F * scale)
            {
                StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round
            };
            e.Graphics.DrawLine(pen, x, y - 8 * scale, x, y + 3 * scale);
            e.Graphics.DrawLines(pen, new PointF[] { new(x - 4 * scale, y - scale), new(x, y + 3 * scale), new(x + 4 * scale, y - scale) });
            e.Graphics.DrawLines(pen, new PointF[] { new(x - 7 * scale, y + 3 * scale), new(x - 7 * scale, y + 7 * scale),
                new(x + 7 * scale, y + 7 * scale), new(x + 7 * scale, y + 3 * scale) });
        }
        else if (Icon != ThemedButtonIcon.None)
        {
            if (IconOnly) DrawIcon(e.Graphics, colors.Foreground);
            else DrawTextIcon(e.Graphics, colors.Foreground);
        }
        else
        {
            var textBounds = IconOnly
                ? Rectangle.Inflate(ClientRectangle, -2, -2)
                : Rectangle.Inflate(ClientRectangle, -8, -2);
            var textFlags = TextFormatFlags.HorizontalCenter |
                            TextFormatFlags.VerticalCenter |
                            TextFormatFlags.SingleLine |
                            (IconOnly ? TextFormatFlags.NoPadding : TextFormatFlags.EndEllipsis);
            TextRenderer.DrawText(
                e.Graphics,
                Text,
                Font,
                textBounds,
                colors.Foreground,
                textFlags);
        }

        if (Focused && ShowFocusCues)
        {
            ControlPaint.DrawFocusRectangle(
                e.Graphics,
                Rectangle.Inflate(ClientRectangle, -5, -5),
                colors.Foreground,
                colors.Background);
        }
    }

    private void DrawIcon(Graphics graphics, Color color)
    {
        var scale = DeviceDpi / 96F;
        var x = (Width - 1) / 2F;
        var y = (Height - 1) / 2F;
        using var pen = new Pen(color, 1.8F * scale)
        {
            StartCap = LineCap.Round,
            EndCap = LineCap.Round,
            LineJoin = LineJoin.Round
        };
        if (Icon == ThemedButtonIcon.Clear)
        {
            graphics.DrawLine(pen, x - 7 * scale, y - 6 * scale, x + 7 * scale, y - 6 * scale);
            graphics.DrawLine(pen, x - 2 * scale, y - 8 * scale, x + 2 * scale, y - 8 * scale);
            graphics.DrawLines(pen, new PointF[]
            {
                new(x - 5 * scale, y - 4 * scale), new(x - 4 * scale, y + 7 * scale),
                new(x + 4 * scale, y + 7 * scale), new(x + 5 * scale, y - 4 * scale)
            });
            graphics.DrawLine(pen, x - 2 * scale, y - 2 * scale, x - 2 * scale, y + 5 * scale);
            graphics.DrawLine(pen, x + 2 * scale, y - 2 * scale, x + 2 * scale, y + 5 * scale);
            return;
        }

        if (Icon is not (ThemedButtonIcon.ShowPassword or ThemedButtonIcon.HidePassword))
        {
            DrawGlyph(graphics, color, new Rectangle(0, 0, Width, Height));
            return;
        }
        graphics.DrawEllipse(pen, x - 8 * scale, y - 5 * scale, 16 * scale, 10 * scale);
        using var pupil = new SolidBrush(color);
        graphics.FillEllipse(pupil, x - 2 * scale, y - 2 * scale, 4 * scale, 4 * scale);
        if (Icon == ThemedButtonIcon.HidePassword)
            graphics.DrawLine(pen, x - 9 * scale, y + 7 * scale, x + 9 * scale, y - 7 * scale);
    }

    private void DrawTextIcon(Graphics graphics, Color color)
    {
        if (Kind == ThemedButtonKind.Header)
        {
            var textSize = TextRenderer.MeasureText(
                graphics,
                Text,
                Font,
                Size.Empty,
                TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);
            var iconSize = (int)Math.Round(18F * DeviceDpi / 96F);
            var gap = (int)Math.Round(8F * DeviceDpi / 96F);
            var groupWidth = iconSize + gap + textSize.Width;
            var groupLeft = Math.Max(0, (Width - groupWidth) / 2);
            DrawGlyph(graphics, color, new Rectangle(groupLeft, 0, iconSize, Height));
            TextRenderer.DrawText(
                graphics,
                Text,
                Font,
                new Rectangle(groupLeft + iconSize + gap, 0, textSize.Width, Height),
                color,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter |
                TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);
            return;
        }

        var iconBounds = new Rectangle(12, 0, 24, Height);
        DrawGlyph(graphics, color, iconBounds);
        TextRenderer.DrawText(graphics, Text, Font,
            new Rectangle(34, 0, Math.Max(0, Width - 42), Height), color,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter |
            TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis);
    }

    private void DrawGlyph(Graphics graphics, Color color, Rectangle bounds)
    {
        var icon = Icon switch
        {
            ThemedButtonIcon.Play => AppIcon.Play,
            ThemedButtonIcon.Pause => AppIcon.Pause,
            ThemedButtonIcon.Stop => AppIcon.Stop,
            ThemedButtonIcon.Document => AppIcon.Document,
            ThemedButtonIcon.Preview => AppIcon.Preview,
            ThemedButtonIcon.Plus => AppIcon.Plus,
            ThemedButtonIcon.Shield => AppIcon.Shield,
            ThemedButtonIcon.RefreshText => AppIcon.Refresh,
            ThemedButtonIcon.Folder => AppIcon.Folder,
            ThemedButtonIcon.Copy => AppIcon.Copy,
            ThemedButtonIcon.Trash => AppIcon.Trash,
            ThemedButtonIcon.Undo => AppIcon.Undo,
            ThemedButtonIcon.ConfigurationTemplate => AppIcon.ConfigurationTemplate,
            _ => AppIcon.None
        };
        AppIcons.Draw(graphics, icon, bounds, color, (int)Math.Round(GlyphSize * DeviceDpi / 96F));
    }

    protected override void OnEnabledChanged(EventArgs e)
    {
        base.OnEnabledChanged(e);
        Invalidate();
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

    internal static GraphicsPath CreateRoundedPath(RectangleF bounds, int radius)
    {
        var path = new GraphicsPath();
        var diameter = Math.Min(radius * 2F, Math.Min(bounds.Width, bounds.Height));
        if (diameter <= 1F)
        {
            path.AddRectangle(bounds);
            return path;
        }

        var arc = new RectangleF(bounds.Location, new SizeF(diameter, diameter));
        path.AddArc(arc, 180, 90);
        arc.X = bounds.Right - diameter;
        path.AddArc(arc, 270, 90);
        arc.Y = bounds.Bottom - diameter;
        path.AddArc(arc, 0, 90);
        arc.X = bounds.Left;
        path.AddArc(arc, 90, 90);
        path.CloseFigure();
        return path;
    }

    private (Color Background, Color Foreground, Color Border) ResolveColors()
    {
        if (Kind == ThemedButtonKind.Refresh)
        {
            var background = Enabled && _pressed ? UiTheme.Selection
                : Enabled && _hovered ? UiTheme.SecondaryHover : Parent?.BackColor ?? UiTheme.SurfaceRaised;
            return (background, !Enabled ? UiTheme.DisabledButtonText
                : _hovered ? UiTheme.Accent : UiTheme.MutedText, background);
        }
        if (!Enabled)
        {
            return (UiTheme.Disabled, UiTheme.DisabledButtonText,
                Kind == ThemedButtonKind.Input ? UiTheme.Disabled : UiTheme.ButtonBorder);
        }

        return Kind switch
        {
            ThemedButtonKind.DialogClose => (
                _pressed ? UiTheme.Selection : _hovered ? UiTheme.SurfaceRaised : UiTheme.Surface,
                _pressed || _hovered ? UiTheme.Text : UiTheme.MutedText,
                UiTheme.Surface),
            ThemedButtonKind.DialogPrimary or ThemedButtonKind.Primary => (
                _pressed ? UiTheme.PrimaryPressed : _hovered ? UiTheme.PrimaryHover : UiTheme.Accent,
                UiTheme.PrimaryButtonText,
                _pressed ? UiTheme.PrimaryPressed : _hovered ? UiTheme.PrimaryHover : UiTheme.Accent),
            ThemedButtonKind.Destructive => (
                _pressed ? UiTheme.RedDark : _hovered ? UiTheme.DestructiveHover : UiTheme.SurfaceRaised,
                UiTheme.DestructiveButtonText,
                UiTheme.Red),
            ThemedButtonKind.Input => (
                UiTheme.Input,
                _pressed || _hovered ? UiTheme.Text : UiTheme.MutedText,
                UiTheme.Input),
            ThemedButtonKind.Header => (
                Selected ? UiTheme.Selection
                    : _pressed ? UiTheme.Selection
                    : _hovered ? UiTheme.SecondaryHover
                    : UiTheme.Surface,
                Selected ? UiTheme.Accent : UiTheme.Text,
                UiTheme.Border),
            ThemedButtonKind.Ghost => (
                _pressed ? UiTheme.Selection : _hovered ? UiTheme.SecondaryHover : Parent?.BackColor ?? UiTheme.SurfaceRaised,
                _pressed || _hovered ? UiTheme.Accent : UiTheme.MutedText,
                Parent?.BackColor ?? UiTheme.SurfaceRaised),
            ThemedButtonKind.IconAction => (
                _pressed ? UiTheme.Selection : _hovered ? UiTheme.NavigationSelected : Parent?.BackColor ?? UiTheme.Surface,
                UiTheme.Accent,
                Parent?.BackColor ?? UiTheme.Surface),
        ThemedButtonKind.Command => (
            _pressed ? UiTheme.Selection : _hovered ? UiTheme.SecondaryHover : UiTheme.Surface,
            ForeColor, UiTheme.Border),
            _ => (
                _pressed ? UiTheme.Selection : _hovered ? UiTheme.SecondaryHover : UiTheme.Surface,
                UiTheme.Text,
                UiTheme.ButtonBorder)
        };
    }
}
