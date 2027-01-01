using System.Collections;
using DComEasy.App;
using DComEasy.Core.Connections;
using DComEasy.Core.Localization;

internal static partial class Program
{
    private static void CheckConnectionHistoryLineBreaks(MainForm form, string? screenshots)
    {
        var tabs = Field<TabControl>(form, "MainTabs");
        tabs.SelectedIndex = 2;
        var history = Field<IList>(form, "_connectionHistory");
        var previous = history.Cast<object>().ToArray();
        var entryType = typeof(MainForm).Assembly.GetType("DComEasy.App.ConnectionHistoryEntry")!;
        var results = Field<TabControl>(form, "_connectionResultsTabs");
        try
        {
            foreach (var language in new[] { "zh-CN", "en-US" })
            {
                UiText.Select(language);
                var now = DateTimeOffset.Now;
                var context = new ProbeExecutionContext(Guid.NewGuid(), now, now,
                    "SERVER", @"SERVER\opcsmart", "S-1-5-21-100-200-300-1003", 9376,
                    "OPCEnum ProgID resolution / Direct CLSID activation / {7bc0cc8e-482c-47ca-abdc-0fe7f9c6e729}");
                var result = ProbeErrorClassifier.Succeeded(TimeSpan.FromMilliseconds(127)) with
                {
                    ExecutionContext = context,
                    VerifiedInterfaces = ["IOPCServer::GetStatus"]
                };
                form.ShowProbeResult(result);
                var full = Field<string>(form, "_connectionDiagnosticText");
                foreach (var kind in new[] { "LF", "CRLF", "mixed" })
                {
                    var details = kind == "CRLF" ? full.ReplaceLineEndings("\r\n")
                        : full.ReplaceLineEndings("\n");
                    if (kind == "mixed") details = "Prior attempt\r\n\r\n" + details;
                    history.Clear();
                    var entry = Activator.CreateInstance(entryType, PrivateInstance, null,
                        [Guid.NewGuid(), now, "192.0.2.124", "135", "Test.Server", "", "opcsmart", true, details], null)!;
                    history.Add(entry);
                    typeof(MainForm).GetMethod("RenderConnectionHistory", PrivateInstance)!.Invoke(form, null);
                    results.SelectedIndex = 1;
                    Application.DoEvents();
                    var display = Field<RichTextBox>(form, "_connectionHistoryDetails");
                    CheckFields(display, kind);
                    display.SelectAll();
                    Check(display.ReadOnly && display.ShortcutsEnabled
                        && display.SelectedText.Contains("IOPCServer::GetStatus")
                        && display.SelectedText.Contains("\n"),
                        $"{language} {kind}: history must retain selectable multiline diagnostics");
                    Check((string)entryType.GetProperty("Details")!.GetValue(entry)! == details,
                        $"{language} {kind}: displaying an old record must not rewrite its stored contents");
                    if (screenshots is not null && kind == "LF")
                    {
                        display.Select(display.TextLength, 0);
                        display.ScrollToCaret();
                        using var frame = new Bitmap(form.Width, form.Height);
                        form.DrawToBitmap(frame, new Rectangle(Point.Empty, frame.Size));
                        frame.Save(Path.Combine(screenshots, $"{language}-connection-history-lines.png"));
                    }
                }

                void CheckFields(RichTextBox display, string kind)
                {
                    var labels = language == "zh-CN"
                        ? new[] { "测试编号：", "开始时间：", "结束时间：", "客户端：", "本机执行账户：",
                            "本机 SID：", "探测进程 PID：", "激活路径：", "本机身份不代表", "连接成功，已验证接口：" }
                        : new[] { "Attempt:", "Started:", "Finished:", "Client:", "Local execution account:",
                            "Local SID:", "Probe PID:", "Activation path:", "The local identity", "Connected; verified interface(s):" };
                    var priorLine = -1;
                    foreach (var label in labels)
                    {
                        var start = display.Text.IndexOf(label, StringComparison.Ordinal);
                        var line = start < 0 ? -1 : display.GetLineFromCharIndex(start);
                        Check(start >= 0 && line > priorLine,
                            $"{language} {kind}: each diagnostic field must appear on a separate native text line ({label}, line={line})");
                        priorLine = line;
                    }
                }
            }
        }
        finally
        {
            history.Clear();
            foreach (var entry in previous) history.Add(entry);
            typeof(MainForm).GetMethod("RenderConnectionHistory", PrivateInstance)!.Invoke(form, null);
            results.SelectedIndex = 0;
        }
    }
}
