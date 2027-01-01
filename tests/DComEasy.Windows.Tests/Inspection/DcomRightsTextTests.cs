using DComEasy.Windows.Inspection;

namespace DComEasy.Windows.Tests.Inspection;

public sealed class DcomRightsTextTests
{
    [Theory]
    [InlineData(5, "执行, 远程访问/启动")]
    [InlineData(21, "执行, 远程访问/启动, 远程激活")]
    [InlineData(31, "执行, 本地访问/启动, 远程访问/启动, 本地激活, 远程激活")]
    public void Known_masks_are_translated_without_inventing_rights(int mask, string expected)
    {
        Assert.Equal(expected, DcomRightsText.Format(mask));
    }

    [Fact]
    public void Unknown_bits_remain_visible()
    {
        Assert.Contains("0x20", DcomRightsText.Format(0x21));
    }
}
