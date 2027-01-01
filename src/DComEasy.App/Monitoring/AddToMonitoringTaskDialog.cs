using DComEasy.Core.Monitoring;

namespace DComEasy.App.Monitoring;

internal sealed class AddToMonitoringTaskDialog : RoundedDialog
{
    internal IReadOnlyList<MonitoringTaskDraft> SelectedTasks { get; private set; } = [];
    internal bool CreateNew { get; private set; }

    internal AddToMonitoringTaskDialog(MonitoringServer server, IReadOnlyList<MonitoringTaskDraft> tasks)
        : this(server, tasks, []) { }

    internal AddToMonitoringTaskDialog(MonitoringServer server, IReadOnlyList<MonitoringTaskDraft> tasks, IReadOnlyList<MonitoringRunState> states)
    {
        Text = MonitoringUi.Text("添加到监测任务"); Size = new Size(760, 460);
        AutoScaleMode = AutoScaleMode.Dpi; AutoScaleDimensions = new SizeF(96, 96);
        FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; StartPosition = FormStartPosition.CenterParent;
        Font = UiTheme.BodyFont(); BackColor = UiTheme.Window;
        var grid = MonitoringUi.Grid(("Name", "任务名称", 220), ("Server", "目标服务器", 290), ("Points", "点位", 75));
        grid.Columns.Insert(0, new ThemedCheckBoxColumn
        {
            Name = "Selected", HeaderText = MonitoringUi.Text("选择"), Width = 68, ReadOnly = true,
            SortMode = DataGridViewColumnSortMode.NotSortable
        });
        grid.Columns["Server"]!.AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill;
        grid.Columns["Points"]!.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleCenter;
        var busy = states.Where(state => state.CollectionState is MonitoringCollectionState.Starting or MonitoringCollectionState.Waiting or MonitoringCollectionState.Collecting)
            .Select(state => state.TaskId).ToHashSet();
        foreach (var task in tasks.Where(task => task.PointSourceServer is null || task.PointSourceServer.Identity == server.Identity))
        {
            var row = grid.Rows.Add(false, task.Name, task.PointSourceServer?.Host ?? MonitoringUi.Text("使用当前连接"), task.Points.Count);
            grid.Rows[row].Tag = task;
            if (busy.Contains(task.TaskId)) grid.Rows[row].DefaultCellStyle.ForeColor = UiTheme.MutedText;
        }
        var add = MainForm.ActionButton(() => MonitoringUi.Text("添加"), primary: true);
        var create = MonitoringUi.Button("新建任务并带入所选点位…");
        var cancel = MonitoringUi.Button("取消"); cancel.DialogResult = DialogResult.Cancel;
        create.Click += (_, _) => { CreateNew = true; DialogResult = DialogResult.OK; };
        add.Click += (_, _) =>
        {
            SelectedTasks = grid.Rows.Cast<DataGridViewRow>().Where(row => row.Cells["Selected"].Value is true)
                .Select(row => (MonitoringTaskDraft)row.Tag!).Where(task => !busy.Contains(task.TaskId)).ToArray();
            if (SelectedTasks.Count > 0) DialogResult = DialogResult.OK;
        };
        add.Enabled = false;
        grid.CellClick += (_, e) =>
        {
            if (e.RowIndex < 0 || e.ColumnIndex != 0 || busy.Contains(((MonitoringTaskDraft)grid.Rows[e.RowIndex].Tag!).TaskId)) return;
            var cell = grid.Rows[e.RowIndex].Cells[0]; cell.Value = cell.Value is not true;
            add.Enabled = grid.Rows.Cast<DataGridViewRow>().Any(row => row.Cells[0].Value is true);
        };
        grid.KeyDown += (_, e) =>
        {
            if (e.KeyCode != Keys.Space || grid.CurrentCell?.ColumnIndex != 0) return;
            var row = grid.CurrentCell!.OwningRow!;
            if (!busy.Contains(((MonitoringTaskDraft)row.Tag!).TaskId))
            { row.Cells[0].Value = row.Cells[0].Value is not true; add.Enabled = grid.Rows.Cast<DataGridViewRow>().Any(item => item.Cells[0].Value is true); }
            e.Handled = true; e.SuppressKeyPress = true;
        };
        var body = new Panel { Dock = DockStyle.Fill, Padding = new Padding(20, 14, 20, 14) };
        body.Controls.Add(MainForm.Section(() => MonitoringUi.Text("任务列表"), SlimDataGridViewHost.Create(grid), icon: AppIcon.Table));
        var actions = new DialogFooter(add, cancel, create);
        Controls.Add(body); Controls.Add(actions); Controls.Add(new DialogHeader(Text, AppIcon.List) { Dock = DockStyle.Top });
        AcceptButton = add; CancelButton = cancel;
    }
}
