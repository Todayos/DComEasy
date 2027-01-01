using DComEasy.App;
using DComEasy.Core.Environment;
using DComEasy.Core.Localization;
using DComEasy.Core.Reports;
using DComEasy.App.Reports;
using static DComEasy.Core.Common.BackendText;

internal static partial class Program
{
    private static void CheckInspectionEvidenceUi(MainForm form, string? screenshots)
    {
        CheckEvidenceReportWrapping();
        var snapshot = new MachineInspectionSnapshot(DateTimeOffset.Now,
        [
            new(B("OpcSecurity.Category"), B("OpcSecurity.Access"), "AppID / AccessPermission", InspectionStatus.Read,
                "Deny | S-1-5-7 | Remote access\r\nAllow | S-1-5-32-544 | Remote activation"),
            new(B("OpcSecurity.Category"), B("OpcSecurity.Authentication"), B("State.ReadFailed"), InspectionStatus.ReadFailed, B("OpcSecurity.ReadAdvice", "80070005"))
        ]);
        foreach (var language in new[] { "zh-CN", "en-US" })
        {
            SelectLanguage(Field<Control>(form, "LanguageSelectorControl"), language);
            if (language == "zh-CN") form.ShowInspection(snapshot);
            Field<TabControl>(form, "MainTabs").SelectedIndex = 0;
            Application.DoEvents();
            var grid = Field<DataGridView>(form, "InspectionGrid");
            Check(grid.Rows.Count == 1, "reference data and missing remote evidence must not occupy check rows");
            Check(grid.Rows[0].Cells["InspectionStatus"].Value?.ToString() == (language == "zh-CN" ? "读取失败" : "Read failed"),
                $"{language}: switching languages must keep the diagnostic failure, not substitute a reference row");
            Check(grid.Rows[0].Cells["InspectionName"].Value?.ToString() == UiText.Render(B("OpcSecurity.Authentication")),
                $"{language}: the displayed check must match the diagnostic row after switching languages");
            Check(Field<LinkLabel>(form, "_inspectionReferenceLink").Enabled,
                "full configuration reference must remain accessible");
            Check(Field<Label>(form, "_inspectionDetailNameLabel").Text == UiText.Get("App.Inspection.EnvironmentNeedsAttention"),
                "an unreadable security setting must prevent a healthy summary");
            var actions = Descendants(form).Single(c => c.Name == "InspectionHeaderActions");
            Check(Descendants(actions).OfType<Button>().Count() == 2,
                "diagnosis must offer only diagnosis and report actions; connection guidance belongs to Connection");
            var report = DiagnosticReport.Create(snapshot, language, "SERVER", "2.0.3");
            if (screenshots is not null)
            {
                File.WriteAllBytes(Path.Combine(screenshots, language + "-inspection-evidence-sample.pdf"), PdfDiagnosticReport.Render(report));
                File.WriteAllText(Path.Combine(screenshots, language + "-inspection-evidence-sample.html"), HtmlDiagnosticReport.Render(report));
                SaveEvidenceCapture(form, Path.Combine(screenshots, language + "-inspection-evidence.png"));
            }
            var copiedDetail = false;
            using var modal = new System.Windows.Forms.Timer { Interval = 30 };
            modal.Tick += (_, _) =>
            {
                var detail = form.OwnedForms.FirstOrDefault(f => f.Modal);
                if (detail is null) return;
                copiedDetail = Descendants(detail).OfType<RichTextBox>().Any(t => t.ReadOnly && t.Text.Contains("S-1-5-32-544"));
                if (screenshots is not null)
                    SaveEvidenceCapture(detail, Path.Combine(screenshots, language + "-configuration-reference.png"));
                detail.Close();
            };
            modal.Start();
            typeof(MainForm).GetMethod("OpenInspectionReferences", PrivateInstance)!.Invoke(form, null);
            Check(copiedDetail, "security details must open with full selectable ACL text");
            Check(report.Tables[0].Rows.Count == 1, "report checks must exclude reference material");
            Check(!Field<Label>(form, "_inspectionDetailStatusLabel").Text.Contains("可以用于"), "summary must not promise remote access");
        }
    }

    private static void CheckEvidenceReportWrapping()
    {
        // Use the real PDF font metrics and line wrapper at narrow report-cell widths.
        _ = PdfDiagnosticReport.Render(DiagnosticReport.Create(new MachineInspectionSnapshot(DateTimeOffset.Now, []), "zh-CN", "TEST", "2.0.3"));
        var type = typeof(PdfDiagnosticReport).GetNestedType("ReportLayout", System.Reflection.BindingFlags.NonPublic)!;
        var report = DiagnosticReport.Create(new MachineInspectionSnapshot(DateTimeOffset.Now, []), "zh-CN", "TEST", "2.0.3");
        using var layout = (IDisposable)Activator.CreateInstance(type, PrivateInstance, null, [report], null)!;
        type.GetMethod("NewPage", PrivateInstance)!.Invoke(layout, null);
        const string text = "无法读取此项配置。请在服务器检查权限，核对账号；读取失败不是已确认缺少权限。";
        for (var width = 50; width <= 200; width++)
        {
            var lines = (List<string>)type.GetMethod("Wrap", PrivateInstance)!.Invoke(layout, [text, (double)width])!;
            Check(string.Concat(lines) == text, "PDF wrapping must preserve every character");
            Check(lines.All(line => line.Length == 0 || !"，。；：！？、）》】”’".Contains(line[0])),
                "PDF evidence advice must not put closing punctuation at the start of a line");
        }
    }

    private static void SaveEvidenceCapture(Form form, string path)
    {
        using var frame = new Bitmap(form.Width, form.Height);
        using (var graphics = Graphics.FromImage(frame))
        {
            var dc = graphics.GetHdc();
            try { Check(PrintBorderWindow(form.Handle, dc, 0), "native evidence screenshot must succeed"); }
            finally { graphics.ReleaseHdc(dc); }
        }
        frame.Save(path);
    }
}
