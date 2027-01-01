using DComEasy.App;
using DComEasy.Core.Common;
using DComEasy.Core.Configuration;
using DComEasy.Core.Connections;
using DComEasy.Core.Localization;
using DComEasy.Core.Users;

internal static partial class Program
{
    private static void CheckOpcNodes(string? screenshotDirectory = null)
    {
        var probe = new NodeProbe();
        var historyPath = Path.Combine(Path.GetTempPath(), "DComEasy.NodeTests.history");
        var languagePath = Path.Combine(Path.GetTempPath(), "DComEasy.NodeTests.language");
        Directory.CreateDirectory(historyPath);
        foreach (var file in Directory.EnumerateFiles(historyPath, "*.json")) File.Delete(file);
        File.WriteAllText(languagePath, "zh-CN");
        using var form = new MainForm(new NodeCoordinator(), probe, new Inspector(), new NodeCredentialStore(),
            languagePreferencePath: languagePath, connectionHistoryDirectory: historyPath);
        form.Show();
        Field<Button>(form, "ConnectionNavigationButton").PerformClick();
        Field<TextBox>(form, "HostTextBox").Text = "server";
        Field<Control>(form, "ProgIdTextBox").Text = "Test.Server";
        var test = Field<Button>(form, "TestConnectionButton");
        var tree = Field<TreeView>(form, "OpcNodesTree");
        Check(tree.DrawMode == TreeViewDrawMode.OwnerDrawAll
              && tree.ItemHeight == 28
              && tree.Indent == 24
              && !tree.ShowPlusMinus
              && !tree.ShowLines
              && tree.FullRowSelect,
            "the OPC node tree must use the design's Fluent owner-drawn rows, spacing, chevrons and full-row selection");
        var grid = Field<DataGridView>(form, "OpcValueGrid");
        var read = (ToolStripMenuItem)grid.ContextMenuStrip!.Items.Find("ReadMonitorOnce", false).Single();
        var search = Field<TextBox>(form, "OpcNodeSearch");
        Application.DoEvents();
        var originalParent = (TableLayoutPanel)grid.Parent!;
        var originalPosition = originalParent.GetPositionFromControl(grid);
        using (var resizeHost = new Form())
        {
            resizeHost.Controls.Add(grid);
            resizeHost.Show();
            foreach (var width in new[] { 1200, 1400, 700, 1200 })
            {
                resizeHost.ClientSize = new Size(width, 400);
                Application.DoEvents();
                var columnsWidth = grid.Columns.Cast<DataGridViewColumn>().Sum(column => column.Width);
                var minimumWidth = grid.Columns.Cast<DataGridViewColumn>().Sum(column => column.MinimumWidth);
                Check(grid.ClientSize.Width < minimumWidth ? columnsWidth > grid.ClientSize.Width
                    : Math.Abs(columnsWidth - grid.ClientSize.Width) <= 4,
                    $"monitor columns must fill expanded space and scroll in a narrow view: client={grid.ClientSize.Width}, columns={columnsWidth}");
            }
            originalParent.Controls.Add(grid, originalPosition.Column, originalPosition.Row);
        }
        Application.DoEvents();
        var inspections = Inspector.CallCount;
        Check(test.Enabled, "saved credentials must enable direct connection without diagnosis");
        test.PerformClick(); Wait();
        Check(Field<string>(form, "_connectionDiagnosticText").Contains("CLIENT\\opcuser")
            && File.ReadAllText(Directory.GetFiles(historyPath, "*.json").Single()).Contains("1234"),
            "execution context must appear in connection results and persisted history");
        Check(probe.Requests.Count == 2 && Inspector.CallCount == inspections, "connect and root browse must not diagnose");
        var summaryCount = form.Controls.Find("ConnectionSummaryNodes", true).Single();
        var access = form.Controls.Find("ConnectionSummaryAccessible", true).Single();
        var banner = form.Controls.Find("ConnectionSummaryBanner", true).Single();
        Check(summaryCount.Text == "1" && access.Text == UiText.Get("App.Connection.Normal"),
            "a successful automatic browse must count the root nodes");
        Check(tree.Nodes.Count == 1 && !tree.Nodes[0].IsExpanded && grid.Rows.Count == 0,
            "root tree must be collapsed and monitoring initially empty");
        tree.Nodes[0].Expand(); Wait();
        Check(summaryCount.Text == "3", "the summary must include lazily loaded children");
        Check(probe.Requests.Count == 3 && tree.Nodes[0].Nodes.Count == 2, "expansion must lazily fetch children");
        tree.SelectedNode = tree.Nodes[0].Nodes[0];
        Check(grid.Rows.Count == 0, "selecting a tree point must not add or read a monitor");
        Add(); Add();
        Check(grid.Rows.Count == 1 && probe.Requests.Count == 3 && Cell(0, "Value") == "—",
            "right-click adds a unique monitor without implicitly reading");
        tree.SelectedNode = tree.Nodes[0].Nodes[1]; Add();
        Check(grid.Rows.Count == 2, "multiple points must remain visible together");
        var textBoundsMethod = grid.GetType().GetMethod("GetTextBounds", PrivateInstance)!;
        var itemCell = grid.Rows[0].Cells["ItemId"];
        var originalTextBounds = (Rectangle)textBoundsMethod.Invoke(grid, [itemCell])!;
        grid.HorizontalScrollingOffset = 70;
        Application.DoEvents();
        var scrolledTextBounds = (Rectangle)textBoundsMethod.Invoke(grid, [itemCell])!;
        var appliedOffset = grid.HorizontalScrollingOffset;
        var monitorColumnsWidth = grid.Columns.Cast<DataGridViewColumn>().Sum(column => column.Width);
        Check(appliedOffset == 0
                ? monitorColumnsWidth <= grid.ClientSize.Width + 4
                  && scrolledTextBounds == originalTextBounds
                : scrolledTextBounds.Left == originalTextBounds.Left - appliedOffset
                  && scrolledTextBounds.Width == originalTextBounds.Width,
            "partially scrolled name text must move with the header without changing its layout width");
        grid.HorizontalScrollingOffset = 0;
        Application.DoEvents();
        grid.CurrentCell = grid.Rows[0].Cells["ItemId"];
        Check(grid.Rows[0].Cells["Value"].InheritedStyle.BackColor == grid.DefaultCellStyle.SelectionBackColor,
            "the current monitor row must use the shared selection background across its cells");
        grid.CurrentCell = grid.Rows[1].Cells["ItemId"];
        Check(grid.Rows[0].Cells["Value"].InheritedStyle.BackColor == grid.DefaultCellStyle.BackColor
            && grid.Rows[1].Cells["Value"].InheritedStyle.BackColor == grid.DefaultCellStyle.SelectionBackColor,
            "changing the current row must move the highlight without checking either row");
        CheckOpcCellCopy(grid, "ItemId", 0, "opaque");
        Check(grid.Columns["MonitorSelected"] is DataGridViewCheckBoxColumn { Frozen: true },
            "monitor selection must use a fixed checkbox column");
        Check(grid.Rows.Cast<DataGridViewRow>().All(row => row.Cells[0].Value is false),
            "new monitors must remain unchecked until explicitly selected");
        grid.CurrentCell = grid.Rows[0].Cells["ItemId"];
        Rate("Interval1");
        Check(Cell(0, "Interval") == UiText.Get("App.Nodes.Seconds", 1)
            && Cell(1, "Interval") == UiText.Get("App.Nodes.RefreshOff") && grid[0, 0].Value is false,
            "an unchecked current point must support its own refresh interval without checking it");
        grid[0, 1].Value = true;
        Rate("Interval2");
        Check(Cell(0, "Interval") == UiText.Get("App.Nodes.Seconds", 2)
            && Cell(1, "Interval") == UiText.Get("App.Nodes.RefreshOff"),
            "right-clicking an unchecked point must not change other checked points");
        Rate("Interval0");
        grid[0, 1].Value = false;
        HeaderCheck();
        Check(grid.Rows.Cast<DataGridViewRow>().All(row => row.Cells[0].Value is true),
            "header must explicitly select all initially unchecked monitors");
        HeaderCheck();
        Check(grid.Rows.Cast<DataGridViewRow>().All(row => row.Cells[0].Value is false),
            "header must clear every monitor check and disable reading");
        HeaderCheck();
        Check(grid.Rows.Cast<DataGridViewRow>().All(row => row.Cells[0].Value is true), "header must check all monitors");
        typeof(DataGridView).GetMethod("OnCellClick", PrivateInstance)!.Invoke(grid, [new DataGridViewCellEventArgs(0, 0)]);
        Check(grid[0, 0].Value is false && grid[0, 1].Value is true,
            "clicking one checkbox must leave other checks unchanged");
        HeaderCheck();
        Check(grid.Rows.Cast<DataGridViewRow>().All(row => row.Cells[0].Value is true),
            "header click from partial selection must check every point");
        CheckRows();
        var selectAllMonitors = grid.ContextMenuStrip!.Items.Find("SelectAll", false).Single();
        selectAllMonitors.PerformClick();
        Check(grid.Rows.Cast<DataGridViewRow>().All(row => row.Cells[0].Value is true),
            "monitor context select all must check all point checkboxes");
        grid[0, 0].Value = false;
        selectAllMonitors.PerformClick();
        selectAllMonitors.PerformClick();
        Check(grid.Rows.Cast<DataGridViewRow>().All(row => row.Cells[0].Value is true),
            "context select all must select partial checks and remain checked on repeated clicks");
        Rate("Interval5");
        Check(Cell(0, "Interval") == UiText.Get("App.Nodes.Seconds", 5) && Cell(1, "Interval") == Cell(0, "Interval"),
            "multi-selection must apply the same interval to all selected monitors");
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        probe.ReadGate = gate;
        var beforeGatedPoll = probe.Requests.Count;
        typeof(MainForm).GetMethod("RefreshDueOpcValuesAsync", PrivateInstance)!.Invoke(form, null);
        PumpUntil(() => probe.Requests.Count > beforeGatedPoll, "multi-point poll must start");
        var refreshSchedule = Field<OpcRefreshSchedule>(form, "_opcRefreshSchedule");
        Check(refreshSchedule.Due(probe.Requests[^1].ItemIds.Select(id => new OpcNode(-1, null, id, id)), DateTimeOffset.UtcNow).Count == 0,
            "fixed cadence must register a dispatched batch before its response arrives, without waiting for completion");
        CheckRows(0); grid.ClearSelection(); foreach (DataGridViewCell cell in grid.Rows[0].Cells) cell.Selected = true;
        var cancelledBeforeStop = probe.CancelledRequests;
        grid.ContextMenuStrip!.Show(grid, new Point(10, 10));
        grid.ContextMenuStrip.Items.OfType<ToolStripMenuItem>().Single(item => item.Name == "StopMonitoring").PerformClick();
        grid.ContextMenuStrip.Close();
        Check(probe.CancelledRequests == cancelledBeforeStop && Field<bool>(form, "_opcAutoRefreshing"),
            "stopping one point must not cancel other points in the same active poll");
        gate.SetResult(); Wait(); probe.ReadGate = null;
        Check(Cell(0, "Value") == "—" && Cell(1, "Value") == "23.5" && grid.Rows.Count == 2,
            "late results for a stopped point must be ignored while other points continue updating");
        CheckRows(1); grid.ClearSelection(); foreach (DataGridViewCell cell in grid.Rows[1].Cells) cell.Selected = true; Rate("Interval5");
        CheckRows(0); grid.ClearSelection(); foreach (DataGridViewCell cell in grid.Rows[0].Cells) cell.Selected = true;
        var before = probe.Requests.Count;
        typeof(MainForm).GetMethod("RefreshDueOpcValuesAsync", PrivateInstance)!.Invoke(form, null); Wait();
        Check(probe.Requests.Count == before + 1 && probe.Requests[^1].ItemIds.SequenceEqual(["opaque::channel/pressure"]),
            "polling must use only enabled monitored points");
        Check(Cell(1, "Value") == "23.5" && grid.Rows[0].Cells.Cast<DataGridViewCell>().All(cell => cell.Selected) && grid.Rows[1].Cells.Cast<DataGridViewCell>().All(cell => !cell.Selected),
            "polling must update values in place without disturbing selection");
        search.Text = "temp";
        CheckRows(1); grid.ClearSelection(); foreach (DataGridViewCell cell in grid.Rows[1].Cells) cell.Selected = true; Rate("Interval5");
        CheckRows(0); grid.ClearSelection(); foreach (DataGridViewCell cell in grid.Rows[0].Cells) cell.Selected = true;
        var toolbar = new[] { Field<Button>(form, "OpcRefreshButton"), test };
        var expectedEnabled = toolbar.Select(button => button.Enabled).ToArray();
        var enabledChanges = 0;
        EventHandler changed = (_, _) => enabledChanges++;
        foreach (var button in toolbar) button.EnabledChanged += changed;
        probe.Wait = true;
        var beforeSlowPoll = probe.Requests.Count;
        typeof(MainForm).GetMethod("RefreshDueOpcValuesAsync", PrivateInstance)!.Invoke(form, null);
        PumpUntil(() => probe.Requests.Count > beforeSlowPoll, "slow automatic poll must start");
        Check(enabledChanges == 0 && toolbar.Select(button => button.Enabled).SequenceEqual(expectedEnabled),
            "automatic polling must not toggle any toolbar button state");
        foreach (var button in toolbar) button.EnabledChanged -= changed;
        probe.Wait = false;
        read.PerformClick(); Wait();
        Check(!Field<bool>(form, "_opcAutoRefreshing") && probe.Requests[^1].ItemIds.SequenceEqual(["opaque::channel/temp"]),
            "manual read must preempt a slow automatic poll and read the selected point");
        search.Clear();
        CheckRows(0, 1); Rate("Interval0"); read.PerformClick(); Wait();
        Check(Cell(0, "Value") == "23.5" && Cell(1, "Quality").Contains("0x0040"),
            "manual batch read must show each point's value and quality");
        CheckRows();
        grid.CurrentCell = grid.Rows[1].Cells["ItemId"];
        var beforeReadOnce = probe.Requests.Count;
        read.PerformClick(); Wait();
        Check(probe.Requests.Count == beforeReadOnce + 1
            && probe.Requests[^1].ItemIds.SequenceEqual(["opaque::channel/pressure"])
            && grid[0, 1].Value is false && Cell(1, "Interval") == UiText.Get("App.Nodes.RefreshOff"),
            "read once must read an unchecked current point without enabling monitoring or checking it");
        CheckRows(0, 1);
        probe.FailRead = true; read.PerformClick(); Wait();
        Check(Cell(0, "Value") == "—" && Cell(0, "ReadError").Contains("read denied"),
            "per-point failures must remain visible in the monitoring list");
        Check(!form.Controls.Find("OpcNodeStatus", true).Any(),
            "the node page must not retain the scrollable status text box");
        probe.FailActivation = true; read.PerformClick(); Wait();
        Check(Cell(0, "ReadError").Contains("0x80004005") && Cell(0, "ReadError").Contains("DcomActivation")
            && Cell(0, "ReadError").Contains("native activation fixture") && Cell(0, "ReadError").Contains("1234"),
            "monitor errors must retain the complete failure in the copyable table");
        Check(access.Text == UiText.Get("App.Connection.ReadFailed") && summaryCount.Text == "3",
            "a failed read must flag access without losing the browsed node count");
        Check(!form.Controls.Find("OpcNodeHint", true).Any(),
            "the node page must not reserve space for a bottom node count");
        probe.FailActivation = false;
        probe.FailRead = false;
        CheckRows(0, 1); read.PerformClick(); Wait();
        Check(access.Text == UiText.Get("App.Connection.Normal"), "rereading the failed items must restore access");
        search.Text = "unopened::Item";
        typeof(Control).GetMethod("OnKeyDown", PrivateInstance)!.Invoke(search,
            [new KeyEventArgs(Keys.Enter)]); Wait();
        Check(grid.Rows.Count == 3 && probe.Requests[^1].ItemId == "unopened::Item",
            "full ItemID query must still work without browsing and add its result to monitoring");
        search.Clear();
        Field<Button>(form, "OpcRefreshButton").PerformClick(); Wait();
        Check(grid.Rows.Count == 3 && Cell(2, "Value") == "23.5", "refreshing the directory must preserve monitored points and values");
        probe.FailActivation = true;
        Field<Button>(form, "OpcRefreshButton").PerformClick(); Wait();
        Check(banner.Text == UiText.Get("App.Connection.BrowseFailed")
            && access.Text == banner.Text && summaryCount.Text == "—"
            && tree.Visible && Field<Button>(form, "OpcRefreshButton").Enabled,
            "a failed browse must report unavailable nodes and leave refresh usable");
        probe.FailActivation = false;
        CheckRows(0); read.PerformClick(); Wait();
        Check(access.Text != UiText.Get("App.Connection.Normal") && summaryCount.Text == "—",
            "reading an explicit ItemID cannot repair a failed directory browse");
        Field<Button>(form, "OpcRefreshButton").PerformClick(); Wait();
        Check(banner.Text == UiText.Get("App.Connection.Succeeded")
            && access.Text == UiText.Get("App.Connection.Normal") && summaryCount.Text == "1",
            "a successful retry must clear the browse error and update the count");
        probe.FailActivation = true;
        tree.Nodes[0].Expand(); Wait();
        Check(summaryCount.Text == "1" && access.Text != UiText.Get("App.Connection.Normal"),
            "a failed branch must keep its parent and flag the access error");
        probe.FailActivation = false;
        tree.Nodes[0].Expand(); Wait();
        Check(summaryCount.Text == "3" && access.Text == UiText.Get("App.Connection.Normal"),
            "a failed branch must be retryable");
        foreach (var language in new[] { "zh-CN", "en-US" })
        {
            var loadedCount = summaryCount.Text;
            SelectLanguage(Field<Control>(form, "LanguageSelectorControl"), language);
            form.Size = new Size(1080, 760); Application.DoEvents();
            var refresh = form.Controls.Find("RefreshTreeButton", true).Single();
            Check(refresh.Text == (language == "zh-CN" ? "刷新节点" : "Refresh nodes")
                && Field<Button>(form, "OpcRefreshButton").AccessibleName == refresh.Text,
                "label and accessible name must describe refreshing nodes in both languages");
            var header = Descendants(form).OfType<Label>().Single(label => label.Name == "OpcNodesHeader");
            Check(header.Text == UiText.Get("App.Nodes.Name") && header.Height == grid.ColumnHeadersHeight
                && header.RectangleToScreen(header.ClientRectangle).Top
                    >= search.RectangleToScreen(search.ClientRectangle).Bottom,
                "the tree header must remain below its search row and use the shared table-header height in both languages");
            Check(summaryCount.Text == loadedCount && access.Text == UiText.Get("App.Connection.Normal"),
                "changing languages must preserve the directory status");
            Check(grid.Rows.Count == 3 && grid.SelectionMode == DataGridViewSelectionMode.CellSelect,
                "language switching must retain the multi-select monitoring list");
            if (screenshotDirectory is not null)
            {
                if (tree.Nodes.Count > 0)
                {
                    tree.Nodes[0].Expand();
                    Wait();
                    if (tree.Nodes[0].Nodes.Count > 0)
                        tree.SelectedNode = tree.Nodes[0].Nodes[^1];
                    Application.DoEvents();
                }
                Directory.CreateDirectory(screenshotDirectory);
                using var shot = new Bitmap(form.Width, form.Height);
                form.DrawToBitmap(shot, new Rectangle(Point.Empty, form.Size));
                shot.Save(Path.Combine(screenshotDirectory, "opc-monitor-" + language + ".png"));
            }
        }
        probe.Wait = true;
        read.PerformClick(); Application.DoEvents();
        Check(!Field<bool>(form, "_isBusy") && tree.Enabled && !search.ReadOnly,
            "waiting for a monitoring read must leave the page interactive");
        Check(!form.UseWaitCursor && !grid.UseWaitCursor && grid.Cursor != Cursors.WaitCursor,
            "background monitoring must not put the form or monitoring list into waiting-cursor mode");
        CheckRows(2); grid.ClearSelection(); foreach (DataGridViewCell cell in grid.Rows[2].Cells) cell.Selected = true;
        grid.ContextMenuStrip!.Items.OfType<ToolStripMenuItem>().Single(item => item.Name == "RemoveMonitor").PerformClick(); Wait();
        Check(grid.Rows.Count == 2, "removing a monitor must cancel pending reads and keep it removed");
        probe.Wait = false;
        search.Text = "previous.server.tag";
        Field<TextBox>(form, "HostTextBox").Text = "different-server";
        Check(search.Text.Length == 0, "a stale filter must not hide the new server's root nodes");
        Check(banner.Text == UiText.Get("App.Connection.NotTested") && summaryCount.Text == "—" && access.Text == "—",
            "changing target must remove the old connection summary");
        Check(grid.Rows.Count == 0 && tree.Nodes.Count == 0, "changing target must clear the old monitoring session");
        Field<TextBox>(form, "PortTextBox").Text = "12345";
        Field<TextBox>(form, "ClsidTextBox").Text = "{11111111-2222-3333-4444-555555555555}";
        probe.FailConnection = true; test.PerformClick(); Wait();
        probe.TransportFailure = true; test.PerformClick(); Wait();
        var lastDetails = Field<RichTextBox>(form, "ConnectionLogTextBox").Text;
        Check(lastDetails.Contains("transport test failure") && lastDetails.Contains("12345")
            && lastDetails.Contains("{11111111-2222-3333-4444-555555555555}") && !lastDetails.Contains("test-password"),
            "the current result must include the target, error and port without credentials");
        var files = Directory.GetFiles(historyPath, "*.json");
        Check(files.Length == 3 && files.Select(File.ReadAllText).All(text => !text.Contains("test-password")),
            "only actual connection attempts must be saved without passwords");
        using (var reopened = new MainForm(new NodeCoordinator(), new NodeProbe(), new Inspector(), new NodeCredentialStore(),
            languagePreferencePath: languagePath, connectionHistoryDirectory: historyPath))
        {
            Check(Field<TextBox>(reopened, "HostTextBox").Text == "different-server"
                && Field<TextBox>(reopened, "PortTextBox").Text == "12345"
                && Field<Control>(reopened, "ProgIdTextBox").Text == "Test.Server"
                && Field<TextBox>(reopened, "ClsidTextBox").Text == "{11111111-2222-3333-4444-555555555555}"
                && Field<TextBox>(reopened, "PasswordTextBox").Text == "test-password",
                "startup must restore latest failed-test inputs and preserve credentials for the same user");
            reopened.Show(); Field<Button>(reopened, "ConnectionNavigationButton").PerformClick();
            Field<TabControl>(reopened, "_connectionResultsTabs").SelectedIndex = 1; Application.DoEvents();
            Check(Field<DataGridView>(reopened, "_connectionHistoryGrid").Rows.Count == 3
                && Field<RichTextBox>(reopened, "_connectionHistoryDetails").Text == lastDetails,
                "reopening a saved attempt must show the exact same details as the original result");
            var history = Field<DataGridView>(reopened, "_connectionHistoryGrid");
            Check(history.ContextMenuStrip!.Items.Cast<ToolStripItem>().Select(item => item.Name)
                .SequenceEqual(["RestoreConnection", "DeleteConnection"]),
                "history context menu must contain only restore and delete actions");
            CheckOpcCellCopy(history, "Host", 0, "different");
            history.CurrentCell = history.Rows[2].Cells[0];
            Check(Field<TextBox>(reopened, "HostTextBox").Text == "different-server", "selecting history alone must not change inputs");
            Field<TextBox>(reopened, "UserNameTextBox").Text = "another-user";
            Field<TextBox>(reopened, "PasswordTextBox").Text = "another-password";
            history.ContextMenuStrip!.Items.OfType<ToolStripMenuItem>().Single(item => item.Name == "RestoreConnection").PerformClick();
            Check(Field<TextBox>(reopened, "HostTextBox").Text == "server"
                && Field<TextBox>(reopened, "PortTextBox").Text == "135"
                && Field<TextBox>(reopened, "ClsidTextBox").Text == ""
                && Field<TextBox>(reopened, "UserNameTextBox").Text == "opcuser"
                && Field<TextBox>(reopened, "PasswordTextBox").Text == "",
                "explicit historical restore must restore the selected target and never reuse another user's password");

        }
        using (var currentUser = new MainForm(new NodeCoordinator(), new NodeProbe(), new Inspector(),
            new NodeCredentialStore("current-opc"), connectionHistoryDirectory: historyPath))
        {
            Check(currentUser.UserName == "current-opc" && currentUser.Password == "test-password"
                && Field<TextBox>(currentUser, "HostTextBox").Text == "different-server",
                "automatic target restore must not replace saved credentials with an older history account");
            Check(Field<Button>(currentUser, "TestConnectionButton").Enabled,
                "a different historical account must not disable direct testing at startup");
        }
        var missingCredentialProbe = new NodeProbe();
        using (var missingPassword = new MainForm(new NodeCoordinator(), missingCredentialProbe, new Inspector(),
            connectionHistoryDirectory: historyPath))
        {
            missingPassword.Show();
            Field<Button>(missingPassword, "ConnectionNavigationButton").PerformClick();
            var directTest = Field<Button>(missingPassword, "TestConnectionButton");
            Check(directTest.Enabled, "missing credentials must be explained on click instead of disabling the test button");
            var beforeInspection = Inspector.CallCount;
            directTest.PerformClick();
            PumpUntil(() => !Field<bool>(missingPassword, "_isBusy"), "input validation must finish");
            Check(missingCredentialProbe.Requests.Count == 0 && Inspector.CallCount == beforeInspection
                && Field<string>(missingPassword, "_connectionDiagnosticText").Contains("user.input"),
                "direct test must explain missing credentials without probing or requiring diagnosis");
        }
        for (var index = 0; index < 40; index++)
        {
            var id = Guid.NewGuid();
            File.WriteAllText(Path.Combine(historyPath, id.ToString("N") + ".json"),
                System.Text.Json.JsonSerializer.Serialize(new { Id = id, StartedAt = DateTimeOffset.Now.AddMinutes(-index),
                    Host = "scroll-fixture-" + index, Port = "135", ProgId = "Test.Server", Clsid = "",
                    UserName = "opcuser", Success = true, Details = "History scrolling fixture" }));
        }
        using (var deletion = new MainForm(new NodeCoordinator(), new NodeProbe(), new Inspector(), connectionHistoryDirectory: historyPath))
        {
            deletion.Show(); Field<Button>(deletion, "ConnectionNavigationButton").PerformClick();
            Field<TabControl>(deletion, "_connectionResultsTabs").SelectedIndex = 1; Application.DoEvents();
            var history = Field<DataGridView>(deletion, "_connectionHistoryGrid");
            var targetBeforeDelete = Field<TextBox>(deletion, "HostTextBox").Text;
            var count = history.Rows.Count;
            history.CurrentCell = history.Rows[0].Cells[0];
            // Right-click a different row must act on that row, not the previous selection.
            typeof(DataGridView).GetMethod("OnCellMouseDown", PrivateInstance, null, [typeof(DataGridViewCellMouseEventArgs)], null)!.Invoke(history,
                [new DataGridViewCellMouseEventArgs(0, count - 1, 5, 5, new MouseEventArgs(MouseButtons.Right, 1, 5, 5, 0))]);
            Check(history.CurrentRow!.Index == count - 1, "history right-click must select the clicked record");
            history.ContextMenuStrip!.Items.OfType<ToolStripMenuItem>().Single(item => item.Name == "DeleteConnection").PerformClick();
            Check(history.Rows.Count == count - 1 && Directory.GetFiles(historyPath, "*.json").Length == count - 1
                && Field<TextBox>(deletion, "HostTextBox").Text == targetBeforeDelete,
                "deleting a history row must remove its persisted record without changing current inputs");
            history.CurrentCell = history.Rows[20].Cells[0];
            history.FirstDisplayedScrollingRowIndex = 18;
            Application.DoEvents();
            var topRow = history.Rows[history.FirstDisplayedScrollingRowIndex];
            var retainedRow = history.Rows[19];
            var rowsBeforeDelete = history.Rows.Count;
            history.ContextMenuStrip!.Items.Find("DeleteConnection", false).Single().PerformClick();
            Application.DoEvents();
            Check(history.Rows.Count == rowsBeforeDelete - 1 && retainedRow.DataGridView == history
                && ReferenceEquals(history.Rows[history.FirstDisplayedScrollingRowIndex], topRow),
                "deleting history in a scrolled list must preserve existing rows and the visible top record");
            count--;
            using var afterDelete = new MainForm(new NodeCoordinator(), new NodeProbe(), new Inspector(), connectionHistoryDirectory: historyPath);
            Check(Field<DataGridView>(afterDelete, "_connectionHistoryGrid").Rows.Count == count - 1,
                "deleted records must remain absent after reopening");
        }
        foreach (var file in Directory.GetFiles(historyPath, "*.json")) File.Delete(file);
        File.Delete(languagePath);
        UiText.Select("zh-CN");
        void Wait() => PumpUntil(() => !Field<bool>(form, "_isBusy") && !Field<bool>(form, "_opcWorkBusy"), "OPC operation must finish");
        void Add() => tree.ContextMenuStrip!.Items.OfType<ToolStripMenuItem>().Single(item => item.Name == "AddMonitor").PerformClick();
        void HeaderCheck() => typeof(DataGridView).GetMethod("OnColumnHeaderMouseClick", PrivateInstance)!.Invoke(grid,
            [new DataGridViewCellMouseEventArgs(0, -1, 10, 10, new MouseEventArgs(MouseButtons.Left, 1, 10, 10, 0))]);
        void CheckRows(params int[] indexes)
        {
            foreach (DataGridViewRow row in grid.Rows) row.Cells["MonitorSelected"].Value = indexes.Contains(row.Index);
            if (indexes.Length > 0) grid.CurrentCell = grid.Rows[indexes[0]].Cells["ItemId"];
        }
        void Rate(string name) => grid.ContextMenuStrip!.Items.OfType<ToolStripMenuItem>().Single(item => item.Name == "OpcRefreshInterval")
            .DropDownItems.OfType<ToolStripMenuItem>().Single(item => item.Name == name).PerformClick();
        string Cell(int row, string column) => grid.Rows[row].Cells[column].Value?.ToString() ?? "";
    }

    private static void CheckOpcCellCopy(DataGridView grid, string column, int row, string prefix)
    {
        var cell = grid.Rows[row].Cells[column];
        grid.CurrentCell = cell;
        grid.Focus(); Application.DoEvents();
        var bounds = grid.GetCellDisplayRectangle(cell.ColumnIndex, row, true);
        var style = cell.InheritedStyle;
        var start = new Point(bounds.Left + style.Padding.Left + 1, bounds.Top + bounds.Height / 2);
        using var graphics = grid.CreateGraphics();
        using var format = (StringFormat)StringFormat.GenericTypographic.Clone();
        var width = graphics.MeasureString(prefix, style.Font!, int.MaxValue, format).Width;
        var end = new Point(start.X + (int)Math.Round(width) - 1, start.Y);
        typeof(Control).GetMethod("OnMouseDown", PrivateInstance)!.Invoke(grid,
            [new MouseEventArgs(MouseButtons.Left, 1, start.X, start.Y, 0)]);
        typeof(Control).GetMethod("OnMouseMove", PrivateInstance)!.Invoke(grid,
            [new MouseEventArgs(MouseButtons.Left, 0, end.X, end.Y, 0)]);
        typeof(Control).GetMethod("OnMouseUp", PrivateInstance)!.Invoke(grid,
            [new MouseEventArgs(MouseButtons.Left, 1, end.X, end.Y, 0)]);
        Check(grid.GetClipboardContent()?.GetText(TextDataFormat.UnicodeText) == prefix,
            grid.Name + " must support selecting and copying part of cell text");
        grid.ContextMenuStrip!.Show(grid, end); Application.DoEvents();
        Check(grid.ContextMenuStrip.Items.Find("CopySelection", false).Length == (grid.Name == "ConnectionHistoryGrid" ? 0 : 1)
            && grid.GetClipboardContent()?.GetText(TextDataFormat.UnicodeText) == prefix,
            grid.Name + " copy menu must preserve selected text alongside domain actions");
        grid.ContextMenuStrip.Close();
        typeof(Control).GetMethod("OnKeyDown", PrivateInstance)!.Invoke(grid, [new KeyEventArgs(Keys.Escape)]);
    }

    private sealed class NodeCoordinator : IConfigurationCoordinator
    {
        public Task<OperationResult<LocalUserCheck>> EnsureUserAsync(LocalCredential c, bool create, CancellationToken t) =>
            Task.FromResult(OperationResult<LocalUserCheck>.Success(new(c.UserName,
                SidValue.Parse("S-1-5-21-1-2-3-1001"), LocalUserState.Enabled, true)));
        public Task<OperationResult<ConfigurationPlan>> PlanAsync(ConfigurationRequest r, CancellationToken t) => throw new InvalidOperationException("must not configure");
        public Task<OperationResult<ConfigurationRunResult>> ExecuteAsync(Guid id, ConfigurationRequest r, CancellationToken t) => throw new InvalidOperationException("must not write");
    }

    private sealed class NodeProbe : IConnectionProbeLauncher
    {
        public List<ConnectionProbeRequest> Requests { get; } = [];
        public TaskCompletionSource? ReadGate { get; set; }
        public int CancelledRequests;
        public bool FailActivation { get; set; }
        public bool FailRead { get; set; }
        public int ReadQuality { get; init; } = 0x40;
        public bool Wait { get; set; }
        public bool FailConnection { get; set; }
        public bool TransportFailure { get; set; }
        public async Task<OperationResult<ConnectionProbeResult>> RunAsync(LocalCredential c, SidValue sid, ConnectionProbeRequest r, CancellationToken t)
        {
            using var registration = t.Register(() => Interlocked.Increment(ref CancelledRequests));
            Requests.Add(r);
            if (r.ItemIds.Count > 0 && ReadGate is { } gate) await gate.Task.WaitAsync(t);
            if (TransportFailure) return OperationResult<ConnectionProbeResult>.Failure(
                new("probe.transport", "test", "transport test failure", ErrorConfidence.Confirmed));
            if (FailActivation)
                return OperationResult<ConnectionProbeResult>.Success(ProbeErrorClassifier.Classify(
                    ProbeStage.DcomActivation, unchecked((int)0x80004005), TimeSpan.Zero)
                    with { ExecutionContext = Context, FailureDetail = "native activation fixture" });
            if (FailConnection && r.NodeOperation == OpcNodeOperation.None)
                return OperationResult<ConnectionProbeResult>.Success(new(false, ProbeStage.DcomActivation,
                    TimeSpan.FromSeconds(1), "0x80070005", "connection test failure", ErrorConfidence.Confirmed, "check access")
                    { ExecutionContext = Context, FailureDetail = "original activation denial" });
            if (Wait && r.NodeOperation != OpcNodeOperation.None) await Task.Delay(Timeout.Infinite, t);
            var result = r.NodeOperation switch
            {
                OpcNodeOperation.Browse => r.BrowsePath.Count == 0
                    ? new OpcNodeResult([new(0, null, "Channel 1", null) { BrowsePath = ["Channel 1"] }])
                    : new OpcNodeResult([new(0, null, "Temperature", "opaque::channel/temp") { BrowsePath = r.BrowsePath },
                        new(1, null, "Pressure", "opaque::channel/pressure") { BrowsePath = r.BrowsePath }]),
                OpcNodeOperation.Read when r.ItemIds.Count > 0 => new OpcNodeResult([])
                {
                    ReadResults = r.ItemIds.Select(id => FailRead ? new OpcItemReadResult(id, null, LocalizedText.Raw("read denied"))
                        : new OpcItemReadResult(id, new(id, "23.5", ReadQuality, DateTimeOffset.UtcNow))).ToArray()
                },
                OpcNodeOperation.Read => FailRead ? new OpcNodeResult([], Error: LocalizedText.Raw("read denied"))
                    : new OpcNodeResult([], new(r.ItemId!, "23.5", ReadQuality, DateTimeOffset.UtcNow)),
                _ => null
            };
            return OperationResult<ConnectionProbeResult>.Success(ProbeErrorClassifier.Succeeded(TimeSpan.Zero) with { NodeResult = result, ExecutionContext = Context });
        }
    }

    private static readonly ProbeExecutionContext Context = new(Guid.NewGuid(), DateTimeOffset.UtcNow, DateTimeOffset.UtcNow,
        "CLIENT", @"CLIENT\opcuser", "S-1-5-21-1", 1234, "OPC.Automation.Connect / ProgID");

    private sealed class NodeCredentialStore(string userName = "opcuser") : IOpcCredentialStore
    {
        public OperationResult<LocalCredential?> Read() => OperationResult<LocalCredential?>.Success(new(userName, "test-password"));
        public OperationResult<bool> Save(LocalCredential credential) => OperationResult<bool>.Success(true);
        public OperationResult<bool> Delete() => OperationResult<bool>.Success(true);
    }
}
