using DComEasy.Windows.Inspection;

namespace DComEasy.Windows.Tests.Inspection;

public sealed class DcomInspectionSectionTests
{
    [Fact]
    public async Task Section_returns_only_general_dcom_properties()
    {
        var section = new DcomInspectionSection(new FixedReader());

        var items = await section.InspectAsync("opcuser", default);

        Assert.Collection(
            items,
            item => Assert.Equal("默认身份验证级别", item.Name),
            item => Assert.Equal("默认协议", item.Name));
        Assert.All(items, item => Assert.NotEmpty(item.RequiredValue));
    }

    [Fact]
    public void Any_configured_default_protocol_satisfies_the_requirement()
    {
        var item = DcomDocumentRequirements.Protocols(["ncacn_np"]);

        Assert.Equal(DComEasy.Core.Environment.InspectionStatus.Passed, item.Status);
        Assert.Contains("至少配置一个", item.RequiredValue);
    }

    [Fact]
    public void Missing_default_protocol_fails_the_requirement()
    {
        var item = DcomDocumentRequirements.Protocols([]);

        Assert.Equal(DComEasy.Core.Environment.InspectionStatus.Failed, item.Status);
    }

    private sealed class FixedReader : IDcomDocumentConfigurationReader
    {
        public int? ReadAuthenticationLevel() => 1;

        public IReadOnlyCollection<string> ReadProtocols() => ["ncacn_ip_tcp"];

        public byte[]? ReadSystemDefaultAcl(string registryValueName) => null;
        public byte[]? ReadConfiguredAcl(string registryValueName) => null;
        public bool IsAclExplicit(string registryValueName) => false;
    }
}
