using DComEasy.Core.Localization;

namespace DComEasy.App;

public partial class MainForm
{
    private static Control NetworkAction(Button button)
    {
        var host = new Panel { Dock = DockStyle.Fill, BackColor = UiTheme.Surface, Margin = Padding.Empty };
        button.AutoSize = false;
        button.MinimumSize = new Size(0, 36);
        button.Height = 36;
        button.Font = UiTheme.BodyFont(strong: true);
        button.Dock = DockStyle.None;
        button.Anchor = AnchorStyles.Right | AnchorStyles.Bottom;
        host.Layout += (_, _) =>
        {
            var width = Math.Min(host.ClientSize.Width, 136 * host.DeviceDpi / 96);
            button.SetBounds(host.ClientSize.Width - width, Math.Max(0, host.ClientSize.Height - button.Height), width, button.Height);
        };
        button.Margin = Padding.Empty;
        host.Controls.Add(button);
        return host;
    }

    private static Control NetworkInlineField(string key, Control input)
    {
        UiBindings.Bind(input, "AccessibleName", () => UiText.Get(key));
        var label = FieldLabel(() => UiText.Get(key));
        var shell = InputShell(input);
        // Keep the credential fields' inner spacing. ToolFieldRow separates the field groups.
        label.Margin = new Padding(0, 0, label.Margin.Right, 0);
        shell.Margin = new Padding(shell.Margin.Left, 0, 0, 0);
        var row = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, Margin = Padding.Empty, BackColor = UiTheme.Surface,
            ColumnCount = 2, RowCount = 1
        };
        row.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        row.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        row.Controls.Add(label, 0, 0);
        row.Controls.Add(shell, 1, 0);
        return row;
    }

    private static Label NetworkLabel(string key, bool heading = false) => UiBindings.Bind(new Label
    {
        Dock = DockStyle.Fill, Margin = Padding.Empty, AutoEllipsis = true,
        TextAlign = ContentAlignment.MiddleLeft, ForeColor = heading ? UiTheme.Text : UiTheme.MutedText,
        Font = heading ? UiTheme.SectionTitleFont() : UiTheme.BodyFont()
    }, "Text", () => UiText.Get(key));

    private bool _layingOutFirewallRows;

    private void LayoutFirewallRows()
    {
        if (_layingOutFirewallRows) return;
        _layingOutFirewallRows = true;
        try
        {
            _firewallRowsHost.SuspendLayout();
            var rowHeight = LogicalToDeviceUnits(FirewallRowHeight);
            var rows = CurrentRules().ToArray();
            var scrollY = Math.Max(0, -_firewallRowsHost.AutoScrollPosition.Y);
            var width = Math.Max(0, _firewallRowsHost.Width - SystemInformation.VerticalScrollBarWidth - 2);
            _firewallRowsHost.AutoScrollPosition = Point.Empty;
            for (var index = 0; index < rows.Length; index++)
                rows[index].Bounds = new Rectangle(0, index * rowHeight, width, rowHeight);
            _firewallRowsHost.AutoScrollMinSize = new Size(0, rows.Length * rowHeight);
            _firewallRowsHost.AutoScrollPosition = new Point(0, scrollY);
        }
        finally
        {
            _firewallRowsHost.ResumeLayout();
            _layingOutFirewallRows = false;
        }
    }

    private Control NetworkWorkspace(Control target)
    {
        var localCard = BuildFirewallCard();
        var results = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, BackColor = UiTheme.Surface,
            ColumnCount = 1, RowCount = 3, Margin = Padding.Empty
        };
        results.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        results.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        results.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        results.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        results.Controls.Add(_networkSummaryPanel, 0, 0);
        NetworkGrid.Dock = DockStyle.Fill;
        NetworkGrid.Margin = Padding.Empty;
        results.Controls.Add(NetworkGrid, 0, 1);
        var suggestion = new TableLayoutPanel
        {
            Name = "NetworkSuggestion", Dock = DockStyle.Fill, ColumnCount = 4, RowCount = 1,
            Height = 82, Visible = false,
            BackColor = UiTheme.SurfaceRaised, Margin = new Padding(0, 10, 0, 0),
            Padding = new Padding(12, 6, 12, 6), AccessibleName = UiText.Get("App.Network.Suggestion")
        };
        suggestion.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        suggestion.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 150));
        for (var index = 0; index < 3; index++)
            suggestion.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 33.333F));
        var suggestionTitle = NetworkLabel("App.Network.Suggestion", heading: true);
        suggestionTitle.Name = "NetworkSuggestionTitle";
        suggestionTitle.Dock = DockStyle.None;
        suggestionTitle.AutoSize = true;
        suggestionTitle.Anchor = AnchorStyles.Left;
        suggestion.Controls.Add(suggestionTitle, 0, 0);
        for (var index = 0; index < 3; index++)
        {
            var key = "App.Network.Suggestion" + (index + 1);
            var item = new TableLayoutPanel
            {
                Name = $"NetworkSuggestionStep{index + 1}", Dock = DockStyle.None,
                Anchor = AnchorStyles.Left | AnchorStyles.Right, Height = 80,
                ColumnCount = 2, RowCount = 1, Margin = new Padding(8, 0, 8, 0),
                BackColor = UiTheme.SurfaceRaised
            };
            item.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            item.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 30));
            item.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            item.Controls.Add(new StepBadge(index + 1)
            {
                BackColor = UiTheme.SurfaceRaised,
                Anchor = AnchorStyles.Left, Size = new Size(24, 24),
                Margin = new Padding(0, 0, 6, 0)
            }, 0, 0);
            item.Controls.Add(UiBindings.Bind(new ContentHeightTextBox
            {
                Multiline = true, ReadOnly = true, BorderStyle = BorderStyle.None,
                BackColor = UiTheme.SurfaceRaised, ForeColor = UiTheme.MutedText,
                Font = UiTheme.GridFont(), Margin = Padding.Empty, TabStop = false
            }, "Text", () => UiText.Get(key)), 1, 0);
            suggestion.Controls.Add(item, index + 1, 0);
        }
        results.Controls.Add(suggestion, 0, 2);
        _networkLayout.SizeChanged += (_, _) => LayoutFirewallRows();
        LayoutFirewallRows();

        var empty = UiBindings.Bind(new Label
        {
            Name = "NetworkEmptyState", BackColor = UiTheme.Surface, ForeColor = UiTheme.MutedText,
            TextAlign = ContentAlignment.MiddleCenter, AutoSize = false
        }, "Text", () => UiText.Get("App.Network.EmptyState"));
        NetworkGrid.Controls.Add(empty);
        void UpdateEmptyState()
        {
            empty.Visible = NetworkGrid.Rows.Count == 0 && _networkNotice.TextLength == 0;
            empty.Bounds = new Rectangle(0, NetworkGrid.ColumnHeadersHeight, NetworkGrid.ClientSize.Width,
                Math.Max(0, NetworkGrid.ClientSize.Height - NetworkGrid.ColumnHeadersHeight));
            if (empty.Visible) empty.BringToFront();
        }
        _networkNotice.TextChanged += (_, _) =>
        {
            _networkSummaryPanel.Visible = _networkNotice.TextLength != 0;
            suggestion.Visible = _networkItems.Count > 0;
            UpdateEmptyState();
        };
        NetworkGrid.RowsAdded += (_, _) => UpdateEmptyState();
        NetworkGrid.RowsRemoved += (_, _) => UpdateEmptyState();
        NetworkGrid.SizeChanged += (_, _) => UpdateEmptyState();
        NetworkGrid.ColumnHeadersHeightChanged += (_, _) => UpdateEmptyState();
        UpdateEmptyState();
        NetworkCheckButton.MinimumSize = new Size(184, 36);
        NetworkCheckButton.Size = NetworkCheckButton.MinimumSize;
        NetworkCheckButton.Margin = new Padding(4, 2, 14, 2);
        NetworkCheckButton.Anchor = AnchorStyles.Right | AnchorStyles.Top;
        var page = ToolPageFrame(() => UiText.Get("App.Network.Title"), null, 3, NetworkCheckButton);
        page.RowStyles[0].Height = ConfigurationPageLayout.HeaderHeight;
        page.RowStyles.Add(new RowStyle(SizeType.Absolute, 108));
        page.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        target.Margin = Padding.Empty;
        var connectionCard = Section(() => UiText.Get("App.Network.Connection"), target);
        connectionCard.Margin = new Padding(0, 0, 0, 16);
        var resultCard = Section(() => UiText.Get("App.Network.Results"), results);
        page.Controls.Add(connectionCard, 0, 1);
        int DefaultPortHeight(int available)
        {
            var rows = Math.Clamp((available - 284 - FirewallChromeHeight) / FirewallRowHeight, 1, 3);
            return FirewallChromeHeight + rows * FirewallRowHeight;
        }
        page.Controls.Add(StackTables("NetworkSplitter", localCard, resultCard,
            minUpper: FirewallChromeHeight + 48, minLower: 284, defaultHeight: DefaultPortHeight), 0, 2);
        LayoutFirewallRows();
        return page;
    }
}
