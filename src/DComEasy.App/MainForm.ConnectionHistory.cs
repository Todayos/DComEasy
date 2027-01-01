using DComEasy.Core.Localization;

namespace DComEasy.App;

public partial class MainForm
{
    private readonly ConnectionHistoryStore _connectionHistoryStore;
    private readonly List<ConnectionHistoryEntry> _connectionHistory = [];
    private ConnectionHistoryEntry? _pendingConnectionHistory;
    private ConnectionHistoryEntry? _currentConnection;
    private DataGridView _connectionHistoryGrid = null!;
    private ConnectionDetailsBox _connectionHistoryDetails = null!;

    private TabPage BuildConnectionHistory()
    {
        var page = Page(() => UiText.Get("App.History.Title"));
        _connectionHistoryGrid = new TextSelectableDataGridView
        {
            Name = "ConnectionHistoryGrid", Dock = DockStyle.Fill, ReadOnly = true,
            AllowUserToAddRows = false, AllowUserToDeleteRows = false, RowHeadersVisible = false,
            MultiSelect = false
        };
        UiTheme.StyleGrid(_connectionHistoryGrid, fullRowSelection: true);
        foreach (var (name, key, weight) in new[]
        {
            ("Time", "App.History.Time", 30), ("Host", "App.History.Host", 25),
            ("Server", "App.History.Server", 30), ("Result", "App.History.Result", 15)
        })
            _connectionHistoryGrid.Columns.Add(UiBindings.Bind(new DataGridViewTextBoxColumn
            {
                Name = name, AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill,
                FillWeight = weight, SortMode = DataGridViewColumnSortMode.NotSortable
            }, "HeaderText", () => UiText.Get(key)));
        _connectionHistoryDetails = new ConnectionDetailsBox("ConnectionHistoryDetails");
        var menu = new ContextMenuStrip(components!) { Font = UiTheme.BodyFont() };
        var restore = UiBindings.Bind(new ToolStripMenuItem { Name = "RestoreConnection" }, "Text",
            () => UiText.Get("App.History.Restore"));
        var delete = UiBindings.Bind(new ToolStripMenuItem { Name = "DeleteConnection" }, "Text",
            () => UiText.Get("App.History.Delete"));
        restore.Click += (_, _) => RestoreSelectedConnection();
        delete.Click += (_, _) => DeleteSelectedConnection();
        menu.Items.AddRange([restore, delete]);
        _connectionHistoryGrid.ContextMenuStrip = menu;
        _connectionHistoryGrid.CellMouseDown += (_, e) =>
        {
            if (e.Button != MouseButtons.Right) return;
            if (e.RowIndex >= 0 && e.ColumnIndex >= 0 && _connectionHistoryGrid[e.ColumnIndex, e.RowIndex].Selected) return;
            _connectionHistoryGrid.ClearSelection();
            _connectionHistoryGrid.CurrentCell = e.RowIndex < 0 ? null
                : _connectionHistoryGrid.Rows[e.RowIndex].Cells[Math.Max(0, e.ColumnIndex)];
            if (e.RowIndex >= 0) _connectionHistoryGrid.Rows[e.RowIndex].Selected = true;
        };
        menu.Opening += (_, e) =>
        {
            e.Cancel = _connectionHistoryGrid.CurrentRow?.Tag is not ConnectionHistoryEntry;
            restore.Enabled = delete.Enabled = !_isBusy && !e.Cancel;
        };
        page.Controls.Add(StackTables("HistorySplitter", _connectionHistoryGrid, SlimRichTextBoxHost.Create(_connectionHistoryDetails),
            minUpper: 96, minLower: 84, defaultHeight: height => height * 45 / 100, gap: 10));
        // SelectionChanged may still expose the previous CurrentRow.
        _connectionHistoryGrid.CurrentCellChanged += (_, _) => RenderConnectionHistoryDetails();
        UiBindings.BindAction(page, "HistoryLanguage", RenderConnectionHistory);
        return page;
    }

    private void LoadConnectionHistory()
    {
        _connectionHistory.AddRange(_connectionHistoryStore.Read(exception =>
            AppendLog(UiText.Get("App.History.LoadFailed", exception.Message))));
        RenderConnectionHistory();
        if (_connectionHistory.FirstOrDefault() is { } latest)
            RestoreConnectionInputs(latest, restoreUser: string.IsNullOrWhiteSpace(UserName));
    }

    private void RestoreSelectedConnection()
    {
        if (_isBusy || _connectionHistoryGrid.CurrentRow?.Tag is not ConnectionHistoryEntry entry) return;
        RestoreConnectionInputs(entry);
        _connectionResultsTabs.SelectedIndex = 0;
        HostTextBox.Focus();
    }


    private void DeleteSelectedConnection()
    {
        if (_isBusy || _connectionHistoryGrid.CurrentRow?.Tag is not ConnectionHistoryEntry entry) return;
        var row = _connectionHistoryGrid.CurrentRow;
        var rowIndex = row.Index;
        var firstIndex = _connectionHistoryGrid.FirstDisplayedScrollingRowIndex;
        var firstRow = firstIndex >= 0 ? _connectionHistoryGrid.Rows[firstIndex] : null;
        var horizontalOffset = _connectionHistoryGrid.HorizontalScrollingOffset;
        try { _connectionHistoryStore.Delete(entry.Id); }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            AppendLog(UiText.Get("App.History.DeleteFailed", exception.Message));
            return;
        }
        _connectionHistory.RemoveAll(item => item.Id == entry.Id);
        _connectionHistoryGrid.Rows.Remove(row);
        if (_connectionHistoryGrid.Rows.Count > 0)
        {
            if (_connectionHistoryGrid.CurrentCell is null)
                _connectionHistoryGrid.CurrentCell = _connectionHistoryGrid.Rows[
                    Math.Min(rowIndex, _connectionHistoryGrid.Rows.Count - 1)].Cells[0];
            if (firstIndex >= 0)
                _connectionHistoryGrid.FirstDisplayedScrollingRowIndex = firstRow?.DataGridView == _connectionHistoryGrid
                    ? firstRow.Index : Math.Min(firstIndex, _connectionHistoryGrid.Rows.Count - 1);
            _connectionHistoryGrid.HorizontalScrollingOffset = horizontalOffset;
        }
        RenderConnectionHistoryDetails();
    }

    private void RestoreConnectionInputs(ConnectionHistoryEntry entry, bool restoreUser = true)
    {
        // A password already loaded for another account must not follow the restored username.
        if (restoreUser && !string.Equals(UserName, entry.UserName, StringComparison.OrdinalIgnoreCase))
        {
            ClearPasswords();
            UserNameTextBox.Text = entry.UserName;
        }
        HostTextBox.Text = entry.Host;
        PortTextBox.Text = entry.Port;
        ProgIdTextBox.Text = entry.ProgId;
        ClsidTextBox.Text = entry.Clsid;
    }

    private void BeginConnectionHistory() => _pendingConnectionHistory = new(Guid.NewGuid(), DateTimeOffset.Now,
        HostTextBox.Text, PortTextBox.Text, ProgIdTextBox.Text, ClsidTextBox.Text, UserName, false, "");

    private void SaveConnectionHistory(ConnectionHistoryEntry? entry)
    {
        if (entry is null || entry.Id != _pendingConnectionHistory?.Id) return;
        _pendingConnectionHistory = null;
        _connectionHistory.Insert(0, entry);
        try { _connectionHistoryStore.Save(entry); }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        { AppendLog(UiText.Get("App.History.SaveFailed", exception.Message)); }
        RenderConnectionHistory();
    }

    private void RenderConnectionHistory()
    {
        var selected = (_connectionHistoryGrid.CurrentRow?.Tag as ConnectionHistoryEntry)?.Id;
        _connectionHistoryGrid.Rows.Clear();
        foreach (var entry in _connectionHistory)
        {
            var index = _connectionHistoryGrid.Rows.Add(entry.StartedAt.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss"),
                entry.Host, string.IsNullOrWhiteSpace(entry.Clsid) ? entry.ProgId : entry.Clsid,
                UiText.Get(entry.CancelledAfter.HasValue ? "App.Progress.Cancelled"
                    : entry.Success ? "App.History.Success" : "App.History.Failure"));
            var row = _connectionHistoryGrid.Rows[index];
            row.Tag = entry;
            if (entry.Id == selected) _connectionHistoryGrid.CurrentCell = row.Cells[0];
        }
        if (_connectionHistoryGrid.CurrentCell is null && _connectionHistoryGrid.Rows.Count > 0)
            _connectionHistoryGrid.CurrentCell = _connectionHistoryGrid.Rows[0].Cells[0];
        RenderConnectionHistoryDetails();
    }

    private void RenderConnectionHistoryDetails()
    {
        var entry = _connectionHistoryGrid.CurrentRow?.Tag as ConnectionHistoryEntry;
        // A language switch can re-render the current attempt without rewriting history files.
        if (entry is not null && entry.Id == _currentConnection?.Id) entry = _currentConnection;
        if (entry is null) _connectionHistoryDetails.Clear();
        else _connectionHistoryDetails.ShowReport(entry, entry.Details, entry.Success);
    }
}
