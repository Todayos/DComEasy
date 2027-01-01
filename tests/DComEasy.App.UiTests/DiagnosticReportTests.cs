using DComEasy.App;
using DComEasy.Core.Common;
using DComEasy.Core.Environment;
using DComEasy.Core.Reports;

internal static partial class Program
{
    private static void CheckReportEntry()
    {
        CheckPdfReport();
        CheckReportFileSafety();
        using var form = new MainForm(new NeverWrite(), new NeverProbe(), new Inspector());
        var button = Descendants(form).OfType<Button>().FirstOrDefault(item => item.Name == "ExportReportButton");
        Check(button is not null, "inspection page must offer diagnostic report export");
        if (button is null) return;
        Check(!button.Enabled, "report export must be disabled before a completed inspection");
        form.Show();
        Field<Button>(form, "CheckButton").PerformClick();
        WaitForInspection(form);
        Check(button.Enabled, "a completed inspection must enable report export");
        form.SetBusy(true);
        Check(!button.Enabled, "report export must not overlap an inspection or configuration write");
        form.SetBusy(false);
        Check(button.Enabled, "report export must recover after operations complete");
        foreach (var language in new[] { "zh-CN", "en-US" })
        {
            DComEasy.Core.Localization.UiText.Select(language);
            form.Size = new Size(1080, 760);
            Application.DoEvents();
            var navigation = Field<Button>(form, "InspectionNavigationButton");
            var diagnosisTitle = language == "zh-CN" ? "配置诊断" : "Configuration check";
            var navigationTitle = language == "zh-CN" ? "配置诊断" : "Diagnostics";
            Check(navigation.Text == navigationTitle, "diagnosis navigation must use the selected language");
            Check(navigation.AccessibleName == navigation.Text, "diagnosis navigation accessible name must follow language changes");
            var tabs = Field<TabControl>(form, "MainTabs");
            tabs.SelectedIndex = 1;
            navigation.PerformClick();
            Check(tabs.SelectedIndex == 0 && tabs.SelectedTab!.Text == diagnosisTitle,
                "renamed diagnosis navigation must open the matching diagnosis page");
            Check(Field<Button>(form, "CheckButton").Text == (language == "zh-CN" ? "开始诊断" : "Start diagnosis"),
                "inspection action must use the localized check label");
            Check(button.Text == (language == "zh-CN" ? "导出报告" : "Export report") && button.Width > button.Height,
                "report export must be a clearly labelled secondary action");
            Check(button.AccessibleName == (language == "zh-CN" ? "导出报告" : "Export report"),
                "export icon must have a localized accessible name");
            var container = Field<System.ComponentModel.IContainer>(form, "components");
            Check(container.Components.OfType<ToolTip>().Any(tip => tip.GetToolTip(button) == button.AccessibleName),
                "export icon must provide a localized hover description");
            foreach (var size in new[] { new Size(1440, 900), new Size(1080, 760) })
            {
                form.Size = size;
                Application.DoEvents();
                var formBounds = form.RectangleToScreen(form.ClientRectangle);
                var exportBounds = button.RectangleToScreen(button.ClientRectangle);
                Check(formBounds.Contains(exportBounds),
                    $"export icon must remain inside the header when resizing: size={size}, form={formBounds}, export={exportBounds}");
                var diagnose = Field<Button>(form, "CheckButton");
                var startBounds = diagnose.RectangleToScreen(diagnose.ClientRectangle);
                Check(exportBounds.Right < startBounds.Left && exportBounds.Top == startBounds.Top,
                    "export must be to the left of the primary diagnosis action without overlap");
            }
            var finalFormBounds = form.RectangleToScreen(form.ClientRectangle);
            var finalExportBounds = button.RectangleToScreen(button.ClientRectangle);
            Check(finalFormBounds.Contains(finalExportBounds),
                $"export button must fit inside the inspection page in both languages: form={finalFormBounds}, export={finalExportBounds}");
            using var timer = new System.Windows.Forms.Timer { Interval = 30 };
            var inspected = false;
            timer.Tick += (_, _) =>
            {
                var dialog = form.OwnedForms.FirstOrDefault(window => window.GetType().Name == "ReportExportDialog");
                if (dialog is null) return;
                timer.Stop();
                var choices = Descendants(dialog).OfType<RadioButton>().ToArray();
                Check(choices.Single(choice => choice.Name == "PdfFormat").Checked, "PDF must be selected by default for every export");
                var htmlChoice = choices.Single(choice => choice.Name == "HtmlFormat");
                Check(htmlChoice.Enabled, "HTML export must be available");
                htmlChoice.Checked = true;
                Check(!choices.Single(choice => choice.Name == "PdfFormat").Checked,
                    "PDF and HTML choices must be mutually exclusive");
                Check(!Descendants(dialog).OfType<CheckBox>().Any(), "format picker must not add an auto-open or remember checkbox");
                var directory = Path.Combine(Path.GetTempPath(), "DComEasy.ReportTests");
                using var shot = new Bitmap(dialog.Width, dialog.Height);
                dialog.DrawToBitmap(shot, dialog.ClientRectangle);
                shot.Save(Path.Combine(directory, "format-" + language + ".png"));
                inspected = true;
                dialog.Close();
            };
            timer.Start();
            button.PerformClick();
            PumpUntil(() => inspected, "export entry must open the format picker");
            Check(button.Enabled, "cancelling format selection must leave export available");
            CheckReportFeedback(form, language);
        }
        DComEasy.Core.Localization.UiText.Select("zh-CN");
    }

    private static void CheckReportFeedback(MainForm form, string language)
    {
        var save = typeof(MainForm).GetMethod("SaveDiagnosticReportAsync", PrivateInstance);
        Check(save is not null, "report save must provide non-modal completion feedback");
        if (save is null) return;
        var grid = Field<DataGridView>(form, "InspectionGrid");
        var originalBounds = grid.RectangleToScreen(grid.ClientRectangle);
        var originalFormBounds = form.Bounds;
        var originalGridBounds = grid.Bounds;
        var report = DiagnosticReport.Create(Snapshot(), language, "FEEDBACK-PC", "1.0");
        var path = Path.Combine(Path.GetTempPath(), "DComEasy.ReportTests", "feedback-" + language + ".pdf");
        var format = Enum.Parse(typeof(MainForm).Assembly.GetType("DComEasy.App.Reports.ReportFormat")!, "Pdf");
        // Close an unexpected modal immediately so a regression cannot hang the UI runner.
        using var modalGuard = new System.Windows.Forms.Timer { Interval = 30 };
        modalGuard.Tick += (_, _) =>
        {
            foreach (var dialog in form.OwnedForms.Where(window => window.Modal).ToArray())
            {
                Check(false, "successful report export must not open a modal dialog");
                dialog.Close();
            }
        };
        modalGuard.Start();
        var task = (Task)save.Invoke(form, [report, path, format])!;
        PumpUntil(() => task.IsCompleted, "report export must complete without dismissing a dialog");
        task.GetAwaiter().GetResult();
        Check(System.Text.Encoding.ASCII.GetString(File.ReadAllBytes(path), 0, 5) == "%PDF-",
            "completion feedback must follow a real saved PDF report");
        var notice = Field<Label>(form, "_reportSuccessLabel");
        Check(notice.Visible && notice.Text == (language == "zh-CN" ? "诊断报告导出成功" : "Diagnostic report exported"),
            "successful export must display localized inline feedback");
        Check(form.Enabled && !form.OwnedForms.Any(window => window.Modal), "completion must leave the main window interactive");
        Check(form.RectangleToScreen(form.ClientRectangle).Contains(notice.RectangleToScreen(notice.ClientRectangle))
              && notice.RectangleToScreen(notice.ClientRectangle).Bottom <= originalBounds.Top,
            "success feedback must fit above the results without obscuring them");
        Check(grid.RectangleToScreen(grid.ClientRectangle) == originalBounds, "success feedback must not move table headers");
        using (var shot = new Bitmap(form.Width, form.Height))
        {
            form.DrawToBitmap(shot, form.ClientRectangle);
            shot.Save(Path.Combine(Path.GetTempPath(), "DComEasy.ReportTests", "feedback-" + language + ".png"));
        }
        PumpUntil(() => !notice.Visible, "success feedback must dismiss automatically");
        Check(grid.RectangleToScreen(grid.ClientRectangle) == originalBounds,
            $"dismissing feedback must not move table headers ({language}): screen={grid.RectangleToScreen(grid.ClientRectangle)}, initial={originalBounds}, grid={grid.Bounds}, initialGrid={originalGridBounds}, form={form.Bounds}, initialForm={originalFormBounds}");
    }

    private static void CheckPdfReport()
    {
        var type = typeof(MainForm).Assembly.GetType("DComEasy.App.Reports.PdfDiagnosticReport");
        Check(type is not null, "report export must generate a text PDF without browser or printer dependencies");
        if (type is null) return;
        foreach (var language in new[] { "zh-CN", "en-US" })
        {
            var items = Enumerable.Range(1, 50).Select(index => new InspectionItem("DCOM", "项目 / Item " + index,
                "报告中文测试 / Snapshot value " + index + "\n" + new string('W', 100), InspectionStatus.Warning,
                index == 1 ? string.Join("\n", Enumerable.Range(1, 90).Select(line => "LONG-ROW-" + line + " 不得丢失")) : "建议检查当前权限。末尾 / END-" + index)).ToArray();
            InspectionItem[] opc =
            [
                new("OPCEnum", BackendText.B("Opc.Version"), "3.1.4.132", InspectionStatus.Passed, null),
                new("OPCEnum", BackendText.B("Opc.Registration"), "OPCEnum.exe", InspectionStatus.Passed, null),
                new("OPCEnum", BackendText.B("Opc.Service"), BackendText.B("State.InstalledStopped"),
                    InspectionStatus.Warning, BackendText.B("Opc.StartRecommended")),
                new("OPC DLL", "gbda_aut.dll", BackendText.B("Dll.Different"), InspectionStatus.Failed,
                    BackendText.B("Dll.ReplacementAdvice")) { TechnicalDetail = BackendText.AsText(@"C:\Windows\SysWOW64\gbda_aut.dll") },
                new("OPC DLL", "OPCDAAuto.dll", BackendText.B("Dll.ActivationFailed"), InspectionStatus.Failed,
                    BackendText.B("Dll.RepairAdvice")) { TechnicalDetail = BackendText.AsText("OPC.Automation [dll.activate/80040154]") }
            ];
            var snapshot = Snapshot() with { Items = [.. opc, .. items] };
            var report = DiagnosticReport.Create(snapshot, language, "REPORT-TEST-PC", "1.0");
            var rows = report.Tables[0].Rows;
            Check(rows.Take(3).All(row => row[0].Text == (language == "zh-CN" ? "OPC DA 运行环境" : "OPC DA Runtime"))
                && rows.Skip(3).Take(2).All(row => row[0].Text == (language == "zh-CN" ? "OPC DA 自动化访问" : "OPC DA Automation Access"))
                && rows[3][1].Text == "Graybox" && rows[4][1].Text == "OPC Foundation"
                && rows[3][5].Text.Contains("gbda_aut.dll") && rows[4][5].Text.Contains("80040154"),
                "localized OPC checks retain technical details in both formats");
            var bytes = (byte[])type.GetMethod("Render")!.Invoke(null, [report])!;
            Check(System.Text.Encoding.ASCII.GetString(bytes, 0, 5) == "%PDF-", "PDF export must produce a PDF file");
            var directory = Path.Combine(Path.GetTempPath(), "DComEasy.ReportTests");
            Directory.CreateDirectory(directory);
            File.WriteAllBytes(Path.Combine(directory, language + ".pdf"), bytes);
            File.WriteAllText(Path.Combine(directory, language + ".html"), HtmlDiagnosticReport.Render(report));
        }
    }

    private static void CheckReportFileSafety()
    {
        var type = typeof(MainForm).Assembly.GetType("DComEasy.App.Reports.DiagnosticReportFile");
        Check(type is not null, "report exporter must persist complete reports");
        if (type is null) return;
        var method = type.GetMethod("Save", PrivateInstance | System.Reflection.BindingFlags.Static)!;
        var formatType = typeof(MainForm).Assembly.GetType("DComEasy.App.Reports.ReportFormat")!;
        var html = Enum.Parse(formatType, "Html");
        var pdf = Enum.Parse(formatType, "Pdf");
        var report = DiagnosticReport.Create(Snapshot(), "zh-CN", "FILE-TEST-PC", "1.0");
        var directory = Path.Combine(Path.GetTempPath(), "DComEasy.ReportTests", "save");
        Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, "report.html");
        method.Invoke(null, [report, path, html, CancellationToken.None]);
        var savedHtml = File.ReadAllText(path);
        Check(savedHtml.Contains("FILE-TEST-PC"), "HTML choice must persist HTML report data");
        var favicon = System.Text.RegularExpressions.Regex.Match(savedHtml,
            "<link rel=\"icon\" type=\"image/x-icon\" href=\"data:image/x-icon;base64,([^\"]+)\">");
        Check(favicon.Success, "exported HTML must embed its tab icon for offline use");
        if (favicon.Success)
        {
            using var iconStream = typeof(MainForm).Assembly.GetManifestResourceStream("DComEasy.App.AppIcon.ico")!;
            using var expectedIcon = new MemoryStream();
            iconStream.CopyTo(expectedIcon);
            Check(Convert.FromBase64String(favicon.Groups[1].Value).SequenceEqual(expectedIcon.ToArray()),
                "exported HTML must use the application icon");
        }
        Check(savedHtml.Contains("img-src data:"), "report content policy must allow the embedded icon");
        var pdfPath = Path.Combine(directory, "report.pdf");
        method.Invoke(null, [report, pdfPath, pdf, CancellationToken.None]);
        Check(System.Text.Encoding.ASCII.GetString(File.ReadAllBytes(pdfPath), 0, 5) == "%PDF-", "PDF choice must persist PDF report data");
        var before = File.ReadAllBytes(path);
        using (var locked = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            try { method.Invoke(null, [report, path, html, CancellationToken.None]); Check(false, "locked report destination must report failure"); }
            catch (System.Reflection.TargetInvocationException ex) { Check(ex.InnerException is IOException or UnauthorizedAccessException, "save failure must propagate an actionable file error: " + ex.InnerException); }
        }
        Check(File.ReadAllBytes(path).SequenceEqual(before), "failed replacement must preserve an existing report");
        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();
        try { method.Invoke(null, [report, path, html, cancelled.Token]); Check(false, "cancelled export must not replace a report"); }
        catch (System.Reflection.TargetInvocationException ex) { Check(ex.InnerException is OperationCanceledException, "cancelled report save must honor cancellation"); }
        Check(File.ReadAllBytes(path).SequenceEqual(before), "cancelled export must preserve an existing report");
        Check(!Directory.EnumerateFiles(directory, ".dcomeasy-report-*.tmp").Any(), "failed saves must clean up owned temporary files");
    }
}
