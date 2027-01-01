using DComEasy.Core.Localization;
using DComEasy.Core.Network;

namespace DComEasy.App;

internal sealed class FirewallPortRow : TableLayoutPanel
{
    internal readonly TextBox Source = new();
    internal readonly TextBox Port = new();
    internal readonly ComboBox? Protocol;
    internal readonly ThemedButton Remove;
    internal readonly InboundRule? Saved;
    internal readonly string LocalIp;
    internal readonly bool IsOpc;
    internal bool Removing;
    private readonly Label _status;
    private readonly AppIconControl _stateIcon;

    internal FirewallPortRow(string localIp, bool opc, InboundRule? saved = null)
    {
        LocalIp = localIp;
        IsOpc = opc;
        Saved = saved;
        Name = "FirewallPortRow";
        BackColor = UiTheme.Surface;
        Margin = Padding.Empty;
        Height = 44;
        SetColumns(this);
        UiTheme.StyleTextBox(Source);
        UiTheme.StyleTextBox(Port);
        Source.Text = saved?.Source ?? "";
        Port.Text = saved?.Ports ?? "";
        UiBindings.Bind(Source, "AccessibleName", () => UiText.Get("App.Firewall.Source"));
        UiBindings.Bind(Source, "PlaceholderText", () => UiText.Get("App.Firewall.SourceHint"));
        UiBindings.Bind(Port, "PlaceholderText", () => UiText.Get("App.Firewall.PortHint"));
        UiBindings.Bind(Port, "AccessibleName", () => UiText.Get("App.Network.Port"));
        Controls.Add(new CompactPortInput(Source), 0, 0);
        if (opc)
        {
            var tcp = new Label { Text = "TCP", TextAlign = ContentAlignment.MiddleLeft, Font = UiTheme.BodyFont(),
                ForeColor = UiTheme.Text, Padding = HeaderInset, Dock = DockStyle.Fill, Margin = new Padding(0, 0, 0, 1) };
            Controls.Add(tcp, 1, 0);
            UiBindings.Bind(Port, "Text", () => UiText.Get("App.Firewall.Dynamic"));
            Port.Anchor = AnchorStyles.Left | AnchorStyles.Right;
            Port.Margin = new Padding(CompactPortInput.TextLeft, 0, 4, 0);
            Port.BackColor = UiTheme.Surface;
            Controls.Add(Port, 2, 0);
        }
        else
        {
            Protocol = new ThemedComboBox { Font = UiTheme.BodyFont(), ContentInset = 2 };
            Protocol.Items.AddRange(["TCP", "UDP"]);
            Protocol.SelectedIndex = saved?.Protocol == PortProtocol.Udp ? 1 : 0;
            UiBindings.Bind(Protocol, "AccessibleName", () => UiText.Get("App.Network.Protocol"));
            Controls.Add(new CompactPortInput(Protocol), 1, 0);
            Controls.Add(new CompactPortInput(Port), 2, 0);
        }
        var state = new FlowLayoutPanel
        {
            AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Margin = Padding.Empty,
            WrapContents = false, Anchor = AnchorStyles.None
        };
        _stateIcon = new AppIconControl(AppIcon.Check, UiTheme.Success, 14)
            { Size = new Size(18, 24), Anchor = AnchorStyles.None };
        _status = new Label { Name = "RuleStatus", Font = UiTheme.BodyFont(), AutoSize = true,
            Anchor = AnchorStyles.None, Margin = Padding.Empty };
        state.Controls.AddRange([_stateIcon, _status]);
        Controls.Add(state, 3, 0);
        Remove = new ThemedButton { Name = "FirewallRowAction" };
        UiTheme.StyleButton(Remove);
        Remove.AutoSize = false;
        Remove.Anchor = AnchorStyles.None;
        Remove.MinimumSize = Size.Empty;
        Remove.Size = new Size(140, UiTheme.InputHeight);
        Remove.Margin = Remove.Padding = Padding.Empty;
        Remove.Font = UiTheme.BodyFont();
        Controls.Add(Remove, 4, 0);
        UiBindings.BindAction(this, "FirewallState", RefreshState);
        SetBusy(false);
        DoubleBuffered = true;
    }

    internal void RefreshState()
    {
        var adding = Saved is null;
        _status.Text = UiText.Get(adding ? "App.Firewall.Adding" : Removing ? "App.Firewall.Removing" : "App.Firewall.Saved");
        _status.ForeColor = _stateIcon.ForeColor = adding ? UiTheme.Amber : Removing ? UiTheme.Red : UiTheme.Success;
        _stateIcon.Icon = adding ? AppIcon.Plus : Removing ? AppIcon.Unset : AppIcon.Check;
        Remove.Text = UiText.Get(adding ? "App.Firewall.CancelAdd" : Removing ? "App.Firewall.CancelRemove" : "App.Firewall.Remove");
        Remove.Icon = adding || Removing ? ThemedButtonIcon.Undo : ThemedButtonIcon.Trash;
    }

    internal InboundRule Draft() => new(LocalIp, Source.Text, Protocol?.SelectedIndex == 1 ? PortProtocol.Udp : PortProtocol.Tcp,
        IsOpc ? null : Port.Text);

    // WinForms labels add a four-pixel glyph margin that borderless edits do not.
    internal static Padding HeaderInset => new(CompactPortInput.TextLeft - 4, 0, 0, 0);

    internal static void SetColumns(TableLayoutPanel panel)
    {
        panel.ColumnCount = 5;
        panel.RowCount = 1;
        panel.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        panel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 56));
        panel.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 112));
        panel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 44));
        panel.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 142));
        panel.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 156));
    }

    internal void SetBusy(bool busy)
    {
        Source.ReadOnly = busy || Saved is not null;
        Port.ReadOnly = Source.ReadOnly || IsOpc;
        Source.TabStop = !Source.ReadOnly;
        Port.TabStop = !Port.ReadOnly;
        if (Protocol is not null) Protocol.Enabled = !Source.ReadOnly;
        Remove.Enabled = !busy;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        using var pen = new Pen(UiTheme.GridLine);
        e.Graphics.DrawLine(pen, 0, Height - 1, Width, Height - 1);
    }
}

/// <summary>A compact rounded input centered within a firewall row.</summary>
internal sealed class CompactPortInput : Panel
{
    internal const int TextLeft = 16;
    private readonly Control _input;

    internal CompactPortInput(Control input)
    {
        _input = input;
        Anchor = AnchorStyles.Left | AnchorStyles.Right;
        Height = UiTheme.InputHeight;
        Margin = new Padding(8, 0, 8, 0);
        BackColor = UiTheme.Input;
        DoubleBuffered = true;
        input.Margin = Padding.Empty;
        input.Anchor = AnchorStyles.Left | AnchorStyles.Right;
        Controls.Add(input);
        input.Enter += (_, _) => Invalidate();
        input.Leave += (_, _) => Invalidate();
    }

    protected override void OnLayout(LayoutEventArgs e)
    {
        base.OnLayout(e);
        if (_input is null) return;
        // ThemedComboBox draws its own text inset and arrow inside the shell.
        var inset = LogicalToDeviceUnits(8) - (_input is ThemedComboBox combo ? combo.ContentInset : 0);
        _input.SetBounds(inset, Math.Max(0, (ClientSize.Height - _input.Height) / 2),
            Math.Max(0, ClientSize.Width - inset * 2), _input.Height);
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        e.Graphics.Clear(Parent?.BackColor ?? UiTheme.Surface);
        e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        using var path = ThemedButton.CreateRoundedPath(
            new Rectangle(0, 0, Math.Max(0, Width - 1), Math.Max(0, Height - 1)), 6 * DeviceDpi / 96);
        using var fill = new SolidBrush(UiTheme.Input);
        using var pen = new Pen(ContainsFocus ? UiTheme.Accent : UiTheme.BorderStrong, ContainsFocus ? 2 : 1);
        e.Graphics.FillPath(fill, path);
        e.Graphics.DrawPath(pen, path);
    }
}
