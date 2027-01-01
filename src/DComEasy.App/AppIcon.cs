using System.Drawing.Drawing2D;

namespace DComEasy.App;

// Application-owned semantic icon names. Every icon below is drawn from vector
// geometry compiled into DComEasy.exe, so rendering never depends on an
// installed font or a loose image file.
internal enum AppIcon
{
    None,
    Search,
    Wrench,
    Settings,
    Link,
    Network,
    Shield,
    Globe,
    Play,
    Document,
    Preview,
    Plus,
    Refresh,
    Undo,
    Trash,
    User,
    Users,
    Server,
    Computer,
    Calendar,
    Clock,
    Key,
    Chart,
    Check,
    Warning,
    Error,
    Information,
    Question,
    Unset,
    List,
    Folder,
    ChevronDown,
    ChevronUp,
    ChevronRight,
    Table,
    Copy,
    Clipboard,
    Database,
    ConfigurationTemplate,
    Import,
    Export,
    Stop,
    Pause
}

internal static class AppIcons
{
    internal static void Draw(Graphics graphics, AppIcon icon, Rectangle bounds, Color color, int size = 0)
    {
        if (icon == AppIcon.None || bounds.Width <= 0 || bounds.Height <= 0) return;
        var iconSize = size > 0 ? size : Math.Max(1, Math.Min(bounds.Width, bounds.Height));
        var scale = iconSize / 24F;
        var left = bounds.Left + (bounds.Width - iconSize) / 2F;
        var top = bounds.Top + (bounds.Height - iconSize) / 2F;
        var state = graphics.Save();
        graphics.SmoothingMode = SmoothingMode.AntiAlias;
        graphics.TranslateTransform(left, top);
        graphics.ScaleTransform(scale, scale);
        using var pen = new Pen(color, 2.4F)
        {
            StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round
        };
        using var brush = new SolidBrush(color);

        switch (icon)
        {
            case AppIcon.Check: DrawStatus(graphics, brush, "check"); break;
            case AppIcon.Warning: DrawStatus(graphics, brush, "alert"); break;
            case AppIcon.Error: DrawStatus(graphics, brush, "alert"); break;
            case AppIcon.Information: DrawStatus(graphics, brush, "info"); break;
            case AppIcon.Unset: DrawStatus(graphics, brush, "minus"); break;
            case AppIcon.Question:
                graphics.DrawEllipse(pen, 2, 2, 20, 20);
                DrawQuestion(graphics, pen, brush);
                break;
            case AppIcon.Search:
                graphics.DrawEllipse(pen, 3, 3, 12, 12);
                graphics.DrawLine(pen, 13.5F, 13.5F, 21, 21);
                break;
            case AppIcon.Wrench:
                using (var path = new GraphicsPath())
                {
                    path.AddBezier(10, 10, 8, 5, 13, 1, 17, 2);
                    path.AddLines([new Point(17, 2), new(14, 6), new(18, 10), new(22, 7)]);
                    path.AddBezier(22, 7, 23, 12, 18, 16, 14, 14);
                    path.AddLine(14, 14, 7, 21);
                    path.AddBezier(7, 21, 4, 24, 0, 20, 3, 17);
                    path.CloseFigure();
                    graphics.DrawPath(pen, path);
                }
                break;
            case AppIcon.Settings: DrawGear(graphics, pen); break;
            case AppIcon.Link: DrawLink(graphics, pen); break;
            case AppIcon.Network: DrawNetwork(graphics, pen); break;
            case AppIcon.Shield: DrawShield(graphics, pen); break;
            case AppIcon.Globe: DrawGlobe(graphics, pen); break;
            case AppIcon.Play:
                graphics.FillPolygon(brush, [new PointF(8, 5), new PointF(19, 12), new PointF(8, 19)]);
                break;
            case AppIcon.Stop:
                graphics.FillRectangle(brush, 6, 6, 12, 12);
                break;
            case AppIcon.Pause:
                graphics.FillRectangle(brush, 6, 5, 4, 14);
                graphics.FillRectangle(brush, 14, 5, 4, 14);
                break;
            case AppIcon.Document: DrawDocument(graphics, pen); break;
            case AppIcon.Preview: DrawEye(graphics, pen, brush); break;
            case AppIcon.Plus:
                graphics.DrawLine(pen, 12, 4, 12, 20); graphics.DrawLine(pen, 4, 12, 20, 12); break;
            case AppIcon.Refresh: DrawRefresh(graphics, pen); break;
            case AppIcon.Trash: DrawTrash(graphics, pen); break;
            case AppIcon.User: DrawUser(graphics, pen); break;
            case AppIcon.Users: DrawUsers(graphics, pen); break;
            case AppIcon.Server: DrawServer(graphics, pen); break;
            case AppIcon.Computer: DrawComputer(graphics, pen); break;
            case AppIcon.Calendar: DrawCalendar(graphics, pen); break;
            case AppIcon.Clock: DrawClock(graphics, pen); break;
            case AppIcon.Key: DrawKey(graphics, pen); break;
            case AppIcon.Chart: DrawChart(graphics, pen); break;
            case AppIcon.List: DrawList(graphics, pen); break;
            case AppIcon.Folder: DrawFolder(graphics, pen); break;
            case AppIcon.ChevronDown: DrawChevron(graphics, pen, false, false); break;
            case AppIcon.ChevronUp: DrawChevron(graphics, pen, false, true); break;
            case AppIcon.ChevronRight: DrawChevron(graphics, pen, true, false); break;
            case AppIcon.Table: DrawTable(graphics, pen); break;
            case AppIcon.Undo:
                graphics.DrawLines(pen, [new Point(9, 4), new Point(3, 10), new Point(9, 16)]);
                graphics.DrawLine(pen, 3, 10, 15, 10);
                graphics.DrawArc(pen, 10, 10, 10, 10, -90, 180);
                graphics.DrawLine(pen, 15, 20, 11, 20);
                break;
            case AppIcon.Copy: DrawCopy(graphics, pen); break;
            case AppIcon.Clipboard: DrawClipboard(graphics, pen); break;
            case AppIcon.Database: DrawDatabase(graphics, pen); break;
            case AppIcon.ConfigurationTemplate: DrawConfigurationTemplate(graphics, pen); break;
            case AppIcon.Import:
            case AppIcon.Export:
                graphics.DrawLines(pen, [new PointF(3, 15), new PointF(3, 20), new PointF(21, 20), new PointF(21, 15)]);
                graphics.DrawLine(pen, 12, 3, 12, 15);
                var tip = icon == AppIcon.Import ? 15 : 3;
                graphics.DrawLines(pen, [new PointF(7, 9), new PointF(12, tip), new PointF(17, 9)]);
                break;
        }
        graphics.Restore(state);
    }

    private static void DrawStatus(Graphics g, Brush color, string symbol)
    {
        g.FillEllipse(color, 2, 2, 20, 20);
        using var white = new Pen(Color.White, 2F) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
        using var whiteBrush = new SolidBrush(Color.White);
        if (symbol == "check") g.DrawLines(white, [new PointF(7, 12), new PointF(10.5F, 15.5F), new PointF(17.5F, 8.5F)]);
        else if (symbol == "minus") g.DrawLine(white, 7, 12, 17, 12);
        else if (symbol == "info")
        {
            g.FillEllipse(whiteBrush, 11, 6, 2, 2); g.DrawLine(white, 12, 11, 12, 17);
        }
        else
        {
            g.DrawLine(white, 12, 6.5F, 12, 14); g.FillEllipse(whiteBrush, 11, 17, 2, 2);
        }
    }

    private static void DrawQuestion(Graphics g, Pen pen, Brush brush)
    {
        using var path = new GraphicsPath();
        path.AddBezier(8, 8.5F, 8.5F, 5.25F, 15.5F, 5.25F, 16, 8.75F);
        path.AddBezier(16, 8.75F, 16, 11.75F, 12, 12, 12, 14.75F);
        g.DrawPath(pen, path);
        g.FillEllipse(brush, 11, 17.25F, 2, 2);
    }

    private static void DrawGear(Graphics g, Pen pen)
    {
        var outline = new PointF[32];
        for (var i = 0; i < outline.Length; i++)
        {
            var angle = (float)((i - .5) * Math.PI / 16);
            var radius = i % 4 < 2 ? 9F : 7F;
            outline[i] = new PointF(12 + MathF.Cos(angle) * radius, 12 + MathF.Sin(angle) * radius);
        }
        g.DrawPolygon(pen, outline);
        g.DrawEllipse(pen, 8.5F, 8.5F, 7, 7);
    }

    private static void DrawLink(Graphics g, Pen pen)
    {
        using var a = new GraphicsPath();
        a.AddBezier(9, 15, 6, 18, 3, 15, 5, 12); a.AddLine(5, 12, 9, 8); a.AddBezier(9, 8, 11, 6, 14, 8, 14, 10);
        using var b = new GraphicsPath();
        b.AddBezier(10, 14, 10, 16, 13, 18, 15, 16); b.AddLine(15, 16, 19, 12); b.AddBezier(19, 12, 21, 9, 18, 6, 15, 9);
        g.DrawPath(pen, a); g.DrawPath(pen, b); g.DrawLine(pen, 9, 15, 15, 9);
    }

    private static void DrawNetwork(Graphics g, Pen pen)
    {
        g.DrawRectangle(pen, 9, 3, 6, 5); g.DrawRectangle(pen, 3, 16, 6, 5); g.DrawRectangle(pen, 15, 16, 6, 5);
        g.DrawLine(pen, 12, 8, 12, 12); g.DrawLine(pen, 6, 12, 18, 12); g.DrawLine(pen, 6, 12, 6, 16); g.DrawLine(pen, 18, 12, 18, 16);
    }

    private static void DrawShield(Graphics g, Pen pen)
    {
        using var p = new GraphicsPath();
        p.AddLines([new PointF(12, 2.5F), new PointF(20, 6), new PointF(19, 14), new PointF(16, 19), new PointF(12, 22), new PointF(8, 19), new PointF(5, 14), new PointF(4, 6), new PointF(12, 2.5F)]);
        g.DrawPath(pen, p);
    }

    private static void DrawGlobe(Graphics g, Pen pen)
    {
        g.DrawEllipse(pen, 2.5F, 2.5F, 19, 19); g.DrawEllipse(pen, 7.5F, 2.5F, 9, 19);
        g.DrawLine(pen, 3, 9, 21, 9); g.DrawLine(pen, 3, 15, 21, 15);
    }

    private static void DrawDocument(Graphics g, Pen pen)
    {
        using var p = new GraphicsPath();
        p.AddLines([new PointF(6, 2.5F), new PointF(14, 2.5F), new PointF(19, 7.5F), new PointF(19, 21.5F), new PointF(6, 21.5F), new PointF(6, 2.5F)]);
        p.StartFigure(); p.AddLines([new PointF(14, 2.5F), new PointF(14, 8), new PointF(19, 8)]); g.DrawPath(pen, p);
        g.DrawLine(pen, 9, 12, 16, 12); g.DrawLine(pen, 9, 16, 16, 16);
    }

    private static void DrawConfigurationTemplate(Graphics g, Pen pen)
    {
        using var document = new GraphicsPath();
        document.AddLines([
            new PointF(4, 2.5F), new PointF(12.5F, 2.5F),
            new PointF(17, 7), new PointF(17, 12.5F),
            new PointF(4, 12.5F), new PointF(4, 2.5F)]);
        document.StartFigure();
        document.AddLines([
            new PointF(12.5F, 2.5F), new PointF(12.5F, 7), new PointF(17, 7)]);
        g.DrawPath(pen, document);
        g.DrawLine(pen, 7, 8.5F, 11.5F, 8.5F);

        g.DrawEllipse(pen, 13, 13, 7, 7);
        g.DrawEllipse(pen, 15.4F, 15.4F, 2.2F, 2.2F);
        for (var index = 0; index < 8; index++)
        {
            var angle = (float)(index * Math.PI / 4);
            g.DrawLine(
                pen,
                16.5F + MathF.Cos(angle) * 4F,
                16.5F + MathF.Sin(angle) * 4F,
                16.5F + MathF.Cos(angle) * 5.5F,
                16.5F + MathF.Sin(angle) * 5.5F);
        }
    }

    private static void DrawEye(Graphics g, Pen pen, Brush brush)
    {
        using var p = new GraphicsPath(); p.AddBezier(2, 12, 6, 5, 18, 5, 22, 12); p.AddBezier(22, 12, 18, 19, 6, 19, 2, 12); g.DrawPath(pen, p); g.FillEllipse(brush, 9, 9, 6, 6);
    }

    private static void DrawRefresh(Graphics g, Pen pen)
    {
        // Keep a short opening at the upper right, with the arrow joined to
        // the circular stroke like a browser's Reload icon.
        g.DrawArc(pen, 3, 3, 18, 18, 0, 318);
        g.DrawLine(pen, 18.02F, 5.31F, 21, 7);
        g.DrawLine(pen, 21, 3, 21, 7);
        g.DrawLine(pen, 17, 7, 21, 7);
    }

    private static void DrawTrash(Graphics g, Pen pen)
    {
        g.DrawLine(pen, 4, 6, 20, 6); g.DrawLine(pen, 9, 3, 15, 3); g.DrawRectangle(pen, 6, 6, 12, 15); g.DrawLine(pen, 10, 10, 10, 17); g.DrawLine(pen, 14, 10, 14, 17);
    }

    private static void DrawUser(Graphics g, Pen pen)
    {
        g.DrawEllipse(pen, 8, 3, 8, 8); g.DrawArc(pen, 4, 12, 16, 10, 180, 180);
    }

    private static void DrawUsers(Graphics g, Pen pen)
    {
        g.DrawEllipse(pen, 8.5F, 3, 7, 7); g.DrawArc(pen, 5, 11, 14, 10, 180, 180);
        g.DrawArc(pen, 2, 6, 6, 6, 90, 180); g.DrawArc(pen, 16, 6, 6, 6, 270, 180); g.DrawArc(pen, 1, 13, 7, 7, 180, 120); g.DrawArc(pen, 16, 13, 7, 7, 240, 120);
    }

    private static void DrawServer(Graphics g, Pen pen)
    {
        g.DrawRectangle(pen, 4, 3, 16, 8); g.DrawRectangle(pen, 4, 13, 16, 8); g.DrawEllipse(pen, 7, 6, 1.5F, 1.5F); g.DrawEllipse(pen, 7, 16, 1.5F, 1.5F); g.DrawLine(pen, 11, 7, 17, 7); g.DrawLine(pen, 11, 17, 17, 17);
    }

    private static void DrawComputer(Graphics g, Pen pen)
    {
        g.DrawRectangle(pen, 2.5F, 3.5F, 19, 13); g.DrawLine(pen, 9, 21, 15, 21); g.DrawLine(pen, 12, 16.5F, 12, 21);
    }

    private static void DrawCalendar(Graphics g, Pen pen)
    {
        g.DrawRectangle(pen, 3, 5, 18, 16); g.DrawLine(pen, 3, 9, 21, 9); g.DrawLine(pen, 8, 2.5F, 8, 7); g.DrawLine(pen, 16, 2.5F, 16, 7);
    }

    private static void DrawClock(Graphics g, Pen pen)
    {
        g.DrawEllipse(pen, 2.5F, 2.5F, 19, 19); g.DrawLine(pen, 12, 6, 12, 12); g.DrawLine(pen, 12, 12, 16, 14);
    }

    private static void DrawKey(Graphics g, Pen pen)
    {
        g.DrawEllipse(pen, 3, 3, 9, 9); g.DrawLine(pen, 10, 10, 21, 21); g.DrawLine(pen, 16, 16, 19, 13); g.DrawLine(pen, 19, 19, 21, 17);
    }

    private static void DrawChart(Graphics g, Pen pen)
    {
        g.DrawLine(pen, 3, 21, 21, 21); g.DrawRectangle(pen, 5, 12, 3.5F, 7); g.DrawRectangle(pen, 10.5F, 7, 3.5F, 12); g.DrawRectangle(pen, 16, 3, 3.5F, 16);
    }

    private static void DrawList(Graphics g, Pen pen)
    {
        for (var y = 6; y <= 18; y += 6) { g.DrawEllipse(pen, 3, y - 1, 2, 2); g.DrawLine(pen, 8, y, 21, y); }
    }

    private static void DrawFolder(Graphics g, Pen pen)
    {
        using var p = new GraphicsPath(); p.AddLines([new PointF(2.5F, 6), new PointF(9, 6), new PointF(11, 9), new PointF(21.5F, 9), new PointF(21.5F, 20), new PointF(2.5F, 20), new PointF(2.5F, 6)]); g.DrawPath(pen, p);
    }

    private static void DrawChevron(Graphics g, Pen pen, bool right, bool up)
    {
        if (right) g.DrawLines(pen, [new PointF(9, 5), new PointF(16, 12), new PointF(9, 19)]);
        else if (up) g.DrawLines(pen, [new PointF(5, 15), new PointF(12, 8), new PointF(19, 15)]);
        else g.DrawLines(pen, [new PointF(5, 9), new PointF(12, 16), new PointF(19, 9)]);
    }

    private static void DrawTable(Graphics g, Pen pen)
    {
        g.DrawRectangle(pen, 3, 3, 7, 7);
        g.DrawRectangle(pen, 14, 3, 7, 7);
        g.DrawRectangle(pen, 3, 14, 7, 7);
        g.DrawRectangle(pen, 14, 14, 7, 7);
    }

    private static void DrawClipboard(Graphics g, Pen pen)
    {
        g.DrawRectangle(pen, 4, 4, 16, 18); g.DrawRectangle(pen, 8, 2, 8, 5); g.DrawLine(pen, 8, 11, 16, 11); g.DrawLine(pen, 8, 15, 16, 15); g.DrawLine(pen, 8, 19, 14, 19);
    }

    private static void DrawCopy(Graphics g, Pen pen)
    {
        g.DrawRectangle(pen, 7, 3, 13, 15);
        g.DrawRectangle(pen, 4, 6, 13, 15);
    }

    private static void DrawDatabase(Graphics g, Pen pen)
    {
        g.DrawEllipse(pen, 3, 3, 18, 6); g.DrawArc(pen, 3, 8, 18, 6, 0, 180); g.DrawArc(pen, 3, 13, 18, 6, 0, 180); g.DrawArc(pen, 3, 16, 18, 6, 0, 180); g.DrawLine(pen, 3, 6, 3, 19); g.DrawLine(pen, 21, 6, 21, 19);
    }
}

internal sealed class AppIconControl : Control
{
    private AppIcon _icon;
    private int _iconSize;

    [System.ComponentModel.DesignerSerializationVisibility(
        System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal AppIcon Icon
    {
        get => _icon;
        set { _icon = value; Invalidate(); }
    }

    [System.ComponentModel.DesignerSerializationVisibility(
        System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal int IconSize
    {
        get => _iconSize;
        set { _iconSize = Math.Max(0, value); Invalidate(); }
    }

    internal AppIconControl(AppIcon icon, Color color, int iconSize = 0)
    {
        SetStyle(ControlStyles.SupportsTransparentBackColor | ControlStyles.UserPaint |
                 ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
        _icon = icon;
        _iconSize = iconSize;
        ForeColor = color;
        BackColor = Color.Transparent;
        Margin = Padding.Empty;
    }

    protected override void OnForeColorChanged(EventArgs e)
    {
        base.OnForeColorChanged(e);
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        var size = IconSize <= 0 ? 0 : (int)Math.Round(IconSize * DeviceDpi / 96F);
        AppIcons.Draw(e.Graphics, Icon, ClientRectangle, ForeColor, size);
    }
}
