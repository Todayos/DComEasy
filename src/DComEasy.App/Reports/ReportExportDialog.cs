using DComEasy.Core.Localization;

namespace DComEasy.App.Reports;

internal enum ReportFormat { Pdf, Html }

internal sealed class ReportExportDialog : RoundedDialog
{
    private readonly RadioButton _pdf;
    internal ReportFormat SelectedFormat => _pdf.Checked ? ReportFormat.Pdf : ReportFormat.Html;

    internal ReportExportDialog()
    {
        Name = "ReportExportDialog";
        Text = UiText.Get("App.Report.Export");
        Font = UiTheme.BodyFont();
        AutoScaleMode = AutoScaleMode.Dpi;
        AutoScaleDimensions = new SizeF(96, 96);
        ClientSize = new Size(540 + Padding.Horizontal, 264 + Padding.Vertical);
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.CenterParent;
        ShowInTaskbar = false;
        BackColor = UiTheme.Surface;
        ForeColor = UiTheme.Text;
        var content = new Panel();
        var hint = new Label { Text = UiText.Get("App.Report.FormatHint"), Dock = DockStyle.Top, Height = 34,
            Font = UiTheme.CreateFont(10F, FontStyle.Regular), ForeColor = UiTheme.MutedText, TextAlign = ContentAlignment.MiddleLeft };
        var formats = new FlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = false };
        _pdf = new RadioButton { Name = "PdfFormat", Text = "PDF (.pdf)", Checked = true, FlatStyle = FlatStyle.Flat, AutoSize = true, Padding = new Padding(0, 6, 0, 6), Margin = new Padding(0, 0, 64, 0) };
        var html = new RadioButton { Name = "HtmlFormat",
            Text = "HTML (.html)",
            FlatStyle = FlatStyle.Flat, AutoSize = true, Padding = new Padding(0, 6, 0, 6) };
        formats.Controls.AddRange([_pdf, html]);
        content.Controls.Add(formats);
        content.Controls.Add(hint);
        var cancel = new ThemedButton { Text = UiText.Get("App.Report.Cancel"), DialogResult = DialogResult.Cancel };
        var export = new ThemedButton { Text = UiText.Get("App.Report.Save"), DialogResult = DialogResult.OK };
        UiTheme.StyleButton(cancel);
        UiTheme.StyleButton(export, true);
        export.Kind = ThemedButtonKind.DialogPrimary;
        SetDialogContent(new DialogHeader(Text, AppIcon.Document), content, new DialogFooter(export, cancel));
        AcceptButton = export;
        CancelButton = cancel;
    }
}
