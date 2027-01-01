using DComEasy.Core.Configuration;
using DComEasy.Core.Dcom;
using DComEasy.Core.Environment;
using DComEasy.Core.Localization;

namespace DComEasy.App;

public partial class MainForm
{
    private IReadOnlyList<PlannedChange>? _previewChanges;
    private ConfigurationRunResult? _lastConfigurationRun;
    private (string Version, DateTimeOffset Created)? _importedDraft;

    private void RenderConfigurationSummary(bool logExecution = false)
    {
        var box = ConfigurationPlanTextBox;
        var sections = new List<(string Text, Color Color, bool Heading, string? Label)>();
        var showRepairHeading = false;
        _planHeading.Text = UiText.Get("App.Configuration.Pending");
        void Line(string text, Color color, string? label = null) => sections.Add((text, color, false, label));
        void Heading(string title, Color color) =>
            sections.Add(((sections.Count == 0 ? "" : "\n") + title, color, true, null));

        void Group(string key, List<string> rows, Color color)
        {
            if (rows.Count == 0) return;
            Heading(UiText.Get("App.Configuration." + key, rows.Count), color);
            Line(string.Join("\n", rows.Select(row => "•  " + row)), UiTheme.Text);
        }

        if (_lastConfigurationRun is { } run)
        {
            _planHeading.Text = UiText.Get(run.Success ? "App.MainForm_Workflow.SelectedChangesApplied"
                : "App.MainForm_Workflow.ConfigurationPartiallyFailed");
            Line(ExecutionSummary(run, logExecution), run.Success ? UiTheme.Text : UiTheme.Red);
        }
        else if (_previewChanges is { } changes)
        {
            _planHeading.Text = UiText.Get("App.Configuration.PreviewCount", changes.Count);
            var hint = changes.Count == 0 ? "App.MainForm.NoChangesNeededTheCurrentConfigurationMeets"
                : IncludeEnvironmentRepairs ? "App.Configuration.PreviewRepairs" : "App.MainForm.PreviewMeaning";
            Line(UiText.Get(hint), UiTheme.MutedText);
            foreach (var change in changes)
            {
                Heading(UiText.Render(OpcDisplay.PlanTarget(change)), UiTheme.Text);
                Line(UiText.Render(change.DescriptionText, change.Description), UiTheme.MutedText);
            }
        }
        else if (_importedDraft is { } template)
            Line(UiText.Get("App.Template.ImportedDraftReady", template.Version,
                template.Created.ToLocalTime().ToString("g")), UiTheme.MutedText);

        if (_lastInspection is { } snapshot)
        {
            var selected = RepairChoices(true).ToList();
            var repairs = RepairChoices(false).Select(choice => choice.Name + " · " + choice.State).ToList();
            if (_previewChanges is { } preview)
                repairs.AddRange(selected.Where(choice => !preview.Any(change => CoversRepair(change, choice)))
                    .Select(choice => choice.Name + " · " + choice.State));
            var choices = new List<string>();
            var manual = new List<string>();
            var edited = new List<string>();
            var basic = GetBasicConfigurationRequest();
            var permissions = GetSelectedPermissions();
            var protocolEdited = !SelectedProtocolCodes().SequenceEqual(_protocolSelectionBaseline);
            foreach (var item in snapshot.DiagnosticItems.Where(GuideTopics.NeedsHelp))
            {
                var name = UiText.Render(OpcDisplay.For(item)?.FullName ?? item.NameText, item.Name);
                var value = UiText.Render(item.ValueText, item.Value);
                var advice = UiText.Render(item.DetailText, item.Detail);
                if (item.NameText?.Key == "Backend.Dcom.Protocols" && protocolEdited) continue;
                if (item.NameText?.Key == "Backend.Dcom.Authentication")
                {
                    if (basic.AuthenticationLevel == DcomAuthenticationLevelChoice.KeepCurrent) choices.Add(name);
                }
                else if (!RepairChoice.CanRepair(item))
                {
                    var detail = $"{name} · {value}";
                    if (item.DetailText?.Key is "Backend.Dll.PayloadAdvice" or "Backend.Opc.ServiceEnableAdvice")
                        detail += $"\n    {advice}";
                    manual.Add(detail);
                }
            }

            foreach (var role in snapshot.DcomRolePermissions.Where(p => !p.IsConfigured))
            {
                var kind = DcomPermissionGridLayout.AclKind(role.Area, role.Scope);
                var edit = permissions.FirstOrDefault(p => p.Kind == kind && p.Sid == role.Sid);
                var missing = role.RequiredRights & ~(edit?.Rights ?? role.Rights);
                if (missing == DcomRights.None && edit is not null) continue;
                var detail = $"{PermissionAreaText(role.Area)} / {PermissionScopeText(role.Scope)} · {role.PrincipalName}";
                if (missing != DcomRights.None)
                {
                    var names = DcomPermissionGridLayout.ApplicableColumns(role.Area)
                        .Where(column => missing.HasFlag(PermissionRight(column)))
                        .Select(column => UiText.Get("App.MainForm_Designer." + column));
                    var rights = string.Join(UiText.Culture.TwoLetterISOLanguageName == "zh" ? "、" : ", ", names);
                    detail += "\n    " + UiText.Get("App.Configuration.MissingRights", rights);
                }
                choices.Add(detail);
            }

            if (_previewChanges is null && _lastConfigurationRun is null)
            {
                if (basic.AuthenticationLevel != DcomAuthenticationLevelChoice.KeepCurrent)
                    edited.Add($"{UiText.Get("App.MainForm_Designer.DefaultAuthenticationLevel")} · {UiText.Render(basic.AuthenticationLevel.ChoiceMessage())}");
                if (protocolEdited)
                    edited.Add($"{UiText.Get("App.MainForm_Designer.DefaultProtocols")} · " +
                        (basic.Protocols is { Count: > 0 } protocols ? string.Join(", ", protocols) : UiText.Get("Backend.Dcom.ProtocolsRequired")));
                foreach (var edit in permissions)
                {
                    var row = DcomPermissionGridLayout.Rows.First(r => r.PrincipalKey == edit.Sid.Value
                        && DcomPermissionGridLayout.AclKind(r.Area, r.Scope) == edit.Kind);
                    edited.Add($"{PermissionAreaText(row.Area)} / {PermissionScopeText(row.Scope)} · {row.PrincipalName}");
                }
                if (selected.Count > 0)
                {
                    showRepairHeading = true;
                    foreach (var choice in selected)
                    {
                        Heading(choice.Name, UiTheme.Text);
                        Line(choice.State, UiTheme.Amber, UiText.Get("App.Configuration.State"));
                        Line(choice.Action, UiTheme.Text, UiText.Get("App.Configuration.PlanAction"));
                    }
                }
                if (edited.Count + selected.Count > 0)
                    _planHeading.Text = UiText.Get(edited.Count == 0 ? "App.Configuration.RepairCount"
                        : "App.Configuration.DraftCount", selected.Count + edited.Count);
                Group("Edited", edited, UiTheme.Accent);
            }
            Group(_previewChanges is not null ? "OutsidePlan" : "RepairOff", repairs, UiTheme.MutedText);
            Group("NeedsSelection", choices, UiTheme.Amber);
            Group("Manual", manual, UiTheme.Amber);
            if (_lastConfigurationRun is null && (selected.Count > 0 || edited.Count > 0))
            {
                var unchanged = new List<string>();
                if (basic.AuthenticationLevel == DcomAuthenticationLevelChoice.KeepCurrent)
                    unchanged.Add(UiText.Get("App.MainForm_Designer.DefaultAuthenticationLevel"));
                if (basic.Protocols is null) unchanged.Add(UiText.Get("App.MainForm_Designer.DefaultProtocols"));
                if (permissions.Count == 0) unchanged.Add(UiText.Get("App.MainForm_Designer.DCOMUserPermissions"));
                if (unchanged.Count != 0)
                {
                    Heading(UiText.Get("App.Configuration.Unchanged"), UiTheme.MutedText);
                    foreach (var entry in unchanged) Line(entry, UiTheme.Text, "✓");
                }
            }
            if (sections.Count == 0) Line(UiText.Get("App.Configuration.Healthy"), UiTheme.Success);
        }
        else if (sections.Count == 0)
            Line(UiText.Get("App.MainForm_Designer.AfterCheckingAndSelectingSettingsYourChange"), UiTheme.MutedText);

        _repairSummaryHeading.Visible = showRepairHeading;
        box.Clear();
        using var headingFont = UiTheme.CreateFont(12F);
        foreach (var (text, color, heading, label) in sections)
        {
            if (box.TextLength != 0) box.AppendText("\n");
            box.SelectionFont = heading ? headingFont : box.Font;
            if (label is not null)
            {
                var tick = label == "✓";
                box.SelectionTabs = [box.LogicalToDeviceUnits(tick ? 26 : 136)];
                box.SelectionColor = tick ? UiTheme.Success : UiTheme.MutedText;
                box.AppendText(label + "\t");
            }
            box.SelectionColor = color;
            box.AppendText(text);
        }
        box.Select(0, 0);
        box.ScrollToCaret();
    }

    private static bool CoversRepair(PlannedChange change, RepairChoice choice) => choice.Kind switch
    {
        EnvironmentRepair.DefaultProtocol => change.TargetText?.Key == "Backend.Dcom.Protocols",
        EnvironmentRepair.StartOpcEnum or EnvironmentRepair.Components => change.Category == "OPC Core Components",
        EnvironmentRepair.GbdaAut or EnvironmentRepair.OpcDaAuto => change.Category == "DLL"
            && ConfigurationRequest.DllRepair(Path.GetFileName(change.Target)) == choice.Kind,
        _ => false
    };
}
