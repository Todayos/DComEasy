using DComEasy.App;
using DComEasy.Core.Localization;
using DComEasy.Core.Monitoring;

internal static partial class Program
{
    private static void CheckTextOverflowLayout(string? screenshots)
    {
        using var form = new NonActivatingMainForm
        {
            ShowInTaskbar = false,
            StartPosition = FormStartPosition.Manual,
            Location = new Point(-32000, -32000)
        };
        form.Show();
        var tabs = Field<TabControl>(form, "MainTabs");
        var pageNames = new[] { "diagnosis", "configuration", "connection", "network", "monitoring" };
        CheckInspectionEvidenceUi(form, screenshots);
        foreach (var language in new[] { "zh-CN", "en-US" })
        foreach (var width in new[] { 1180, 1440, 1536 })
        {
            SelectLanguage(Field<Control>(form, "LanguageSelectorControl"), language);
            form.Size = new Size(width, width == 1180 ? 760 : width == 1536 ? 1024 : 900);
            for (var page = 0; page < tabs.TabCount; page++)
            {
                tabs.SelectedIndex = page;
                Application.DoEvents();
                foreach (var button in Descendants(form).OfType<Button>()
                             .Where(button => button.Visible && !string.IsNullOrWhiteSpace(button.Text)))
                {
                    var requiredWidth = ButtonTextRequiredWidth(button);
                    Check(requiredWidth <= button.ClientSize.Width,
                        $"{language} {width} page {page}: {button.Name}/{button.Text} text must fit without ellipsis " +
                        $"(required={requiredWidth}, actual={button.ClientSize.Width})");
                }

                var visible = tabs.Parent!.RectangleToScreen(tabs.Parent.ClientRectangle);
                var pageBoundsX = tabs.SelectedTab!.RectangleToScreen(tabs.SelectedTab.ClientRectangle);
                Check(pageBoundsX.Left == visible.Left && pageBoundsX.Right == visible.Right,
                    $"{language} {width} page {page}: both card borders must fit the visible tab area");
                if (page == 0)
                {
                    foreach (var field in new[] { "_inspectionDetailNameLabel", "_inspectionDetailStatusLabel" })
                    {
                        var label = Field<Label>(form, field);
                        Check(label.GetPreferredSize(Size.Empty).Width <= label.Width,
                            $"{language} {width}: show the complete diagnosis conclusion ({field})");
                    }
                    var advice = Descendants(tabs.SelectedTab!).Single(control => control.Name == "InspectionSuggestedActionsBody");
                    Check(advice.Controls.Cast<Control>().All(p => p.Bottom <= advice.ClientSize.Height),
                        $"{language} {width}: show every suggested action");
                    var links = Descendants(tabs.SelectedTab!).Single(control => control.Name == "InspectionQuickHelpBody");
                    Check(links.Parent!.Parent!.ClientRectangle.Contains(links.Parent.Bounds),
                        $"{language} {width}: all three help links must fit in the sidebar");
                    foreach (var label in Descendants(tabs.SelectedTab!).OfType<Label>().Where(label =>
                                 label.Name == "InspectionExplanationBody" || label.Name.StartsWith("InspectionLegendTitle")
                                 || label.Name.StartsWith("InspectionLegendBody")))
                        Check(label.GetPreferredSize(new Size(label.Width, 0)).Height <= label.Height,
                            $"{language} {width}: diagnosis note and legend must show complete text ({label.Name})");
                }
                if (page == 1)
                {
                    var hint = Descendants(tabs.SelectedTab!).OfType<Label>()
                        .Single(c => c.Text == UiText.Get("App.MainForm_Designer.ClickAPermissionHeaderToSelectClear"));
                    Check(hint.Right <= hint.Parent!.ClientSize.Width - hint.Parent.Padding.Right,
                        $"{language} {width}: the permissions hint must fit its card");
                    var pageBounds = tabs.SelectedTab!.RectangleToScreen(tabs.SelectedTab.ClientRectangle);
                    foreach (var radio in Descendants(tabs.SelectedTab).OfType<RadioButton>())
                    foreach (var label in radio.Parent!.Controls.OfType<Label>())
                        Check(label.GetPreferredSize(new Size(label.Width, 0)).Height <= label.Height,
                            $"{language} {width}: authentication descriptions must show every wrapped line " +
                            $"(text={label.Text}, required={label.GetPreferredSize(new Size(label.Width, 0)).Height}, actual={label.Height})");
                    foreach (var name in new[]
                             {
                                 "ConfigurationChangesTabButton", "ConfigurationTemplateButton",
                                 "PreviewConfigurationButton", "ConfigureButton"
                             })
                    {
                        var button = Field<Button>(form, name);
                        var bounds = button.RectangleToScreen(button.ClientRectangle);
                        Check(button.Visible && pageBounds.Contains(bounds),
                            $"{language} {width}: {name} must stay fully inside the configuration page " +
                            $"(page={pageBounds}, button={bounds})");
                    }
                }

                if (page == 2)
                {
                    var identity = Field<Label>(form, "ConnectionIdentityLabel");
                    var serverTitle = Descendants(tabs.SelectedTab!).OfType<Label>()
                        .Single(label => label.Text == UiText.Get("App.MainForm_Designer.RemoteOPCDAServer"));
                    var original = identity.Text;
                    Check(identity.GetPreferredSize(Size.Empty).Width <= identity.Width,
                        $"{language} {width}: the initial test identity must fit");
                    foreach (var text in new[] { original, new string('W', 48) })
                    {
                        identity.Text = text;
                        Check(serverTitle.GetPreferredSize(Size.Empty).Width <= serverTitle.Width,
                            $"{language} {width}: the identity must leave room for the full OPC server title " +
                            $"({serverTitle.Width} available, {serverTitle.GetPreferredSize(Size.Empty).Width} needed)");
                    }
                    identity.Text = original;
                    var summary = Descendants(tabs.SelectedTab!).OfType<TableLayoutPanel>()
                        .Single(c => c.Name == "ConnectionSummary");
                    for (var row = 1; row < summary.RowCount; row++)
                    {
                        var label = summary.GetControlFromPosition(0, row)!;
                        var value = summary.GetControlFromPosition(1, row)!;
                        if (!value.Visible)
                        {
                            Check(!label.Visible && summary.GetRowHeights()[row] == 0,
                                $"{language} {width}: a hidden summary value must leave no label or empty row");
                            continue;
                        }
                        Check(Math.Abs(label.Top + label.Height / 2d - value.Top - value.Height / 2d) <= 1,
                            $"{language} {width}: align summary value {value.Name} with its label");
                    }
                }

                if (page == 3)
                {
                    if (Field<DataGridView>(form, "NetworkGrid").Rows.Count == 0)
                    {
                        Field<Button>(form, "NetworkCheckButton").PerformClick();
                        PumpUntil(() => !Field<TextBox>(form, "NetworkHostTextBox").ReadOnly, "the sample network check must complete");
                    }
                    Check(Descendants(tabs.SelectedTab!).Single(c => c.Name == "NetworkSuggestion").Visible,
                        $"{language} {width}: show advice after the sample check");
                    foreach (var suggestion in Descendants(tabs.SelectedTab!).OfType<TextBox>()
                                 .Where(control => control.GetType().Name == "ContentHeightTextBox"))
                        Check(suggestion.Parent!.ClientRectangle.Contains(suggestion.Bounds),
                            $"{language} {width}: network suggestions must not be clipped by their parent");
                }

                if (page == 4)
                {
                    var taskSection = Descendants(tabs.SelectedTab!).Single(control => control.Name == "RefreshMonitoringTasksButton").Parent!;
                    var viewport = tabs.Parent!;
                    var topLeft = viewport.PointToClient(taskSection.PointToScreen(Point.Empty));
                    Check(topLeft.X == 0 && taskSection.Width == viewport.ClientSize.Width,
                        $"{language} {width}: monitoring must use the full page width like configuration " +
                        $"(left={topLeft.X}, width={taskSection.Width}, page={viewport.ClientSize.Width})");
                }

                if (screenshots is not null && width == 1180)
                {
                    Directory.CreateDirectory(screenshots);
                    using var image = new Bitmap(form.Width, form.Height);
                    form.DrawToBitmap(image, new Rectangle(Point.Empty, form.Size));
                    image.Save(Path.Combine(screenshots, $"{language}-1180-{pageNames[page]}.png"));
                }
            }
        }
        CheckConnectionFailureGuidance(form, screenshots);
        CheckConnectionHistoryLineBreaks(form, screenshots);
        CheckConnectionLogRemoved(form);
        CheckTemplatePunctuation(form, screenshots);
        CheckMainWindowBorder(form, screenshots);
        Console.WriteLine("Main page overflow scan completed.");
        CheckTrendErrorLayout(screenshots);
    }

    private static void CheckTrendErrorLayout(string? screenshots)
    {
        var draft = MonitoringTaskDraft.FromDefinition(Definition(Guid.NewGuid(), "Error layout"));
        var type = typeof(MainForm).Assembly.GetType("DComEasy.App.Monitoring.MonitoringTrendWindow")!;
        using var window = (Form)Activator.CreateInstance(type, PrivateInstance, null,
            [draft, null, Array.Empty<MonitoringBatch>(), null], null)!;
        window.Show();
        Field<System.Windows.Forms.Timer>(window, "_timer").Stop();
        var status = Field<TextBox>(window, "_status");
        var error = "System.UnauthorizedAccessException: Retrieving the COM class factory failed.\r\n" +
            "Target: 192.167.0.124; HRESULT: 0x80070005 (Access denied).\r\n" +
            "Complete diagnostic details must remain readable and copyable.\r\n" +
            new string('x', 1200) + "\r\nEnd of complete diagnostic details.";
        foreach (var language in new[] { "zh-CN", "en-US" })
        foreach (var size in new[] { new Size(720, 480), new Size(1150, 780) })
        {
            UiText.Select(language);
            window.Size = size;
            status.Text = error;
            Application.DoEvents();
            Check(status.ClientSize.Height >= status.Font.Height * 3,
                $"{language} {size.Width}: long trend errors must show at least three complete lines");
            var copy = Descendants(window).OfType<Button>().SingleOrDefault(control => control.Name == "CopyTrendStatusButton");
            var details = Descendants(window).OfType<Button>().SingleOrDefault(control => control.Name == "TrendStatusDetailsButton");
            Check(copy?.Visible == true && details?.Visible == true,
                $"{language} {size.Width}: long trend errors need visible copy and full-details actions");
            Console.WriteLine($"Trend status actions: {language} {size.Width}");
            if (copy is not null)
            {
                try
                {
                    Clipboard.SetText("trend clipboard validation sentinel");
                    status.Select(0, 10);
                    using var clipboardNoticeCloser = new System.Windows.Forms.Timer { Interval = 20 };
                    clipboardNoticeCloser.Tick += (_, _) =>
                    {
                        var notice = Application.OpenForms.Cast<Form>()
                            .FirstOrDefault(form => form.GetType().Name == "SelectableMessageDialog");
                        if (notice is null) return;
                        clipboardNoticeCloser.Stop();
                        notice.Close();
                    };
                    clipboardNoticeCloser.Start();
                    copy.PerformClick();
                    clipboardNoticeCloser.Stop();
                    var copied = Clipboard.GetText();
                    Check(copied == error,
                        $"{language} {size.Width}: copy trend status must retain all lines beyond the visible area, even with a partial selection " +
                        $"(enabled={copy.Enabled}, selectable={copy.CanSelect}, copied={copied.Length}, expected={error.Length}, " +
                        $"statusLength={status.Text.Length}, selection={status.SelectionLength})");
                }
                catch (System.Runtime.InteropServices.ExternalException)
                {
                    Console.WriteLine($"SKIP: {language} {size.Width}: system clipboard is unavailable; copy validation could not run.");
                }
            }
            if (details is not null)
            {
                string? shownDetails = null;
                using var closer = new System.Windows.Forms.Timer { Interval = 20 };
                closer.Tick += (_, _) =>
                {
                    var dialog = Application.OpenForms.Cast<Form>()
                        .FirstOrDefault(form => form.GetType().Name == "SelectableMessageDialog");
                    if (dialog is null) return;
                    shownDetails = Descendants(dialog).OfType<RichTextBox>().Single().Text;
                    closer.Stop();
                    dialog.Close();
                };
                closer.Start();
                details.PerformClick();
                Check(shownDetails?.Replace("\r\n", "\n") == error.Replace("\r\n", "\n"),
                    "full trend details must open a selectable dialog with the entire diagnostic");
            }
            status.SelectAll();
            Check(status.SelectedText == error, "trend status must retain the complete selectable diagnostic");
            if (screenshots is not null && language == "en-US")
            {
                using var frame = new Bitmap(window.Width, window.Height);
                window.DrawToBitmap(frame, new Rectangle(Point.Empty, frame.Size));
                frame.Save(Path.Combine(screenshots, $"en-US-{size.Width}-trend-error.png"));
            }
        }
        window.Dispose();
    }

    private static int ButtonTextRequiredWidth(Button button)
    {
        var textWidth = TextRenderer.MeasureText(
            button.Text,
            button.Font,
            Size.Empty,
            TextFormatFlags.SingleLine).Width;
        if (button.GetType().Name == "NavigationButton") return textWidth + 74;
        if (button.GetType().Name != "ThemedButton") return button.GetPreferredSize(Size.Empty).Width;

        var type = button.GetType();
        var iconOnly = (bool)type.GetProperty("IconOnly", PrivateInstance)!.GetValue(button)!;
        if (iconOnly) return 0;
        var icon = Convert.ToString(type.GetProperty("Icon", PrivateInstance)!.GetValue(button));
        if (icon == "None") return textWidth + 16;
        var kind = Convert.ToString(type.GetProperty("Kind", PrivateInstance)!.GetValue(button));
        return kind == "Header"
            ? TextRenderer.MeasureText(button.Text, button.Font, Size.Empty,
                TextFormatFlags.SingleLine | TextFormatFlags.NoPadding).Width + (int)Math.Round(26F * button.DeviceDpi / 96F)
            : textWidth + 42;
    }
}
