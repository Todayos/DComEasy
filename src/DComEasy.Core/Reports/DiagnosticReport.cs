using System.Globalization;
using DComEasy.Core.Configuration;
using DComEasy.Core.Dcom;
using DComEasy.Core.Environment;
using DComEasy.Core.Localization;

namespace DComEasy.Core.Reports;

public enum ReportTone { Normal, Good, Warning, Bad, Muted }
public sealed record ReportCell(string Text, ReportTone Tone = ReportTone.Normal);
public sealed record ReportTable(string Title, string[] Headers, double[] Widths, IReadOnlyList<ReportCell[]> Rows);

/// <summary>A rendered, credential-free snapshot shared by both export formats.</summary>
public sealed record DiagnosticReport(string Language, string Title, string[] Metadata, string Note,
    string PageLabel, IReadOnlyList<ReportTable> Tables)
{
    public IReadOnlyList<ReportTable> Overview { get; init; } = [];
    public IEnumerable<ReportTable> Sections => Overview.Concat(Tables);

    public static DiagnosticReport Create(MachineInspectionSnapshot snapshot, string language, string machine, string version)
    {
        var culture = CultureInfo.GetCultureInfo(language);
        var localizer = new TextLocalizer();
        string T(string key) => localizer.Render(LocalizedText.Resource(key), culture);
        string R(LocalizedText? text, string? fallback) => text is null ? fallback ?? "" : localizer.Render(text, culture);
        string Status(InspectionStatus status) => T(status switch
        {
            InspectionStatus.Passed => "App.Inspection.Healthy",
            InspectionStatus.Warning => "App.Inspection.Review",
            InspectionStatus.Failed => "App.Inspection.Failed",
            InspectionStatus.Read => "App.Inspection.Read",
            InspectionStatus.Unverified => "App.Inspection.Unverified",
            InspectionStatus.ReadFailed => "App.Inspection.ReadFailed",
            _ => "App.MainForm.Information"
        });
        var tables = new List<ReportTable>();
        tables.Add(new(T("App.MainForm_Designer.BasicConfiguration"),
            [T("App.MainForm_Designer.Category"), T("App.MainForm_Designer.Setting"), T("App.MainForm_Designer.RequiredValue"),
             T("App.MainForm_Designer.CurrentValue"), T("App.MainForm_Designer.Status"), T("App.MainForm_Designer.ReasonSuggestedAction")],
            [10, 14, 18, 24, 10, 24], snapshot.DiagnosticItems.Select(item => new ReportCell[]
            {
                new(R(OpcDisplay.For(item)?.Category ?? item.CategoryText, item.Category)),
                new(R(OpcDisplay.For(item)?.Name ?? item.NameText, item.Name)),
                new(R(item.RequiredValueText, item.RequiredValue)), new(R(OpcDisplay.Problem(item) ?? item.ValueText, item.Value)),
                new(Status(item.Status), item.Status switch
                {
                    InspectionStatus.Passed => ReportTone.Good, InspectionStatus.Warning => ReportTone.Warning,
                    InspectionStatus.Failed or InspectionStatus.ReadFailed => ReportTone.Bad,
                    InspectionStatus.Unverified => ReportTone.Warning,
                    _ => ReportTone.Normal
                }), new(item.TechnicalDetail is null ? R(item.DetailText, item.Detail)
                    : R(item.DetailText, item.Detail) + "\n" + R(item.TechnicalDetail, null))
            }).ToArray()));

        var recommendations = new List<ReportCell[]>();
        var configuration = T("App.MainForm_Designer.ApplyConfiguration94") + " → ";
        foreach (var choice in RepairChoice.ForInspection(snapshot, culture))
            recommendations.Add([new(choice.Name), new(configuration + T("App.Configuration.RepairTitle")),
                new(choice.Action)]);
        foreach (var item in snapshot.DiagnosticItems.Where(i => i.NeedsAttention && !RepairChoice.CanRepair(i)))
        {
            var location = item.NameText?.Key == "Backend.Dcom.Authentication" && item.Status != InspectionStatus.ReadFailed
                ? configuration + T("App.MainForm_Designer.DefaultAuthenticationLevel") : T("App.Report.ManualCheck");
            var advice = R(item.DetailText, item.Detail);
            if (string.IsNullOrWhiteSpace(advice)) advice = T("App.Inspection.EnvironmentNeedsAttentionHint");
            // Full multi-line diagnostics belong in the checks table below the summary.
            if (advice.Length > 160 || advice.Contains('\n')) advice = T("App.Report.CheckDetails");
            recommendations.Add([new(R(OpcDisplay.For(item)?.FullName ?? item.NameText, item.Name)), new(location), new(advice)]);
        }

        foreach (var area in Enum.GetValues<DcomPermissionArea>())
        foreach (var scope in Enum.GetValues<DcomPermissionScope>())
        {
            var access = area == DcomPermissionArea.Access;
            var group = T(access ? "App.MainForm.AccessPermissions" : "App.MainForm.LaunchAndActivation")
                + " · " + T(scope == DcomPermissionScope.Restriction ? "App.MainForm.EditLimits" : "App.MainForm.EditDefaults");
            var headings = new List<string> { T("App.Report.Principal") };
            headings.AddRange(access ? new[] { T("App.Report.LocalAccess"), T("App.Report.RemoteAccess") }
                : new[] { T("App.Report.LocalLaunch"), T("App.Report.RemoteLaunch"), T("App.Report.LocalActivation"), T("App.Report.RemoteActivation") });
            headings.Add(T("App.MainForm_Designer.Status"));
            var rights = access ? new[] { DcomRights.ExecuteLocal, DcomRights.ExecuteRemote }
                : new[] { DcomRights.ExecuteLocal, DcomRights.ExecuteRemote, DcomRights.ActivateLocal, DcomRights.ActivateRemote };
            var rows = snapshot.DcomRolePermissions.Where(item => item.Area == area && item.Scope == scope).Select(item =>
            {
                if (!item.IsConfigured)
                {
                    var missing = item.RequiredRights & ~item.Rights;
                    var labels = rights.Select((right, i) => missing.HasFlag(right) ? headings[i + 1] : null)
                        .Where(label => label != null);
                    var separator = culture.TwoLetterISOLanguageName == "zh" ? "、" : ", ";
                    var advice = missing == DcomRights.None ? T("App.MainForm.NotConfigured")
                        : string.Format(culture, T("App.Configuration.MissingRights"), string.Join(separator, labels));
                    recommendations.Add([new(item.PrincipalName + " · " + group),
                        new(configuration + T("App.MainForm_Designer.DCOMUserPermissions")), new(advice)]);
                }
                var cells = new List<ReportCell> { new(item.PrincipalName, item.IsPresent ? ReportTone.Normal : ReportTone.Muted) };
                foreach (var right in rights)
                    cells.Add(!item.IsPresent ? new("—", ReportTone.Muted)
                        : item.Rights.HasFlag(right) ? new(T("App.Report.Granted"), ReportTone.Good) : new(T("App.Report.NotGranted"), ReportTone.Bad));
                var statusKey = item.ApplicationState switch
                {
                    DcomPermissionApplicationState.Configured => "App.MainForm.Configured",
                    DcomPermissionApplicationState.WindowsDefault => "App.MainForm.WindowsDefault",
                    _ => "App.MainForm.NotConfigured"
                };
                cells.Add(new(T(statusKey), !item.IsPresent ? ReportTone.Muted
                    : item.IsConfigured ? ReportTone.Good : ReportTone.Bad));
                return cells.ToArray();
            }).ToArray();
            tables.Add(new("DCOM · " + group,
                headings.ToArray(), access ? [34, 17, 17, 32] : [24, 11, 11, 11, 11, 32], rows));
        }
        tables.Add(new(T("App.Report.Protocols"), [T("App.Report.Order"), T("App.Report.Protocol"), T("App.Report.Code"), T("App.MainForm_Designer.Status")],
            [9, 41, 30, 20], snapshot.DcomProtocols.Select((protocol, index) => new ReportCell[]
            {
                new(protocol.IsConfigured ? (snapshot.DcomProtocols.Take(index + 1).Count(p => p.IsConfigured)).ToString(culture) : "—"),
                new(R(protocol.DisplayNameText, protocol.DisplayName)), new(protocol.Code),
                new(T(protocol.IsConfigured ? "App.MainForm.Configured" : "App.MainForm.Available"), protocol.IsConfigured ? ReportTone.Good : ReportTone.Muted)
            }).ToArray()));
        var references = snapshot.Items.Where(item => item.IsReferenceOnly).ToArray();
        if (references.Length > 0)
        {
            tables.Add(new(T("App.Inspection.ConfigReference"),
                [T("App.MainForm_Designer.Setting"), T("App.MainForm_Designer.CurrentValue"),
                 T("App.MainForm_Designer.ReasonSuggestedAction")], [20, 25, 55],
                references.Select(item => new ReportCell[]
                {
                    new(R(item.NameText, item.Name)), new(R(item.ValueText, item.Value)),
                    new(R(item.DetailText, item.Detail))
                }).ToArray()));
        }
        // Explicitly show missing data; an empty section must not look like a successful check.
        for (var index = 0; index < tables.Count; index++)
            if (tables[index].Rows.Count == 0)
                tables[index] = tables[index] with { Rows = [tables[index].Headers.Select((_, column) =>
                    new ReportCell(column == 0 ? T("App.MainForm.NotRead") : "—", ReportTone.Muted)).ToArray()] };
        var counts = snapshot.CountResults();
        var overview = new List<ReportTable>
        {
            new(T("App.Inspection.Conclusion") + " · " + T(counts.ConclusionKey),
                [T("App.Inspection.TotalLabel"), T("App.Inspection.Healthy"), T("App.Inspection.Information"),
                 T("App.Inspection.Review"), T("App.Inspection.Required")], [20, 20, 20, 20, 20],
                [[new(counts.Total.ToString(culture)), new(counts.Configured.ToString(culture), ReportTone.Good),
                  new(counts.Information.ToString(culture)), new(counts.Warnings.ToString(culture), counts.Warnings > 0 ? ReportTone.Warning : ReportTone.Normal),
                  new(counts.Failures.ToString(culture), counts.Failures > 0 ? ReportTone.Bad : ReportTone.Normal)]])
        };
        if (recommendations.Count > 0)
            overview.Add(new(T("App.Inspection.SuggestedActions"),
                [T("App.MainForm_Designer.Setting"), T("App.Report.Method"), T("App.MainForm_Designer.ReasonSuggestedAction")],
                [32, 32, 36], recommendations));
        return new(language, "DComEasy · " + T("App.Report.Title"),
            [T("App.Report.Machine") + ": " + machine, T("App.Report.Version") + ": " + version,
             T("App.Report.InspectedAt") + ": " + snapshot.InspectedAt.ToString("yyyy-MM-dd HH:mm:ss zzz", CultureInfo.InvariantCulture)],
            T("App.Report.Note"), T("App.Report.Page"), tables)
        { Overview = overview };
    }
}
