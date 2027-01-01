using DComEasy.App.Monitoring;
using DComEasy.Core.Connections;
using DComEasy.Core.Monitoring;

internal static partial class Program
{
    private static void CheckMonitoringPointSelection()
    {
        System.Threading.ThreadExceptionEventHandler uiError = (_, e) =>
        { Console.WriteLine(e.Exception); Failures.Add(e.Exception.ToString()); };
        Application.ThreadException += uiError;
        try
        {
        var assembly = typeof(MonitoringPage).Assembly;
        var server = new MonitoringServer("point-browser", 135, "Test.Opc", null);
        var draft = new MonitoringTaskDraft(Guid.NewGuid(), "point selection", [new("A", "A"), new("B", "B"), new("C", "C")],
            1, new(true, "B", NumericComparison.LessThan, 1), 30, 30, "", DateTimeOffset.UtcNow, server);
        var editorType = assembly.GetType("DComEasy.App.Monitoring.MonitoringTaskEditorDialog")!;
        using var editor = (Form)Activator.CreateInstance(editorType, PrivateInstance, null, [draft, null], null)!;
        var grid = Field<DataGridView>(editor, "_points");
        var selected = grid.Columns.OfType<DataGridViewCheckBoxColumn>().SingleOrDefault();
        Check(selected is not null && grid.Columns.Contains("Number"), "task points must support explicit batch checks and visible row numbers");
        if (selected is not null && grid.Columns.Contains("Number"))
        {
            editor.Show(); Application.DoEvents();
            var remove = Descendants(editor).OfType<Button>().Single(button => button.Text == "移除点位" || button.Text == "Remove points");
            Check(!remove.Enabled, "text selection alone must not enable batch removal");
            typeof(DataGridView).GetMethod("OnColumnHeaderMouseClick", PrivateInstance)!.Invoke(grid,
                [new DataGridViewCellMouseEventArgs(selected.Index, -1, 4, 4, new MouseEventArgs(MouseButtons.Left, 1, 4, 4, 0))]);
            Check(grid.Rows.Cast<DataGridViewRow>().All(row => row.Cells["Selected"].Value is true), "point checkbox header must select all rows");
            typeof(DataGridView).GetMethod("OnColumnHeaderMouseClick", PrivateInstance)!.Invoke(grid,
                [new DataGridViewCellMouseEventArgs(selected.Index, -1, 4, 4, new MouseEventArgs(MouseButtons.Left, 1, 4, 4, 0))]);
            Check(grid.Rows.Cast<DataGridViewRow>().All(row => row.Cells["Selected"].Value is false), "point checkbox header must clear every row");
            grid.CurrentCell = grid.Rows[2].Cells["ItemId"];
            ClickMonitoringDestination(grid, selected.Index, 0);
            ClickMonitoringDestination(grid, selected.Index, 1);
            remove.PerformClick();
            Check(grid.Rows.Count == 1 && Equals(grid.Rows[0].Cells["ItemId"].Value, "C")
                  && Equals(grid.Rows[0].Cells["Number"].Value, 1), "batch removal must affect checked rows only and renumber survivors");
            Check(Field<ComboBox>(editor, "_triggerPoint").SelectedIndex == -1,
                "removing the trigger point must clear the obsolete trigger selection");
            Check(grid.ContextMenuStrip is not null && grid.ClipboardCopyMode != DataGridViewClipboardCopyMode.Disable,
                "point checks must not remove text copying");
            editor.Close();
        }

        var pickerType = assembly.GetType("DComEasy.App.Monitoring.MonitoringPointPickerDialog");
        var sessionType = assembly.GetType("DComEasy.App.Monitoring.MonitoringPointBrowserSession");
        Check(pickerType is not null && sessionType is not null, "Add points must provide a server tree picker instead of manual ItemID entry");
        if (pickerType is null || sessionType is null) return;
        var paths = new List<string>();
        Func<IReadOnlyList<string>, CancellationToken, Task<OpcNodeResult>> browse = (path, token) =>
        {
            paths.Add(string.Join("/", path));
            return Task.FromResult(path.Count == 0 ? new OpcNodeResult([
                new(1, null, "Area", null) { BrowsePath = ["Area"] }, new(2, null, "Existing A", "A"), new(3, null, "Root C", "C")])
                : new OpcNodeResult([new(1, null, "Child B", "B"), new(2, null, "Duplicate C", "C")]));
        };
        var session = Activator.CreateInstance(sessionType, [server, browse])!;
        using var picker = (Form)Activator.CreateInstance(pickerType, PrivateInstance, null,
            [session, new MonitoringPoint[] { new("A", "A") }, 3], null)!;
        picker.Show(); Application.DoEvents();
        var tree = Descendants(picker).OfType<TreeView>().Single();
        Check(tree.CheckBoxes && tree.Nodes.Count == 3, "picker must load the connected server root with multi-select checkboxes");
        if (tree.Nodes.Count == 3)
        {
            void ClickTreeName(TreeNode node, MouseButtons button = MouseButtons.Left)
            {
                var x = 80 + node.Level * tree.Indent;
                var y = node.Bounds.Top + node.Bounds.Height / 2;
                // Exercise the actual application hit-testing and Before/AfterCheck handlers;
                // native TreeView mouse tracking requires an active input desktop.
                tree.GetType().GetMethod("OnMouseDown", PrivateInstance)!.Invoke(tree,
                    [new MouseEventArgs(button, 1, x, y, 0)]);
                Application.DoEvents();
            }
            ClickTreeName(tree.Nodes[2]);
            Check(tree.Nodes[2].Checked, "clicking a tag name must check it without targeting the checkbox");
            ClickTreeName(tree.Nodes[2]);
            Check(!tree.Nodes[2].Checked, "clicking a checked tag name again must uncheck it");
            ClickTreeName(tree.Nodes[1]);
            Check(!tree.Nodes[1].Checked, "name clicks must not bypass the already-added tag restriction");
            ClickTreeName(tree.Nodes[2], MouseButtons.Right);
            Check(!tree.Nodes[2].Checked, "right-clicking a tag name for copying must not check it");
            tree.ContextMenuStrip?.Close();
            ClickTreeName(tree.Nodes[0]);
            Check(!tree.Nodes[0].Checked, "branch name clicks must not select a non-sampleable tag");
            tree.Nodes[1].Checked = true;
            Check(!tree.Nodes[1].Checked, "already-added tags must be marked and unselectable");
            tree.Nodes[2].Checked = true;
            tree.Nodes[0].Expand(); Application.DoEvents();
            Check(paths.SequenceEqual(new[] { "", "Area" }) && tree.Nodes[0].Nodes.Count == 2,
                "expanding a branch must browse its exact path without losing checks from other branches");
            Check(tree.Nodes[0].IsExpanded, "successful branch browsing must actually expose its children to the user");
            tree.Nodes[0].Checked = true;
            Check(!tree.Nodes[0].Checked, "branches are navigation nodes, not sampleable tags");
            tree.Nodes[0].Nodes[0].Checked = true;
            tree.Nodes[0].Nodes[1].Checked = true;
            ((Button)picker.AcceptButton!).PerformClick();
            var points = (IReadOnlyList<MonitoringPoint>)pickerType.GetProperty("SelectedPoints", PrivateInstance)!.GetValue(picker)!;
            Check(points.Count == 2 && points.Select(point => point.ItemId).ToHashSet().SetEquals(["B", "C"]),
                "picker must return unique checked tags across branches, excluding already-added tags");
        }
        picker.Close();
        using var limited = (Form)Activator.CreateInstance(pickerType, PrivateInstance, null, [session, Array.Empty<MonitoringPoint>(), 1], null)!;
        limited.Show(); Application.DoEvents();
        var limitedTree = Descendants(limited).OfType<TreeView>().Single();
        limitedTree.Nodes[2].Checked = true; limitedTree.Nodes[0].Expand(); Application.DoEvents();
        limitedTree.Nodes[0].Nodes[0].Checked = true;
        Check(!limitedTree.Nodes[0].Nodes[0].Checked && Field<TextBox>(limited, "_status").Text.Contains("64"),
            "selection beyond task capacity must be rejected with explicit feedback");
        limited.Close();
        Func<IReadOnlyList<string>, CancellationToken, Task<OpcNodeResult>> partialBrowse = (path, token) => Task.FromResult(
            path.Count == 0 ? new OpcNodeResult([new(1, null, "Area", null) { BrowsePath = ["Area"] }])
                : new OpcNodeResult([new(1, null, "Available A", "A")], Truncated: true));
        var partialSession = new MonitoringPointBrowserSession(server, partialBrowse);
        using var partial = (Form)Activator.CreateInstance(pickerType, PrivateInstance, null,
            [partialSession, Array.Empty<MonitoringPoint>(), 64], null)!;
        partial.Show(); Application.DoEvents();
        var partialTree = Descendants(partial).OfType<TreeView>().Single();
        partialTree.Nodes[0].Expand(); Application.DoEvents();
        Check(partialTree.Nodes[0].IsExpanded && Field<TextBox>(partial, "_status").Text.Length > 20,
            "truncated branch results must remain visible with an explicit incomplete-list warning");
        partial.Close();

        var emptyDraft = draft with { Points = [], Trigger = null, PointSourceServer = null };
        var expectedUnset = false;
        Func<MonitoringServer?, CancellationToken, Task<MonitoringPointBrowserSession>> provider = (expected, token) =>
        { expectedUnset = expected is null; return Task.FromResult(new MonitoringPointBrowserSession(server, browse)); };
        using var configured = (Form)Activator.CreateInstance(editorType, PrivateInstance, null, [emptyDraft, null, provider], null)!;
        configured.Show(); Application.DoEvents();
        using var choose = new System.Windows.Forms.Timer { Interval = 20 };
        choose.Tick += (_, _) =>
        {
            var dialog = Application.OpenForms.Cast<Form>().FirstOrDefault(form => form.GetType() == pickerType && form.Modal);
            if (dialog is null) return;
            choose.Stop();
            var nodes = Descendants(dialog).OfType<TreeView>().Single();
            nodes.Nodes[2].Checked = true; ((Button)dialog.AcceptButton!).PerformClick();
        };
        choose.Start();
        Descendants(configured).OfType<Button>().Single(button => button.Text is "添加点位" or "Add points").PerformClick();
        Application.DoEvents();
        editorType.GetMethod("Save", PrivateInstance)!.Invoke(configured, null);
        var saved = (MonitoringTaskDraft)editorType.GetProperty("Definition", PrivateInstance)!.GetValue(configured)!;
        Check(expectedUnset && saved.PointSourceServer == server && saved.Points.Single().ItemId == "C"
              && saved.Points.Single().Name == "Root C", "tree selection must bind the first server to an empty task and preserve tag display names");
        configured.Close();
        }
        finally { Application.ThreadException -= uiError; }
    }
}
