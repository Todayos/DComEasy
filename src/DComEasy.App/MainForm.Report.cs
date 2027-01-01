using DComEasy.App.Reports;
using DComEasy.Core.Localization;
using DComEasy.Core.Reports;
using DComEasy.Core.Common;

namespace DComEasy.App;

public partial class MainForm
{
    private Label _reportSuccessLabel = null!;
    private System.Windows.Forms.Timer _reportSuccessTimer = null!;

    private Button CreateReportExportButton()
    {
        var button = UiBindings.Bind(new ThemedButton
        {
            Name = "ExportReportButton", Enabled = false,
            Margin = new Padding(8, 2, 0, 2),
            Text = UiText.Get("App.Inspection.ExportReport")
        }, nameof(Button.Text), () => UiText.Get("App.Inspection.ExportReport"));
        UiTheme.StyleButton(button);
        button.Icon = ThemedButtonIcon.Document;
        var tip = new ThemedToolTip(components!);
        UiBindings.Bind(button, nameof(button.AccessibleName), () => UiText.Get("App.Inspection.ExportReport"));
        UiBindings.BindAction(button, "ExportToolTip", () => tip.SetToolTip(button, UiText.Get("App.Inspection.ExportReport")));
        return button;
    }

    private Control CreateReportStatus()
    {
        _reportSuccessLabel = UiBindings.Bind(new Label
        {
            Name = "ReportSuccessLabel", AutoSize = true, Anchor = AnchorStyles.Left, AutoEllipsis = true,
            BackColor = UiTheme.SuccessSurface, ForeColor = UiTheme.Success, Padding = new Padding(12, 6, 12, 6),
            TextAlign = ContentAlignment.MiddleLeft, Visible = false, AccessibleRole = AccessibleRole.StatusBar
        }, nameof(Label.Text), () => UiText.Get("App.Report.ExportSucceeded"));
        _reportSuccessTimer = new System.Windows.Forms.Timer(components!) { Interval = 4000 };
        _reportSuccessTimer.Tick += (_, _) => HideReportSuccess();
        return _reportSuccessLabel;
    }

    private void HideReportSuccess()
    {
        _reportSuccessTimer.Stop();
        _reportSuccessLabel.Visible = false;
    }

    private void ShowReportSuccess()
    {
        _reportSuccessTimer.Stop();
        _reportSuccessLabel.Visible = true;
        _reportSuccessTimer.Start();
    }

    private async Task ExportReportAsync()
    {
        if (_isBusy || _lastInspection is null) return;
        using var format = new ReportExportDialog();
        if (format.ShowDialog(this) != DialogResult.OK) return;
        var selectedFormat = format.SelectedFormat;
        var pdf = selectedFormat == ReportFormat.Pdf;
        var filters = UiText.Get("App.Report.Filter").Split('|');
        using var save = new SaveFileDialog
        {
            Title = UiText.Get("App.Report.SaveTitle"), Filter = pdf ? string.Join("|", filters.Take(2)) : string.Join("|", filters.Skip(2)),
            DefaultExt = pdf ? "pdf" : "html", AddExtension = true, OverwritePrompt = true,
            FileName = $"DComEasy-Diagnostic-{_lastInspection.InspectedAt:yyyyMMdd-HHmmss}.{(pdf ? "pdf" : "html")}",
            RestoreDirectory = true
        };
        if (save.ShowDialog(this) != DialogResult.OK) return;
        var path = save.FileName;
        var report = DiagnosticReport.Create(_lastInspection, UiText.Culture.Name, System.Environment.MachineName,
            AppVersion.Display);
        await SaveDiagnosticReportAsync(report, path, selectedFormat);
    }

    private async Task SaveDiagnosticReportAsync(DiagnosticReport report, string path, ReportFormat selectedFormat)
    {
        await RunAsync(async token =>
        {
            SetLocalizedOperationStage(() => UiText.Get("App.Report.Exporting"));
            try { await Task.Run(() => DiagnosticReportFile.Save(report, path, selectedFormat, token), token); }
            catch (OperationCanceledException) { throw; }
            catch (Exception exception)
            {
                if (!IsDisposed && !Disposing)
                {
                    AppendLog(UiText.Get("App.Report.Failed") + ": " + UiText.Render(BackendText.FromException(exception)));
                    SelectableMessageDialog.Show(this, UiText.Render(BackendText.FromException(exception)),
                        UiText.Get("App.Report.Failed"), MessageBoxButtons.OK, MessageBoxIcon.Error, guide: GuideTopic.Export);
                }
                return;
            }
            if (!IsDisposed && !Disposing)
            {
                AppendLog(UiText.Get("App.Report.Saved", path));
                ShowReportSuccess();
            }
        });
    }
}
