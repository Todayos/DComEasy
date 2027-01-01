using DComEasy.Windows.Dcom;
using Microsoft.Win32;

namespace DComEasy.Windows.Tests.Dcom;

public sealed class WindowsDcomBasicRegistryAccessorTests
{
    [WindowsFact]
    public void Snapshot_reads_configured_protocols_from_rpc_named_value_and_available_client_protocols()
    {
        using var registry = new TestRegistry();
        using var root = registry.OpenRoot();
        using var rpc = root.CreateSubKey(@"SOFTWARE\Microsoft\Rpc");
        rpc.SetValue("DCOM Protocols", new[] { "ncacn_ip_tcp", "ncacn_http" }, RegistryValueKind.MultiString);
        using var legacy = rpc.CreateSubKey("DCOM Protocols");
        legacy.SetValue("1", "ncadg_ip_udp", RegistryValueKind.String);
        using var client = rpc.CreateSubKey("ClientProtocols");
        client.SetValue("ncacn_np", "rpcrt4.dll", RegistryValueKind.String);
        var accessor = new WindowsDcomBasicRegistryAccessor(registry.OpenRoot);

        var snapshot = accessor.Read();

        Assert.Equal(["ncacn_ip_tcp", "ncacn_http"], snapshot.Protocols);
        Assert.Equal(["ncacn_ip_tcp", "ncacn_http", "ncacn_np"], snapshot.AvailableProtocols);
    }

    [WindowsTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void Write_updates_rpc_multi_string_and_preserves_unrelated_values_and_legacy_subkey(bool empty)
    {
        using var registry = new TestRegistry();
        using var root = registry.OpenRoot();
        using var rpc = root.CreateSubKey(@"SOFTWARE\Microsoft\Rpc");
        rpc.SetValue("DCOM Protocols", new[] { "ncacn_ip_tcp" }, RegistryValueKind.MultiString);
        rpc.SetValue("OtherValue", "keep", RegistryValueKind.String);
        using var legacy = rpc.CreateSubKey("DCOM Protocols");
        legacy.SetValue("1", "ncadg_ip_udp", RegistryValueKind.String);
        var accessor = new WindowsDcomBasicRegistryAccessor(registry.OpenRoot);

        accessor.WriteProtocols(empty ? [] : ["ncacn_http", "ncacn_np", "ncacn_http"]);

        Assert.Equal(RegistryValueKind.MultiString, rpc.GetValueKind("DCOM Protocols"));
        Assert.Equal(empty ? [] : new[] { "ncacn_http", "ncacn_np" },
            Assert.IsType<string[]>(rpc.GetValue("DCOM Protocols")));
        Assert.Equal("keep", rpc.GetValue("OtherValue"));
        Assert.Equal("ncadg_ip_udp", legacy.GetValue("1"));
        Assert.Equal(["1"], legacy.GetValueNames());
    }

    [WindowsFact]
    public void Configured_protocols_come_only_from_the_named_multi_string_value()
    {
        using var registry = new TestRegistry();
        using var rpc = registry.OpenRoot();
        rpc.SetValue("DCOM Protocols", new[] { "ncacn_ip_tcp", "ncacn_http" }, RegistryValueKind.MultiString);
        rpc.SetValue("ncacn_np", "unrelated", RegistryValueKind.String);

        Assert.Equal(["ncacn_ip_tcp", "ncacn_http"],
            WindowsDcomBasicRegistryAccessor.ReadProtocols(rpc));
    }
}

internal sealed class TestRegistry : IDisposable
{
    private readonly string _path = @"Software\DComEasy.Tests\Protocols-" + Guid.NewGuid().ToString("N");

    public TestRegistry()
    {
        using var key = Registry.CurrentUser.CreateSubKey(_path);
    }

    public RegistryKey OpenRoot() => Registry.CurrentUser.OpenSubKey(_path, writable: true)!;

    public void Dispose() => Registry.CurrentUser.DeleteSubKeyTree(_path, throwOnMissingSubKey: false);
}
