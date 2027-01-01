using DComEasy.Core.Monitoring;

namespace DComEasy.App.Monitoring;

internal enum MonitoringRowAction { Configure, Trend, Start, Stop, Delete }

public sealed class MonitoringPage : UserControl
{
    private IReadOnlyList<MonitoringTaskDraft> _definitions;
    private IReadOnlyDictionary<Guid, MonitoringRunState> _states;
    private readonly Dictionary<Guid, IReadOnlyList<MonitoringBatch>> _batches = [];
    private readonly Dictionary<Guid, MonitoringTrendWindow> _trends = [];
    private IReadOnlyList<MonitoringEventIndexEntry> _history = [];
    private readonly Dictionary<Guid, string> _retryErrors = [];
    private readonly TextBox _help = new()
    {
        Dock = DockStyle.Fill, ReadOnly = true, Multiline = true, WordWrap = true,
        BorderStyle = BorderStyle.None, BackColor = UiTheme.Window, ForeColor = UiTheme.MutedText
    };
    private int _keyboardAction;
    private StableGridColumns? _columns;
    private bool _columnLayoutQueued;
    private readonly System.ComponentModel.Container _components = new();
    private readonly ThemedToolTip _actionTip;
    private readonly ContextMenuStrip _reportFolders = new() { ShowImageMargin = false };
    private (int Row, int Action) _hoveredAction = (-1, -1);
    private static readonly string[] ActionCaptions = ["配置", "查看趋势", "启动", "停止", "删除"];
    private static readonly AppIcon[] ActionIcons = [AppIcon.Settings, AppIcon.Chart, AppIcon.Play, AppIcon.Stop, AppIcon.Trash];
    public DataGridView TaskGrid { get; }
    public Button NewTaskButton { get; }
    public Button RefreshTasksButton { get; }
    internal event Action? RefreshRequested;
    internal event Action<Guid>? StartDetectionRequested;
    internal event Action<Guid>? StopDetectionRequested;
    internal event Action<Guid>? DeleteRequested;
    internal event Action<MonitoringTaskDraft>? SaveRequested;
    internal event Action<string>? OpenReportFolderRequested;
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal Func<string>? ConnectionSummaryRequested { get; set; }
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal Func<MonitoringServer?, CancellationToken, Task<MonitoringPointBrowserSession>>? PointBrowserRequested { get; set; }
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal Func<MonitoringTaskDraft, CancellationToken, Task<MonitoringTrendPreview>>? TrendPreviewRequested { get; set; }
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal Func<MonitoringTaskDraft, string?>? TrendRequirementErrorRequested { get; set; }
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal Func<MonitoringTrendPreview, ValueTask>? ReleaseTrendPreviewRequested { get; set; }
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal Func<Guid, Task<IReadOnlyList<MonitoringBatch>>>? TrendDataRequested { get; set; }
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal Func<Guid, bool>? RetryRequested { get; set; }

    public MonitoringPage(IReadOnlyList<MonitoringTaskDraft> definitions, IReadOnlyList<MonitoringRunState> states)
    {
        _definitions = definitions; _states = states.ToDictionary(state => state.TaskId);
        _actionTip = new ThemedToolTip(_components);
        Name = "MonitoringPage"; Dock = DockStyle.Fill; BackColor = UiTheme.Window; Font = UiTheme.BodyFont();
        TaskGrid = MonitoringUi.Grid(("Name", "任务名称", 160), ("Server", "目标服务器", 130),
            ("Port", "端口", 65), ("ProgId", "ProgID", 150),
            ("PointCount", "点位", 65), ("Interval", "间隔", 65),
            ("StartedAt", "任务启动时间", 175),
            ("Reports", "报告数", 75), ("Actions", "操作", 190));
        // Actions must not enter the read-only text-cell selection path, which consumes mouse down/up.
        var actionColumn = TaskGrid.Columns["Actions"]!;
        var actionIndex = actionColumn.Index;
        TaskGrid.Columns.Remove(actionColumn);
        TaskGrid.Columns.Insert(actionIndex, UiBindings.Bind(new DataGridViewButtonColumn
        { Name = "Actions", Width = actionColumn.Width, ReadOnly = true, SortMode = DataGridViewColumnSortMode.NotSortable },
            "HeaderText", () => MonitoringUi.Text("操作")));
        var reportsColumn = TaskGrid.Columns["Reports"]!;
        var reportsIndex = reportsColumn.Index;
        TaskGrid.Columns.Remove(reportsColumn);
        TaskGrid.Columns.Insert(reportsIndex, UiBindings.Bind(new DataGridViewLinkColumn
        {
            Name = "Reports", Width = reportsColumn.Width, ReadOnly = true, SortMode = DataGridViewColumnSortMode.NotSortable,
            LinkColor = UiTheme.Text, ActiveLinkColor = UiTheme.Accent, VisitedLinkColor = UiTheme.Text,
            TrackVisitedState = false, LinkBehavior = LinkBehavior.AlwaysUnderline,
            DefaultCellStyle = new DataGridViewCellStyle { Alignment = DataGridViewContentAlignment.MiddleCenter }
        }, "HeaderText", () => MonitoringUi.Text("报告数")));
        TaskGrid.Columns["Actions"]!.ToolTipText = MonitoringUi.Text("操作列：左右键选择，Enter 执行；灰色操作不可用。");
        foreach (DataGridViewColumn column in TaskGrid.Columns)
        {
            column.AutoSizeMode = DataGridViewAutoSizeColumnMode.None;
            column.FillWeight = column.Name switch { "Name" => 140, "Server" => 130, "ProgId" => 150, "StartedAt" => 165, _ => 60 };
        }
        TaskGrid.Columns["Actions"]!.AutoSizeMode = DataGridViewAutoSizeColumnMode.None;
        foreach (var name in new[] { "Port", "PointCount", "Interval" })
            TaskGrid.Columns[name]!.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleCenter;
        TaskGrid.ColumnHeadersDefaultCellStyle.Padding = new Padding(4, 2, 4, 2);
        TaskGrid.RowTemplate.Height = 44;
        TaskGrid.DefaultCellStyle.Font = UiTheme.CreateFont(10.25F);
        TaskGrid.ColumnHeadersDefaultCellStyle.Font = UiTheme.CreateFont(10F);
        TaskGrid.ColumnWidthChanged += (_, e) =>
        {
            if (e.Column.Name == "Actions" && e.Column.Width < ActionBounds(new Rectangle(0, 0, 1000, TaskGrid.RowTemplate.Height))[^1].Right + 8)
                FitActionColumn();
            if (!IsHandleCreated || _columnLayoutQueued) return;
            _columnLayoutQueued = true;
            BeginInvoke(() =>
            {
                _columnLayoutQueued = false;
                if (IsDisposed) return;
                FitActionColumn(); _columns?.Arrange();
            });
        };
        TaskGrid.CellPainting += PaintActions;
        TaskGrid.MouseClick += (_, e) =>
        {
            if (e.Button != MouseButtons.Left) return;
            var hit = TaskGrid.HitTest(e.X, e.Y);
            if (hit.RowIndex < 0 || hit.ColumnIndex < 0 || TaskGrid.Rows[hit.RowIndex].Tag is not Guid id) return;
            if (TaskGrid.Columns[hit.ColumnIndex].Name == "Reports") { OpenReportFolder(id); return; }
            if (TaskGrid.Columns[hit.ColumnIndex].Name != "Actions") return;
            var bounds = ActionBounds(ActionCellBounds(hit.ColumnIndex, hit.RowIndex));
            for (var i = 0; i < bounds.Length; i++)
                if (bounds[i].Contains(e.X, e.Y))
                { _keyboardAction = i; InvokeRowAction(id, (MonitoringRowAction)i); break; }
        };
        TaskGrid.MouseMove += HoverAction;
        TaskGrid.MouseLeave += (_, _) => ClearActionHover();
        TaskGrid.Scroll += (_, _) => ClearActionHover();
        var retry = UiBindings.Bind(new ToolStripMenuItem { Name = "RetryMonitoringReports" }, "Text", () => MonitoringUi.Text("重试失败报告"));
        retry.Click += (_, _) =>
        {
            if (TaskGrid.CurrentRow?.Tag is not Guid taskId) return;
            var errors = new List<string>();
            foreach (var entry in _history.Where(entry => entry.TaskId == taskId && entry.State == MonitoringEventState.Failed).ToArray())
            {
                try
                {
                    if (RetryRequested?.Invoke(entry.EventId) != true)
                        errors.Add($"{entry.EventId}: {MonitoringUi.Text("正在处理或队列已满，请稍后重试。")}");
                }
                catch (Exception exception) { errors.Add($"{entry.EventId}: {exception}"); }
            }
            if (errors.Count == 0) _retryErrors.Remove(taskId);
            else _retryErrors[taskId] = string.Join(Environment.NewLine, errors);
            Render();
        };
        TaskGrid.ContextMenuStrip!.Items.Add(new ToolStripSeparator());
        TaskGrid.ContextMenuStrip.Items.Add(retry);
        var viewError = new ToolStripMenuItem(MonitoringUi.Text("查看错误详情")) { Name = "ViewMonitoringError" };
        var copyError = new ToolStripMenuItem(MonitoringUi.Text("复制错误详情")) { Name = "CopyMonitoringError" };
        viewError.Click += (_, _) =>
        {
            if (TaskGrid.CurrentRow?.Tag is Guid id)
                SelectableMessageDialog.Show(FindForm(), TaskError(id, _states.GetValueOrDefault(id)), MonitoringUi.Text("错误详情"),
                    MessageBoxButtons.OK, MessageBoxIcon.Information, guide: TaskGuide(id));
        };
        copyError.Click += (_, _) => MonitoringUi.Try(this, () =>
        {
            if (TaskGrid.CurrentRow?.Tag is Guid id && TaskError(id, _states.GetValueOrDefault(id)) is { Length: > 0 } error)
                Clipboard.SetText(error);
        });
        TaskGrid.ContextMenuStrip.Items.AddRange([viewError, copyError]);
        TaskGrid.ContextMenuStrip.Opening += (_, _) => viewError.Enabled = copyError.Enabled =
            TaskGrid.CurrentRow?.Tag is Guid id && TaskError(id, _states.GetValueOrDefault(id)).Length > 0;
        TaskGrid.ContextMenuStrip.Opening += (_, _) => retry.Enabled = RetryRequested is not null
            && TaskGrid.CurrentRow?.Tag is Guid taskId
            && _history.Any(entry => entry.TaskId == taskId && entry.State == MonitoringEventState.Failed);
        TaskGrid.KeyDown += (_, e) =>
        {
            if (TaskGrid.CurrentCell?.OwningColumn?.Name == "Reports" && TaskGrid.CurrentRow?.Tag is Guid reportTask
                && e.KeyCode is Keys.Enter or Keys.Space)
            { OpenReportFolder(reportTask); e.Handled = true; e.SuppressKeyPress = true; return; }
            if (TaskGrid.CurrentCell?.OwningColumn?.Name != "Actions" || TaskGrid.CurrentRow?.Tag is not Guid id) return;
            if (e.KeyCode is Keys.Left or Keys.Right)
                _keyboardAction = (_keyboardAction + (e.KeyCode == Keys.Right ? 1 : ActionCaptions.Length - 1)) % ActionCaptions.Length;
            else if (e.KeyCode is Keys.Enter or Keys.Space) InvokeRowAction(id, (MonitoringRowAction)_keyboardAction);
            else return;
            TaskGrid.CurrentCell.ToolTipText = MonitoringUi.Text(ActionCaptions[_keyboardAction]);
            e.Handled = true; e.SuppressKeyPress = true; TaskGrid.InvalidateCell(TaskGrid.CurrentCell);
        };
        NewTaskButton = MainForm.ActionButton(() => MonitoringUi.Text("新建任务"), primary: true);
        ((ThemedButton)NewTaskButton).Icon = ThemedButtonIcon.Plus;
        // Reserve enough space for either language before the shared header measures it.
        NewTaskButton.AutoSize = false; NewTaskButton.MinimumSize = new Size(170, 36); NewTaskButton.Size = NewTaskButton.MinimumSize;
        NewTaskButton.Click += (_, _) => Edit(null);
        var subtitle = MonitoringUi.Caption(new Label { ForeColor = UiTheme.MutedText, Font = UiTheme.BodyFont() },
            "先创建任务，再添加点位。");
        var header = MainForm.CreateWorkbenchHeader(() => MonitoringUi.Text("监测任务"), subtitle, NewTaskButton);
        var layout = MainForm.PageLayout(header, 3);
        // The monitoring host already fits the visible tab area.
        layout.Padding = new Padding(0, 6, 0, 8);
        layout.RowStyles[0].Height = 70F;
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        var taskSection = MainForm.Section(() => MonitoringUi.Text("任务列表"), SlimDataGridViewHost.Create(TaskGrid));
        RefreshTasksButton = new ThemedButton
        {
            Name = "RefreshMonitoringTasksButton", Kind = ThemedButtonKind.IconAction,
            IconOnly = true, Icon = ThemedButtonIcon.RefreshText, GlyphSize = 20,
            Size = new Size(36, 36), Margin = Padding.Empty, Cursor = Cursors.Hand
        };
        UiBindings.Bind(RefreshTasksButton, "AccessibleName", () => MonitoringUi.Text("刷新任务列表"));
        var refreshTip = new ThemedToolTip(_components);
        UiBindings.BindAction(RefreshTasksButton, "MonitoringRefreshTip", () =>
            refreshTip.SetToolTip(RefreshTasksButton, MonitoringUi.Text("刷新任务列表")));
        RefreshTasksButton.Click += (_, _) => RefreshRequested?.Invoke();
        taskSection.Controls.Add(RefreshTasksButton);
        RefreshTasksButton.BringToFront();
        void FitRefreshButton()
        {
            var scale = RefreshTasksButton.DeviceDpi / 96f;
            var size = (int)Math.Round(36 * scale);
            var right = taskSection.ClientSize.Width - taskSection.Padding.Right;
            if (TaskGrid.Width > 0)
            {
                var gridRight = TaskGrid.Right;
                var ancestor = TaskGrid.Parent;
                while (ancestor is not null && ancestor != taskSection)
                { gridRight += ancestor.Left; ancestor = ancestor.Parent; }
                if (ancestor == taskSection)
                    right = Math.Min(right, gridRight - (int)Math.Round(4 * scale));
            }
            RefreshTasksButton.Size = new Size(size, size);
            RefreshTasksButton.Location = new Point(
                Math.Max(0, right - size),
                Math.Max(0, (taskSection.Padding.Top - size) / 2));
        }
        taskSection.SizeChanged += (_, _) => FitRefreshButton();
        TaskGrid.SizeChanged += (_, _) => FitRefreshButton();
        RefreshTasksButton.DpiChangedAfterParent += (_, _) => FitRefreshButton();
        FitRefreshButton();
        layout.Controls.Add(taskSection, 0, 1);
        var footer = new Panel
        {
            Dock = DockStyle.Fill, BackColor = UiTheme.SurfaceRaised,
            Margin = Padding.Empty, Padding = new Padding(12, 8, 12, 8)
        };
        _help.BackColor = footer.BackColor;
        footer.Controls.Add(_help);
        void FitHelp()
        {
            var width = Math.Max(1, footer.ClientSize.Width - footer.Padding.Horizontal);
            var height = TextRenderer.MeasureText(_help.Text, _help.Font, new Size(width, int.MaxValue),
                TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix | TextFormatFlags.TextBoxControl).Height;
            var wanted = height + footer.Padding.Vertical;
            if (footer.Height != wanted) { footer.Height = wanted; footer.MinimumSize = new Size(0, wanted); }
        }
        footer.SizeChanged += (_, _) => FitHelp(); _help.TextChanged += (_, _) => FitHelp(); _help.FontChanged += (_, _) => FitHelp();
        layout.Controls.Add(footer, 0, 2);
        Controls.Add(layout);
        MonitoringUi.Caption(_help, "保存、加载和查看趋势不会启动任务。配置完整的触发规则后才能启动。停止后保留本次趋势，修改配置前请先停止。");
        UiBindings.BindAction(TaskGrid, "MonitoringActionWidth", FitActionColumn);
        _columns = new StableGridColumns(TaskGrid, "Actions", "Port", "PointCount", "Interval", "Reports");
        UiBindings.BindAction(TaskGrid, "MonitoringColumns", () => _columns.Arrange());
        TaskGrid.DpiChangedAfterParent += (_, _) => FitActionColumn();
        Render();
    }

    private Rectangle[] ActionBounds(Rectangle cell)
    {
        var scale = TaskGrid.DeviceDpi / 96f;
        var left = cell.Left + (int)(8 * scale);
        var result = new Rectangle[ActionCaptions.Length];
        for (var i = 0; i < result.Length; i++)
        {
            var width = (int)(30 * scale);
            result[i] = new Rectangle(left, cell.Top + (cell.Height - width) / 2, width, width);
            left += width + (int)(6 * scale);
        }
        return result;
    }
    private Rectangle ActionCellBounds(int column, int row)
    {
        var bounds = TaskGrid.GetCellDisplayRectangle(column, row, false);
        if (column == TaskGrid.FirstDisplayedScrollingColumnIndex && TaskGrid.RightToLeft != RightToLeft.Yes)
        {
            var hidden = TaskGrid.FirstDisplayedScrollingColumnHiddenWidth;
            bounds.X -= hidden; bounds.Width += hidden;
        }
        return bounds;
    }
    private void FitActionColumn()
    {
        var rectangles = ActionBounds(new Rectangle(0, 0, 1000, TaskGrid.RowTemplate.Height));
        TaskGrid.Columns["Actions"]!.Width = rectangles[^1].Right + 8;
        TaskGrid.Columns["Actions"]!.MinimumWidth = rectangles[^1].Right + 8;
        _columns?.Arrange();
        TaskGrid.Invalidate();
    }
    private void PaintActions(object? sender, DataGridViewCellPaintingEventArgs e)
    {
        if (e.RowIndex < 0 || e.ColumnIndex < 0 || TaskGrid.Columns[e.ColumnIndex].Name != "Actions" || e.Graphics is null) return;
        e.PaintBackground(e.CellBounds, (e.State & DataGridViewElementStates.Selected) != 0);
        var id = (Guid)TaskGrid.Rows[e.RowIndex].Tag!;
        var bounds = ActionBounds(ActionCellBounds(e.ColumnIndex, e.RowIndex));
        var graphicsState = e.Graphics.Save();
        e.Graphics.SetClip(Rectangle.Intersect(e.CellBounds, e.ClipBounds), System.Drawing.Drawing2D.CombineMode.Intersect);
        for (var i = 0; i < bounds.Length; i++)
        {
            var enabled = CanExecute(id, (MonitoringRowAction)i);
            var color = enabled ? (i == (int)MonitoringRowAction.Delete ? UiTheme.Red : UiTheme.Accent) : UiTheme.FaintText;
            if (enabled && _hoveredAction == (e.RowIndex, i))
            {
                using var background = new SolidBrush(i == (int)MonitoringRowAction.Delete ? UiTheme.RedSurface : UiTheme.NavigationSelected);
                e.Graphics.FillRectangle(background, bounds[i]);
            }
            AppIcons.Draw(e.Graphics, ActionIcons[i], bounds[i], color, (int)(18 * TaskGrid.DeviceDpi / 96f));
            if (TaskGrid.Focused && TaskGrid.CurrentCell == TaskGrid.Rows[e.RowIndex].Cells[e.ColumnIndex] && _keyboardAction == i)
                ControlPaint.DrawFocusRectangle(e.Graphics, Rectangle.Inflate(bounds[i], -2, -2));
        }
        e.Graphics.Restore(graphicsState);
        e.Handled = true;
    }

    private void HoverAction(object? sender, MouseEventArgs e)
    {
        var hit = TaskGrid.HitTest(e.X, e.Y);
        if (hit.RowIndex < 0 || hit.ColumnIndex < 0 || TaskGrid.Columns[hit.ColumnIndex].Name != "Actions")
        { ClearActionHover(); return; }
        var bounds = ActionBounds(ActionCellBounds(hit.ColumnIndex, hit.RowIndex));
        var action = Array.FindIndex(bounds, rectangle => rectangle.Contains(e.Location));
        if (action < 0) { ClearActionHover(); return; }
        var id = (Guid)TaskGrid.Rows[hit.RowIndex].Tag!;
        TaskGrid.Cursor = CanExecute(id, (MonitoringRowAction)action) ? Cursors.Hand : Cursors.Default;
        if (_hoveredAction == (hit.RowIndex, action)) return;
        ClearActionHover(); _hoveredAction = (hit.RowIndex, action);
        var caption = (MonitoringRowAction)action == MonitoringRowAction.Start
            ? MonitoringUi.StartRequirementError(_definitions.Single(task => task.TaskId == id))
                ?? MonitoringUi.Text(ActionCaptions[action])
            : MonitoringUi.Text(ActionCaptions[action]);
        TaskGrid.Rows[hit.RowIndex].Cells["Actions"].ToolTipText = caption;
        _actionTip.Show(caption, TaskGrid, e.X + 12, e.Y + 18, 4000);
        TaskGrid.InvalidateCell(TaskGrid.Columns["Actions"]!.Index, hit.RowIndex);
        TaskGrid.Cursor = CanExecute(id, (MonitoringRowAction)action) ? Cursors.Hand : Cursors.Default;
    }
    private void ClearActionHover()
    {
        var previous = _hoveredAction; _hoveredAction = (-1, -1); _actionTip.Hide(TaskGrid);
        if (previous.Row >= 0 && previous.Row < TaskGrid.Rows.Count)
            TaskGrid.InvalidateCell(TaskGrid.Columns["Actions"]!.Index, previous.Row);
    }

    private IReadOnlyList<string> GetReportDirectories(Guid taskId) => _history
        .Where(entry => entry.TaskId == taskId && entry.State == MonitoringEventState.Completed)
        .OrderByDescending(entry => entry.GeneratedAtUtc ?? entry.TriggeredAtUtc)
        .Select(entry => entry.EventDirectory ?? Path.GetDirectoryName(entry.PdfPath ?? entry.CsvPath))
        .Where(directory => !string.IsNullOrWhiteSpace(directory))
        .Select(directory => Path.GetDirectoryName(directory!.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)))
        .Where(directory => !string.IsNullOrWhiteSpace(directory)).Cast<string>()
        .Distinct(StringComparer.OrdinalIgnoreCase).ToArray();

    private void OpenReportFolder(Guid taskId)
    {
        var folders = GetReportDirectories(taskId);
        if (folders.Count == 0) return;
        if (folders.Count == 1) { OpenReportFolderRequested?.Invoke(folders[0]); return; }
        _reportFolders.Items.Clear(); _reportFolders.Font = UiTheme.BodyFont();
        foreach (var folder in folders)
        {
            var item = new ToolStripMenuItem(folder);
            item.Click += (_, _) => OpenReportFolderRequested?.Invoke(folder);
            _reportFolders.Items.Add(item);
        }
        _reportFolders.Items.Add(new ToolStripSeparator());
        var copy = new ToolStripMenuItem(MonitoringUi.Text("复制目录列表"));
        copy.Click += (_, _) => MonitoringUi.Try(this, () => Clipboard.SetText(string.Join(System.Environment.NewLine, folders)));
        _reportFolders.Items.Add(copy);
        var row = TaskGrid.Rows.Cast<DataGridViewRow>().First(item => item.Tag is Guid id && id == taskId);
        var bounds = TaskGrid.GetCellDisplayRectangle(TaskGrid.Columns["Reports"]!.Index, row.Index, true);
        _reportFolders.Show(TaskGrid, new Point(bounds.Left, bounds.Bottom));
    }

    internal bool CanExecute(Guid id, MonitoringRowAction action)
    {
        var task = _definitions.FirstOrDefault(task => task.TaskId == id);
        if (task is null) return false;
        var state = _states.GetValueOrDefault(id);
        var running = state?.CollectionState is MonitoringCollectionState.Waiting or MonitoringCollectionState.Starting or MonitoringCollectionState.Collecting;
        return action switch
        {
            MonitoringRowAction.Configure or MonitoringRowAction.Delete => !running,
            MonitoringRowAction.Start => !running && MonitoringUi.StartRequirementError(task) is null,
            MonitoringRowAction.Stop => running || state is
                { CollectionState: MonitoringCollectionState.Faulted, TaskStartedAtUtc: not null },
            _ => true
        };
    }

    internal void InvokeRowAction(Guid id, MonitoringRowAction action)
    {
        if (!CanExecute(id, action)) return;
        var task = _definitions.Single(task => task.TaskId == id);
        switch (action)
        {
            case MonitoringRowAction.Configure: Edit(task); break;
            case MonitoringRowAction.Trend: ShowTrend(task); break;
            case MonitoringRowAction.Start: StartDetectionRequested?.Invoke(id); break;
            case MonitoringRowAction.Stop:
                if (_states.GetValueOrDefault(id)?.DetectionState == MonitoringDetectionState.CollectingPostTrigger
                    && SelectableMessageDialog.Show(FindForm(), MonitoringUi.Text("仍有事件正在收集触发后数据。停止后保存已有数据并标注后段不足，是否停止？"),
                        MonitoringUi.Text("停止任务"), MessageBoxButtons.OKCancel, MessageBoxIcon.Warning) != DialogResult.OK) return;
                StopDetectionRequested?.Invoke(id); break;
            case MonitoringRowAction.Delete:
                if (SelectableMessageDialog.Show(FindForm(), $"{MonitoringUi.Text("删除任务")}: {task.Name}\r\n{MonitoringUi.Text("只删除任务配置，保留已有事件和报告。")}",
                    MonitoringUi.Text("删除任务"), MessageBoxButtons.OKCancel, MessageBoxIcon.Question) == DialogResult.OK) DeleteRequested?.Invoke(id);
                break;
        }
    }

    public void RefreshData(IReadOnlyList<MonitoringTaskDraft> definitions, IReadOnlyList<MonitoringRunState> states)
    { _definitions = definitions; _states = states.ToDictionary(state => state.TaskId); Render(); }
    internal void SetHistory(IReadOnlyList<MonitoringEventIndexEntry> entries)
    {
        _history = entries;
        foreach (var id in _retryErrors.Keys.Where(id => !entries.Any(entry => entry.TaskId == id && entry.State == MonitoringEventState.Failed)).ToArray())
            _retryErrors.Remove(id);
        Render();
    }
    public void SetBatches(Guid taskId, IReadOnlyList<MonitoringBatch> batches) => _batches[taskId] = batches.ToArray();
    public void SelectTask(Guid taskId)
    {
        var row = TaskGrid.Rows.Cast<DataGridViewRow>().FirstOrDefault(item => item.Tag is Guid id && id == taskId);
        if (row is null) return;
        TaskGrid.ClearSelection(); TaskGrid.CurrentCell = row.Cells["Name"]; row.Cells["Name"].Selected = true;
    }
    public MonitoringTrendControl CreateTrendControl(MonitoringTaskDraft task, IReadOnlyList<MonitoringBatch> batches)
    { var control = new MonitoringTrendControl(); control.SetData(task, batches); return control; }

    private void Render()
    {
        var selected = TaskGrid.CurrentRow?.Tag as Guid?;
        var ids = TaskGrid.Rows.Cast<DataGridViewRow>().Select(row => (Guid)row.Tag!).ToArray();
        var rebuild = !ids.SequenceEqual(_definitions.Select(task => task.TaskId));
        if (rebuild)
        {
            TaskGrid.Rows.Clear();
            if (_definitions.Count == 0) TaskGrid.HorizontalScrollingOffset = 0;
            foreach (var task in _definitions) { var i = TaskGrid.Rows.Add(); TaskGrid.Rows[i].Tag = task.TaskId; }
        }
        for (var i = 0; i < _definitions.Count; i++)
        {
            var task = _definitions[i]; var state = _states.GetValueOrDefault(task.TaskId);
            var server = task.PointSourceServer;
            object[] values = [task.Name, server?.Host ?? MonitoringUi.Text("使用当前连接"),
                server?.Port.ToString() ?? "—", server?.ProgId ?? "—",
                task.Points.Count, task.SamplingIntervalSeconds + " s",
                Time(state?.TaskStartedAtUtc),
                _history.Count(entry => entry.TaskId == task.TaskId && entry.State == MonitoringEventState.Completed),
                string.Join(" / ", ActionCaptions.Select(MonitoringUi.Text))];
            for (var c = 0; c < values.Length; c++)
                if (!Equals(TaskGrid.Rows[i].Cells[c].Value, values[c])) TaskGrid.Rows[i].Cells[c].Value = values[c];
            var reportCell = (DataGridViewLinkCell)TaskGrid.Rows[i].Cells["Reports"];
            TextSelectableDataGridView.AttachGuide(TaskGrid.Rows[i].Cells["Name"], TaskGuide(task.TaskId));
            var hasFolder = GetReportDirectories(task.TaskId).Count > 0;
            reportCell.LinkColor = hasFolder ? UiTheme.Text : UiTheme.MutedText;
            reportCell.LinkBehavior = hasFolder ? LinkBehavior.AlwaysUnderline : LinkBehavior.NeverUnderline;
            reportCell.ToolTipText = hasFolder ? MonitoringUi.Text("打开本任务报告归档目录") : MonitoringUi.Text("暂无已生成报告");
        }
        if (rebuild && selected is { } id) SelectTask(id);
        TaskGrid.InvalidateColumn(TaskGrid.Columns["Actions"]!.Index);
    }
    private GuideTopic? TaskGuide(Guid id)
    {
        if (!string.IsNullOrWhiteSpace(_states.GetValueOrDefault(id)?.Error)) return GuideTopic.Monitor;
        return _retryErrors.ContainsKey(id) || _history.Any(e => e.TaskId == id && !string.IsNullOrWhiteSpace(e.LastError))
            ? GuideTopic.Reports : null;
    }

    private string TaskError(Guid taskId, MonitoringRunState? state)
    {
        var errors = new List<string>();
        if (!string.IsNullOrWhiteSpace(state?.Error)) errors.Add(state.Error);
        errors.AddRange(_history.Where(entry => entry.TaskId == taskId && !string.IsNullOrWhiteSpace(entry.LastError))
            .Select(entry => $"{entry.EventId}: {entry.LastError}"));
        if (_retryErrors.TryGetValue(taskId, out var retryError)) errors.Add(retryError);
        return string.Join(Environment.NewLine, errors.Distinct());
    }
    private static string Time(DateTimeOffset? time) => time?.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss") ?? "—";
    private void Edit(MonitoringTaskDraft? task)
    {
        if (task is null)
        {
            using var creation = new MonitoringTaskCreationDialog();
            if (creation.ShowDialog(FindForm()) == DialogResult.OK && creation.Definition is { } created) SaveRequested?.Invoke(created);
            return;
        }
        using var dialog = new MonitoringTaskEditorDialog(task, ConnectionSummaryRequested?.Invoke(), PointBrowserRequested);
        if (dialog.ShowDialog(FindForm()) == DialogResult.OK && dialog.Definition is { } draft) SaveRequested?.Invoke(draft);
    }
    private void ShowTrend(MonitoringTaskDraft task)
    {
        var running = _states.GetValueOrDefault(task.TaskId)?.CollectionState is MonitoringCollectionState.Starting
            or MonitoringCollectionState.Waiting or MonitoringCollectionState.Collecting;
        string? requirement;
        try
        {
            requirement = task.Points.Count == 0 ? MonitoringUi.Text("请先为任务添加点位。")
                : running ? null : TrendRequirementErrorRequested?.Invoke(task);
        }
        catch (Exception exception) { MonitoringUi.Error(this, exception); return; }
        if (requirement is not null)
        {
            SelectableMessageDialog.Show(FindForm(), requirement, MonitoringUi.Text("查看趋势"),
                MessageBoxButtons.OK, MessageBoxIcon.Warning, guide: GuideTopic.Monitor);
            return;
        }
        if (_trends.TryGetValue(task.TaskId, out var existing) && !existing.IsDisposed) { existing.Activate(); return; }
        var form = new MonitoringTrendWindow(task, id => TrendDataRequested is null
            ? Task.FromResult(_batches.GetValueOrDefault(id) ?? (IReadOnlyList<MonitoringBatch>)[]) : TrendDataRequested(id),
            _batches.GetValueOrDefault(task.TaskId) ?? [], () => _definitions.FirstOrDefault(item => item.TaskId == task.TaskId));
        form.PreviewRequested = TrendPreviewRequested; form.ReleasePreviewRequested = ReleaseTrendPreviewRequested;
        form.IsTaskRunning = () => _states.GetValueOrDefault(task.TaskId)?.CollectionState is MonitoringCollectionState.Starting
            or MonitoringCollectionState.Waiting or MonitoringCollectionState.Collecting;
        _trends[task.TaskId] = form;
        form.FormClosed += (_, _) => _trends.Remove(task.TaskId); form.Show(FindForm());
    }
    protected override void Dispose(bool disposing)
    {
        if (disposing) { _components.Dispose(); _reportFolders.Dispose(); }
        base.Dispose(disposing);
    }
}
