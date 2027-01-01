using DComEasy.Core.Dcom;

namespace DComEasy.Core.Tests.Dcom;

public sealed class DcomBasicConfigurationModelsTests
{
    [Theory]
    [InlineData(DcomAuthenticationLevelChoice.None, 1)]
    [InlineData(DcomAuthenticationLevelChoice.Connect, 2)]
    [InlineData(DcomAuthenticationLevelChoice.Call, 3)]
    [InlineData(DcomAuthenticationLevelChoice.Packet, 4)]
    [InlineData(DcomAuthenticationLevelChoice.PacketIntegrity, 5)]
    [InlineData(DcomAuthenticationLevelChoice.PacketPrivacy, 6)]
    public void Explicit_choice_maps_to_registry_value(
        DcomAuthenticationLevelChoice choice,
        int expected)
    {
        Assert.Equal(expected, choice.ToRegistryValue());
    }

    [Fact]
    public void Keep_current_has_no_registry_value()
    {
        Assert.Null(DcomAuthenticationLevelChoice.KeepCurrent.ToRegistryValue());
    }

    [Theory]
    [InlineData(null, "Windows 系统默认（连接）")]
    [InlineData(1, "无")]
    [InlineData(5, "数据包完整性")]
    [InlineData(99, "无效值 (99)")]
    public void Registry_value_has_stable_display_text(int? value, string expected)
    {
        Assert.Equal(expected, DcomAuthenticationLevels.RegistryValueText(value));
    }
}
