using DComEasy.Core.Localization;

namespace DComEasy.App;

public partial class MainForm
{
    private const int FirewallRowHeight = 44;
    private const int FirewallChromeHeight = 40 + 6 + 40 + 24 + 24 + 22;
    private readonly ThemedTabControl _firewallTabs = new();
    private readonly ThemedComboBox _firewallAddress = new() { ContentInset = 2 };
    private Label _firewallCount = null!;
    private Label _firewallChanges = null!;
    private Label _firewallEmpty = null!;
    private bool OpcRules => _firewallTabs.SelectedIndex != 1;

    private Control BuildFirewallCard()
    {
        var frame = new TableLayoutPanel { BackColor = UiTheme.Surface, Margin = Padding.Empty,
            Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 2 };
        frame.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        frame.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 376));
        frame.RowStyles.Add(new RowStyle(SizeType.Absolute, 40));
        frame.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        var card = Section(() => UiText.Get("App.Network.LocalPortRule"), frame);
        card.Padding = new Padding(16, 40, 16, 6);
        var title = card.Controls.OfType<Label>().Single();
        var shield = card.Controls.OfType<AppIconControl>().Single();
        title.Top = (40 - title.Height) / 2;
        shield.Top = (40 - shield.Height) / 2;

        _firewallTabs.Name = "FirewallTabs";
        _firewallTabs.Dock = DockStyle.Fill;
        _firewallTabs.DrawMode = TabDrawMode.OwnerDrawFixed;
        _firewallTabs.SizeMode = TabSizeMode.Fixed;
        _firewallTabs.ItemSize = new Size(148, 36);
        _firewallTabs.Margin = Padding.Empty;
        _firewallTabs.Font = UiTheme.BodyFont();
        _firewallTabs.TabPages.Add(Page(() => UiText.Get("App.Firewall.Clients")));
        _firewallTabs.TabPages.Add(Page(() => UiText.Get("App.Firewall.Custom")));
        foreach (TabPage tab in _firewallTabs.TabPages) tab.BackColor = UiTheme.Surface;
        _firewallTabs.DrawItem += (_, e) =>
        {
            var selected = e.Index == _firewallTabs.SelectedIndex;
            var bounds = _firewallTabs.GetTabRect(e.Index);
            var color = selected ? UiTheme.NavigationText : UiTheme.MutedText;
            var icon = e.Index == 0 ? AppIcon.Users : AppIcon.Network;
            var text = _firewallTabs.TabPages[e.Index].Text;
            var font = _firewallTabs.Font;
            var size = LogicalToDeviceUnits(16);
            var gap = LogicalToDeviceUnits(8);
            var left = bounds.X + Math.Max(0, (bounds.Width - size - gap - TextRenderer.MeasureText(text, font).Width) / 2);
            AppIcons.Draw(e.Graphics, icon, new Rectangle(left, bounds.Y, size, bounds.Height), color, size);
            TextRenderer.DrawText(e.Graphics, text, font, Rectangle.FromLTRB(left + size + gap, bounds.Top, bounds.Right, bounds.Bottom),
                color, TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
            if (!selected) return;
            using var brush = new SolidBrush(UiTheme.Accent);
            e.Graphics.FillRectangle(brush, bounds.X + gap, bounds.Bottom - 3, bounds.Width - 2 * gap, 3);
        };
        frame.Controls.Add(_firewallTabs, 0, 0);

        var addressBar = new TableLayoutPanel
        {
            Name = "FirewallAddressBar", BackColor = UiTheme.Surface, Margin = Padding.Empty,
            ColumnCount = 3, RowCount = 1, Size = new Size(273, 36)
        };
        addressBar.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 24));
        addressBar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        addressBar.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 178));
        addressBar.Controls.Add(new AppIconControl(AppIcon.Computer, UiTheme.MutedText, 16) { Dock = DockStyle.Fill }, 0, 0);
        addressBar.Controls.Add(NetworkLabel("App.Firewall.Local"), 1, 0);
        UiBindings.Bind(_firewallAddress, "AccessibleName", () => UiText.Get("App.Firewall.Local"));
        addressBar.Controls.Add(new CompactPortInput(_firewallAddress) { Margin = Padding.Empty }, 2, 0);
        card.Controls.Add(addressBar);
        card.Layout += (_, _) => addressBar.Location = new Point(card.ClientSize.Width - card.Padding.Right - addressBar.Width,
            (card.Padding.Top - addressBar.Height) / 2);

        FirewallAddButton = ActionButton(() => UiText.Get("App.Firewall.Add"));
        FirewallAddButton.Name = "FirewallAddButton";
        ((ThemedButton)FirewallAddButton).Icon = ThemedButtonIcon.Plus;
        FirewallAddButton.Click += (_, _) => AddFirewallDraft();
        FirewallOpenButton = ActionButton(() => UiText.Get("App.Firewall.Save"), primary: true);
        ((ThemedButton)FirewallOpenButton).Icon = ThemedButtonIcon.Shield;
        FirewallOpenButton.Click += async (_, _) => await RunAsync(SaveFirewallChangesAsync);
        var actions = new Panel { Size = new Size(376, 36), Margin = Padding.Empty, BackColor = UiTheme.Surface };
        foreach (var button in new[] { FirewallAddButton, FirewallOpenButton })
        {
            button.AutoSize = false;
            button.Size = new Size(184, 36);
            button.Left = button == FirewallOpenButton ? 192 : 0;
            actions.Controls.Add(button);
        }
        frame.Controls.Add(actions, 1, 0);

        _networkLayout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, BackColor = UiTheme.Surface, Margin = Padding.Empty, ColumnCount = 1, RowCount = 4
        };
        _networkLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        _networkLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 24));
        _networkLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 24));
        _networkLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        _networkLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 22));
        var hint = NetworkLabel("App.Firewall.OpcHint");
        UiBindings.Forget(hint, "Text");
        var examples = UiBindings.Bind(new LinkLabel
        {
            Name = "FirewallExamples", AutoSize = true, Anchor = AnchorStyles.Right, Margin = Padding.Empty,
            Font = UiTheme.BodyFont(), LinkColor = UiTheme.Accent, ActiveLinkColor = UiTheme.PrimaryPressed,
            LinkBehavior = LinkBehavior.NeverUnderline
        }, "Text", () => UiText.Get("App.Firewall.Examples"));
        examples.LinkClicked += (_, _) => SelectableMessageDialog.Show(this,
            UiText.Get("App.Firewall.Sources") + (OpcRules ? "" : Environment.NewLine + UiText.Get("App.Firewall.Ports")),
            examples.Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
        _networkLayout.Controls.Add(FirewallLine(hint, examples), 0, 0);
        var columns = new TableLayoutPanel
        {
            Name = "FirewallHeaders", Dock = DockStyle.Fill, BackColor = UiTheme.SurfaceRaised,
            Margin = new Padding(0, 0, SystemInformation.VerticalScrollBarWidth + 2, 0)
        };
        FirewallPortRow.SetColumns(columns);
        var keys = new[] { "App.Firewall.Source", "App.Network.Protocol", "App.Firewall.LocalPort", "App.Firewall.State", "App.Network.Operation" };
        for (var i = 0; i < keys.Length; i++)
        {
            var header = NetworkLabel(keys[i]);
            if (i == 2) UiBindings.Forget(header, "Text");
            if (i < 3) header.Padding = FirewallPortRow.HeaderInset;
            else header.TextAlign = ContentAlignment.MiddleCenter;
            columns.Controls.Add(header, i, 0);
        }
        _networkLayout.Controls.Add(columns, 0, 1);
        _firewallRowsHost = new Panel { Dock = DockStyle.Fill, AutoScroll = true, BackColor = UiTheme.Surface, Margin = Padding.Empty };
        _firewallEmpty = NetworkLabel("App.Firewall.Empty");
        _firewallEmpty.TextAlign = ContentAlignment.MiddleCenter;
        _firewallRowsHost.Controls.Add(_firewallEmpty);
        _firewallRowsHost.Layout += (_, _) => LayoutFirewallRows();
        _networkLayout.Controls.Add(_firewallRowsHost, 0, 2);
        _firewallCount = NetworkLabel("App.Firewall.Empty");
        UiBindings.Forget(_firewallCount, "Text");
        _firewallChanges = new Label { AutoSize = true, Font = UiTheme.GridFont(), ForeColor = UiTheme.MutedText,
            Margin = Padding.Empty, Anchor = AnchorStyles.Right };
        _networkLayout.Controls.Add(FirewallLine(_firewallCount, _firewallChanges), 0, 3);
        frame.Controls.Add(_networkLayout, 0, 1);
        frame.SetColumnSpan(_networkLayout, 2);
        _firewallTabs.SelectedIndexChanged += (_, _) =>
        {
            UpdateHeadings();
            ShowFirewallRows();
        };
        _firewallAddress.SelectedIndexChanged += (_, _) => ShowFirewallRows();
        UiBindings.BindAction(_networkLayout, "RuleSummary", RenderFirewallFooter);
        UiBindings.BindAction(_firewallTabs, "FirewallHeadings", UpdateHeadings);
        void UpdateHeadings()
        {
            hint.Text = UiText.Get(OpcRules ? "App.Firewall.OpcHint" : "App.Firewall.CustomHint");
            columns.GetControlFromPosition(2, 0)!.Text = UiText.Get(OpcRules ? "App.Firewall.LocalPort" : "App.Firewall.Range");
            _firewallTabs.Invalidate();
        }
        card.VisibleChanged += async (_, _) =>
        {
            if (card.Visible) await LoadFirewallAsync();
        };
        return card;
    }

    private static Control FirewallLine(Control left, Control right)
    {
        var line = new TableLayoutPanel { Dock = DockStyle.Fill, Margin = Padding.Empty, ColumnCount = 2, RowCount = 1 };
        line.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        line.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        line.Controls.Add(left, 0, 0);
        line.Controls.Add(right, 1, 0);
        return line;
    }
}
