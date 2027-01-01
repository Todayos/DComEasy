using DComEasy.App;

namespace DComEasy.Core.Tests.Presentation;

public sealed class SlimScrollBarLayoutTests
{
    [Fact]
    public void Thumb_size_and_position_follow_the_visible_row_ratio()
    {
        var thumb = SlimScrollBarLayout.ThumbBounds(
            trackLength: 200, totalRows: 100, visibleRows: 20, firstVisibleRow: 40, minimumThumbLength: 24);

        Assert.Equal(new ScrollThumbBounds(80, 40), thumb);
    }

    [Theory]
    [InlineData(-20, 0)]
    [InlineData(80, 40)]
    [InlineData(300, 80)]
    public void Drag_position_maps_to_a_clamped_first_visible_row(int thumbTop, int expectedRow)
    {
        Assert.Equal(expectedRow, SlimScrollBarLayout.FirstVisibleRow(
            thumbTop, trackLength: 200, thumbLength: 40, totalRows: 100, visibleRows: 20));
    }

    [Fact]
    public void A_grid_that_fits_uses_the_whole_track_and_cannot_scroll()
    {
        Assert.Equal(new ScrollThumbBounds(0, 200), SlimScrollBarLayout.ThumbBounds(
            trackLength: 200, totalRows: 10, visibleRows: 10, firstVisibleRow: 0, minimumThumbLength: 24));
        Assert.Equal(0, SlimScrollBarLayout.FirstVisibleRow(
            thumbTop: 120, trackLength: 200, thumbLength: 200, totalRows: 10, visibleRows: 10));
    }
}
