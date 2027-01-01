using DComEasy.Core.Connections;
using DComEasy.Core.Localization;

namespace DComEasy.App;

public partial class MainForm
{
    private readonly Dictionary<string, OpcNode> _opcMonitors = new(StringComparer.Ordinal);
    private bool _renderingOpcMonitor;

    private void InitializeOpcMonitor()
    {
        OpcValueGrid = new TextSelectableDataGridView
        {
            Name = "OpcValueGrid", Dock = DockStyle.Fill, ReadOnly = true, MultiSelect = true,
            AllowUserToAddRows = false, AllowUserToDeleteRows = false, RowHeadersVisible = false,
            ClipboardCopyMode = DataGridViewClipboardCopyMode.EnableAlwaysIncludeHeaderText
        };
        UiTheme.StyleGrid(OpcValueGrid, fullRowSelection: true);
        DataGridViewRow? highlightedRow = null;
        OpcValueGrid.CurrentCellChanged += (_, _) =>
        {
            var currentRow = OpcValueGrid.CurrentCell?.OwningRow;
            if (ReferenceEquals(highlightedRow, currentRow)) return;
            if (highlightedRow is not null) highlightedRow.DefaultCellStyle.BackColor = Color.Empty;
            highlightedRow = currentRow;
            if (highlightedRow is not null)
                highlightedRow.DefaultCellStyle.BackColor = OpcValueGrid.DefaultCellStyle.SelectionBackColor;
        };
        UiBindings.Bind(OpcValueGrid, "AccessibleName", () => UiText.Get("App.Monitor.Title"));
        OpcValueGrid.Columns.Add(new DataGridViewCheckBoxColumn
        {
            Name = "MonitorSelected", HeaderText = "", Width = 42, MinimumWidth = 42,
            AutoSizeMode = DataGridViewAutoSizeColumnMode.None,
            Frozen = true, Resizable = DataGridViewTriState.False,
            SortMode = DataGridViewColumnSortMode.NotSortable,
            TrueValue = true, FalseValue = false,
            DefaultCellStyle = new DataGridViewCellStyle { Alignment = DataGridViewContentAlignment.MiddleCenter, Padding = Padding.Empty }
        });
        UiBindings.Bind(OpcValueGrid.Columns["MonitorSelected"]!, "ToolTipText", () => UiText.Get("App.Monitor.CheckAll"));
        OpcValueGrid.CellClick += (_, e) =>
        {
            if (e.ColumnIndex == 0 && e.RowIndex >= 0) ToggleOpcMonitorCheck(e.RowIndex);
        };
        OpcValueGrid.ColumnHeaderMouseClick += (_, e) =>
        {
            if (e.ColumnIndex != 0 || e.Button != MouseButtons.Left) return;
            var check = OpcValueGrid.Rows.Cast<DataGridViewRow>().Any(row => row.Cells[0].Value is not true);
            foreach (DataGridViewRow row in OpcValueGrid.Rows) row.Cells[0].Value = check;
        };
        OpcValueGrid.CellValueChanged += (_, e) =>
        {
            if (e.ColumnIndex != 0 || _renderingOpcMonitor) return;
            OpcValueGrid.InvalidateCell(0, -1);
        };
        OpcValueGrid.CellPainting += (_, e) =>
        {
            if (e.ColumnIndex != 0 || e.RowIndex != -1 || e.Graphics is null) return;
            e.Paint(e.ClipBounds, DataGridViewPaintParts.Background | DataGridViewPaintParts.Border);
            var count = OpcValueGrid.Rows.Cast<DataGridViewRow>().Count(row => row.Cells[0].Value is true);
            var state = count == 0 ? System.Windows.Forms.VisualStyles.CheckBoxState.UncheckedNormal
                : count == OpcValueGrid.Rows.Count ? System.Windows.Forms.VisualStyles.CheckBoxState.CheckedNormal
                : System.Windows.Forms.VisualStyles.CheckBoxState.MixedNormal;
            var size = CheckBoxRenderer.GetGlyphSize(e.Graphics, state);
            CheckBoxRenderer.DrawCheckBox(e.Graphics, new Point(e.CellBounds.Left + (e.CellBounds.Width - size.Width) / 2,
                e.CellBounds.Top + (e.CellBounds.Height - size.Height) / 2), state);
            e.Handled = true;
        };
        foreach (var (name, key, width) in new[]
        {
            ("ItemId", "App.Monitor.Item", 190), ("Value", "App.Monitor.Value", 100),
            ("Quality", "App.Nodes.Quality", 164), ("Interval", "App.Monitor.Interval", 110),
            ("Timestamp", "App.Nodes.Timestamp", 190), ("ReadError", "App.Nodes.ReadError", 200)
        })
            OpcValueGrid.Columns.Add(UiBindings.Bind(new DataGridViewTextBoxColumn
            {
                Name = name, Width = width, MinimumWidth = width,
                AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill, FillWeight = width,
                SortMode = DataGridViewColumnSortMode.NotSortable
            }, "HeaderText", () => UiText.Get(key)));
        var menu = new ContextMenuStrip(components!) { Font = UiTheme.BodyFont() };
        var readOnce = UiBindings.Bind(new ToolStripMenuItem { Name = "ReadMonitorOnce" }, "Text",
            () => UiText.Get("App.Monitor.ReadOnce"));
        readOnce.Click += async (_, _) => await ReadSelectedMonitorsAsync();
        menu.Items.Add(readOnce);
        menu.Opening += (_, _) => readOnce.Enabled = !_isBusy && (!_opcWorkBusy || _opcAutoRefreshing)
            && _hasOpcTarget && OpcContextMonitors().Count > 0;
        InitializeOpcRefresh(menu);
        var stop = UiBindings.Bind(new ToolStripMenuItem { Name = "StopMonitoring" }, "Text",
            () => UiText.Get("App.Monitor.Stop"));
        stop.Click += (_, _) => SetOpcInterval(0);
        var remove = UiBindings.Bind(new ToolStripMenuItem { Name = "RemoveMonitor" }, "Text",
            () => UiText.Get("App.Monitor.Remove"));
        remove.Click += (_, _) => RemoveOpcMonitors(useContext: true);
        menu.Items.AddRange([stop, remove]);
        menu.Opening += (_, _) => stop.Visible = OpcContextMonitors().Any(node => _opcRefreshSchedule.Interval(node) > 0);
        menu.Opening += (_, _) => remove.Enabled = OpcContextMonitors().Count > 0;
        OpcValueGrid.ContextMenuStrip = menu;
        OpcValueGrid.CellMouseDown += (_, e) =>
        {
            if (e.Button != MouseButtons.Right || e.RowIndex < 0 || e.ColumnIndex < 0) return;
            OpcValueGrid.CurrentCell = OpcValueGrid[e.ColumnIndex, e.RowIndex];
            if (OpcValueGrid[e.ColumnIndex, e.RowIndex].Selected) return;
            OpcValueGrid.ClearSelection();
            OpcValueGrid.CurrentCell = OpcValueGrid.Rows[e.RowIndex].Cells[e.ColumnIndex];
            OpcValueGrid[e.ColumnIndex, e.RowIndex].Selected = true;
        };
        OpcValueGrid.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Space && OpcValueGrid.CurrentCell is { ColumnIndex: 0, RowIndex: >= 0 } cell)
            {
                ToggleOpcMonitorCheck(cell.RowIndex);
                e.Handled = true; e.SuppressKeyPress = true;
                return;
            }
            if (e.KeyCode != Keys.Delete) return;
            RemoveOpcMonitors(); e.Handled = true;
        };
    }

    private void InitializeOpcMonitorAdd(ContextMenuStrip menu)
    {
        var add = UiBindings.Bind(new ToolStripMenuItem { Name = "AddMonitor" }, "Text",
            () => UiText.Get("App.Monitor.Add"));
        add.Click += (_, _) =>
        {
            if (OpcNodesTree.SelectedNode?.Tag is not OpcNode node) return;
            if (node.ItemId is not null) AddOpcMonitor(node);
            else foreach (var child in _opcNodes.Where(child => child.ItemId is not null
                && child.BrowsePath.Take(node.BrowsePath.Count).SequenceEqual(node.BrowsePath))) AddOpcMonitor(child);
            RenderOpcMonitor();
            if (node.ItemId is not null) SelectOpcMonitor(node.ItemId);
            BindOpcStatusText(() => UiText.Get("App.Monitor.Hint"));
        };
        menu.Items.Insert(0, add);
        menu.Opening += (_, _) =>
        {
            add.Enabled = _hasOpcTarget && OpcNodesTree.SelectedNode?.Tag is OpcNode;
            add.Text = UiText.Get(OpcNodesTree.SelectedNode?.Tag is OpcNode { ItemId: null }
                ? "App.Monitor.AddLoaded" : "App.Monitor.Add");
        };
    }

    private void AddOpcMonitor(OpcNode node)
    {
        if (node.ItemId is { } id) _opcMonitors.TryAdd(id, node);
    }

    private void ToggleOpcMonitorCheck(int rowIndex)
    {
        var cell = OpcValueGrid.Rows[rowIndex].Cells["MonitorSelected"];
        cell.Value = cell.Value is not true;
    }

    private List<OpcNode> SelectedOpcMonitors() => OpcValueGrid.Rows.Cast<DataGridViewRow>()
        .Where(row => row.Cells["MonitorSelected"].Value is true).Select(row => row.Tag).OfType<OpcNode>().ToList();

    private List<OpcNode> OpcContextMonitors()
    {
        var row = OpcValueGrid.CurrentCell?.OwningRow;
        if (row?.Tag is not OpcNode node) return [];
        return row.Cells["MonitorSelected"].Value is true ? SelectedOpcMonitors() : [node];
    }

    private void SelectOpcMonitor(string itemId)
    {
        RenderOpcMonitor();
        var row = OpcValueGrid.Rows.Cast<DataGridViewRow>().FirstOrDefault(row => (row.Tag as OpcNode)?.ItemId == itemId);
        if (row is null) return;
        OpcValueGrid.ClearSelection();
        OpcValueGrid.CurrentCell = row.Cells["ItemId"];
        foreach (DataGridViewCell cell in row.Cells) cell.Selected = true;
    }

    private void RemoveOpcMonitors(bool useContext = false)
    {
        foreach (var node in useContext ? OpcContextMonitors() : SelectedOpcMonitors())
        {
            _opcMonitors.Remove(node.ItemId!);
            _opcRefreshSchedule.Set(node, null);
            _opcValues.Remove(node.ItemId!);
            _opcReadErrors.Remove(node.ItemId!);
        }
        if (!_opcAutoRefreshing || !_opcPollingItems.Any(IsActivelyMonitored)) _opcCancellation?.Cancel();
        RenderOpcMonitor();
    }

    private async Task ReadSelectedMonitorsAsync()
    {
        var items = OpcContextMonitors().Select(node => node.ItemId!).ToArray();
        if (items.Length == 0) return;
        await RunOpcOperationAsync(async token =>
        {
            foreach (var batch in items.Chunk(64))
            {
                token.ThrowIfCancellationRequested();
                _opcPollingItems = batch;
                try { await _presenter.RefreshOpcValuesAsync(batch, token); }
                finally { _opcPollingItems = []; }
            }
        });
    }

    private void RenderOpcMonitor()
    {
        if (_renderingOpcMonitor) return;
        _renderingOpcMonitor = true;
        try
        {
            // Update rows in place so polling preserves selection, scrolling and column widths.
            foreach (var row in OpcValueGrid.Rows.Cast<DataGridViewRow>().ToArray())
                if (row.Tag is OpcNode node && !_opcMonitors.ContainsKey(node.ItemId!)) OpcValueGrid.Rows.Remove(row);
            var rows = OpcValueGrid.Rows.Cast<DataGridViewRow>().Where(row => row.Tag is OpcNode)
                .ToDictionary(row => ((OpcNode)row.Tag!).ItemId!, StringComparer.Ordinal);
            foreach (var (id, node) in _opcMonitors)
            {
                if (!rows.TryGetValue(id, out var row))
                {
                    row = OpcValueGrid.Rows[OpcValueGrid.Rows.Add()];
                    row.Tag = node;
                    row.Cells["MonitorSelected"].Value = false;
                }
                _opcValues.TryGetValue(id, out var value);
                Set("ItemId", id);
                Set("Value", value?.Value ?? "—");
                Set("Quality", value is null ? "—" : UiText.Get((value.Quality & 0xC0) switch
                {
                    0xC0 => "App.Nodes.Good", 0x40 => "App.Nodes.Uncertain", _ => "App.Nodes.Bad"
                }) + $" (0x{value.Quality:X4})");
                Set("Timestamp", value?.Timestamp?.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss.fff") ?? "—");
                Set("Interval", _opcRefreshSchedule.Interval(node) is var seconds && seconds > 0
                    ? UiText.Get("App.Nodes.Seconds", seconds) : UiText.Get("App.Nodes.RefreshOff"));
                Set("ReadError", _opcReadErrors.TryGetValue(id, out var error) ? UiText.Render(error) : "");
                TextSelectableDataGridView.AttachGuide(row.Cells["ReadError"],
                    error is not null || value is not null && (value.Quality & 0xC0) != 0xC0 ? GuideTopic.Read : null);
                void Set(string column, string text)
                {
                    if (!Equals(row.Cells[column].Value, text)) row.Cells[column].Value = text;
                    row.Cells[column].ToolTipText = text;
                }
            }
        }
        finally { _renderingOpcMonitor = false; }
        _connectionSummaryRender?.Invoke();
        OpcValueGrid.InvalidateCell(0, -1);
        UpdateOpcNodeButtons();
    }

    private void ClearAllOpcMonitors()
    {
        foreach (var node in _opcMonitors.Values.ToArray())
        {
            _opcRefreshSchedule.Set(node, null);
            if (node.ItemId is { } id)
            {
                _opcValues.Remove(id);
                _opcReadErrors.Remove(id);
            }
        }
        _opcMonitors.Clear();
        _opcCancellation?.Cancel();
        RenderOpcMonitor();
    }

    private async Task RefreshAllOpcMonitorsAsync()
    {
        foreach (DataGridViewRow row in OpcValueGrid.Rows)
            row.Cells["MonitorSelected"].Value = true;
        if (OpcValueGrid.Rows.Count > 0) await ReadSelectedMonitorsAsync();
    }
}
