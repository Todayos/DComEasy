using System.Net;
using System.Text;

namespace DComEasy.Core.Reports;

public static class HtmlDiagnosticReport
{
    public static string Render(DiagnosticReport report, ReadOnlySpan<byte> icon = default)
    {
        static string E(string value) => WebUtility.HtmlEncode(value);
        var html = new StringBuilder("<!DOCTYPE html>\n<html lang=\"").Append(E(report.Language))
            .Append("\"><head><meta charset=\"utf-8\"><meta name=\"viewport\" content=\"width=device-width,initial-scale=1\">")
            .Append("<meta http-equiv=\"Content-Security-Policy\" content=\"default-src 'none'; img-src data:; style-src 'unsafe-inline'\"><title>")
            .Append(E(report.Title)).Append("</title>");
        if (!icon.IsEmpty)
            html.Append("<link rel=\"icon\" type=\"image/x-icon\" href=\"data:image/x-icon;base64,")
                .Append(Convert.ToBase64String(icon)).Append("\">");
        html.Append("<style>")
            .Append("body{font:14px/1.6 'Microsoft YaHei','Noto Sans SC',Arial,sans-serif;color:#202b3b;background:#f3f5f7;margin:0;padding:32px}main{max-width:1400px;margin:auto;background:white;padding:32px;border-radius:12px}h1{color:#2563eb;font-size:24px}h2{font-size:17px;margin-top:28px;color:#2563eb}.meta{color:#526173}.note{padding:12px;background:#edf1f5;border-left:3px solid #2563eb}.scroll{overflow-x:auto}table{width:100%;border-collapse:collapse;table-layout:fixed;margin:12px 0 24px}caption{text-align:left;font-size:17px;font-weight:bold;color:#2563eb;margin:16px 0 8px}th{background:#2563eb;color:white;text-align:left}th,td{padding:9px;border:1px solid #ccd4de;vertical-align:top;white-space:pre-wrap;overflow-wrap:anywhere}tbody tr:nth-child(even){background:#f3f5f7}.good{color:#237a4b}.warning{color:#85570d}.bad{color:#b42332}.muted{color:#526173}thead{display:table-header-group}@media print{@page{size:A4 landscape;margin:12mm}body,main{background:white;margin:0;padding:0;font-size:9pt}main{max-width:none}.scroll{overflow:visible}th{print-color-adjust:exact}tr{break-inside:avoid}}")
            .Append("</style></head><body>");
        html.Append("<main><h1>").Append(E(report.Title)).Append("</h1><div class=\"meta\">");
        foreach (var line in report.Metadata) html.Append("<div>").Append(E(line)).Append("</div>");
        html.Append("</div><p class=\"note\">").Append(E(report.Note)).Append("</p>");
        foreach (var table in report.Sections)
        {
            html.Append("<div class=\"scroll\"><table><caption>").Append(E(table.Title)).Append("</caption><colgroup>");
            foreach (var width in table.Widths) html.Append("<col style=\"width:").Append(width.ToString(System.Globalization.CultureInfo.InvariantCulture)).Append("%\">");
            html.Append("</colgroup><thead><tr>");
            foreach (var header in table.Headers) html.Append("<th scope=\"col\">").Append(E(header)).Append("</th>");
            html.Append("</tr></thead><tbody>");
            foreach (var row in table.Rows)
            {
                html.Append("<tr>");
                foreach (var cell in row) html.Append("<td class=\"").Append(cell.Tone.ToString().ToLowerInvariant()).Append("\">").Append(E(cell.Text)).Append("</td>");
                html.Append("</tr>");
            }
            html.Append("</tbody></table></div>");
        }
        return html.Append("</main></body></html>").ToString();
    }
}
