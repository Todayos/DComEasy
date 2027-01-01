using DComEasy.Core.Common;
using DComEasy.Core.Dcom;
using DComEasy.Core.Environment;
using DComEasy.Core.Reports;

namespace DComEasy.Core.Tests.Reports;

public sealed class DiagnosticReportTests
{
    [Theory]
    [InlineData("zh-CN", "当前环境需要处理", "执行配置", "环境修复", "启动 OPCEnum 服务", "远程访问", "手动检查")]
    [InlineData("en-US", "Issues found", "Configuration", "Environment repairs", "Start OPCEnum", "Remote access", "Manual check")]
    public void Both_reports_summarize_only_local_checks_and_offer_the_actual_repairs(
        string language, string conclusion, string page, string repair, string service, string missing, string manual)
    {
        var snapshot = new MachineInspectionSnapshot(DateTimeOffset.UtcNow,
        [
            new("OPCEnum", BackendText.B("Opc.Service"), BackendText.B("State.InstalledStopped"),
                InspectionStatus.Warning, BackendText.B("Opc.StartRecommended")),
            new("OPC DLL", "OPCDAAuto.dll", BackendText.B("Dll.Missing"), InspectionStatus.ReadFailed, "check <path>"),
            new("Local", "Check 1", "OK", InspectionStatus.Passed, null),
            new("Local", "Read 1", "ok", InspectionStatus.Information, null),
            new("Evidence", "Appendix", "reference only", InspectionStatus.Unverified, null)
                { CategoryId = "Backend.OpcSecurity.Category" }
        ])
        {
            DcomRolePermissions = [new(DcomPermissionArea.Access, DcomPermissionScope.Restriction,
                "NETWORK", SidValue.Parse("S-1-5-2"), DcomPermissionOrigin.Explicit, DcomRights.ExecuteLocal,
                DcomRights.ExecuteLocal | DcomRights.ExecuteRemote, DcomRights.ExecuteLocal,
                DcomPermissionApplicationState.NotConfigured)]
        };
        var report = DiagnosticReport.Create(snapshot, language, "DEMO", "1");
        Assert.Equal(new[] { "5", "1", "1", "1", "2" }, report.Overview[0].Rows.Single().Select(cell => cell.Text));
        Assert.Equal(report.Overview[0].Headers[3], report.Tables[0].Rows[0][4].Text);
        Assert.Equal(report.Overview[0].Headers[1], report.Tables[0].Rows[2][4].Text);
        Assert.Equal(3, report.Overview[1].Rows.Count);
        Assert.Contains(missing, report.Overview[1].Rows.Last().Last().Text);
        var html = HtmlDiagnosticReport.Render(report);
        Assert.Contains(System.Net.WebUtility.HtmlEncode(conclusion), html);
        Assert.Contains(System.Net.WebUtility.HtmlEncode(page + " → " + repair), html);
        Assert.Contains(System.Net.WebUtility.HtmlEncode(service), html);
        Assert.Contains(System.Net.WebUtility.HtmlEncode(missing), html);
        Assert.Contains(System.Net.WebUtility.HtmlEncode(manual), html);
        Assert.Contains("check &lt;path&gt;", html);
        Assert.DoesNotContain("[App.", html);
    }

    [Fact]
    public void Overview_keeps_long_errors_in_the_details_and_skips_empty_recommendations()
    {
        var snapshot = new MachineInspectionSnapshot(DateTimeOffset.UtcNow, []);
        var empty = DiagnosticReport.Create(snapshot, "en-US", "DEMO", "1");
        Assert.Single(empty.Overview);
        var error = new InspectionItem("Local", "Component", "", InspectionStatus.ReadFailed, "line one\nline two");
        var report = DiagnosticReport.Create(snapshot with { Items = [error] }, "en-US", "DEMO", "1");
        Assert.DoesNotContain("line two", report.Overview[1].Rows.Single().Last().Text);
        Assert.Equal(error.Detail, report.Tables[0].Rows.Single().Last().Text);
    }

    [Theory]
    [InlineData("zh-CN", "诊断报告", "本地访问")]
    [InlineData("en-US", "Diagnostic report", "Local access")]
    public void Html_exports_snapshot_values_and_permission_groups_in_selected_language(string language, string title, string permission)
    {
        var snapshot = new MachineInspectionSnapshot(new DateTimeOffset(2026, 9, 9, 12, 30, 0, TimeSpan.FromHours(8)),
        [new("DCOM", "Authentication", "<script>alert('x')</script>\nSecond line", InspectionStatus.Warning, "Check & retry")])
        {
            DcomRolePermissions =
            [new(DcomPermissionArea.Access, DcomPermissionScope.Default, "DOMAIN\\Alice", SidValue.Parse("S-1-5-18"),
                DcomPermissionOrigin.Explicit, DcomRights.ExecuteLocal, DcomRights.ExecuteLocal | DcomRights.ExecuteRemote,
                DcomRights.ExecuteLocal, DcomPermissionApplicationState.NotConfigured)]
        };
        var report = DiagnosticReport.Create(snapshot, language, "TEST-PC", "1.0");
        var html = HtmlDiagnosticReport.Render(report);
        Assert.Contains(title, html);
        Assert.Contains(permission, html);
        Assert.Contains("DOMAIN\\Alice", html);
        Assert.Contains("TEST-PC", html);
        Assert.Contains("2026-09-09 12:30:00 +08:00", html);
        Assert.Contains("&lt;script&gt;", html);
        Assert.DoesNotContain("<script>", html);
        Assert.Contains("Second line", html);
        Assert.Contains("<thead>", html);
        Assert.DoesNotContain("[App.Report.", html);
        var defaults = report.Tables[2];
        Assert.Equal(language == "zh-CN" ? "有权限" : "Granted", defaults.Rows[0][1].Text);
        Assert.Equal(ReportTone.Good, defaults.Rows[0][1].Tone);
        Assert.Equal(ReportTone.Bad, defaults.Rows[0][2].Tone);
        Assert.Equal(ReportTone.Bad, defaults.Rows[0][3].Tone);
    }

    [Fact]
    public void Report_excludes_unapplied_permissions_and_preserves_missing_principals()
    {
        var permission = new DcomRolePermissionState(DcomPermissionArea.LaunchAndActivation, DcomPermissionScope.Restriction,
            "Absent account", SidValue.Parse("S-1-5-18"), DcomPermissionOrigin.Absent, DcomRights.ExecuteLocal,
            DcomRights.ExecuteLocal, DcomRights.ExecuteLocal, DcomPermissionApplicationState.NotConfigured);
        var snapshot = new MachineInspectionSnapshot(DateTimeOffset.Now, [])
        {
            DcomRolePermissions = [permission],
            DcomConfigurationPermissions = [permission with { PrincipalName = "DRAFT-MUST-NOT-EXPORT" }]
        };
        var report = DiagnosticReport.Create(snapshot, "en-US", "TEST", "1");
        Assert.Equal(6, report.Tables.Count);
        var row = report.Tables[3].Rows.Single();
        Assert.Equal("Absent account", row[0].Text);
        Assert.All(row.Skip(1).Take(4), cell => { Assert.Equal("—", cell.Text); Assert.Equal(ReportTone.Muted, cell.Tone); });
        Assert.DoesNotContain("DRAFT-MUST-NOT-EXPORT", HtmlDiagnosticReport.Render(report));
    }

    [Fact]
    public void Protocol_order_only_numbers_configured_protocols_and_retains_available_choices()
    {
        var snapshot = new MachineInspectionSnapshot(DateTimeOffset.Now, [])
        {
            DcomProtocols = [new("ncacn_ip_tcp", "TCP", true), new("ncacn_http", "HTTP", false), new("custom", "Custom", true)]
        };
        var rows = DiagnosticReport.Create(snapshot, "en-US", "TEST", "1").Tables.Last().Rows;
        Assert.Equal(new[] { "1", "—", "2" }, rows.Select(row => row[0].Text));
        Assert.Equal(new[] { "ncacn_ip_tcp", "ncacn_http", "custom" }, rows.Select(row => row[2].Text));
    }
}
