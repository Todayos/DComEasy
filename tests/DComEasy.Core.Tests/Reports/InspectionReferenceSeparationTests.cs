using DComEasy.Core.Environment;
using DComEasy.Core.Reports;
using static DComEasy.Core.Common.BackendText;

namespace DComEasy.Core.Tests.Reports;

public sealed class InspectionReferenceSeparationTests
{
    [Theory]
    [InlineData("zh-CN")]
    [InlineData("en-US")]
    public void Reference_material_is_retained_outside_diagnostic_results(string language)
    {
        var snapshot = new MachineInspectionSnapshot(DateTimeOffset.Now,
        [
            new("DCOM", "Basic", "OK", InspectionStatus.Passed, null),
            new(B("OpcSecurity.Category"), "ACL reference", "2 rules", InspectionStatus.Read, "SDDL: TEST"),
            new(B("OpcSecurity.Category"), "Empty ACL", "No grants", InspectionStatus.Warning, "Review permissions")
        ]);
        var report = DiagnosticReport.Create(snapshot, language, "SERVER", "2.0.3");
        Assert.Equal(new[] { "Basic", "Empty ACL" }, report.Tables[0].Rows.Select(r => r[1].Text));
        Assert.Contains(report.Tables.Skip(1).SelectMany(t => t.Rows), r => r.Any(c => c.Text == "SDDL: TEST"));

        Assert.False(snapshot.HasFailures); // Reference data must not create failed configuration checks.
    }
}
