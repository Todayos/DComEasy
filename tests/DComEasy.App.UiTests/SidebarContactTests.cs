using System.Globalization;
using System.Runtime.InteropServices;
using DComEasy.App;

internal static partial class Program
{
    [DllImport("kernel32.dll")]
    private static extern uint GetCurrentThreadId();
    [DllImport("user32.dll")]
    private static extern IntPtr GetThreadDesktop(uint threadId);
    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool GetUserObjectInformationW(IntPtr handle, int index,
        System.Text.StringBuilder text, uint length, out uint needed);

    private static bool IsIsolatedDesktop()
    {
        var name = new System.Text.StringBuilder(256);
        return GetUserObjectInformationW(GetThreadDesktop(GetCurrentThreadId()), 2, name, 512, out _)
            && name.ToString() == "DComEasy.SidebarValidation";
    }

    private static bool UseIsolatedSidebarDesktop()
    {
        if (IsIsolatedDesktop()) return true;
        Console.Error.WriteLine("Sidebar validation requires the isolated DComEasy.SidebarValidation desktop; refusing to show windows on the user desktop.");
        return false;
    }

    private static void CheckSidebarContact(string? screenshotDirectory, string languageCode)
    {
        foreach (var language in new[] { languageCode })
        {
            using var form = new MainForm(new NeverWrite(), new NeverProbe(), new Inspector(),
                languagePreferencePath: Path.Combine(Path.GetTempPath(), "DComEasy.FreeAccess", "sidebar-language-" + language + ".json"),
                initialUiCulture: CultureInfo.GetCultureInfo(language));
            // Main assigns this thread to a private desktop before initializing WinForms.
            // No SwitchDesktop call is made, so the user's input desktop is untouched.
            form.Show();
            Application.DoEvents();
            var contact = Descendants(form).Single(control => control.Name == "ContactDeveloperButton");
            var selector = Descendants(form).Single(control => control.Name == "LanguageSelector");
            Check(contact.Text == (language == "zh-CN" ? "联系开发者" : "Contact"),
                "contact screenshot must use the requested language");
            var textWidth = TextRenderer.MeasureText(contact.Text, contact.Font, Size.Empty,
                TextFormatFlags.SingleLine | TextFormatFlags.NoPadding).Width;
            Check(textWidth <= contact.Width - (int)Math.Round(68 * contact.DeviceDpi / 96d),
                "contact label must fit without ellipsis in both languages");
            var sidebar = contact.Parent!.Parent!;
            Check(sidebar.Width > 100 && sidebar.Height > 220, "sidebar must have a rendered layout before capture");
            using var bitmap = new Bitmap(sidebar.Width, sidebar.Height);
            sidebar.DrawToBitmap(bitmap, new Rectangle(Point.Empty, sidebar.Size));
            Check(contact.Font.Equals(selector.Font), "contact and language controls must use the same font");
            Check(contact.ForeColor == selector.ForeColor, "contact and language controls must use the same text color");
            Check(contact.Height == selector.Height, "contact and language rows must have equal heights");
            Check(contact.Left + contact.Parent.Left == selector.Left + selector.Parent!.Left,
                "contact and language rows must share the same left inset");
            if (screenshotDirectory is not null)
            {
                Directory.CreateDirectory(screenshotDirectory);
                var height = Math.Min(220, bitmap.Height);
                using var footer = bitmap.Clone(new Rectangle(0, bitmap.Height - height, bitmap.Width, height), bitmap.PixelFormat);
                footer.Save(Path.Combine(screenshotDirectory, "sidebar-contact-" + language + ".png"));
            }
            var inspected = false;
            using var timer = new System.Windows.Forms.Timer { Interval = 100 };
            timer.Tick += (_, _) =>
            {
                var dialog = form.OwnedForms.FirstOrDefault(window => window.Modal);
                if (dialog is null) return;
                timer.Stop();
                try
                {
                    Check(dialog.AcceptButton is null && !Descendants(dialog).OfType<Button>()
                        .Any(button => button.DialogResult == DialogResult.OK), "contact information must not have an OK action");
                    var message = Descendants(dialog).OfType<RichTextBox>().Single();
                    Check(!message.Focused, "opening contact information must not focus the text or show an insertion caret");
                    Check(Descendants(dialog).OfType<Button>().Any(button => button.Focused),
                        "opening contact information must focus its close action");
                    Check(message.ReadOnly && message.ShortcutsEnabled && message.ContextMenuStrip is not null,
                        "contact information must remain selectable and copyable");
                    Check(message.Text.Contains("wangzd1618@gmail.com") && message.Lines.Contains("GitHub: https://github.com/Todayos/DComEasy"),
                        "contact information must preserve the existing offline addresses");
                    Check(message.DetectUrls, "the GitHub repository URL must be clickable");
                    foreach (var address in new[] { "https://github.com/", "wangzd1618@gmail.com" })
                    {
                        var start = message.Text.IndexOf(address, StringComparison.Ordinal);
                        Check(start >= 2 && message.Text.Substring(start - 2, 2) == ": ",
                            $"{language}: use one space after the label for {address}");
                        var gap = message.GetPositionFromCharIndex(start).X
                            - message.GetPositionFromCharIndex(start - 1).X;
                        Check(gap > 0 && gap <= message.LogicalToDeviceUnits(6),
                            $"{language}: keep the label close to {address} ({gap}px)");
                    }
                    Check(message.Text.Contains(language == "zh-CN" ? "点个 Star" : "a GitHub star"),
                        "contact information must include a localized invitation to star the project");
                    if (screenshotDirectory is not null)
                    {
                        using var image = new Bitmap(dialog.Width, dialog.Height);
                        dialog.DrawToBitmap(image, new Rectangle(Point.Empty, dialog.Size));
                        image.Save(Path.Combine(screenshotDirectory, "contact-dialog-" + language + ".png"));
                    }
                    message.Focus();
                    message.Select(message.Text.IndexOf("wangzd1618@gmail.com", StringComparison.Ordinal),
                        "wangzd1618@gmail.com".Length);
                    Check(message.SelectedText == "wangzd1618@gmail.com",
                        "contact text must still support selecting an address after opening");
                    inspected = true;
                }
                finally { dialog.Close(); }
            };
            timer.Start();
            ((Button)contact).PerformClick();
            Check(inspected, "contact entry must open its information dialog");
            form.Close();
        }
    }
}
