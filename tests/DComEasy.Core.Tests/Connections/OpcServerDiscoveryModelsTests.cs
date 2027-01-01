using DComEasy.Core.Connections;

namespace DComEasy.Core.Tests.Connections;

public sealed class OpcServerDiscoveryModelsTests
{
    [Fact]
    public void Request_trims_host_and_validates_port()
    {
        var request = new OpcServerDiscoveryRequest("  server  ", 135);
        Assert.Equal("server", request.Host);
        Assert.Equal(135, request.Port);
        Assert.Throws<ArgumentException>(() => new OpcServerDiscoveryRequest(" "));
        Assert.Throws<ArgumentException>(() => new OpcServerDiscoveryRequest("server", 0));
    }

    [Fact]
    public void Descriptor_copies_deduplicates_and_orders_categories()
    {
        var categories = new List<OpcServerRegistrationCategory>
        {
            OpcServerRegistrationCategory.Da30,
            OpcServerRegistrationCategory.Da10,
            OpcServerRegistrationCategory.Da10
        };
        var server = new OpcServerDescriptor("Server", "Vendor.Server.1", null, Guid.NewGuid(), categories);
        categories.Clear();
        Assert.Equal([OpcServerRegistrationCategory.Da10, OpcServerRegistrationCategory.Da30], server.Categories);
    }
}
