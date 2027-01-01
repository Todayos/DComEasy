using System.Runtime.InteropServices;
using DComEasy.App;
using DComEasy.Core.Localization;

internal static partial class Program
{
    private static void CheckDialogScrolling(string? screenshots)
    {
        var originalCulture = UiText.Culture.Name;
        try
        {
            if (screenshots is not null) Directory.CreateDirectory(screenshots);
            CheckCloseRememberLayout(screenshots);
            foreach (var language in new[] { "zh-CN", "en-US" })
            {
                UiText.Select(language);
                CheckDialogLayout(language, screenshots);
                var heading = UiText.Get("App.Inspection.Help.Topic1");
                var section = heading + "\n" + UiText.Get("App.Inspection.Help.Topic1.Steps");
                var text = string.Join("\n", Enumerable.Repeat(section, 8)).ReplaceLineEndings("\r\n");
                var type = typeof(MainForm).Assembly.GetType("DComEasy.App.SelectableMessageDialog")!;
                using var dialog = (Form)Activator.CreateInstance(type, PrivateInstance, null,
                    [text, UiText.Get("App.Inspection.Help.Title"), MessageBoxButtons.OK, MessageBoxIcon.Information,
                        MessageBoxDefaultButton.Button1, true, null, 430, false, true, true], null)!;
                dialog.StartPosition = FormStartPosition.Manual;
                dialog.Height = 430;
                dialog.Location = new Point(-32000, -32000);
                dialog.Show();
                Application.DoEvents();
                var message = Descendants(dialog).OfType<RichTextBox>().Single();
                var bar = Descendants(dialog).Single(control => control.GetType().Name == "SlimRichTextBoxScrollBar");
                var header = Descendants(dialog).Single(control => control.GetType().Name == "DialogHeader");
                var close = Field<Button>(header, "_closeButton");
                var point = message.PointToScreen(new Point(message.Width / 2, message.Height / 2));
                var coordinates = new IntPtr((point.Y << 16) | (point.X & 0xffff));
                Check(message.ReadOnly && message.DetectUrls && message.ContextMenuStrip is not null,
                    $"{language}: help must retain selectable text, links and copying");
                var viewport = message.RectangleToScreen(message.ClientRectangle);
                var dialogBounds = dialog.RectangleToScreen(dialog.ClientRectangle);
                Check(dialogBounds.Bottom - viewport.Bottom >= 20 * dialog.DeviceDpi / 96,
                    $"{language}: a button-free help dialog must leave a visible bottom inset");

                message.Select(0, 1);
                var headingSize = message.SelectionFont?.SizeInPoints ?? 0;
                message.Select(message.Text.IndexOf("1. ", StringComparison.Ordinal) + 3, 1);
                Check(headingSize > message.SelectionFont?.SizeInPoints && message.SelectionHangingIndent > 0,
                    $"{language}: help headings must stand out and wrapped steps must align with their text");
                var lastHeading = message.Text.LastIndexOf(heading, StringComparison.Ordinal);
                Check(lastHeading > 0, $"{language}: the final help heading must be present");
                message.Select(lastHeading, heading.Length);
                Check(message.SelectionFont?.SizeInPoints == headingSize, $"{language}: section styling must survive CRLF line breaks");
                message.Select(0, 0);
                Save("top");
                if (SystemInformation.MouseWheelScrollLines != 0)
                {
                    message.Select(12, 0);
                    close.Focus();
                    var first = FirstLine();
                    Wheel(close, -120);
                    Check(FirstLine() > first, $"{language}: wheel input must scroll help while the close button has focus");
                    Reset();
                    Wheel(message, -120);
                    Check(FirstLine() > 0, $"{language}: wheel input over help text must scroll the actual content");
                    Reset();
                    Wheel(bar, -120);
                    Check(FirstLine() > 0, $"{language}: wheel input over the slim scrollbar must scroll the actual content");
                    Check(message.SelectionStart == 12 && !message.Focused,
                        $"{language}: scrolling must preserve the text selection and must not force focus into the text");
                    Reset();
                    Wheel(message, -40);
                    Wheel(message, -40);
                    Check(FirstLine() == 0, $"{language}: partial wheel deltas must accumulate without jumping early");
                    Wheel(message, -40);
                    Check(FirstLine() > 0, $"{language}: three partial wheel deltas must produce one scroll step");
                    for (var index = 0; index < 100; index++) Wheel(message, -120);
                    var last = message.GetPositionFromCharIndex(message.TextLength - 1);
                    Check(last.Y >= 0 && last.Y + message.Font.Height <= message.ClientSize.Height,
                        $"{language}: scrolling to the end must reveal the complete final line (y={last.Y}, height={message.Height})");
                }
                message.SelectAll();
                Check(message.SelectedText.Replace("\r\n", "\n") == text.Replace("\r\n", "\n"),
                    $"{language}: the entire help text must remain selectable after scrolling");
                Save("bottom");

                int FirstLine() => (int)DialogScrollMessage(message.Handle, 0x00CE, IntPtr.Zero, IntPtr.Zero);
                void Wheel(Control target, int delta)
                {
                    DialogScrollMessage(target.Handle, 0x020A, new IntPtr(delta << 16), coordinates);
                    Application.DoEvents();
                }
                void Reset()
                {
                    DialogScrollMessage(message.Handle, 0x00B6, IntPtr.Zero, new IntPtr(-10000));
                    Application.DoEvents();
                }
                void Save(string state)
                {
                    if (screenshots is null) return;
                    Directory.CreateDirectory(screenshots);
                    using var frame = new Bitmap(dialog.Width, dialog.Height);
                    dialog.DrawToBitmap(frame, new Rectangle(Point.Empty, frame.Size));
                    frame.Save(Path.Combine(screenshots, $"{language}-inspection-help-{state}.png"));
                }
            }
        }
        finally { UiText.Select(originalCulture); }
    }

    private static void CheckDialogLayout(string language, string? screenshots)
    {
        var zh = language == "zh-CN";
        foreach (var (name, arguments) in new (string, object[])[] { ("Reports.ReportExportDialog", []), ("OpcRefreshIntervalDialog", [5]) })
        {
            var formType = typeof(MainForm).Assembly.GetType("DComEasy.App." + name)!;
            using var form = (Form)Activator.CreateInstance(formType, PrivateInstance, null, arguments, null)!;
            form.StartPosition = FormStartPosition.Manual;
            form.Location = new Point(-32000, -32000);
            form.Show();
            Application.DoEvents();
            var accept = (Control)form.AcceptButton!;
            var cancel = (Control)form.CancelButton!;
            if (name == "OpcRefreshIntervalDialog")
            {
                Check(accept.Text == UiText.Get("App.SelectableMessageDialog.OK"), $"{language}: refresh interval must not show a report export action");
                var input = Descendants(form).OfType<NumericUpDown>().Single().Parent!;
                Check(input.Parent!.ClientRectangle.Contains(input.Bounds), $"{language}: numeric input border must fit the dialog");
            }
            var gap = accept.Left - cancel.Right;
            Check(gap >= form.LogicalToDeviceUnits(8) && accept.Top == cancel.Top
                && accept.Bottom <= accept.Parent!.ClientSize.Height && accept.Right <= accept.Parent.ClientSize.Width,
                $"{language}/{name}: actions must stay aligned, separated and visible");
            if (screenshots is null) continue;
            using var shot = new Bitmap(form.Width, form.Height);
            form.DrawToBitmap(shot, form.ClientRectangle);
            shot.Save(Path.Combine(screenshots, $"{language}-{name}.png"));
        }
        var error = UiText.Get("App.MainForm.StageCode", zh ? "无法连接到指定的 OPC 服务器。" : "Could not connect to the OPC server.", "connection", "0x800706BA")
            + UiText.Get("App.MainForm.Suggestion", zh ? "请检查服务器地址及防火墙配置。" : "Check the host and firewall settings.");
        var changes = zh ? "[DCOM] 修改访问权限 -> OPCEnum\r\n[OPC DA] 更新组件 -> Demo.Server"
            : "[DCOM] Update access permissions -> OPCEnum\r\n[OPC DA] Update components -> Demo.Server";
        var warning = UiText.Get("App.MainFormPresenter.DeleteLocalUserWarning", "opc_demo", "S-1-5-21-123456789-123456789-123456789-1001");
        var type = typeof(MainForm).Assembly.GetType("DComEasy.App.SelectableMessageDialog")!;
        foreach (var (message, title, icon) in new[]
        {
            (error, "App.MainForm.OperationFailed", MessageBoxIcon.Error),
            (changes, "App.MainFormPresenter.ConfirmConfigurationPlan", MessageBoxIcon.Question),
            (warning, "App.MainFormPresenter.DeleteLocalUser", MessageBoxIcon.Warning)
        })
        {
            var confirm = icon != MessageBoxIcon.Error;
            using var dialog = (Form)Activator.CreateInstance(type, PrivateInstance, null,
                [message, UiText.Get(title), confirm ? MessageBoxButtons.YesNo : MessageBoxButtons.OK,
                    icon, MessageBoxDefaultButton.Button2, true, null, 204], null)!;
            dialog.StartPosition = FormStartPosition.Manual;
            dialog.Location = new Point(-32000, -32000);
            dialog.Show();
            Application.DoEvents();
            var content = Descendants(dialog).OfType<RichTextBox>().Single();
            var last = content.GetPositionFromCharIndex(content.TextLength - 1);
            Check(last.Y >= 0 && last.Y + content.Font.Height <= content.ClientSize.Height,
                $"{language}/{icon}: ordinary messages must fit without scrolling");
            if (confirm)
                Check(dialog.CancelButton == dialog.AcceptButton && dialog.AcceptButton?.DialogResult == DialogResult.No,
                    $"{language}/{icon}: default confirmation must remain cancel");
            if (icon == MessageBoxIcon.Error)
            {
                content.Select(content.Text.IndexOf('\n') + 1, 1);
                var labelColor = content.SelectionColor;
                content.Select(content.Text.IndexOf("connection", StringComparison.Ordinal), 1);
                Check(content.SelectionColor != labelColor, $"{language}: error field names and values need distinct styles");
            }
            content.SelectAll();
            Check(content.SelectedText.Replace("\r\n", "\n") == message.Replace("\r\n", "\n"),
                $"{language}/{icon}: visual grouping must preserve the full copyable text");
            content.Select(0, 0);
            if (screenshots is null) continue;
            using var frame = new Bitmap(dialog.Width, dialog.Height);
            dialog.DrawToBitmap(frame, dialog.ClientRectangle);
            frame.Save(Path.Combine(screenshots, $"{language}-message-{icon}.png"));
        }
    }

    [DllImport("user32.dll", EntryPoint = "SendMessageW")]
    private static extern IntPtr DialogScrollMessage(IntPtr handle, int message, IntPtr wParam, IntPtr lParam);
}
