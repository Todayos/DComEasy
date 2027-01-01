using DComEasy.App;
using DComEasy.Core.Localization;
using System.Reflection;

internal static partial class Program
{
    private static void CheckInspectionHelp(string? screenshotDirectory)
    {
        var previousCulture = UiText.Culture.Name;
        try
        {
            UiText.Select("zh-CN");
            using var form = new NonActivatingMainForm
            {
                ShowInTaskbar = false,
                StartPosition = FormStartPosition.Manual,
                Location = new Point(-32000, -32000),
                Size = new Size(1672, 941)
            };
            form.Show();
            Application.DoEvents();
            UiText.Select("zh-CN");
            form.ShowInspection(Snapshot());
            Application.DoEvents();
            var tabs = Field<TabControl>(form, "MainTabs");
            tabs.SelectedIndex = 0;
            Application.DoEvents();
            var permissionHelp = Descendants(tabs.SelectedTab!).OfType<LinkLabel>()
                .Single(link => link.Name == "InspectionQuickHelpLink1");
            var remoteHelp = Descendants(tabs.SelectedTab!).OfType<LinkLabel>()
                .Single(link => link.Name == "InspectionQuickHelpLink2");
            RaiseLink(permissionHelp);
            Application.DoEvents();
            var helpPanel = Descendants(tabs.SelectedTab!).Single(control => control.Name == "InspectionHelpPanel");
            var host = Descendants(tabs.SelectedTab!).Single(control => control.Name == "InspectionSidebarHost");
            var back = Descendants(helpPanel).OfType<LinkLabel>()
                .Single(link => link.Name == "InspectionHelpBack");
            Check(helpPanel.Visible && helpPanel.Bounds == host.ClientRectangle,
                "inspection help must replace the existing right sidebar without moving the main page");
            Check(Descendants(helpPanel).OfType<TextBox>().Count(text => text.Visible && text.ReadOnly) == 3,
                "inspection help explanation, steps and configuration path must be selectable");
            Check(Descendants(helpPanel).Single(control => control.Name == "InspectionHelpTopicTitle").Text
                  == UiText.Get("App.Inspection.Help.Topic1"),
                "the DCOM permission help link must open the matching topic");
            if (!string.IsNullOrWhiteSpace(screenshotDirectory))
            {
                Directory.CreateDirectory(screenshotDirectory);
                using var permissionImage = new Bitmap(form.Width, form.Height);
                form.DrawToBitmap(permissionImage, new Rectangle(Point.Empty, form.Size));
                permissionImage.Save(Path.Combine(screenshotDirectory, "inspection-help-permissions-zh-CN.png"));
            }
            RaiseLink(back);
            Application.DoEvents();
            RaiseLink(remoteHelp);
            Application.DoEvents();
            Check(Descendants(helpPanel).Single(control => control.Name == "InspectionHelpTopicTitle").Text
                  == UiText.Get("App.Inspection.Help.Topic2"),
                "the remote OPC help link must open the matching topic");
            var scrollHost = Descendants(helpPanel).OfType<ScrollableControl>()
                .Single(control => control.Name == "InspectionHelpScrollHost");
            form.Size = new Size(1180, 760);
            Application.DoEvents();
            var lastAction = Descendants(helpPanel).Single(control => control.Name == "InspectionHelpOpenConfiguration");
            var actionBounds = lastAction.RectangleToScreen(lastAction.ClientRectangle);
            var hostBounds = scrollHost.RectangleToScreen(scrollHost.ClientRectangle);
            Check(hostBounds.Contains(actionBounds) || scrollHost.VerticalScroll.Visible,
                "help must remain reachable through vertical scrolling when the window is short");
            form.Size = new Size(1672, 941);
            Application.DoEvents();

            if (!string.IsNullOrWhiteSpace(screenshotDirectory))
            {
                Directory.CreateDirectory(screenshotDirectory);
                using var image = new Bitmap(form.Width, form.Height);
                form.DrawToBitmap(image, new Rectangle(Point.Empty, form.Size));
                image.Save(Path.Combine(screenshotDirectory, "inspection-help-remote-zh-CN.png"));
            }

            var configure = Descendants(helpPanel).OfType<Button>()
                .Single(button => button.Name == "InspectionHelpOpenConfiguration");
            configure.PerformClick();
            Application.DoEvents();
            Check(tabs.SelectedIndex == 1, "the help action must open the configuration page");
            tabs.SelectedIndex = 0;
            Application.DoEvents();

            RaiseLink(back);
            Application.DoEvents();
            Check(!helpPanel.Visible
                  && Descendants(tabs.SelectedTab!).Single(control => control.Name == "InspectionQuickHelp").Visible,
                "the Back link must restore the diagnosis conclusion sidebar");

            var faq = Descendants(tabs.SelectedTab!).OfType<LinkLabel>()
                .Single(link => link.Name == "InspectionQuickHelpLink3");
            foreach (var language in new[] { "zh-CN", "en-US" })
            {
                form.Size = new Size(1180, 760);
                UiText.Select(language);
                RaiseLink(faq);
                Application.DoEvents();
                Check(scrollHost.AutoScrollPosition.Y == 0,
                    $"{language}: reopening the FAQ must start at the top ({scrollHost.AutoScrollPosition.Y})");
                var heading = Descendants(helpPanel).OfType<Label>()
                    .Single(label => label.Text == UiText.Get("App.Inspection.Help.Title"));
                Check(heading.GetPreferredSize(Size.Empty).Width <= heading.Width,
                    $"{language}: the help heading must fit beside the Back link");
                var fields = Descendants(helpPanel).OfType<TextBox>().Where(field => field.Visible).ToArray();
                var questions = fields.Where(field => field.Name.StartsWith("InspectionFaqQuestion")).ToArray();
                var answers = fields.Where(field => field.Name.StartsWith("InspectionFaqAnswer")).ToArray();
                Check(questions.Length == 4 && answers.Length == 4,
                    $"{language}: FAQ must show four separate questions and answers");
                foreach (var (question, answer) in questions.Zip(answers))
                {
                    Check(question.ForeColor != answer.ForeColor && question.Font.Bold && !answer.Font.Bold,
                        $"{language}: {question.Name} must be visually distinct from the answer");
                    Check(question.ReadOnly && answer.ReadOnly && question.Left == answer.Left
                          && answer.Top > question.Bottom && answer.ContextMenuStrip is not null,
                        $"{language}: each selectable answer must start below its question");
                }
                var markers = Descendants(helpPanel).OfType<Label>().Where(label => label.Visible).ToArray();
                foreach (var marker in new[] { "Q", "A" })
                    Check(markers.Count(label => label.Text == marker) == 4,
                        $"{language}: every FAQ pair must have an explicit {marker} marker");
                var open = Descendants(helpPanel).OfType<Button>().Single(button => button.Name == "OpenInstallDirectory");
                var copy = Descendants(helpPanel).OfType<Button>().Single(button => button.Name == "CopyRepairCommand");
                var script = Path.Combine(AppContext.BaseDirectory, "tools", "Repair-DComEasyOpcUser.ps1");
                Check(open.Visible && open.AccessibleDescription == AppContext.BaseDirectory && File.Exists(script),
                    $"{language}: the installation folder must contain the shipped repair script");
                var shell = fields.Single(field => field.Name == "InspectionFaqShellRepair");
                var run = fields.Single(field => field.Name == "InspectionFaqRunRepair");
                Check(shell.Text.Contains("Alt + D") && shell.Text.Contains("powershell") && shell.Text.Contains("Enter")
                      && shell.Text.Contains(language == "zh-CN" ? "地址栏" : "address bar"),
                    $"{language}: show the Explorer shortcut to open PowerShell in the current folder");
                var content = string.Join(" ", fields.Select(field => field.Text));
                Check(helpPanel.Visible && content.Contains(language == "zh-CN" ? "密码" : "password")
                      && content.Contains("-Apply") && content.Contains("SID"),
                    $"{language}: FAQ must explain password repair and the SID change on account recreation");
                void CheckFaqLayout()
                {
                    foreach (var (answer, next) in answers.Zip(questions.Skip(1)))
                    {
                        var bottom = answer.Bottom;
                        if (answer.Name == "InspectionFaqAnswerRepair")
                        {
                            Check(open.Top >= bottom && shell.Top >= open.Bottom && copy.Top >= shell.Bottom && run.Top >= copy.Bottom,
                                $"{language} {form.Width}: folder, shortcut, copy action and instructions must be in order");
                            foreach (var button in new[] { open, copy })
                                Check(button.GetPreferredSize(Size.Empty).Width <= button.Width,
                                    $"{language} {form.Width}: {button.Name} caption must fit");
                            bottom = run.Bottom;
                        }
                        var gap = next.Top - bottom;
                        Check(gap >= answer.Font.Height / 2 && gap <= 2 * answer.Font.Height,
                            $"{language} {form.Width}: unexpected gap after {answer.Name} ({gap}px)");
                    }
                    foreach (var field in fields.Where(field => field.Multiline))
                    {
                        var first = field.GetPositionFromCharIndex(0).Y;
                        var bottom = field.GetPositionFromCharIndex(field.TextLength - 1).Y + field.Font.Height;
                        var extra = field.ClientSize.Height - bottom;
                        Check(first >= 0 && extra >= 0 && extra < field.Font.Height,
                            $"{language} {form.Width}: {field.Name} must fit without clipping or empty lines " +
                            $"(first={first}, bottom={bottom}, height={field.ClientSize.Height})");
                    }
                }
                CheckFaqLayout();
                if (!string.IsNullOrWhiteSpace(screenshotDirectory))
                {
                    using var faqImage = new Bitmap(helpPanel.Width, helpPanel.Height);
                    helpPanel.DrawToBitmap(faqImage, helpPanel.ClientRectangle);
                    faqImage.Save(Path.Combine(screenshotDirectory, $"inspection-help-faq-{language}.png"));
                }
                var idleCaption = copy.Text;
                shell.Select(0, 2);
                copy.PerformClick();
                var actual = Clipboard.GetText();
                Check(actual == copy.AccessibleDescription && actual.StartsWith("Start-Process ")
                      && actual.Contains("-Verb RunAs ") && actual.EndsWith($"-File \"{script.Replace("'", "''")}\" -Apply'")
                      && !actual.Contains('\n') && !actual.Contains('\r') && copy.Text != idleCaption && tabs.SelectedIndex == 0,
                    $"{language}: one click must copy one command containing the full script path and -Apply without help text");
                shell.Select(0, 0);
                scrollHost.ScrollControlIntoView(lastAction);
                Application.DoEvents();
                Check(scrollHost.RectangleToScreen(scrollHost.ClientRectangle)
                        .Contains(lastAction.RectangleToScreen(lastAction.ClientRectangle)),
                    $"{language}: actions after the FAQ must be reachable");
                scrollHost.AutoScrollPosition = Point.Empty;
                form.Size = new Size(1672, 1040);
                Application.DoEvents();
                CheckFaqLayout();
                if (!string.IsNullOrWhiteSpace(screenshotDirectory))
                {
                    using var fullImage = new Bitmap(helpPanel.Width, helpPanel.Height);
                    helpPanel.DrawToBitmap(fullImage, helpPanel.ClientRectangle);
                    fullImage.Save(Path.Combine(screenshotDirectory, $"inspection-help-faq-full-{language}.png"));
                }
                RaiseLink(back);
                Application.DoEvents();
            }
            RaiseLink(permissionHelp);
            Application.DoEvents();
            Check(Descendants(helpPanel).Single(control => control.Name == "InspectionHelpSteps").Visible
                  && !Descendants(helpPanel).Single(control => control.Name == "InspectionHelpFaq").Visible,
                "opening another help topic must restore its steps and hide all FAQ entries");
        }
        finally
        {
            UiText.Select(previousCulture);
        }
    }

    private static void RaiseLink(LinkLabel link)
    {
        typeof(LinkLabel).GetMethod("OnLinkClicked", BindingFlags.Instance | BindingFlags.NonPublic)!
            .Invoke(link, [new LinkLabelLinkClickedEventArgs(link.Links[0])]);
    }
}
