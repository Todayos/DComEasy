using DComEasy.App;

namespace DComEasy.Core.Tests.Presentation;

public sealed class ConfigurationPageLayoutTests
{
    [Theory]
    [InlineData(72, 40, 24)]
    [InlineData(50, 40, 10)]
    public void Header_actions_stay_below_the_chrome_clearance_without_clipping(
        int hostHeight,
        int actionHeight,
        int expectedTop)
    {
        Assert.Equal(expectedTop, ConfigurationPageLayout.ActionTop(hostHeight, actionHeight));
    }

    [Theory]
    [InlineData(600, 300, 300)]
    [InlineData(601, 300, 301)]
    public void Split_header_gives_both_labels_equal_space(
        int availableWidth,
        int expectedLeftWidth,
        int expectedRightWidth)
    {
        var (leftWidth, rightWidth) = ConfigurationPageLayout.SplitHeaderWidths(availableWidth);

        Assert.Equal(expectedLeftWidth, leftWidth);
        Assert.Equal(expectedRightWidth, rightWidth);
        Assert.InRange(Math.Abs(leftWidth - rightWidth), 0, 1);
    }

    [Theory]
    [InlineData(0, true, false)]
    [InlineData(1, false, true)]
    public void Selected_card_tab_shows_only_its_own_content(
        int selectedValue,
        bool expectedChanges,
        bool expectedTemplates)
    {
        var selected = (ConfigurationCardTab)selectedValue;
        var visibility = ConfigurationPageLayout.ContentVisibility(selected);

        Assert.Equal(expectedChanges, visibility.ShowChanges);
        Assert.Equal(expectedTemplates, visibility.ShowTemplates);
    }
}
