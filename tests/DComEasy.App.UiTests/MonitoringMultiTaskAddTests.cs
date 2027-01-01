using DComEasy.App;
using DComEasy.App.Monitoring;
using DComEasy.Core.Monitoring;

internal static partial class Program
{
    private static void CheckMonitoringMultiTaskAdd()
    {
        // A current row must never substitute for checks, and checking another row must retain earlier checks.
        var server = new MonitoringServer("monitoring-test", 135, "Test.Opc", null);
        var first = new MonitoringTaskDraft(Guid.NewGuid(), "first destination", [new("original A", "A")],
            3, null, 20, 40, "original output", DateTimeOffset.UtcNow, server);
        var second = first with { TaskId = Guid.NewGuid(), Name = "second destination", Points = [], PointSourceServer = null };
        var foreign = first with { TaskId = Guid.NewGuid(), Name = "foreign destination", PointSourceServer = server with { Port = 136 } };
        var type = typeof(MonitoringPage).Assembly.GetType("DComEasy.App.Monitoring.AddToMonitoringTaskDialog")!;
        using (var dialog = (Form)Activator.CreateInstance(type, PrivateInstance, null,
                   [server, new MonitoringTaskDraft[] { first, second, foreign }], null)!)
        {
            var grid = Descendants(dialog).OfType<DataGridView>().Single();
            var add = (Button)dialog.AcceptButton!;
            Check(grid.Rows.Count == 2, "the destination picker must include matching and unset servers, excluding another server");
            Check(grid.GetType().Name == "TextSelectableDataGridView" && grid.ContextMenuStrip is not null,
                "destination task names must remain selectable and copyable with the existing right-click menu");
            Check(!add.Enabled, "Add must remain disabled until a task is explicitly checked, even when a current row exists");
            var selected = grid.Columns.OfType<DataGridViewCheckBoxColumn>().SingleOrDefault();
            Check(selected is not null, "the task destination picker must provide a checkbox column for selecting multiple tasks");
            if (selected is null) return;
            Check(grid.Rows.Cast<DataGridViewRow>().All(row => row.Cells[selected.Index].Value is false),
                "destination tasks must initially be unchecked");
            grid.CurrentCell = grid.Rows[0].Cells["Name"];
            Check(!add.Enabled, "highlighting task text must not check a destination or enable Add");
            ClickMonitoringDestination(grid, selected.Index, 0);
            ClickMonitoringDestination(grid, selected.Index, 1);
            Check(add.Enabled && grid.Rows.Cast<DataGridViewRow>().All(row => row.Cells[selected.Index].Value is true),
                "checking two destinations must retain both checks and enable Add");
            ClickMonitoringDestination(grid, selected.Index, 0);
            Check(grid.Rows[0].Cells[selected.Index].Value is false && grid.Rows[1].Cells[selected.Index].Value is true,
                "unchecking one destination must preserve every other checked task");
            ClickMonitoringDestination(grid, selected.Index, 0);
            dialog.Show(); add.PerformClick();
            var chosen = type.GetProperty("SelectedTasks", PrivateInstance)?.GetValue(dialog) as IReadOnlyList<MonitoringTaskDraft>;
            Check(dialog.DialogResult == DialogResult.OK && chosen is { Count: 2 }
                  && chosen.Select(task => task.TaskId).SequenceEqual(new[] { first.TaskId, second.TaskId }),
                "Add must return every checked task, not just the current row");
            dialog.Close();
        }

        // Removing the busy-state guard would let one of these three real states mutate an active task.
        var constructor = type.GetConstructors(PrivateInstance).FirstOrDefault(candidate => candidate.GetParameters().Length == 3);
        Check(constructor is not null, "the destination picker must accept current run states to disable active tasks");
        if (constructor is not null)
        {
            foreach (var collection in new[] { MonitoringCollectionState.Starting, MonitoringCollectionState.Waiting, MonitoringCollectionState.Collecting })
            {
                var state = new MonitoringRunState(first.TaskId, null, collection, MonitoringDetectionState.NotStarted, null, null, null, null);
                using var dialog = (Form)constructor.Invoke([server, new MonitoringTaskDraft[] { first, second }, new MonitoringRunState[] { state }]);
                var grid = Descendants(dialog).OfType<DataGridView>().Single();
                var checkbox = grid.Columns.OfType<DataGridViewCheckBoxColumn>().Single();
                ClickMonitoringDestination(grid, checkbox.Index, 0);
                Check(grid.Rows[0].Cells[checkbox.Index].Value is false && !((Button)dialog.AcceptButton!).Enabled,
                    $"a {collection} task must be uncheckable and must not enable Add");
                ClickMonitoringDestination(grid, checkbox.Index, 1);
                Check(grid.Rows[1].Cells[checkbox.Index].Value is true && ((Button)dialog.AcceptButton!).Enabled,
                    $"an idle task must remain selectable beside a {collection} task");
            }
        }

        CheckMonitoringMultiTaskAppend(server, first, second, partialFailure: false);
        CheckMonitoringMultiTaskAppend(server, first, second, partialFailure: true);
    }

    private static void ClickMonitoringDestination(DataGridView grid, int column, int row) =>
        typeof(DataGridView).GetMethod("OnCellClick", PrivateInstance)!.Invoke(grid, [new DataGridViewCellEventArgs(column, row)]);

    private static void CheckMonitoringMultiTaskAppend(MonitoringServer server, MonitoringTaskDraft first,
        MonitoringTaskDraft second, bool partialFailure)
    {
        // Appending from the picker snapshot would overwrite the edits made while the modal dialog is open.
        // Stopping after one validation error would prevent the other checked destination from being saved.
        var directory = Path.Combine(Path.GetTempPath(), "DComEasy-validation", "monitoring-validation",
            partialFailure ? "multi-task-partial-failure" : "multi-task-append");
        Directory.CreateDirectory(directory);
        var store = new MonitoringTaskStore(directory);
        first = first with { TaskId = Guid.NewGuid() };
        second = second with { TaskId = Guid.NewGuid() };
        if (partialFailure)
            first = first with { Points = Enumerable.Range(0, 64).Select(index => new MonitoringPoint("point " + index, "P" + index)).ToArray() };
        store.Save(first); store.Save(second);
        using var main = new MainForm(new NeverWrite(), new NeverProbe(), new Inspector());
        typeof(MainForm).GetField("_monitoringTaskStore", PrivateInstance)!.SetValue(main, store);
        Field<Control>(main, "HostTextBox").Text = server.Host;
        Field<TextBox>(main, "PortTextBox").Text = server.Port.ToString();
        Field<Control>(main, "ProgIdTextBox").Text = server.ProgId;
        Field<TextBox>(main, "ClsidTextBox").Text = "";
        main.Show();
        var pickerHandled = false;
        var errors = new List<string>();
        using var automate = new System.Windows.Forms.Timer { Interval = 10 };
        automate.Tick += (_, _) =>
        {
            var dialog = main.OwnedForms.FirstOrDefault(form => form.Modal);
            if (dialog is null) return;
            if (dialog.GetType().Name == "AddToMonitoringTaskDialog" && !pickerHandled)
            {
                pickerHandled = true;
                var grid = Descendants(dialog).OfType<DataGridView>().Single();
                var checkbox = grid.Columns.OfType<DataGridViewCheckBoxColumn>().Single();
                if (!partialFailure)
                {
                    store.Save(first with { Name = "edited while picker open", SamplingIntervalSeconds = 7,
                        PreTriggerSeconds = 15, PostTriggerSeconds = 25, OutputDirectory = "edited output",
                        Trigger = new(false, "A", NumericComparison.GreaterThan, 12),
                        Points = [new("original A", "A"), new("concurrent C", "C")] });
                }
                for (var row = 0; row < grid.Rows.Count; row++) ClickMonitoringDestination(grid, checkbox.Index, row);
                ((Button)dialog.AcceptButton!).PerformClick();
            }
            else if (dialog.GetType().Name == "SelectableMessageDialog")
            {
                var text = Descendants(dialog).OfType<TextBoxBase>().Select(control => control.Text).ToArray();
                Check(text.Length > 0, "each multi-task save error and partial-success report must use selectable, copyable text");
                errors.Add(string.Join("\n", text));
                dialog.DialogResult = DialogResult.OK; dialog.Close();
            }
        };
        try
        {
            automate.Start();
            typeof(MainForm).GetMethod("AddPointsToMonitoringTask", PrivateInstance)!.Invoke(main,
                [new MonitoringPoint[] { new("incoming A", "A"), new("incoming B", "B"), new("duplicate B", "B") }]);
            PumpUntil(() => pickerHandled && store.Read(_ => { }).First(task => task.TaskId == second.TaskId).Points.Count == 2,
                "every checked destination must receive the selected points, even after another destination fails");
            PumpUntil(() => Field<SemaphoreSlim>(main, "_monitoringChanges").CurrentCount == 1
                && (!partialFailure || errors.Count > 0), "multi-task append must finish all saves and report any failure");
            var saved = store.Read(_ => { });
            var savedSecond = saved.First(task => task.TaskId == second.TaskId);
            Check(savedSecond.Points.Select(point => point.ItemId).SequenceEqual(new[] { "A", "B" })
                  && savedSecond.Points[1].Name == "incoming B" && savedSecond.PointSourceServer == server,
                "each checked task must independently deduplicate incoming ItemIDs and use the selected point display name");
            var savedFirst = saved.First(task => task.TaskId == first.TaskId);
            if (partialFailure)
            {
                Check(savedFirst.Points.Count == 64, "a failed destination save must preserve its prior points");
                Check(errors.Any(error => error.Contains(first.Name, StringComparison.Ordinal)
                      && (error.Contains("1", StringComparison.Ordinal))
                      && (error.Contains("成功", StringComparison.Ordinal) || error.Contains("succeeded", StringComparison.OrdinalIgnoreCase))),
                    "partial failure must identify the failing task and report the successfully saved destination count");
            }
            else
            {
                Check(savedFirst.Points.Select(point => point.ItemId).SequenceEqual(new[] { "A", "C", "B" })
                      && savedFirst.Points[0].Name == "original A",
                    "append must merge with the latest saved points while preserving existing names and task order");
                Check(savedFirst.Name == "edited while picker open" && savedFirst.SamplingIntervalSeconds == 7
                      && savedFirst.PreTriggerSeconds == 15 && savedFirst.PostTriggerSeconds == 25
                      && savedFirst.OutputDirectory == "edited output" && savedFirst.Trigger?.Threshold == 12,
                    "adding points must preserve unrelated task configuration changed while the picker is open");
                Check(errors.Count == 0, "successful multi-task append must not display an error");
            }
        }
        finally
        {
            automate.Stop(); main.Close();
            store.Delete(first.TaskId); store.Delete(second.TaskId);
            if (!Directory.EnumerateFileSystemEntries(directory).Any()) Directory.Delete(directory);
        }
    }
}
