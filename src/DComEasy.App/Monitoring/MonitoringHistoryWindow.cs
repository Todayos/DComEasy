using DComEasy.Core.Monitoring;

namespace DComEasy.App.Monitoring;

internal sealed class MonitoringHistoryWindow : Form
{
    private readonly MonitoringTaskDraft _task;
    private readonly Func<Task<IReadOnlyList<MonitoringEventIndexEntry>>>? _read;
    private readonly TextSelectableDataGridView _grid = MonitoringUi.Grid(("Trigger", "触发时间", 175),
        ("State", "事件状态", 130), ("Short", "窗口完整性", 160), ("Generated", "报告生成时间", 175),
        ("Retries", "失败次数", 90), ("Pdf", "PDF 路径", 220), ("Csv", "CSV 路径", 220), ("Error", "完整错误", 350));
    private readonly System.Windows.Forms.Timer _timer = new() { Interval = 2000 };
    private readonly TextBox _status = new() { Dock = DockStyle.Bottom, ReadOnly = true, Height = 28 };
    private bool _reading;
    private Action _updateActions = () => { };
    internal MonitoringHistoryWindow(MonitoringTaskDraft task,
        Func<Task<IReadOnlyList<MonitoringEventIndexEntry>>>? read, Func<Guid, bool>? retry)
    {
        _task = task; _read = read; Text = task.Name + " - 事件与报告";
        Size = new Size(1150, 620); StartPosition = FormStartPosition.CenterParent;
        Font = UiTheme.BodyFont(); BackColor = UiTheme.Window;
        var actions = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, WrapContents = true, Padding = new Padding(16, 4, 16, 4) };
        var pdf = MonitoringUi.Button("查看 PDF");
        var csv = MonitoringUi.Button("打开 CSV");
        var folder = MonitoringUi.Button("打开事件目录");
        var again = MonitoringUi.Button("重试失败报告");
        pdf.Click += (_, _) => MonitoringUi.Open(this, Selected()?.PdfPath);
        csv.Click += (_, _) => MonitoringUi.Open(this, Selected()?.CsvPath);
        folder.Click += (_, _) => MonitoringUi.Open(this, Selected()?.EventDirectory ?? Path.GetDirectoryName(Selected()?.PdfPath ?? Selected()?.CsvPath));
        again.Click += (_, _) => MonitoringUi.Try(this, () =>
        {
            if (Selected() is { State: MonitoringEventState.Failed } entry)
                _status.Text = retry?.Invoke(entry.EventId) == true ? "已排入报告重试队列。" : "正在处理或队列已满，请稍后重试。";
        });
        _updateActions = () =>
        {
            var entry = Selected(); pdf.Enabled = !string.IsNullOrEmpty(entry?.PdfPath);
            csv.Enabled = !string.IsNullOrEmpty(entry?.CsvPath); folder.Enabled = entry?.EventDirectory is not null || entry?.PdfPath is not null || entry?.CsvPath is not null;
            again.Enabled = retry is not null && entry?.State == MonitoringEventState.Failed;
        };
        _grid.SelectionChanged += (_, _) => _updateActions();
        _updateActions();
        actions.Controls.AddRange([pdf, csv, folder, again]);
        var body = new Panel { Dock = DockStyle.Fill, Padding = new Padding(20, 14, 20, 14) };
        body.Controls.Add(MainForm.Section(() => MonitoringUi.Text("事件 / 报告"), SlimDataGridViewHost.Create(_grid)));
        CopyableMessage.Attach(_status);
        Controls.Add(body); Controls.Add(actions); Controls.Add(_status);
        _timer.Tick += async (_, _) => await RefreshAsync();
        Shown += async (_, _) => { _timer.Start(); await RefreshAsync(); };
    }
    private MonitoringEventIndexEntry? Selected() => _grid.CurrentRow?.Tag as MonitoringEventIndexEntry;
    private async Task RefreshAsync()
    {
        if (_read is null || _reading || IsDisposed) return;
        _reading = true;
        try
        {
            var entries = (await _read()).Where(entry => entry.TaskId == _task.TaskId).ToArray();
            if (IsDisposed) return;
            if (_grid.ContainsFocus)
            {
                _status.Text = "查看/复制表格期间暂不刷新明细；点击上方操作区后恢复，后台任务继续。";
                return;
            }
            var selected = Selected()?.EventId; _grid.Rows.Clear();
            foreach (var entry in entries)
            {
                var state = MonitoringUi.Text(entry.State switch { MonitoringEventState.Collecting => "收集触发后数据", MonitoringEventState.Completed => "已完成",
                    MonitoringEventState.Failed => "保存失败", MonitoringEventState.PartiallyGenerated => "部分文件已生成", _ => "等待生成报告" });
                var i = _grid.Rows.Add(entry.TriggeredAtUtc?.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss.fff") ?? "—", state,
                    (entry.PreTriggerIncomplete ? "前段不足 " : "") + (entry.PostTriggerIncomplete ? "后段不足" : ""),
                    entry.GeneratedAtUtc?.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss") ?? "—", entry.RetryCount,
                    entry.PdfPath ?? "", entry.CsvPath ?? "", entry.LastError ?? "");
                _grid.Rows[i].Tag = entry;
                if (entry.EventId == selected) _grid.CurrentCell = _grid.Rows[i].Cells[0];
            }
            _status.Text = $"{entries.Length} 个事件；失败事件的采样快照会保留，支持重试。";
            _updateActions();
        }
        catch (Exception exception) { if (!IsDisposed) _status.Text = exception.ToString(); }
        finally { _reading = false; }
    }
    protected override void Dispose(bool disposing) { if (disposing) _timer.Dispose(); base.Dispose(disposing); }
}
