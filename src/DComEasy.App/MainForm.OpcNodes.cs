using System.Runtime.InteropServices;
using DComEasy.Core.Common;
using DComEasy.Core.Connections;
using DComEasy.Core.Localization;

namespace DComEasy.App;

public partial class MainForm
{
    internal TreeView OpcNodesTree = null!;
    internal DataGridView OpcValueGrid = null!;
    internal TextBox OpcNodeSearch = null!;
    internal Button OpcRefreshButton = null!;
    internal Button OpcQueryButton = null!;
    private TabControl _connectionResultsTabs = null!;
    private readonly LinkLabel _connectionActionLink = new()
    {
        Name = "ConnectionAction", Visible = false, AutoSize = true, Anchor = AnchorStyles.Top | AnchorStyles.Left,
        Margin = new Padding(2, 5, 0, 0), Font = UiTheme.GridFont(),
        LinkColor = UiTheme.Accent, ActiveLinkColor = UiTheme.PrimaryPressed, VisitedLinkColor = UiTheme.Accent,
        LinkBehavior = LinkBehavior.NeverUnderline
    };
    private readonly GuideLink _nodeGuide = new("NodeGuide") { Dock = DockStyle.Right, TextAlign = ContentAlignment.MiddleCenter };

    private void BindOpcStatusText(Func<string> text)
    {
        if (IsHandleCreated && !_opcAutoRefreshing) AppendLog(text());
    }
    private List<OpcNode> _opcNodes = [];
    private readonly HashSet<int> _opcLoadedBranches = [];
    private readonly Dictionary<int, LocalizedText> _opcBrowseErrors = [];
    private bool _opcRootLoaded;
    private bool _renderingOpcTree;
    private int _nextOpcNodeId;
    private string? _opcQueryItem;
    private string? _opcRequestedItem;
    private readonly Dictionary<string, LocalizedText> _opcReadErrors = new(StringComparer.Ordinal);
    private readonly Dictionary<string, OpcNodeValue> _opcValues = new(StringComparer.Ordinal);
    private bool _hasOpcTarget;

    private Control BuildConnectionResults()
    {
        _connectionResultsTabs = new ThemedTabControl
        {
            Dock = DockStyle.Fill, Font = UiTheme.BodyFont(),
            DrawMode = TabDrawMode.OwnerDrawFixed, SizeMode = TabSizeMode.Fixed,
            ItemSize = new Size(148, 40), Padding = new Point(12, 6)
        };
        _connectionResultsTabs.DrawItem += (_, e) =>
        {
            var selected = e.Index == _connectionResultsTabs.SelectedIndex;
            var bounds = _connectionResultsTabs.GetTabRect(e.Index);
            using var background = new SolidBrush(UiTheme.Surface);
            e.Graphics.FillRectangle(background, bounds);
            if (selected)
            {
                using var accent = new SolidBrush(UiTheme.Accent);
                e.Graphics.FillRectangle(accent, bounds.Left + 8, bounds.Bottom - 3, bounds.Width - 16, 3);
            }
            using var font = UiTheme.BodyFont(strong: selected);
            var icon = e.Index switch
            {
                0 => AppIcon.Database,
                _ => AppIcon.Clock
            };
            var color = selected ? UiTheme.NavigationText : UiTheme.MutedText;
            var text = _connectionResultsTabs.TabPages[e.Index].Text;
            var iconSize = new Size(16, 16);
            var textSize = TextRenderer.MeasureText(text, font, Size.Empty, TextFormatFlags.NoPadding);
            const int gap = 7;
            var left = bounds.Left + Math.Max(8, (bounds.Width - iconSize.Width - gap - textSize.Width) / 2);
            AppIcons.Draw(e.Graphics, icon,
                new Rectangle(left, bounds.Top, iconSize.Width + 2, bounds.Height), color, 16);
            TextRenderer.DrawText(e.Graphics, text, font,
                new Rectangle(left + iconSize.Width + gap, bounds.Top,
                    Math.Max(0, bounds.Right - left - iconSize.Width - gap - 5), bounds.Height), color,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
        };
        var resultTab = Page(() => UiText.Get("App.MainForm_Designer.ConnectionResult"));
        _connectionResultsTabs.TabPages.Add(resultTab);
        _connectionResultsTabs.TabPages.Add(BuildConnectionHistory());
        OpcNodeSearch = InputTextBox();
        OpcNodeSearch.Name = "OpcNodeSearch";
        UiBindings.Bind(OpcNodeSearch, "PlaceholderText", () => UiText.Get("App.Nodes.Search"));
        UiBindings.Bind(OpcNodeSearch, "AccessibleName", () => UiText.Get("App.Nodes.Search"));
        OpcQueryButton = ActionButton(() => UiText.Get("App.Nodes.Query"));
        OpcQueryButton.Visible = false;
        OpcRefreshButton = new ThemedButton
        {
            Name = "OpcRefreshButton", Kind = ThemedButtonKind.Refresh,
            Size = new Size(30, 30), Margin = Padding.Empty
        };
        UiBindings.Bind(OpcRefreshButton, "AccessibleName", () => UiText.Get("App.Nodes.Refresh"));
        var refreshTree = ActionButton(() => UiText.Get("App.Nodes.Refresh"));
        refreshTree.Name = "RefreshTreeButton";
        ((ThemedButton)refreshTree).Icon = ThemedButtonIcon.RefreshText;
        refreshTree.AutoSize = false;
        refreshTree.Size = new Size(88, 36);
        var actions = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Margin = Padding.Empty
        };
        actions.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        actions.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        actions.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        var searchShell = InputShell(OpcNodeSearch);
        foreach (var button in new[] { refreshTree })
        {
            button.MinimumSize = new Size(88, UiTheme.InputHeight);
            button.Height = UiTheme.InputHeight;
            button.Dock = DockStyle.None;
            button.Anchor = AnchorStyles.Left;
            button.Margin = new Padding(4, searchShell.Margin.Top, 0, searchShell.Margin.Bottom);
        }
        actions.Controls.Add(searchShell, 0, 0);
        actions.Controls.Add(refreshTree, 1, 0);
        OpcNodesTree = new FluentOpcTreeView
        {
            Name = "OpcNodesTree", Dock = DockStyle.Fill, HideSelection = false,
            BackColor = UiTheme.Input, ForeColor = UiTheme.Text, BorderStyle = BorderStyle.None,
            ShowNodeToolTips = true, Font = UiTheme.BodyFont()
        };
        UiBindings.Bind(OpcNodesTree, "AccessibleName", () => UiText.Get("App.Nodes.Title"));
        InitializeOpcMonitor();
        var content = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1,
            BackColor = UiTheme.Window, Margin = new Padding(0, 6, 0, 0)
        };
        content.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 33));
        content.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 67));
        content.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        var treeHost = new Panel { Dock = DockStyle.Fill, Margin = OpcValueGrid.Margin };
        var treeHeader = UiBindings.Bind(new Label
        {
            Name = "OpcNodesHeader", Dock = DockStyle.Top, Height = OpcValueGrid.ColumnHeadersHeight,
            BackColor = OpcValueGrid.ColumnHeadersDefaultCellStyle.BackColor,
            ForeColor = OpcValueGrid.ColumnHeadersDefaultCellStyle.ForeColor,
            Font = OpcValueGrid.ColumnHeadersDefaultCellStyle.Font ?? UiTheme.BodyFont(),
            TextAlign = ContentAlignment.MiddleLeft, Padding = new Padding(12, 0, 0, 0)
        }, "Text", () => UiText.Get("App.Nodes.Name"));
        var nodeHelp = new HelpHintIcon { Name = "OpcNodesHelp" };
        UiBindings.Bind(nodeHelp, "AccessibleName", () => UiText.Get("App.Nodes.Name"));
        UiBindings.Bind(nodeHelp, "AccessibleDescription", () => UiText.Get("App.Nodes.BrowseHelp"));
        var nodeHelpTip = new ThemedToolTip(components!);
        UiBindings.BindAction(nodeHelp, "BrowseHelp", () =>
            nodeHelpTip.SetToolTip(nodeHelp, UiText.Get("App.Nodes.BrowseHelp")));
        treeHeader.Controls.Add(nodeHelp);
        treeHeader.Controls.Add(_nodeGuide);
        UiBindings.BindAction(OpcRefreshButton, "RefreshHelp", () =>
            nodeHelpTip.SetToolTip(OpcRefreshButton, UiText.Get("App.Nodes.Refresh")));
        void PositionNodeHelp() => nodeHelp.Location = new Point(
            treeHeader.Padding.Left + TextRenderer.MeasureText(treeHeader.Text, treeHeader.Font).Width + 4,
            Math.Max(0, (treeHeader.Height - nodeHelp.Height) / 2));
        treeHeader.TextChanged += (_, _) => PositionNodeHelp();
        treeHeader.FontChanged += (_, _) => PositionNodeHelp();
        treeHeader.SizeChanged += (_, _) => PositionNodeHelp();
        PositionNodeHelp();
        OpcValueGrid.ColumnHeadersHeightChanged += (_, _) => treeHeader.Height = OpcValueGrid.ColumnHeadersHeight;
        treeHost.Controls.Add(OpcNodesTree);
        treeHost.Controls.Add(treeHeader);
        var treeLayout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2,
            BackColor = UiTheme.Surface, Margin = Padding.Empty
        };
        treeLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        treeLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 46));
        treeLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        treeLayout.Controls.Add(actions, 0, 0);
        treeLayout.Controls.Add(treeHost, 0, 1);

        var clearMonitors = ActionButton(() => UiText.Get("App.Monitor.Clear"));
        clearMonitors.Name = "ClearMonitorsButton";
        ((ThemedButton)clearMonitors).Icon = ThemedButtonIcon.Trash;
        clearMonitors.AutoSize = false;
        clearMonitors.Size = new Size(78, 34);
        clearMonitors.Click += (_, _) => ClearAllOpcMonitors();
        var monitorActions = new Panel
        {
            Name = "MonitorActions", AutoSize = false, BackColor = UiTheme.Surface,
            Margin = Padding.Empty, Padding = Padding.Empty
        };
        monitorActions.Controls.Add(clearMonitors);
        var monitorLayout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 1,
            BackColor = UiTheme.Surface, Margin = Padding.Empty, Padding = new Padding(0, 7, 0, 0)
        };
        monitorLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        monitorLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        monitorLayout.Controls.Add(OpcValueGrid, 0, 0);

        var treeSection = Section(() => UiText.Get("App.Nodes.BrowseTitle"), treeLayout);
        treeSection.Margin = new Padding(0, 0, 10, 0);
        var monitorSection = Section(() => UiText.Get("App.Monitor.Title"), monitorLayout);
        monitorActions.Dock = DockStyle.None;
        monitorActions.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        monitorSection.Controls.Add(monitorActions);
        monitorSection.Layout += (_, _) =>
        {
            var gap = Math.Max(8, 8 * monitorSection.DeviceDpi / 96);
            var inset = gap * 2;
            var height = clearMonitors.Height;
            var width = clearMonitors.Width;
            monitorActions.SetBounds(Math.Max(inset, monitorSection.ClientSize.Width - width - inset),
                gap, width, height);
            clearMonitors.Location = new Point(0, (height - clearMonitors.Height) / 2);
        };
        monitorActions.BringToFront();
        // The themed icon renderer reserves 42 px before/after the text.
        // Re-evaluate after localization, font and DPI changes; retain height.
        foreach (var button in new[] { refreshTree, clearMonitors })
        {
            void FitActionWidth()
            {
                var textWidth = TextRenderer.MeasureText(button.Text, button.Font, Size.Empty,
                    TextFormatFlags.SingleLine).Width;
                button.Width = Math.Max(button.MinimumSize.Width, textWidth + 46);
                monitorSection.PerformLayout();
            }
            button.TextChanged += (_, _) => FitActionWidth();
            button.FontChanged += (_, _) => FitActionWidth();
            button.DpiChangedAfterParent += (_, _) => FitActionWidth();
            FitActionWidth();
        }
        content.Controls.Add(treeSection, 0, 0);
        content.Controls.Add(monitorSection, 1, 0);
        var guidance = new TableLayoutPanel
        {
            Name = "ConnectionGuidancePanel", Dock = DockStyle.Fill, BackColor = UiTheme.Surface,
            ColumnCount = 1, RowCount = 2, Padding = new Padding(12, 8, 12, 8), Margin = Padding.Empty,
            Visible = false
        };
        guidance.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        guidance.RowStyles.Add(new RowStyle(SizeType.Absolute, 80));
        guidance.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        UiBindings.Bind(_connectionActionLink, "Text", () => UiText.Get("App.Connection.ViewSteps"));
        _connectionActionLink.LinkClicked += (_, _) =>
        {
            if (_connectionAction is { } topic) TroubleshootingDialog.Open(_connectionActionLink, topic);
        };
        guidance.Controls.Add(SlimRichTextBoxHost.Create(ConnectionLogTextBox), 0, 0);
        guidance.Controls.Add(_connectionActionLink, 0, 1);
        resultTab.Controls.Add(content);
        resultTab.Controls.Add(guidance);
        void FitGuidance()
        {
            var text = ConnectionLogTextBox;
            if (!guidance.Visible || !text.IsHandleCreated) return;
            var height = guidance.ClientSize.Height - guidance.Padding.Vertical;
            if (_connectionActionLink.Visible && text.TextLength > 0)
            {
                height -= _connectionActionLink.PreferredHeight + _connectionActionLink.Margin.Vertical;
                var last = text.GetPositionFromCharIndex(text.TextLength - 1);
                var body = last.Y - text.GetPositionFromCharIndex(0).Y + text.Font.Height + text.Margin.Vertical + 4;
                height = Math.Min(height, body);
            }
            guidance.RowStyles[0].Height = Math.Max(text.Font.Height, height);
        }
        guidance.SizeChanged += (_, _) => FitGuidance();
        guidance.VisibleChanged += (_, _) => FitGuidance();
        _showConnectionDetails = showDetails =>
        {
            guidance.Visible = showDetails;
            content.Visible = !showDetails;
            if (showDetails) FitGuidance();
        };
        OpcNodeSearch.TextChanged += (_, _) => RenderOpcTree();
        OpcNodesTree.AfterSelect += (_, _) => { if (!_renderingOpcTree) _opcQueryItem = null; RenderOpcValue(); };
        OpcNodesTree.BeforeExpand += async (_, e) =>
        {
            if (_renderingOpcTree || e.Node?.Tag is not OpcNode { ItemId: null } branch
                || _opcLoadedBranches.Contains(branch.Id)) return;
            e.Cancel = true;
            if (_isBusy || _opcWorkBusy && !_opcAutoRefreshing) return;
            await RunOpcOperationAsync(token => _presenter.BrowseOpcChildrenAsync(branch.BrowsePath, token));
            if (_opcLoadedBranches.Contains(branch.Id)) FindOpcTreeNode(branch.Id)?.Expand();
        };
        OpcQueryButton.Click += async (_, _) => await QueryOpcItemAsync();
        OpcNodeSearch.KeyDown += async (_, e) =>
        {
            if (e.KeyCode != Keys.Enter) return;
            e.Handled = true; e.SuppressKeyPress = true;
            await QueryOpcItemAsync();
        };
        OpcRefreshButton.Click += async (_, _) => await RunOpcOperationAsync(_presenter.RefreshOpcNodesAsync);
        refreshTree.Click += (_, _) => OpcRefreshButton.PerformClick();
        var menu = new ContextMenuStrip(components!) { Font = UiTheme.BodyFont() };
        var copy = UiBindings.Bind(new ToolStripMenuItem(), "Text", () => UiText.Get("App.Nodes.Copy"));
        copy.Click += (_, _) => CopyOpcItemId();
        menu.Items.Add(copy);
        InitializeOpcMonitorAdd(menu);
        menu.Opening += (_, _) => copy.Enabled = (_opcQueryItem is not null || OpcNodesTree.SelectedNode?.Tag is OpcNode { ItemId: not null });
        OpcNodesTree.ContextMenuStrip = menu;
        OpcNodesTree.NodeMouseClick += (_, e) => OpcNodesTree.SelectedNode = e.Node;
        OpcNodesTree.KeyDown += (_, e) =>
        {
            if (e.KeyData != (Keys.Control | Keys.C)) return;
            CopyOpcItemId(); e.Handled = true; e.SuppressKeyPress = true;
        };
        foreach (var input in new Control[] { HostTextBox, PortTextBox, ProgIdTextBox, ClsidTextBox })
            input.TextChanged += (_, _) => _presenter?.InvalidateOpcNodes();
        ClearOpcNodes();
        return _connectionResultsTabs;
    }

    public void ClearOpcNodes()
    {
        _opcCancellation?.Cancel();
        _hasOpcTarget = false;
        _connectionProbe = null;
        _probeRender = null;
        _opcRootLoaded = false;
        _opcBrowseErrors.Clear();
        ResetConnectionDetails();
        _connectionSummaryRender?.Invoke();
        _opcNodes = [];
        _opcMonitors.Clear();
        _opcLoadedBranches.Clear();
        _opcRefreshSchedule.Clear();
        _opcQueryItem = null;
        _opcRequestedItem = null;
        _opcReadErrors.Clear();
        _nextOpcNodeId = 0;
        _opcValues.Clear();
        OpcNodeSearch.Clear();
        OpcNodesTree.Nodes.Clear();
        _nodeGuide.SetTopic(null);
        OpcValueGrid.Rows.Clear();
        BindOpcStatusText(() => UiText.Get("App.Nodes.Empty"));
        UpdateOpcNodeButtons();
    }

    public void SetOpcNodeStatus(LocalizedText message)
    {
        _hasOpcTarget = true;
        if (!_connectionOperation) _connectionResultsTabs.SelectedIndex = 0;
        BindOpcStatusText(() => UiText.Render(message));
        if (message.Key == "App.Nodes.Reading" && (_opcQueryItem ?? (OpcNodesTree.SelectedNode?.Tag as OpcNode)?.ItemId) is { } itemId)
        {
            _opcRequestedItem = itemId;
            _opcValues.Remove(itemId);
            _opcReadErrors.Remove(itemId);
            RenderOpcValue();
        }
        UpdateOpcNodeButtons();
    }

    public void ShowOpcNodes(OpcNodeResult result, bool readingValue = false)
    {
        _hasOpcTarget = true;
        if (!readingValue)
        {
            _opcNodes.Clear();
            _opcLoadedBranches.Clear();
            _opcRootLoaded = result.Error is null || result.Nodes.Count > 0;
            _opcBrowseErrors.Clear();
            if (result.Error is { } browseError) _opcBrowseErrors[-1] = browseError;
            // Directory refresh leaves the explicitly selected monitoring list intact.
            _opcQueryItem = null;
            AddOpcNodes(result.Nodes, null);
            RenderOpcTree();
        }
        if (result.Value is { } value)
        {
            _opcValues[value.ItemId] = value;
            _opcReadErrors.Remove(value.ItemId);
            AddOpcMonitor(_opcNodes.FirstOrDefault(node => node.ItemId == value.ItemId)
                ?? new OpcNode(-1, null, value.ItemId, value.ItemId));
            SelectOpcMonitor(value.ItemId);

        }
        foreach (var read in result.ReadResults)
        {
            if (_opcAutoRefreshing && !IsActivelyMonitored(read.ItemId)) continue;
            if (read.Value is not null) { _opcValues[read.ItemId] = read.Value; _opcReadErrors.Remove(read.ItemId); }
            else if (read.Error is not null) { _opcValues.Remove(read.ItemId); _opcReadErrors[read.ItemId] = read.Error; }
        }
        if (readingValue && result.Error is { } error)
            foreach (var item in (_opcPollingItems.Count > 0 ? _opcPollingItems
                : new[] { _opcRequestedItem }.OfType<string>()).Where(item => !_opcAutoRefreshing || IsActivelyMonitored(item)))
            { _opcValues.Remove(item); _opcReadErrors[item] = error; }
        RenderOpcValue();
        if (!_opcAutoRefreshing && !_connectionOperation) _connectionResultsTabs.SelectedIndex = 0;
        BindOpcResultStatus(result, readingValue);
        UpdateOpcNodeButtons();
    }

    public void ShowOpcChildren(IReadOnlyList<string> path, OpcNodeResult result)
    {
        var parent = _opcNodes.FirstOrDefault(node => node.ItemId is null && node.BrowsePath.SequenceEqual(path));
        if (parent is null) return;
        var removed = new HashSet<int>();
        foreach (var node in _opcNodes)
            if (node.ParentId == parent.Id || node.ParentId is { } id && removed.Contains(id)) removed.Add(node.Id);
        _opcNodes.RemoveAll(node => removed.Contains(node.Id));
        _opcLoadedBranches.ExceptWith(removed);
        foreach (var id in removed) _opcBrowseErrors.Remove(id);
        if (result.Error is { } error) _opcBrowseErrors[parent.Id] = error;
        else _opcBrowseErrors.Remove(parent.Id);
        AddOpcNodes(result.Nodes, parent.Id);
        if (result.Error is null && !result.Truncated) _opcLoadedBranches.Add(parent.Id);
        RenderOpcTree();
        _connectionSummaryRender?.Invoke();
        BindOpcResultStatus(result, false);
    }

    private void AddOpcNodes(IEnumerable<OpcNode> nodes, int? parent)
    {
        foreach (var node in nodes) _opcNodes.Add(node with { Id = _nextOpcNodeId++, ParentId = parent });
    }

    private void BindOpcResultStatus(OpcNodeResult result, bool reading) =>
        BindOpcStatusText(() => (result.Error ?? result.ReadResults.FirstOrDefault(read => read.Error is not null)?.Error) is { } error ? UiText.Render(error)
            : reading ? UiText.Get(_opcAutoRefreshing ? "App.Nodes.AutoUpdated" : "App.Nodes.ReadDone")
            : result.Truncated ? UiText.Get("App.Nodes.Partial", result.Nodes.Count)
            : UiText.Get("App.Nodes.Count", _opcNodes.Count));

    private async Task QueryOpcItemAsync()
    {
        if (_isBusy || _opcWorkBusy && !_opcAutoRefreshing || !_hasOpcTarget || string.IsNullOrWhiteSpace(OpcNodeSearch.Text)) return;
        _opcQueryItem = OpcNodeSearch.Text.Trim();
        AddOpcMonitor(new OpcNode(-1, null, _opcQueryItem, _opcQueryItem));
        RenderOpcMonitor();
        await RunOpcOperationAsync(token => _presenter.ReadOpcNodeAsync(_opcQueryItem, token));
    }

    private TreeNode? FindOpcTreeNode(int id) => AllOpcTreeNodes(OpcNodesTree.Nodes)
        .FirstOrDefault(node => node.Tag is OpcNode item && item.Id == id);

    private static IEnumerable<TreeNode> AllOpcTreeNodes(TreeNodeCollection nodes) =>
        nodes.Cast<TreeNode>().SelectMany(node => new[] { node }.Concat(AllOpcTreeNodes(node.Nodes)));

    private void RenderOpcTree()
    {
        _nodeGuide.SetTopic(_opcBrowseErrors.Count > 0 ? GuideTopic.Read : null);
        var selected = (OpcNodesTree.SelectedNode?.Tag as OpcNode)?.Id;
        var query = OpcNodeSearch.Text.Trim();
        var visible = new HashSet<int>();
        var byId = _opcNodes.ToDictionary(node => node.Id);
        foreach (var node in _opcNodes)
        {
            if (query.Length > 0 && !node.Name.Contains(query, StringComparison.OrdinalIgnoreCase)
                && node.ItemId?.Contains(query, StringComparison.OrdinalIgnoreCase) != true) continue;
            var current = node;
            while (visible.Add(current.Id) && current.ParentId is { } parent && byId.TryGetValue(parent, out var ancestor))
                current = ancestor;
        }
        var expanded = AllOpcTreeNodes(OpcNodesTree.Nodes).Where(node => node.IsExpanded && node.Tag is OpcNode)
            .Select(node => ((OpcNode)node.Tag!).Id).ToHashSet();
        _renderingOpcTree = true;
        OpcNodesTree.BeginUpdate();
        try
        {
            OpcNodesTree.Nodes.Clear();
            var treeNodes = new Dictionary<int, TreeNode>();
            foreach (var node in _opcNodes.Where(node => visible.Contains(node.Id)))
            {
                var treeNode = new TreeNode(node.Name) { Tag = node, ToolTipText = node.ItemId ?? node.Name };
                treeNodes[node.Id] = treeNode;
                var collection = node.ParentId is { } parent && treeNodes.TryGetValue(parent, out var parentNode)
                    ? parentNode.Nodes : OpcNodesTree.Nodes;
                collection.Add(treeNode);
                if (node.ItemId is null && !_opcLoadedBranches.Contains(node.Id))
                    treeNode.Nodes.Add(new TreeNode(UiText.Get("App.Nodes.Expand")) { Tag = null });
                if (selected == node.Id) OpcNodesTree.SelectedNode = treeNode;
            }
            if (query.Length > 0) OpcNodesTree.ExpandAll();
            foreach (var id in expanded) if (treeNodes.TryGetValue(id, out var node)) node.Expand();
        }
        finally { OpcNodesTree.EndUpdate(); _renderingOpcTree = false; }
        RenderOpcValue();
    }

    private void RenderOpcValue() => RenderOpcMonitor();

    private void UpdateOpcNodeButtons()
    {
        var foregroundBusy = _isBusy || _opcWorkBusy && !_opcAutoRefreshing;
        OpcRefreshButton.Enabled = !foregroundBusy && _hasOpcTarget;
        OpcQueryButton.Enabled = !foregroundBusy && _hasOpcTarget && !string.IsNullOrWhiteSpace(OpcNodeSearch.Text);
        OpcNodesTree.Enabled = !_isBusy;
        OpcNodeSearch.ReadOnly = _isBusy;
    }

    private void CopyOpcItemId()
    {
        if (OpcNodesTree.SelectedNode?.Tag is not OpcNode { ItemId: { } itemId }) return;
        try { Clipboard.SetDataObject(itemId, copy: true, retryTimes: 5, retryDelay: 50); }
        catch (ExternalException)
        {
            SetOpcNodeStatus(LocalizedText.Resource("App.Grid.ClipboardBusy"));
            _nodeGuide.SetTopic(GuideTopic.Clipboard);
        }
    }
}

internal sealed class FluentOpcTreeView : TreeView
{
    internal FluentOpcTreeView()
    {
        DoubleBuffered = true;
        DrawMode = TreeViewDrawMode.OwnerDrawAll;
        FullRowSelect = true;
        Indent = 24;
        ItemHeight = 28;
        ShowLines = false;
        ShowPlusMinus = false;
        ShowRootLines = false;
    }

    protected override void OnDrawNode(DrawTreeNodeEventArgs e)
    {
        // Native TreeView can send custom-draw notifications while its HWND is being hidden/destroyed.
        if (e.Node is null || IsDisposed || Disposing || !Visible || !IsHandleCreated
            || e.Bounds.Height <= 0) return;
        var selected = (e.State & TreeNodeStates.Selected) != 0 || ReferenceEquals(SelectedNode, e.Node);
        using var background = new SolidBrush(selected ? UiTheme.Selection : BackColor);
        e.Graphics.FillRectangle(background, new Rectangle(0, e.Bounds.Top, ClientSize.Width, e.Bounds.Height));

        var rowTop = e.Bounds.Top;
        var branchLeft = 8 + e.Node.Level * Indent;
        var iconLeft = branchLeft + 18;
        if (e.Node.Nodes.Count > 0)
            AppIcons.Draw(e.Graphics, e.Node.IsExpanded ? AppIcon.ChevronDown : AppIcon.ChevronRight,
                new Rectangle(branchLeft, rowTop, 14, ItemHeight), UiTheme.MutedText, 10);
        if (CheckBoxes)
        {
            if (e.Node.Tag is OpcNode { ItemId: not null })
            {
                var state = e.Node.Checked ? System.Windows.Forms.VisualStyles.CheckBoxState.CheckedNormal
                    : System.Windows.Forms.VisualStyles.CheckBoxState.UncheckedNormal;
                var size = CheckBoxRenderer.GetGlyphSize(e.Graphics, state);
                CheckBoxRenderer.DrawCheckBox(e.Graphics, new Point(iconLeft, rowTop + (ItemHeight - size.Height) / 2), state);
            }
            iconLeft += 22;
        }
        AppIcons.Draw(e.Graphics, e.Node.Nodes.Count > 0 ? AppIcon.Folder : AppIcon.Document,
            new Rectangle(iconLeft, rowTop, 18, ItemHeight), UiTheme.MutedText, 14);

        var textBounds = new Rectangle(iconLeft + 23, rowTop, Math.Max(0, ClientSize.Width - iconLeft - 27), ItemHeight);
        TextRenderer.DrawText(e.Graphics, e.Node.Text, Font, textBounds,
            Enabled ? (e.Node.ForeColor.IsEmpty ? ForeColor : e.Node.ForeColor) : UiTheme.FaintText,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        var node = GetNodeAt(e.Location);
        if (CheckBoxes && e.Button == MouseButtons.Left && node?.Tag is OpcNode { ItemId: not null })
        {
            var checkLeft = 26 + node.Level * Indent;
            var textLeft = checkLeft + 45;
            var textRight = Math.Min(ClientSize.Width - 4, textLeft + TextRenderer.MeasureText(node.Text, Font,
                Size.Empty, TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix).Width);
            if ((e.X >= checkLeft - 3 && e.X <= checkLeft + 18) || (e.X >= textLeft && e.X <= textRight))
            { SelectedNode = node; node.Checked = !node.Checked; Invalidate(); return; }
        }
        if (node is not null && node.Nodes.Count > 0)
        {
            var branchLeft = 8 + node.Level * Indent;
            if (e.X >= branchLeft - 3 && e.X <= branchLeft + 13)
            {
                SelectedNode = node;
                if (node.IsExpanded) node.Collapse(); else node.Expand();
                return;
            }
        }
        base.OnMouseDown(e);
    }
}
