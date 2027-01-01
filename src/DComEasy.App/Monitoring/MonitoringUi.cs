using System.Diagnostics;
using DComEasy.Core.Common;
using DComEasy.Core.Localization;
using DComEasy.Core.Monitoring;

namespace DComEasy.App.Monitoring;

internal static class MonitoringUi
{
    // Explicit bindings for feature-owned captions only; task names and sampled values are never translated.
    private static readonly IReadOnlyDictionary<string, string> English = new Dictionary<string, string>
    {
        ["监测任务"] = "Monitoring tasks", ["任务列表"] = "Task list", ["任务配置"] = "Task settings",
        ["序号"] = "No.", ["选择"] = "Select", ["选择服务器点位"] = "Select server tags", ["已添加"] = "Added",
        ["已勾选点位"] = "Selected tags", ["刷新节点"] = "Refresh nodes", ["展开加载点位…"] = "Expand to load tags…",
        ["重试实时采集"] = "Retry live acquisition", ["请先为任务添加点位。"] = "Add tags to this task first.",
        ["查看趋势不会启动任务检测或生成报告。"] = "Viewing trends does not start task detection or generate reports.",
        ["正在查看采样明细；明细暂不刷新以保留文字选择，后台采集和趋势绘图继续。"] = "Sample selection is active; the table is paused while collection and charting continue.",
        ["质量无效或非数值"] = "Bad quality or non-numeric",
        ["最近采样：{0:yyyy-MM-dd HH:mm:ss.fff}；{1} 个点，统一间隔 {2} 秒。"] = "Last sample: {0:yyyy-MM-dd HH:mm:ss.fff}; {1} tags; {2} s interval.",
        ["请先配置有效的 OPC 连接和用户信息。"] = "Configure a valid OPC connection and user first.",
        ["请先在连接测试页填写 OPC 服务器地址。"] = "Enter the OPC server address on Connection test before viewing trends.",
        ["请在连接测试页填写有效的 OPC 服务器地址。"] = "Enter a valid OPC server address on Connection test.",
        ["请在连接测试页填写有效端口（1～65535）。"] = "Enter a port from 1 to 65535 on Connection test.",
        ["请在连接测试页填写 ProgID 或 CLSID。"] = "Enter a ProgID or CLSID on Connection test.",
        ["请在连接测试页填写有效的 ProgID。"] = "Enter a valid ProgID on Connection test.",
        ["请在连接测试页填写有效的 CLSID。"] = "Enter a valid CLSID on Connection test.",
        ["请先在配置页填写 OPC 用户名和密码。"] = "Enter the OPC user name and password in Configuration.",
        ["当前 OPC 服务器与任务点位来源不一致，请在连接测试页切换到对应服务器。"] =
            "The current OPC server differs from this task's tag source. Select the matching server on Connection test.",
        ["正在浏览服务器点位…"] = "Browsing server tags…", ["节点列表不完整，请缩小浏览范围或重试。"] = "The node list is incomplete. Narrow the browse scope or retry.",
        ["任务最多包含 64 个点位，请先移除部分点位。"] = "A task can contain up to 64 tags. Remove some tags first.",
        ["请先在连接测试页成功连接 OPC 服务器，再添加点位。"] = "Connect successfully on Connection test before adding tags.",
        ["请先启用数值阈值规则。"] = "Enable the numeric trigger rule before starting.",
        ["请先从任务点位中选择触发点。"] = "Select a trigger tag from this task before starting.",
        ["请选择有效的比较条件。"] = "Select a valid comparison before starting.",
        ["请先填写有效的数值阈值。"] = "Enter a valid numeric threshold before starting.",
        ["此阈值无法精确保存，请减少有效数字。"] = "This threshold cannot be saved exactly. Use fewer significant digits.",
        ["采样间隔"] = "Sampling interval", ["触发前时长"] = "Pre-trigger window", ["触发后时长"] = "Post-trigger window",
        ["请输入范围内的整数（秒）"] = "Enter a whole number of seconds in range",
        ["采样间隔必须为 1～3600 秒的整数。"] = "Sampling interval: 1–3600 whole seconds.",
        ["触发前时长必须为 0～60 秒的整数；0 表示不记录前段。"] = "Pre-trigger window: 0–60 whole seconds; 0 disables pre-trigger recording.",
        ["触发后时长必须为 0～60 秒的整数；0 表示不继续记录后段。"] = "Post-trigger window: 0–60 whole seconds; 0 disables post-trigger recording.",
        ["配置"] = "Configure", ["查看趋势"] = "Trends", ["启动"] = "Start", ["停止"] = "Stop", ["删除"] = "Delete",
        ["操作"] = "Actions", ["未启动"] = "Not started", ["已停止"] = "Stopped", ["使用当前连接"] = "Use current connection",
        ["停止任务"] = "Stop task", ["OPC 用户"] = "OPC user", ["当前连接（只读）"] = "Current connection (read-only)",
        ["暂无数据；请启动任务开始采集，查看趋势不会自动启动。"] = "No samples yet. Start the task to collect; viewing trends does not start it.",
        ["全部点位（0–64，启动至少 1 个）"] = "All points (0–64; at least 1 to start)",
        ["触发与报告（可稍后配置）"] = "Trigger and reports (optional until start)",
        ["添加点位：每行一个 ItemID"] = "Add points: one ItemID per line",
        ["先创建任务，再添加点位；连接与用户复用系统配置，任务操作在每行右侧。"] =
            "Create a task, then add points. Reuse the configured connection and user; actions are on each row.",
        ["先创建任务，再添加点位。"] = "Create a task, then add points.",
        ["连接和用户来自配置页及连接测试页，启动时固定本次运行配置。"] =
            "Connection and user come from Configuration and Connection test. Starting captures a fixed runtime configuration.",
        ["操作列：左右键选择，Enter 执行；灰色操作不可用。"] = "Actions: use Left/Right to select, Enter to execute. Gray actions are unavailable.",
        ["仍有事件正在收集触发后数据。停止后保存已有数据并标注后段不足，是否停止？"] =
            "Events are still collecting post-trigger data. Stopping saves partial data marked as incomplete. Stop now?",
        ["只删除任务配置，保留已有事件和报告。"] = "Only the task configuration is deleted; existing events and reports are retained.",
        ["保存、加载和查看趋势不会启动任务。配置完整的触发规则后才能启动。停止后保留本次趋势，修改配置前请先停止。"] =
            "Saving, loading and viewing trends do not start tasks. Configure a complete trigger rule before starting. Stopping keeps the current trend. Stop the task before editing.",
        ["任务名称"] = "Task", ["目标服务器"] = "OPC Server", ["点位"] = "Tags", ["间隔"] = "Interval",
        ["刷新任务列表"] = "Refresh tasks",
        ["采集状态"] = "Acquisition", ["检测状态"] = "Status", ["开始检测时间"] = "Detection Started",
        ["任务启动时间"] = "Started At", ["打开本任务报告归档目录"] = "Open this task's report archive",
        ["暂无已生成报告"] = "No generated reports yet", ["复制目录列表"] = "Copy folder list",
        ["查看错误详情"] = "View error details", ["复制错误详情"] = "Copy error details",
        ["正在处理或队列已满，请稍后重试。"] = "Already processing or the queue is full. Try again later.",
        ["最近触发"] = "Last trigger", ["报告数"] = "Reports", ["错误详情"] = "Error details",
        ["全部点位趋势"] = "All-point trends", ["查看"] = "View", ["新建任务"] = "New task",
        ["全部点位"] = "All points",
        ["实时更新"] = "Live",
        ["视图已暂停"] = "View paused",
        ["后台采集中"] = "Collecting",
        ["暂停视图"] = "Pause view",
        ["恢复视图"] = "Resume view",
        ["最近 1000 条"] = "Latest 1,000 samples",
        ["选取点位"] = "Select points",
        ["查看本次明细"] = "View samples",
        ["触发阈值"] = "Trigger",
        ["搜索点位或 ItemID"] = "Search name or ItemID",
        ["包含表头"] = "Headers",
        ["复制选区"] = "Copy selection",
        ["导出 CSV"] = "Export CSV",
        ["复制采样详情"] = "Copy sample details",
        ["OPC 时间"] = "OPC time",
        ["质量码"] = "Quality",
        ["超出显示范围"] = "Outside sample limit",
        ["已选 {0} 个点位 × {1} 个时刻"] = "Selected {0} points × {1} times",
        ["有效值 {0}"] = "Valid {0}",
        ["异常 {0}"] = "Issues {0}",
        ["{0} 个点位   |   采样间隔 {1} 秒"] = "{0} points   |   Interval {1} s",
        ["未选择采样值"] = "Select sample values",
        ["已复制"] = "Copied",
        ["已导出"] = "Exported",
        ["导出当前日期和搜索结果中的全部数据"] = "Export all rows and times for the selected date and search",
        ["未找到匹配点位"] = "No points match",
        ["超过最近 1000 条，无法在明细中定位。"] = "This round is outside the latest 1,000 samples.",
        ["恢复全部点位"] = "Show all points",
        ["原始值"] = "Raw value",
        ["显示范围"] = "Range", ["分钟"] = "min",
        ["配置 / 点位"] = "Configure / points", ["删除任务"] = "Delete task", ["查看点位趋势"] = "View point trends",
        ["开始检测"] = "Start detection", ["停止检测"] = "Stop detection", ["事件 / 报告"] = "Events / reports",
        ["打开目录"] = "Open folder", ["等待采集"] = "Waiting", ["连接中"] = "Connecting", ["采集中"] = "Collecting",
        ["采集异常"] = "Collection fault", ["未加载"] = "Not loaded", ["检测中"] = "Detecting",
        ["收集触发后数据"] = "Collecting post-trigger", ["已停止检测"] = "Detection stopped", ["未启动检测"] = "Detection off",
        ["点位名称"] = "Point name", ["时间"] = "Time", ["客户端采样时间"] = "Client sampling time", ["数值"] = "Value", ["质量"] = "Quality",
        ["测点名："] = "Tag: ", ["数据时间："] = "Time: ", ["值："] = "Value: ",
        ["："] = ": ", ["读取失败"] = "Read failed", ["质量无效"] = "Bad quality",
        ["非数值"] = "Non-numeric", ["缺失采样"] = "Missing sample",
        ["OPC 原始时间戳"] = "Original OPC timestamp", ["数据时间"] = "Time", ["读取错误"] = "Read error", ["复制"] = "Copy",
        ["复制完整单元格内容"] = "Copy entire cell", ["新建监测任务"] = "New monitoring task", ["配置监测任务"] = "Configure monitoring task",
        ["服务器主机"] = "Server host", ["端口"] = "Port", ["CLSID（可选）"] = "CLSID (optional)", ["凭据用户名"] = "Credential user",
        ["全部点位（1–64）"] = "All points (1–64)", ["添加点位"] = "Add points", ["移除点位"] = "Remove points",
        ["设为触发点"] = "Set trigger point", ["采样间隔（秒）"] = "Interval (seconds)", ["触发规则"] = "Trigger rule",
        ["触发点 ItemID"] = "Trigger ItemID", ["比较条件"] = "Comparison", ["数值阈值"] = "Threshold",
        ["触发前时长（秒）"] = "Pre-trigger (s)", ["触发后时长（秒）"] = "Post-trigger (s)", ["报告输出目录"] = "Output folder",
        ["浏览目录…"] = "Browse folder…", ["保存"] = "Save", ["取消"] = "Cancel", ["添加"] = "Add",
        ["添加到监测任务"] = "Add to monitoring task", ["新建任务并带入所选点位…"] = "New task with selected points…",
        ["启用数值阈值规则（保存不会启动检测）"] = "Enable numeric rule (saving does not start detection)",
        ["暂停视图刷新（采集继续）"] = "Pause view updates (collection continues)",
        ["继续视图刷新（采集继续）"] = "Resume view updates (collection continues)",
        ["实时趋势（共用时间轴）"] = "Live trends (shared time axis)",
        ["实时趋势"] = "Live Trends", ["采样明细"] = "Samples",
        ["采样明细（最近 1000 条；完整事件数据见 CSV）"] = "Samples (latest 1000; full event data in CSV)",
        ["触发时间"] = "Trigger time", ["事件状态"] = "Event state", ["窗口完整性"] = "Window integrity",
        ["报告生成时间"] = "Report generated", ["失败次数"] = "Failures", ["PDF 路径"] = "PDF path", ["CSV 路径"] = "CSV path",
        ["完整错误"] = "Full error", ["查看 PDF"] = "View PDF", ["打开 CSV"] = "Open CSV", ["打开事件目录"] = "Open event folder",
        ["重试失败报告"] = "Retry failed report", ["已完成"] = "Completed", ["保存失败"] = "Save failed",
        ["部分文件已生成"] = "Partially generated", ["等待生成报告"] = "Pending report", ["暂无采样数据"] = "No samples yet",
        ["采集与检测独立：未启动检测或未设置规则时仍可查看趋势，不生成报告。检测中请先停止再修改配置。"] =
            "Collection and detection are independent: trends remain available without detection or a rule; no reports are generated. Stop detection before editing the configuration."
    };
    internal static string Text(string caption) => UiText.Culture.Name.StartsWith("zh", StringComparison.OrdinalIgnoreCase)
        ? caption : English.GetValueOrDefault(caption) ?? caption;
    internal static string? StartRequirementError(MonitoringTaskDraft draft)
    {
        ArgumentNullException.ThrowIfNull(draft);
        if (draft.Points.Count == 0) return Text("请先为任务添加点位。");
        if (draft.Trigger is not { Enabled: true } trigger) return Text("请先启用数值阈值规则。");
        if (string.IsNullOrWhiteSpace(trigger.ItemId)
            || !draft.Points.Any(point => string.Equals(point.ItemId, trigger.ItemId, StringComparison.Ordinal)))
            return Text("请先从任务点位中选择触发点。");
        if (!Enum.IsDefined(trigger.Comparison)) return Text("请选择有效的比较条件。");
        if (trigger.Threshold is not { } threshold || !double.IsFinite(threshold))
            return Text("请先填写有效的数值阈值。");
        return null;
    }
    internal static T Caption<T>(T control, string caption) where T : Control =>
        UiBindings.Bind(control, "Text", () => Text(caption));
    internal static Button Button(string caption) => MainForm.ActionButton(() => Text(caption));
    internal static TextSelectableDataGridView Grid(params (string Name, string Text, int Width)[] columns)
    {
        var grid = new TextSelectableDataGridView
        {
            Dock = DockStyle.Fill, ReadOnly = true, AllowUserToAddRows = false,
            AllowUserToDeleteRows = false, RowHeadersVisible = false, MultiSelect = true,
            SelectionMode = DataGridViewSelectionMode.CellSelect,
            ClipboardCopyMode = DataGridViewClipboardCopyMode.EnableWithoutHeaderText
        };
        UiTheme.StyleGrid(grid, fullRowSelection: false);
        void FitHeader(DataGridViewColumn column)
        {
            if (grid.IsDisposed || column.DataGridView != grid) return;
            var style = column.HeaderCell.InheritedStyle;
            var textWidth = TextRenderer.MeasureText(column.HeaderText, style.Font ?? grid.Font,
                Size.Empty, TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix).Width;
            column.MinimumWidth = textWidth + style.Padding.Horizontal + (int)Math.Ceiling(6 * grid.DeviceDpi / 96d);
        }
        grid.ColumnAdded += (_, e) => UiBindings.BindAction(e.Column, "MonitoringHeaderWidth", () => FitHeader(e.Column));
        grid.DpiChangedAfterParent += (_, _) => { foreach (DataGridViewColumn column in grid.Columns) FitHeader(column); };
        foreach (var (name, text, width) in columns)
            grid.Columns.Add(UiBindings.Bind(new DataGridViewTextBoxColumn { Name = name,
                Width = width, SortMode = DataGridViewColumnSortMode.NotSortable }, "HeaderText", () => Text(text)));
        var menu = new ContextMenuStrip { ShowImageMargin = false, Font = UiTheme.BodyFont() };
        var copy = UiBindings.Bind(new ToolStripMenuItem
        {
            Name = "CopySelection", ShortcutKeys = Keys.Control | Keys.C
        }, "Text", () => Text("复制"));
        copy.Click += (_, _) => Try(grid, () => { if (grid.GetClipboardContent() is { } data) Clipboard.SetDataObject(data); });
        var complete = UiBindings.Bind(new ToolStripMenuItem(), "Text", () => Text("复制完整单元格内容"));
        complete.Click += (_, _) => Try(grid, () =>
        {
            var value = Convert.ToString(grid.CurrentCell?.Value);
            if (!string.IsNullOrEmpty(value)) Clipboard.SetText(value);
        });
        menu.Items.AddRange([copy, complete]); grid.ContextMenuStrip = menu;
        grid.MouseDown += (_, e) =>
        {
            if (e.Button != MouseButtons.Right) return;
            var hit = grid.HitTest(e.X, e.Y);
            if (hit.RowIndex >= 0 && hit.ColumnIndex >= 0 && !grid[hit.ColumnIndex, hit.RowIndex].Selected)
            { grid.ClearSelection(); grid.CurrentCell = grid[hit.ColumnIndex, hit.RowIndex]; grid.CurrentCell.Selected = true; }
        };
        return grid;
    }

    internal static void Try(Control owner, Action action)
    {
        try { action(); }
        catch (Exception exception) { Error(owner, exception); }
    }

    internal static void Error(Control owner, Exception exception)
    {
        var zh = UiText.Culture.Name.StartsWith("zh", StringComparison.OrdinalIgnoreCase);
        var message = ErrorMessage(exception);
        if (exception is ArgumentException argument)
            message = argument.ParamName switch
            {
                "Name" => zh ? "请输入任务名称，且名称不能与已有任务重复。" : "Enter a task name that is not already used.",
                "Points" => zh ? "启动前请添加 1～64 个点位，ItemID 不能为空或重复。" : "Add 1–64 points before starting; ItemIDs must be non-empty and unique.",
                "Trigger" or "TriggerRule" => zh ? "规则尚未完整：请选择任务中的触发点，并输入有限数值阈值。可先保存，稍后配置。" : "Select a task trigger point and enter a finite numeric threshold. An unfinished rule can be saved for later.",
                "PointSourceServer" => zh ? "当前 OPC 服务器与任务点位来源不一致，请在连接测试页切换到对应服务器。" : "The current OPC server differs from the point source. Select the corresponding server on Connection test.",
                "OutputDirectory" => zh ? "启用触发规则时，请先设置可写的报告输出目录。" : "Set a writable report output folder before starting a task with a trigger rule.",
                _ => argument.Message
            };
        var guide = exception switch
        {
            ArgumentException { ParamName: "Name" or "Trigger" or "TriggerRule" or "OutputDirectory" } => GuideTopic.TaskInput,
            System.Runtime.InteropServices.ExternalException when owner is MonitoringSampleGrid => GuideTopic.Clipboard,
            IOException or UnauthorizedAccessException when owner is MonitoringSampleGrid => GuideTopic.Export,
            _ => GuideTopic.Monitor
        };
        SelectableMessageDialog.Show(owner.FindForm(), message, Text("监测任务"), MessageBoxButtons.OK, MessageBoxIcon.Error,
            guide: guide);
    }

    internal static string ErrorMessage(Exception exception)
    {
        if (exception is AggregateException aggregate)
        {
            var summary = aggregate.Message;
            foreach (var inner in aggregate.InnerExceptions.Reverse())
            {
                var suffix = $" ({inner.Message})";
                if (summary.EndsWith(suffix, StringComparison.Ordinal)) summary = summary[..^suffix.Length];
            }
            return ErrorMessage(new InvalidOperationException(summary)) + Environment.NewLine
                + string.Join(Environment.NewLine, aggregate.Flatten().InnerExceptions.Select(ErrorMessage).Distinct(StringComparer.Ordinal));
        }
        var lines = UiText.Render(BackendText.FromException(exception)).Replace("\r\n", "\n").Split('\n');
        return string.Join(Environment.NewLine, lines.Where(line =>
        {
            var trimmed = line.TrimStart();
            return !(trimmed.StartsWith("at ", StringComparison.Ordinal) && trimmed.Contains('('))
                && !trimmed.StartsWith("--- End of stack trace", StringComparison.Ordinal);
        }).Select(line => System.Text.RegularExpressions.Regex.Replace(line,
            @"^(?:\w+\.)+\w+Exception(?:\s+\((0x[0-9A-Fa-f]+)\))?:\s*",
            match => match.Groups[1].Success ? $"{match.Groups[1].Value}: " : "")));
    }

    internal static void Open(Control owner, string? path) => Try(owner, () =>
    {
        if (string.IsNullOrWhiteSpace(path) || (!File.Exists(path) && !Directory.Exists(path)))
            throw new FileNotFoundException("目录或报告文件尚不存在。", path);
        Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
    });
}
