using DComEasy.Core.Dcom;
using DComEasy.Windows.Dcom;
using DComEasy.Windows.Tests.Dcom;
using Microsoft.Win32;
using DComEasy.Windows.Inspection;

namespace DComEasy.Windows.Tests.Inspection;

public sealed class WindowsDcomDocumentConfigurationReaderTests
{
    [WindowsFact]
    public void Inspection_uses_the_same_named_protocol_value_as_configuration()
    {
        using var registry = new TestRegistry();
        using var root = registry.OpenRoot();
        using var rpc = root.CreateSubKey(@"SOFTWARE\Microsoft\Rpc");
        rpc.SetValue("DCOM Protocols", new[] { "ncacn_http", "ncacn_ip_tcp" }, RegistryValueKind.MultiString);
        using var legacy = rpc.CreateSubKey("DCOM Protocols");
        legacy.SetValue("1", "ncadg_ip_udp", RegistryValueKind.String);
        using var client = rpc.CreateSubKey("ClientProtocols");
        client.SetValue("ncacn_np", "rpcrt4.dll", RegistryValueKind.String);
        var reader = new WindowsDcomDocumentConfigurationReader(
            _ => [], basicRegistry: new WindowsDcomBasicRegistryAccessor(registry.OpenRoot));

        Assert.Equal(["ncacn_http", "ncacn_ip_tcp"], reader.ReadProtocols());
        Assert.Equal(["ncacn_http", "ncacn_ip_tcp", "ncacn_np"], reader.ReadAvailableProtocols());
    }

    [Fact]
    public void Invalid_authentication_registry_value_is_reported_instead_of_throwing()
    {
        var value = WindowsDcomDocumentConfigurationReader.NormalizeAuthenticationLevel("invalid");

        Assert.Equal(int.MinValue, value);
    }

    [Theory]
    [InlineData("DefaultLaunchPermission", DcomAclKind.DefaultLaunchPermission)]
    [InlineData("DefaultAccessPermission", DcomAclKind.DefaultAccessPermission)]
    [InlineData("MachineLaunchRestriction", DcomAclKind.MachineLaunchRestriction)]
    [InlineData("MachineAccessRestriction", DcomAclKind.MachineAccessRestriction)]
    public void Acl_names_map_to_the_corresponding_system_defaults(
        string registryValueName,
        DcomAclKind expectedKind)
    {
        DcomAclKind? requestedKind = null;
        var expected = new byte[] { 1, 2, 3 };
        var reader = new WindowsDcomDocumentConfigurationReader(kind =>
        {
            requestedKind = kind;
            return expected;
        });

        var actual = reader.ReadSystemDefaultAcl(registryValueName);

        Assert.Equal(expectedKind, requestedKind);
        Assert.Same(expected, actual);
    }

    [Fact]
    public void Configured_acl_is_read_independently_from_system_defaults()
    {
        var effective = new byte[] { 1 };
        var configured = new byte[] { 2 };
        var reader = new WindowsDcomDocumentConfigurationReader(
            _ => effective,
            name => name == "DefaultAccessPermission" ? configured : null);

        Assert.Same(effective, reader.ReadSystemDefaultAcl("DefaultAccessPermission"));
        Assert.Same(configured, reader.ReadConfiguredAcl("DefaultAccessPermission"));
        Assert.True(reader.IsAclExplicit("DefaultAccessPermission"));
        Assert.False(reader.IsAclExplicit("DefaultLaunchPermission"));
    }

    [Theory]
    [InlineData("invalid")]
    [InlineData(7)]
    public void Invalid_registry_value_is_not_treated_as_missing_configuration(object value)
    {
        Assert.Throws<InvalidDataException>(() =>
            WindowsDcomDocumentConfigurationReader.ParseConfiguredAcl(value, "DefaultAccessPermission"));
    }

    [Fact]
    public void Only_a_missing_registry_value_allows_default_fallback()
    {
        Assert.Null(WindowsDcomDocumentConfigurationReader.ParseConfiguredAcl(null, "DefaultAccessPermission"));
        byte[] empty = [];
        Assert.Same(empty, WindowsDcomDocumentConfigurationReader.ParseConfiguredAcl(empty, "DefaultAccessPermission"));
    }
}
