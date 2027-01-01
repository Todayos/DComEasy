using DComEasy.Core.Configuration;
using DComEasy.Core.Environment;
using DComEasy.Core.Localization;

namespace DComEasy.App;

public partial class MainForm
{
    private LinkLabel _inspectionReferenceLink = null!;

    private void OpenInspectionReferences()
    {
        if (_lastInspection is null) return;
        ShowInspectionReferences(_lastInspection.Items.Where(item =>
            item.CategoryId == "Backend.OpcSecurity.Category"),
            "App.Inspection.ConfigReference");
    }

    private void ShowInspectionReferences(IEnumerable<InspectionItem> items, string titleKey)
    {
        var blocks = items.Select(item => string.Join("\r\n",
            UiText.Render(item.NameText, item.Name),
            UiText.Render(item.ValueText, item.Value),
            UiText.Render(item.DetailText, item.Detail)));
        SelectableMessageDialog.Show(this,
            UiText.Get("App.Inspection.ReferenceHint") + "\r\n\r\n" + string.Join("\r\n\r\n", blocks),
            UiText.Get(titleKey), MessageBoxButtons.OK, MessageBoxIcon.Information);
    }

    private void OpenInspectionEvidenceDetail(int rowIndex)
    {
        if (rowIndex < 0 || InspectionGrid.Rows[rowIndex].Tag is not InspectionItem item) return;
        if (OpcDisplay.For(item) is { } display)
        {
            var lines = new[] { UiText.Render(display.Tooltip), StatusText(item.Status),
                UiText.Render(OpcDisplay.Problem(item) ?? item.ValueText, item.Value),
                UiText.Render(item.DetailText, item.Detail) };
            SelectableMessageDialog.Show(this, string.Join("\r\n\r\n", lines.Where(line => !string.IsNullOrWhiteSpace(line))),
                UiText.Render(display.FullName), MessageBoxButtons.OK, MessageBoxIcon.Information,
                guide: InspectionGrid.Rows[rowIndex].Cells["InspectionDetail"].Tag as GuideTopic?);
            return;
        }
        if (item.CategoryId != "Backend.OpcSecurity.Category") return;
        var text = string.Join("\r\n\r\n", UiText.Render(item.ValueText, item.Value),
            StatusText(item.Status), UiText.Render(item.DetailText, item.Detail));
        SelectableMessageDialog.Show(this, text, UiText.Render(item.NameText, item.Name),
            MessageBoxButtons.OK, MessageBoxIcon.Information,
            guide: GuideTopics.NeedsHelp(item) ? GuideTopic.Discovery : null);
    }
}
