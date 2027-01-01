using DComEasy.Core.Localization;
namespace DComEasy.App;

internal sealed class DialogHeader : Panel
{
    private readonly Button _closeButton;

    internal const int BarHeight = 56;
    private readonly AppIcon _icon;

    internal DialogHeader(string title, AppIcon icon = AppIcon.Information)
    {
        Dock = DockStyle.Fill;
        DoubleBuffered = true;
        ResizeRedraw = true;
        BackColor = UiTheme.Surface;
        Margin = Padding.Empty;
        _icon = icon;
        Height = BarHeight;
        Padding = new Padding(60, 10, 16, 10);
        var label = new Label
        {
            Text = title, Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft,
            Font = UiTheme.SectionTitleFont(), ForeColor = UiTheme.Text,
            Margin = Padding.Empty, AutoEllipsis = true, BackColor = Color.Transparent
        };
        var close = UiBindings.Bind(new ThemedButton
        {
            AccessibleName = UiText.Get("App.DialogHeader.CloseDialog"), Dock = DockStyle.Right, Width = 32,
            Kind = ThemedButtonKind.DialogClose, CornerRadius = 8, ForeColor = UiTheme.MutedText,
            BackColor = UiTheme.Surface, TabStop = false, Margin = Padding.Empty
        }, "AccessibleName", () => UiText.Get("App.DialogHeader.CloseDialog"));
        close.Click += (_, _) => FindForm()?.Close();
        _closeButton = close;
        label.MouseDown += DragHeader;
        MouseDown += DragHeader;
        Controls.Add(label);
        Controls.Add(close);
    }

    internal void FocusCloseButton()
    {
        _closeButton.TabStop = true;
        _closeButton.Focus();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        var (ink, fill) = _icon switch
        {
            AppIcon.Error => (UiTheme.Red, UiTheme.RedSurface),
            AppIcon.Warning => (UiTheme.Amber, UiTheme.AmberSurface),
            _ => (UiTheme.Accent, UiTheme.SurfaceRaised)
        };
        var size = LogicalToDeviceUnits(32);
        var badge = new Rectangle(LogicalToDeviceUnits(20), (Height - size) / 2, size, size);
        e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        using var shape = ThemedButton.CreateRoundedPath(badge, LogicalToDeviceUnits(9));
        using var brush = new SolidBrush(fill);
        e.Graphics.FillPath(brush, shape);
        AppIcons.Draw(e.Graphics, _icon, badge, ink, LogicalToDeviceUnits(20));
        using var divider = new Pen(UiTheme.Border);
        e.Graphics.DrawLine(divider, 0, Height - 1, Width, Height - 1);
    }

    private void DragHeader(object? sender, MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Left && FindForm() is RoundedDialog dialog)
            dialog.DragFromHeader();
    }
}

internal sealed class DialogFooter : TableLayoutPanel
{
    internal const int BarHeight = 68;

    internal DialogFooter(Button primary, Button? secondary = null, Button? auxiliary = null)
    {
        Dock = DockStyle.Bottom;
        Height = BarHeight;
        Margin = Padding.Empty;
        Padding = new Padding(20, 0, 20, 0);
        BackColor = UiTheme.Surface;
        ColumnCount = 3;
        RowCount = 1;
        ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        Add(primary, 2);
        if (secondary is not null) Add(secondary, 1);
        if (auxiliary is not null) Add(auxiliary, 0);

        void Add(Button button, int column)
        {
            button.Anchor = AnchorStyles.Left;
            button.Margin = new Padding(column == 2 ? 10 : 0, 0, 0, 0);
            Controls.Add(button, column, 0);
        }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        using var pen = new Pen(UiTheme.Border);
        e.Graphics.DrawLine(pen, 0, 0, Width, 0);
    }
}
