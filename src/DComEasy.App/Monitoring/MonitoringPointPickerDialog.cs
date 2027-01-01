using DComEasy.Core.Connections;
using DComEasy.Core.Localization;
using DComEasy.Core.Monitoring;

namespace DComEasy.App.Monitoring;

public sealed record MonitoringPointBrowserSession(MonitoringServer Server,
    Func<IReadOnlyList<string>, CancellationToken, Task<OpcNodeResult>> BrowseAsync);

internal sealed class MonitoringPointPickerDialog : RoundedDialog
{
    private readonly MonitoringPointBrowserSession _session;
    private readonly HashSet<string> _existing;
    private readonly int _remaining;
    private readonly Dictionary<string, MonitoringPoint> _checked = new(StringComparer.Ordinal);
    private readonly HashSet<TreeNode> _loaded = [];
    private readonly CancellationTokenSource _lifetime = new();
    private readonly TreeView _tree = new FluentOpcTreeView
    {
        Dock = DockStyle.Fill, CheckBoxes = true, HideSelection = false, ShowNodeToolTips = true,
        BorderStyle = BorderStyle.None, BackColor = UiTheme.Input, ForeColor = UiTheme.Text, Font = UiTheme.BodyFont()
    };
    private readonly TextBox _status = new() { Dock = DockStyle.Fill, Multiline = true,
        ReadOnly = true, BorderStyle = BorderStyle.None, BackColor = UiTheme.Window, ForeColor = UiTheme.MutedText };
    private readonly Button _add = MainForm.ActionButton(() => MonitoringUi.Text("添加"), primary: true);
    private bool _loading;
    private bool _checking;
    private bool _resourcesDisposed;
    private string _notice = "";
    private readonly GuideLink _browseGuide = new("BrowseGuide") { Dock = DockStyle.Right, TextAlign = ContentAlignment.MiddleCenter };
    internal IReadOnlyList<MonitoringPoint> SelectedPoints { get; private set; } = [];

    internal MonitoringPointPickerDialog(MonitoringPointBrowserSession session, IReadOnlyList<MonitoringPoint> existing, int remaining)
    {
        _session = session; _existing = existing.Select(point => point.ItemId).ToHashSet(StringComparer.Ordinal);
        _remaining = Math.Clamp(remaining, 0, 64);
        Text = MonitoringUi.Text("添加点位"); ClientSize = new Size(760, 580); MinimumSize = new Size(600, 440);
        AutoScaleMode = AutoScaleMode.Dpi; AutoScaleDimensions = new SizeF(96, 96);
        FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; StartPosition = FormStartPosition.CenterParent;
        Font = UiTheme.BodyFont(); BackColor = UiTheme.Window;
        _status.Font = UiTheme.CreateFont(9.5F, FontStyle.Regular); CopyableMessage.Attach(_status);
        var server = new TextBox { Text = $"{session.Server.Host}:{session.Server.Port} / {session.Server.ProgId}",
            ReadOnly = true, BorderStyle = BorderStyle.None, Dock = DockStyle.Top,
            BackColor = UiTheme.SurfaceRaised, ForeColor = UiTheme.MutedText, Font = UiTheme.BodyFont() };
        CopyableMessage.Attach(server);
        var source = new Panel { Dock = DockStyle.Top, Height = 34, Padding = new Padding(10, 8, 10, 8), BackColor = server.BackColor };
        source.Controls.Add(server);
        var status = new Panel { Dock = DockStyle.Bottom, Height = 38, Padding = new Padding(10, 8, 10, 8), BackColor = _status.BackColor };
        status.Controls.Add(_status);
        status.Controls.Add(_browseGuide);
        _status.TextChanged += (_, _) =>
        {
            var hasDetails = _status.Lines.Length > 1;
            status.Height = LogicalToDeviceUnits(hasDetails ? 80 : 38);
            _status.ScrollBars = hasDetails ? ScrollBars.Vertical : ScrollBars.None;
        };
        var content = new Panel { Dock = DockStyle.Fill, BackColor = UiTheme.Surface };
        var nodes = new Panel { Dock = DockStyle.Fill, Padding = new Padding(0, 10, 0, 10) };
        nodes.Controls.Add(_tree);
        content.Controls.Add(nodes); content.Controls.Add(status); content.Controls.Add(source);
        var body = new Panel { Dock = DockStyle.Fill, Padding = new Padding(20, 14, 20, 14) };
        body.Controls.Add(MainForm.Section(() => MonitoringUi.Text("选择服务器点位"), content, icon: AppIcon.Server));
        var cancel = MonitoringUi.Button("取消"); cancel.DialogResult = DialogResult.Cancel;
        var refresh = MonitoringUi.Button("刷新节点");
        refresh.Click += async (_, _) => await LoadAsync(null);
        var actions = new DialogFooter(_add, cancel, refresh);
        Controls.Add(body); Controls.Add(actions); Controls.Add(new DialogHeader(Text, AppIcon.Database) { Dock = DockStyle.Top });
        AcceptButton = _add; CancelButton = cancel; _add.Enabled = false;
        _add.Click += (_, _) => { SelectedPoints = _checked.Values.ToArray(); if (SelectedPoints.Count > 0) DialogResult = DialogResult.OK; };
        _tree.BeforeCheck += (_, e) =>
        {
            if (_checking) return;
            if (e.Node?.Tag is not OpcNode { ItemId: { } id } || _existing.Contains(id)) { e.Cancel = true; return; }
            if (!e.Node.Checked && !_checked.ContainsKey(id) && _checked.Count >= _remaining)
            { e.Cancel = true; _status.Text = MonitoringUi.Text("任务最多包含 64 个点位，请先移除部分点位。"); }
        };
        _tree.AfterCheck += (_, e) =>
        {
            if (_checking || e.Node?.Tag is not OpcNode { ItemId: { } id } point) return;
            if (e.Node.Checked) _checked[id] = new(point.Name, id); else _checked.Remove(id);
            _checking = true;
            try { foreach (var node in AllNodes(_tree.Nodes).Where(node => node.Tag is OpcNode p && p.ItemId == id)) node.Checked = e.Node.Checked; }
            finally { _checking = false; }
            UpdateSelection();
        };
        _tree.BeforeExpand += async (_, e) =>
        {
            if (e.Node?.Tag is not OpcNode { ItemId: null } || _loaded.Contains(e.Node)) return;
            e.Cancel = true; await LoadAsync(e.Node);
            if (!IsDisposed && _loaded.Contains(e.Node)) e.Node.Expand();
        };
        var menu = new ContextMenuStrip { ShowImageMargin = false, Font = UiTheme.BodyFont() };
        var copy = new ToolStripMenuItem(MonitoringUi.Text("复制"));
        copy.Click += (_, _) => CopySelectedNode(); menu.Items.Add(copy); _tree.ContextMenuStrip = menu;
        _tree.NodeMouseClick += (_, e) => _tree.SelectedNode = e.Node;
        _tree.KeyDown += (_, e) => { if (e.KeyData == (Keys.Control | Keys.C)) { CopySelectedNode(); e.Handled = true; e.SuppressKeyPress = true; } };
        Shown += async (_, _) => await LoadAsync(null);
        FormClosing += (_, _) => _lifetime.Cancel();
    }

    private async Task LoadAsync(TreeNode? parent)
    {
        if (_loading || _lifetime.IsCancellationRequested) return;
        _browseGuide.SetTopic(null);
        _loading = true; _add.Enabled = false; _status.Text = MonitoringUi.Text("正在浏览服务器点位…");
        try
        {
            var path = (parent?.Tag as OpcNode)?.BrowsePath ?? [];
            var result = await _session.BrowseAsync(path, _lifetime.Token);
            if (_lifetime.IsCancellationRequested || IsDisposed) return;
            // A failed browse retains the existing nodes; partial results remain visible with a warning.
            if (result.Error is { } error) { _notice = UiText.Render(error); UpdateSelection(); return; }
            _notice = result.Truncated ? MonitoringUi.Text("节点列表不完整，请缩小浏览范围或重试。") : "";
            var target = parent?.Nodes ?? _tree.Nodes;
            _tree.BeginUpdate();
            try
            {
                if (parent is null) _loaded.Clear();
                target.Clear();
                foreach (var point in result.Nodes)
                {
                    var added = point.ItemId is { } id && _existing.Contains(id);
                    var node = new TreeNode(point.Name + (added ? $" ({MonitoringUi.Text("已添加")})" : ""))
                    { Tag = point, ToolTipText = point.ItemId ?? string.Join(" / ", point.BrowsePath),
                        ForeColor = added ? UiTheme.MutedText : UiTheme.Text };
                    target.Add(node);
                    if (point.ItemId is null) node.Nodes.Add(new TreeNode(MonitoringUi.Text("展开加载点位…")));
                    else if (_checked.ContainsKey(point.ItemId))
                    { _checking = true; try { node.Checked = true; } finally { _checking = false; } }
                }
                if (parent is not null) _loaded.Add(parent);
            }
            finally { _tree.EndUpdate(); }
            UpdateSelection();
        }
        catch (OperationCanceledException) when (_lifetime.IsCancellationRequested) { }
        catch (Exception exception)
        { if (!IsDisposed && !_lifetime.IsCancellationRequested) { _notice = MonitoringUi.ErrorMessage(exception); UpdateSelection(); } }
        finally { _loading = false; if (!IsDisposed) _add.Enabled = _checked.Count > 0; }
    }

    private void UpdateSelection()
    {
        _status.Text = $"{MonitoringUi.Text("已勾选点位")}: {_checked.Count} / {_remaining}";
        if (_notice.Length > 0) _status.Text += "\r\n" + _notice;
        _browseGuide.SetTopic(_notice.Length > 0 ? GuideTopic.Read : null);
        _add.Enabled = !_loading && _checked.Count > 0;
    }
    private void CopySelectedNode() => MonitoringUi.Try(this, () =>
    { if (_tree.SelectedNode?.Tag is OpcNode node) Clipboard.SetText(node.ItemId ?? node.Name); });
    private static IEnumerable<TreeNode> AllNodes(TreeNodeCollection nodes)
    {
        foreach (TreeNode node in nodes) { yield return node; foreach (var child in AllNodes(node.Nodes)) yield return child; }
    }
    protected override void Dispose(bool disposing)
    {
        if (disposing && !_resourcesDisposed)
        { _resourcesDisposed = true; _lifetime.Cancel(); _lifetime.Dispose(); _tree.ContextMenuStrip?.Dispose(); }
        base.Dispose(disposing);
    }
}
