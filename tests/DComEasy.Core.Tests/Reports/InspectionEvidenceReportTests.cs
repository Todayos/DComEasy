using DComEasy.Core.Environment;
using DComEasy.Core.Reports;

namespace DComEasy.Core.Tests.Reports;

public sealed class InspectionEvidenceReportTests
{
    [Theory]
    [InlineData("zh-CN", "已读取", "未验证", "读取失败")]
    [InlineData("en-US", "Read", "Unverified", "Read failed")]
    public void Evidence_states_are_exported_without_claiming_configuration_or_connection_passed(
        string language, string read, string unverified, string failed)
    {
        var snapshot = new MachineInspectionSnapshot(DateTimeOffset.Now,
        [
            new("OPCEnum", "ACL", "source", (InspectionStatus)4, "Deny S-1-5-7"),
            new("Connection", "Remote identity", "unknown", (InspectionStatus)5, "Collect evidence"),
            new("OPCEnum", "Authentication", "unreadable", (InspectionStatus)6, "Run as administrator")
        ]);
        var report = DiagnosticReport.Create(snapshot, language, "SERVER", "2.0.3");
        var rows = report.Tables[0].Rows;
        Assert.Equal(new[] { read, unverified, failed }, rows.Select(row => row[4].Text));
        Assert.All(rows, row => Assert.NotEqual(ReportTone.Good, row[4].Tone));
        Assert.True(snapshot.HasFailures);
        Assert.Contains("Deny S-1-5-7", HtmlDiagnosticReport.Render(report));
    }
}
