using DComEasy.App;
using DComEasy.Core.Connections;
using DComEasy.Core.Localization;

internal static partial class Program
{
    private static void RecordProbe(MainForm form, ConnectionProbeResult result)
    {
        Func<CancellationToken, Task> attempt = _ => { form.ShowProbeResult(result); return Task.CompletedTask; };
        var run = (Task)typeof(MainForm).GetMethod("RunAsync", PrivateInstance)!.Invoke(form, [attempt, true])!;
        PumpUntil(() => run.IsCompleted, "connection attempt must finish");
        run.GetAwaiter().GetResult();
    }

    private static void CheckCurrentRecord(MainForm form)
    {
        var results = Field<TabControl>(form, "_connectionResultsTabs");
        var details = Field<RichTextBox>(form, "ConnectionLogTextBox");
        var text = details.Text;
        Check(results.SelectedIndex == 0 && details.Visible && details.ReadOnly && details.ShortcutsEnabled && text.Length > 0,
            "the complete result must be visible and selectable without opening history");
        results.SelectedIndex = 1;
        var history = Field<DataGridView>(form, "_connectionHistoryGrid");
        if (history.RowCount > 1) history.CurrentCell = history.Rows[1].Cells[0];
        history.CurrentCell = history.Rows[0].Cells[0];
        Check(Field<RichTextBox>(form, "_connectionHistoryDetails").Text == text,
            "the latest history entry must have exactly the same text as the current result");
        Check(history.CurrentRow?.Cells["Result"].Tag is null, "history must not ask users to find the same row again");
        results.SelectedIndex = 0;
        Application.DoEvents();
        Check(details.Visible && details.Text == text, "selecting history must leave the current result intact");
    }

    private static void CheckConnectionFailureGuidance(MainForm form, string? screenshots)
    {
        var tabs = Field<TabControl>(form, "MainTabs");
        tabs.SelectedIndex = 2;
        Field<TextBox>(form, "HostTextBox").Text = "192.0.2.124";
        Field<Control>(form, "ProgIdTextBox").Text = "Test.Server";
        Field<TextBox>(form, "UserNameTextBox").Text = "opcsmart";
        const string originalError = "System.UnauthorizedAccessException: raw diagnostic sentinel";
        const string sid = "S-1-5-21-100-200-300-1018";
        var attempt = Guid.NewGuid();
        var result = ProbeErrorClassifier.Classify(ProbeStage.ServerDiscovery,
            unchecked((int)0x80070005), TimeSpan.FromMilliseconds(600)) with
        {
            FailureDetail = originalError,
            ExecutionContext = new(attempt, DateTimeOffset.Now, DateTimeOffset.Now,
                "CLIENT", @"CLIENT\opcsmart", sid, 13520, "OPCEnum"),
            NetworkChecks = [new("TCP 135", true, DComEasy.Core.Common.BackendText.B("Probe.PortOpen"))]
        };
        foreach (var language in new[] { "zh-CN", "en-US" })
        foreach (var width in new[] { 1180, 1536 })
        {
            SelectLanguage(Field<Control>(form, "LanguageSelectorControl"), language);
            form.Size = new Size(width, width == 1180 ? 760 : 1024);
            RecordProbe(form, result);
            Application.DoEvents();
            var details = Field<RichTextBox>(form, "ConnectionLogTextBox");
            Check(details.Text.Contains("192.0.2.124") && details.Text.Contains("0x80070005") && details.Text.Contains("OPCEnum")
                && details.Text.Contains(language == "zh-CN" ? "目标服务器" : "target server")
                && details.Text.Contains(originalError) && details.Text.Contains(sid)
                && details.Text.Contains(attempt.ToString()) && details.Text.Contains("TCP 135"),
                $"{language}: show this attempt's inputs, actual error, network checks and execution context inline");
            CheckCurrentRecord(form);
            var link = Field<LinkLabel>(form, "_connectionActionLink");
            Check(link.Visible && link.Enabled && link.Text == (language == "zh-CN" ? "查看解决步骤" : "View troubleshooting steps")
                && link.Parent!.ClientRectangle.Contains(link.Bounds),
                $"{language} {width}: troubleshooting must be visible and fully clickable");
            var advice = details.Text.IndexOf(language == "zh-CN" ? "处理建议" : "Recommended steps", StringComparison.Ordinal);
            var network = details.Text.IndexOf(language == "zh-CN" ? "网络检查" : "Network checks", StringComparison.Ordinal);
            Check(advice > 0 && network > advice && details.Text.IndexOf(originalError, StringComparison.Ordinal) > network,
                "put the explanation and recommendations before supporting network and technical evidence");
            var results = Field<TabControl>(form, "_connectionResultsTabs");
            Check(!Descendants(results.TabPages[0]).OfType<Button>().Any(button =>
                    button.Text == UiText.Get("App.History.Title")),
                $"{language} {width}: the result page must not repeat the history tab as a button");
            if (screenshots is not null)
            {
                using var frame = new Bitmap(form.Width, form.Height);
                form.DrawToBitmap(frame, new Rectangle(Point.Empty, frame.Size));
                frame.Save(Path.Combine(screenshots, $"{language}-{width}-connection-actionable-error.png"));
            }
        }
        var audit = Field<TextBox>(form, "OperationLogTextBox");
        var auditBefore = audit.Text;
        SelectLanguage(Field<Control>(form, "LanguageSelectorControl"), "zh-CN");
        Check(audit.Text == auditBefore,
            "switching the result language must not append a duplicate diagnostic record");
        CheckCurrentRecord(form);
        Check(Field<RichTextBox>(form, "ConnectionLogTextBox").Text.Contains("目标服务器"),
            "changing language must refresh both views of the current attempt");
        var current = Field<LinkLabel>(form, "_connectionActionLink");
        var beforeDelete = Field<RichTextBox>(form, "ConnectionLogTextBox").Text;
        Field<TabControl>(form, "_connectionResultsTabs").SelectedIndex = 1;
        typeof(MainForm).GetMethod("DeleteSelectedConnection", PrivateInstance)!.Invoke(form, null);
        Field<TabControl>(form, "_connectionResultsTabs").SelectedIndex = 0;
        Check(current.Visible && Field<RichTextBox>(form, "ConnectionLogTextBox").Text == beforeDelete,
            "deleting a historical copy must not remove the current result or its troubleshooting action");
        Func<CancellationToken, Task> inputError = _ =>
        {
            form.ShowError(new("probe.input", "invalid", string.Join("\r\n", Enumerable.Repeat("Input validation failed", 80)),
                DComEasy.Core.Common.ErrorConfidence.Confirmed));
            return Task.CompletedTask;
        };
        var task = (Task)typeof(MainForm).GetMethod("RunAsync", PrivateInstance)!.Invoke(form, [inputError, true])!;
        PumpUntil(() => task.IsCompleted, "input validation must finish");
        task.GetAwaiter().GetResult();
        Application.DoEvents();
        var message = Field<RichTextBox>(form, "ConnectionLogTextBox");
        Check(message.GetPositionFromCharIndex(message.TextLength - 1).Y > message.ClientSize.Height
            && current.Visible && current.Parent!.ClientRectangle.Contains(current.Bounds),
            "long validation errors must scroll while keeping troubleshooting visible");
        Check(message.Text.Contains("invalid"), "preflight details must include the failure code");
        CheckCurrentRecord(form);
        const string rpcError = "COM: Creating an instance of the COM component with CLSID "
            + "{13486D51-4821-11D2-A494-3CB306C10000} from the IClassFactory failed due to the following error: "
            + "800706ba RPC 服务器不可用。(0x800706BA).";
        var unreachable = ProbeErrorClassifier.Classify(ProbeStage.ServerDiscovery, unchecked((int)0x800706BA),
            TimeSpan.FromSeconds(50.7)) with
        {
            NetworkChecks = [new("DNS", true, LocalizedText.Raw("192.0.2.124")),
                new("Ping", false, DComEasy.Core.Common.BackendText.B("Probe.PingNoReply", "TimedOut")),
                new("TCP 135", true, DComEasy.Core.Common.BackendText.B("Probe.PortOpen"))],
            FailureDetail = rpcError, ExecutionContext = result.ExecutionContext
        };
        form.Size = new Size(1668, 948);
        RecordProbe(form, unreachable);
        CheckCurrentRecord(form);
        Check(!current.Visible && message.Text.Contains("0x800706BA") && message.Text.Contains("TCP 135")
            && message.Text.IndexOf("处理建议", StringComparison.Ordinal) < message.Text.IndexOf("DNS", StringComparison.Ordinal),
            "RPC failures should explain the cause and the fix inline without a network button");
        if (screenshots is not null) SaveThemeScreenshot(form, screenshots, "connection-rpc-unavailable");
        message.SelectAll();
        var report = message.SelectedText;
        Check(report.Contains(rpcError) && report.IndexOf("连接参数", StringComparison.Ordinal) <
            report.IndexOf("原始错误", StringComparison.Ordinal) && report.Contains("执行信息")
            && message.ContextMenuStrip?.Items.Find("MessageDetails", false).Length == 1,
            "the full technical message must remain intact, selectable and available in the context menu");
        message.Select(message.TextLength, 0);
        message.ScrollToCaret();
        if (screenshots is not null) SaveThemeScreenshot(form, screenshots, "connection-rpc-technical");
        RecordProbe(form, ProbeErrorClassifier.Succeeded(TimeSpan.FromMilliseconds(620)) with
        {
            VerifiedInterfaces = ["IOPCServer::GetStatus"]
        });
        Application.DoEvents();
        var successTabs = Field<TabControl>(form, "_connectionResultsTabs");
        Check(!current.Visible && !message.Visible && Field<TreeView>(form, "OpcNodesTree").Visible
            && Field<DataGridView>(form, "OpcValueGrid").Visible
            && !Descendants(successTabs.SelectedTab!).Any(c => c.Visible && c.Name == "ConnectionDetailsSplitter"),
            "success must show nodes and monitors immediately, without details or a splitter");
        successTabs.SelectedIndex = 1;
        var records = Field<DataGridView>(form, "_connectionHistoryGrid");
        records.CurrentCell = records.Rows[0].Cells[0];
        Check(Field<RichTextBox>(form, "_connectionHistoryDetails").Text.Contains("IOPCServer::GetStatus"),
            "successful attempt details remain available in history");
        successTabs.SelectedIndex = 0;
        if (screenshots is not null) SaveThemeScreenshot(form, screenshots, "connection-success");
    }
}
