using DComEasy.App;
using System.Drawing;

namespace DComEasy.Core.Tests.Presentation;

public sealed class MergedCellLayoutTests
{
    [Fact]
    public void Finds_complete_contiguous_group_for_any_row_in_the_group()
    {
        string[] values =
        [
            "访问权限", "访问权限", "访问权限",
            "启动和激活权限", "启动和激活权限"
        ];

        Assert.Equal(new MergedCellRange(0, 2), MergedCellLayout.FindRange(values, 1));
        Assert.Equal(new MergedCellRange(3, 4), MergedCellLayout.FindRange(values, 3));
    }

    [Fact]
    public void Does_not_merge_across_different_or_empty_values()
    {
        string?[] values = ["编辑限制", null, "编辑默认值"];

        Assert.Equal(new MergedCellRange(0, 0), MergedCellLayout.FindRange(values, 0));
        Assert.Equal(new MergedCellRange(1, 1), MergedCellLayout.FindRange(values, 1));
        Assert.Equal(new MergedCellRange(2, 2), MergedCellLayout.FindRange(values, 2));
    }

    [Fact]
    public void Combines_visible_cell_rectangles_into_one_text_area()
    {
        Rectangle[] visibleCells =
        [
            new(10, 30, 120, 24),
            new(10, 54, 120, 24),
            new(10, 78, 120, 24)
        ];

        var bounds = MergedCellLayout.CombineBounds(visibleCells);

        Assert.Equal(new Rectangle(10, 30, 120, 72), bounds);
    }

    [Theory]
    [InlineData(0, true)]
    [InlineData(1, true)]
    [InlineData(2, false)]
    public void Suppresses_only_internal_bottom_borders_of_a_merged_range(
        int rowIndex,
        bool expected)
    {
        var range = new MergedCellRange(0, 2);

        Assert.Equal(expected, MergedCellLayout.SuppressBottomBorder(range, rowIndex));
    }

    [Theory]
    [InlineData(0, false)]
    [InlineData(1, true)]
    [InlineData(2, true)]
    public void Suppresses_only_internal_top_borders_of_a_merged_range(
        int rowIndex,
        bool expected)
    {
        var range = new MergedCellRange(0, 2);

        Assert.Equal(expected, MergedCellLayout.SuppressTopBorder(range, rowIndex));
    }

    [Fact]
    public void Internal_border_erasure_covers_the_full_cell_width_without_line_stubs()
    {
        var cell = new Rectangle(20, 85, 122, 29);

        Assert.Equal((20, 141), MergedCellLayout.InternalBorderSpan(cell));
    }

}
