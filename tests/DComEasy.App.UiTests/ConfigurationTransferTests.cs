using DComEasy.App;
using DComEasy.Core.Common;
using DComEasy.Core.Configuration;
using DComEasy.Core.Dcom;
using DComEasy.Core.Environment;
using DComEasy.Core.Localization;

internal static partial class Program
{
    private static void CheckConfigurationTransfer()
    {
        var folder = Directory.CreateTempSubdirectory("DComEasy.Template-").FullName;
        using var source = new MainForm(new NeverWrite(), new NeverProbe(), new Inspector());
        Field<TextBox>(source, "UserNameTextBox").Text = "demo-operator";
        Field<TextBox>(source, "PasswordTextBox").Text = "demo-password";
        Field<TextBox>(source, "HostTextBox").Text = "192.0.2.4";
        Field<TextBox>(source, "NetworkHostTextBox").Text = "192.0.2.5";
        var service = new InspectionItem("OPCEnum", BackendText.B("Opc.Service"),
            BackendText.B("State.InstalledStopped"), InspectionStatus.Warning, BackendText.B("Opc.StartRecommended"));
        var sourceCheck = Snapshot() with
        {
            Items = [service],
            DcomProtocols = [new("ncacn_np", "Named pipes", true), new("ncacn_ip_tcp", "TCP/IP", false)]
        };
        source.ShowInspection(sourceCheck);
        Field<DataGridView>(source, "EnvironmentRepairGrid")[0, 0].Value = true;
        var draft = source.CaptureConfigurationTemplateDraft(DateTimeOffset.UtcNow, "2.1.1");
        Check(draft.Credential.Password is null, "capture must omit the password by default");
        var include = Descendants(source).OfType<CheckBox>().Single(c => c.Name == "IncludeTemplatePassword");
        include.Checked = true;
        var withPassword = source.CaptureConfigurationTemplateDraft(DateTimeOffset.UtcNow, "2.1.1");
        Check(withPassword.Credential.Password == "demo-password", "explicit opt-in must capture the password");
        Field<TextBox>(source, "PasswordTextBox").Text = "different";
        Check(!include.Checked, "a credential change must reset password export");
        var file = Path.Combine(folder, "test.dc");
        var package = new ConfigurationTemplatePackageService();
        var store = new ConfigurationTemplateFileStore();
        var saved = store.WriteAtomicAsync(file, package.Serialize(draft).Value!, CancellationToken.None).GetAwaiter().GetResult();
        Check(saved.IsSuccess && File.Exists(file), "export the current draft to a real .dc file");
        var data = store.ReadAsync(file, CancellationToken.None).GetAwaiter().GetResult();
        var loaded = package.Deserialize(data.Value!);
        Check(loaded.IsSuccess, "open the exported configuration");
        var template = loaded.Value!;
        Check(template.SelectedRepairs == EnvironmentRepair.StartOpcEnum
            && template.Permissions.Count == 24 && template.BasicConfiguration.Protocols.SequenceEqual(["ncacn_np"]),
            "the .dc file must preserve the repair, complete permission matrix and selected protocols");
        var targetCheck = sourceCheck with
        {
            DcomProtocols = [new("ncacn_ip_tcp", "TCP/IP", true), new("ncacn_np", "Named pipes", false)],
            DcomConfigurationPermissions = [sourceCheck.DcomConfigurationPermissions[0] with
                { Rights = DcomRights.ExecuteLocal, ConfiguredRights = DcomRights.ExecuteLocal }]
        };
        foreach (var inspectFirst in new[] { true, false })
        {
            using var target = new MainForm(new NeverWrite(), new NeverProbe(), new Inspector(),
                languagePreferencePath: Path.Combine(folder, "language"),
                connectionHistoryDirectory: Path.Combine(folder, "history"));
            target.Show();
            Field<Button>(target, "ConfigurationNavigationButton").PerformClick();
            if (inspectFirst) target.ShowInspection(targetCheck);
            Field<Button>(target, "ConfigurationTemplateButton").PerformClick();
            var host = Field<TextBox>(target, "HostTextBox");
            host.Text = "192.0.2.17";
            var networkHost = Field<TextBox>(target, "NetworkHostTextBox");
            networkHost.Text = "192.0.2.21";
            var password = Field<TextBox>(target, "PasswordTextBox");
            password.UseSystemPasswordChar = false;
            target.ApplyConfigurationTemplateDraft(withPassword);
            Check(password.UseSystemPasswordChar, "import must hide a newly loaded password");
            Check(Field<TextBox>(target, "PasswordTextBox").Text == "demo-password", "restore the opted-in password");
            target.ApplyConfigurationTemplateDraft(template);
            Check(Field<TextBox>(target, "PasswordTextBox").Text.Length == 0, "clear stale passwords on import");
            Check(Field<TextBoxBase>(target, "ConfigurationPlanTextBox").Visible,
                "import must show the draft summary immediately");
            if (!inspectFirst) target.ShowInspection(targetCheck);
            Check(host.Text == "192.0.2.17" && networkHost.Text == "192.0.2.21",
                "import and inspection must leave both target addresses unchanged");
            var grid = Field<DataGridView>(target, "ProtocolsGrid");
            var rows = grid.Rows.Cast<DataGridViewRow>().ToDictionary(r => (string)r.Cells["ProtocolCode"].Value!);
            Check(rows.Count == 2 && rows["ncacn_np"].Cells[0].Value is true
                && rows["ncacn_ip_tcp"].Cells[0].Value is false,
                "retain available local protocols and apply the template selection only");
            Check(Equals(rows["ncacn_np"].Cells["ProtocolCurrent"].Value, UiText.Get("App.MainForm.Available"))
                && rows.TryGetValue("ncacn_ip_tcp", out var tcp)
                && Equals(tcp.Cells["ProtocolCurrent"].Value, UiText.Get("App.MainForm.Configured")),
                "the protocol status column must reflect the target computer");
            var edits = target.GetSelectedPermissions();
            Check(edits.Count == 1 && edits[0].ReplaceExisting && edits[0].Rights == DcomRights.None,
                "compare a template with inspected target permissions regardless of import order");
            Check(target.SelectedRepairs == EnvironmentRepair.StartOpcEnum
                && target.GetBasicConfigurationRequest().Protocols?.SequenceEqual(["ncacn_np"]) == true,
                "the preview must use the saved repair and protocol order");
            var again = target.CaptureConfigurationTemplateDraft(DateTimeOffset.UtcNow, "2.1.1");
            Check(again.Permissions.SequenceEqual(template.Permissions) && again.SelectedRepairs == template.SelectedRepairs
                && again.Credential == template.Credential && again.BasicConfiguration.Protocols.SequenceEqual(["ncacn_np"]),
                "importing and exporting again must retain the intended draft");
            string[] priority = ["ncacn_np", "ncacn_ip_tcp"];
            target.ApplyConfigurationTemplateDraft(template with
            {
                BasicConfiguration = template.BasicConfiguration with { Protocols = priority }
            });
            target.ShowInspection(targetCheck);
            Check(target.GetBasicConfigurationRequest().Protocols?.SequenceEqual(priority) == true,
                "refreshing the target state must preserve the imported order of multiple protocols");
            target.ApplyConfigurationTemplateDraft(template with
            {
                BasicConfiguration = template.BasicConfiguration with { ProtocolMode = ConfigurationProtocolMode.KeepCurrent, Protocols = [] }
            });
            Check(target.GetBasicConfigurationRequest().Protocols is null,
                "KeepCurrent must not reuse the previous template's pending protocol change");
        }
        var interfaces = sourceCheck with
        {
            Items = new[] { "gbda_aut.dll", "OPCDAAuto.dll" }.Select(fileName => new InspectionItem("OPC DLL", fileName,
                BackendText.B("Dll.Different"), InspectionStatus.Failed, BackendText.B("Dll.ReplacementAdvice"))).ToArray()
        };
        using var receiver = new MainForm(new NeverWrite(), new NeverProbe(), new Inspector(),
            languagePreferencePath: Path.Combine(folder, "language"));
        receiver.Show();
        receiver.ShowInspection(interfaces);
        var both = EnvironmentRepair.GbdaAut | EnvironmentRepair.OpcDaAuto;
        var language = Field<Control>(receiver, "LanguageSelectorControl");
        var initial = UiText.Culture.Name;
        foreach (var selection in new EnvironmentRepair?[] { EnvironmentRepair.GbdaAut, EnvironmentRepair.OpcDaAuto,
                     both, EnvironmentRepair.None, EnvironmentRepair.All, null })
        {
            var input = template with { SelectedRepairs = selection, IncludeEnvironmentRepairs = selection != EnvironmentRepair.None };
            receiver.ApplyConfigurationTemplateDraft(package.Deserialize(package.Serialize(input).Value!).Value!);
            SelectLanguage(language, "en-US");
            receiver.ShowInspection(interfaces);
            SelectLanguage(language, "zh-CN");
            var expected = (selection ?? EnvironmentRepair.All) & both;
            Check(receiver.SelectedRepairs == expected, $"repair selection after refresh: {selection}");
            var exported = receiver.CaptureConfigurationTemplateDraft(DateTimeOffset.UtcNow, "2.1.1");
            receiver.ApplyConfigurationTemplateDraft(package.Deserialize(package.Serialize(exported).Value!).Value!);
            Check(receiver.SelectedRepairs == expected, $"repair selection after round trip: {selection}");
        }
        receiver.ApplyConfigurationTemplateDraft(template with { SelectedRepairs = null, IncludeEnvironmentRepairs = false });
        Check(receiver.SelectedRepairs == EnvironmentRepair.None, "legacy false means no repair");
        receiver.ApplyConfigurationTemplateDraft(template with { SelectedRepairs = EnvironmentRepair.GbdaAut });
        receiver.ShowInspection(interfaces with { Items = [interfaces.Items[0] with { Status = InspectionStatus.Passed }, interfaces.Items[1]] });
        Check(receiver.SelectedRepairs == EnvironmentRepair.None, "a healthy selection must not switch to another interface");
        SelectLanguage(language, initial);
        File.Delete(file);
    }
}
