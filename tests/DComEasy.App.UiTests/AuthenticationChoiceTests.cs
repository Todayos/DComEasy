using DComEasy.App;
using DComEasy.Core.Dcom;
using DComEasy.Core.Common;
using DComEasy.Core.Environment;

internal static partial class Program
{
    private static void CheckAuthenticationChoiceRetention()
    {
        using var form = new NonActivatingMainForm
        {
            ShowInTaskbar = false, StartPosition = FormStartPosition.Manual,
            Location = new Point(-32000, -32000), Size = new Size(1920, 1028)
        };
        form.Show();
        var choices = Field<ComboBox>(form, "AuthenticationLevelComboBox");
        foreach (var language in new[] { "zh-CN", "en-US" })
        {
            SelectLanguage(Field<Control>(form, "LanguageSelectorControl"), language);
            Check(choices.Items.Count == 6, "only six actual authentication choices are shown");
            foreach (int? value in new int?[] { null, 999 })
            {
                form.ConfigurationApplied(true);
                form.ShowInspection(Snapshot() with { Items = [new InspectionItem("DCOM", BackendText.B("Dcom.Authentication"), DcomAuthenticationLevels.RegistryValueMessage(value), InspectionStatus.Information, null)] });
                Check(choices.SelectedIndex == (value is null ? 1 : -1), "OS default selects Connect; invalid values select nothing");
                Check(form.GetBasicConfigurationRequest().AuthenticationLevel == DcomAuthenticationLevelChoice.KeepCurrent,
                    "default and invalid reads do not write registry values");
            }
            foreach (var choice in Enum.GetValues<DcomAuthenticationLevelChoice>().Where(c => c != DcomAuthenticationLevelChoice.KeepCurrent))
            {
                var actual = Snapshot() with { Items = [new InspectionItem("DCOM", BackendText.B("Dcom.Authentication"), DcomAuthenticationLevels.RegistryValueMessage((int)choice), InspectionStatus.Information, null)] };
                form.ConfigurationApplied(true);
                form.ShowInspection(actual);
                Check(choices.SelectedIndex == (int)choice - 1, "actual value is selected");
                Check(form.GetBasicConfigurationRequest().AuthenticationLevel == DcomAuthenticationLevelChoice.KeepCurrent, "reading does not schedule a write");
                choices.SelectedIndex = ((int)choice) % 6;
                var target = choices.SelectedIndex;
                var draft = Field<bool>(form, "_hasConfigurationDraft");
                form.ShowInspection(actual);
                form.ConfigurationApplied(false);
                Check(choices.SelectedIndex == target && Field<bool>(form, "_hasConfigurationDraft") == draft,
                    $"{language}/{choice}: failure retains the selected target for retry");
                form.ConfigurationApplied(true);
                Check(choices.SelectedIndex == target && !Field<bool>(form, "_hasConfigurationDraft"),
                    $"{language}/{choice}: success retains the applied choice and clears the draft");
                form.ShowInspection(actual);
                Check(choices.SelectedIndex == (int)choice - 1, "successful refresh shows actual system value");
                choices.SelectedIndex = (int)choice % 6;
                Check(Field<bool>(form, "_hasConfigurationDraft"), "editing an applied choice creates a new draft");
                choices.SelectedIndex = (int)choice - 1;
                Check(!Field<bool>(form, "_hasConfigurationDraft"), "returning to the applied choice clears the new draft");
            }
        }
        form.Hide();
    }
}
