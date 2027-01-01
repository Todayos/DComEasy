namespace DComEasy.App;

internal enum ConfigurationCardTab
{
    Changes,
    Templates
}

internal static class ConfigurationPageLayout
{
    internal const float HeaderHeight = 68F;
    internal const int ActionWidth = 160;
    internal const int ActionGap = 8;
    internal const int SidebarWidth = 2 * ActionWidth + ActionGap;
    internal const float CredentialSectionHeight = 134F;
    private const int WindowChromeClearance = 24;

    internal static int ActionTop(int hostHeight, int actionHeight)
    {
        var maximumTop = Math.Max(0, hostHeight - actionHeight);
        var centeredTop = Math.Max(0, (hostHeight - actionHeight) / 2);
        return Math.Min(maximumTop, Math.Max(WindowChromeClearance, centeredTop));
    }

    internal static (int LeftWidth, int RightWidth) SplitHeaderWidths(int availableWidth)
    {
        var width = Math.Max(0, availableWidth);
        var leftWidth = width / 2;
        return (leftWidth, width - leftWidth);
    }

    internal static (bool ShowChanges, bool ShowTemplates) ContentVisibility(
        ConfigurationCardTab selected) => selected switch
        {
            ConfigurationCardTab.Changes => (true, false),
            ConfigurationCardTab.Templates => (false, true),
            _ => throw new ArgumentOutOfRangeException(nameof(selected), selected, null)
        };
}
