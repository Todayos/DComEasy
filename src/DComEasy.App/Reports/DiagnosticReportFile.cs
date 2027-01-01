using System.Text;
using DComEasy.Core.Reports;

namespace DComEasy.App.Reports;

internal static class DiagnosticReportFile
{
    internal static void Save(DiagnosticReport report, string path, ReportFormat format, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var bytes = format == ReportFormat.Pdf ? PdfDiagnosticReport.Render(report)
            : Encoding.UTF8.GetBytes(RenderHtml(report));
        token.ThrowIfCancellationRequested();
        // Complete the report before replacing the user-selected file; never leave a partial destination.
        var temporary = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(path))!, ".dcomeasy-report-" + Guid.NewGuid().ToString("N") + ".tmp");
        var created = false;
        try
        {
            using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                created = true;
                stream.Write(bytes);
                stream.Flush(true);
            }
            token.ThrowIfCancellationRequested();
            File.Move(temporary, path, overwrite: true);
        }
        finally { if (created && File.Exists(temporary)) File.Delete(temporary); }
    }

    private static string RenderHtml(DiagnosticReport report)
    {
        using var iconStream = typeof(DiagnosticReportFile).Assembly
            .GetManifestResourceStream("DComEasy.App.AppIcon.ico")!;
        using var icon = new MemoryStream();
        iconStream.CopyTo(icon);
        return HtmlDiagnosticReport.Render(report, icon.ToArray());
    }
}
