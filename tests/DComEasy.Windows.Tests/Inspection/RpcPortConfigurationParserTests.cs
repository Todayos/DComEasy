using DComEasy.Core.Environment;
using DComEasy.Windows.Inspection;

namespace DComEasy.Windows.Tests.Inspection;

public sealed class RpcPortConfigurationParserTests
{
    [Fact]
    public void Missing_custom_configuration_reports_modern_windows_default()
    {
        var item = RpcPortConfigurationParser.Parse(null, null, null);

        Assert.Equal("49152-65535", item.Value);
        Assert.Equal(InspectionStatus.Information, item.Status);
        Assert.Contains("默认", item.Detail);
    }

    [Fact]
    public void Valid_custom_configuration_reports_all_ranges()
    {
        var item = RpcPortConfigurationParser.Parse(
            ["5000-5100", "5200"],
            "Y",
            "Y");

        Assert.Equal("5000-5100, 5200", item.Value);
        Assert.Equal(InspectionStatus.Passed, item.Status);
        Assert.Contains("Internet 可用", item.Detail);
    }

    [Theory]
    [InlineData("0-20")]
    [InlineData("70000")]
    [InlineData("abc")]
    public void Invalid_custom_range_is_reported_as_failure(string ports)
    {
        var item = RpcPortConfigurationParser.Parse([ports], "Y", "Y");

        Assert.Equal(InspectionStatus.Failed, item.Status);
        Assert.Contains("无效", item.Detail);
    }
}
