using DComEasy.App;
using DComEasy.Core.Connections;
using DComEasy.Core.Localization;

internal static partial class Program
{
    private static void CheckConnectionLogRemoved(MainForm form)
    {
        Field<TabControl>(form, "MainTabs").SelectedIndex = 2;
        var results = Field<TabControl>(form, "_connectionResultsTabs");
        results.SelectedIndex = 0;
        form.ShowProbeResult(ProbeErrorClassifier.Succeeded(TimeSpan.Zero));
        Application.DoEvents();
        Check(!Descendants(form).OfType<Label>().Any(label => label.Visible
            && label.Text == UiText.Get("App.Connection.Log")),
            "the connection page must no longer display a standalone connection log section");
        Check(results.Parent!.ClientSize.Height - results.Bottom <= 4 * form.DeviceDpi / 96,
            "the result and history workspace must reclaim the removed bottom log area");
        var summary = Field<RichTextBox>(form, "ConnectionLogTextBox");
        Check(!summary.Visible && Field<TreeView>(form, "OpcNodesTree").Visible,
            "success must use the full result area for the node browser");
        form.ShowProbeResult(ProbeErrorClassifier.Classify(ProbeStage.ServerDiscovery,
            unchecked((int)0x80070005), TimeSpan.Zero));
        Application.DoEvents();
        Check(summary.Visible && Descendants(results.SelectedTab!).Contains(summary),
            "failure recovery instructions must appear in the current result tab");
        form.ShowProbeResult(new ConnectionProbeResult(false, ProbeStage.ServerStatus, TimeSpan.Zero,
            "test-unknown", "Failure fixture", DComEasy.Core.Common.ErrorConfidence.Probable, null));
        Check(summary.Text.Contains("test-unknown") && !summary.Text.Contains(UiText.Get("App.History.Title"), StringComparison.OrdinalIgnoreCase),
            "an unknown failure must show its code here instead of redirecting to history");
        form.ShowProbeResult(ProbeErrorClassifier.Succeeded(TimeSpan.Zero));
        Check(!summary.Visible && Field<TreeView>(form, "OpcNodesTree").Visible,
            "a subsequent success must restore node browsing without leaving stale failure instructions");
    }
}
