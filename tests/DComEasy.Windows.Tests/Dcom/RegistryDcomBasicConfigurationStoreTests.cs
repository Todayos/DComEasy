using DComEasy.Core.Common;
using DComEasy.Core.Dcom;
using DComEasy.Core.Environment;
using DComEasy.Windows.Dcom;

namespace DComEasy.Windows.Tests.Dcom;

public sealed class RegistryDcomBasicConfigurationStoreTests
{
    [Fact]
    public async Task Preview_keeps_registry_values_and_protocol_codes_while_rendering_both_languages()
    {
        var registry = new FakeRegistry(2, ["ncacn_ip_tcp"]);
        var sut = new RegistryDcomBasicConfigurationStore(registry, new NullLogger());
        var result = await sut.PreviewAsync(new(DcomAuthenticationLevelChoice.None, ["ncacn_np"]), default);
        Assert.True(result.IsSuccess);
        var localizer = new DComEasy.Core.Localization.TextLocalizer();
        var english = System.Globalization.CultureInfo.GetCultureInfo("en-US");
        var chinese = System.Globalization.CultureInfo.GetCultureInfo("zh-CN");
        var authentication = result.Value![0];
        Assert.Equal("Connect", localizer.Render(authentication.CurrentValueText!, english));
        Assert.Equal("None", localizer.Render(authentication.RequestedValueText!, english));
        Assert.Equal("无", localizer.Render(authentication.RequestedValueText!, chinese));
        Assert.Equal("ncacn_np", localizer.Render(result.Value[1].RequestedValueText!, english));
        Assert.Equal(2, registry.AuthenticationLevel);
        Assert.Equal(0, registry.AuthenticationWriteCount);
        Assert.Equal(0, registry.ProtocolWriteCount);
    }

    [Fact]
    public async Task Selected_protocols_replace_existing_protocols_and_preserve_order()
    {
        var registry = new FakeRegistry(2, ["ncacn_ip_tcp", "ncacn_np"]);
        var sut = new RegistryDcomBasicConfigurationStore(registry, new NullLogger());

        var result = await sut.ApplyAsync(
            new DcomBasicConfigurationRequest(
                DcomAuthenticationLevelChoice.KeepCurrent,
                ["ncacn_http", "ncadg_ip_udp"]),
            default);

        Assert.True(result.IsSuccess);
        Assert.Equal(["ncacn_http", "ncadg_ip_udp"], registry.Protocols);
        Assert.Equal(1, registry.ProtocolWriteCount);
    }

    [Fact]
    public async Task Empty_protocol_selection_is_rejected_without_writing()
    {
        var registry = new FakeRegistry(2, ["ncacn_ip_tcp"]);
        var sut = new RegistryDcomBasicConfigurationStore(registry, new NullLogger());

        var result = await sut.ApplyAsync(
            new DcomBasicConfigurationRequest(DcomAuthenticationLevelChoice.KeepCurrent, []),
            default);

        Assert.False(result.IsSuccess);
        Assert.Equal("protocol-required", result.Error!.Code);
        Assert.Equal(0, registry.ProtocolWriteCount);
    }

    [Fact]
    public async Task Preview_rejects_empty_protocol_selection()
    {
        var registry = new FakeRegistry(2, ["ncacn_ip_tcp"]);
        var sut = new RegistryDcomBasicConfigurationStore(registry, new NullLogger());

        var result = await sut.PreviewAsync(
            new DcomBasicConfigurationRequest(DcomAuthenticationLevelChoice.KeepCurrent, []),
            default);

        Assert.False(result.IsSuccess);
        Assert.Equal("protocol-required", result.Error!.Code);
    }

    [Fact]
    public async Task Keep_current_does_not_write_authentication_level()
    {
        var registry = new FakeRegistry(2, ["ncacn_ip_tcp"]);
        var sut = new RegistryDcomBasicConfigurationStore(registry, new NullLogger());

        var result = await sut.ApplyAsync(
            new DcomBasicConfigurationRequest(DcomAuthenticationLevelChoice.KeepCurrent),
            default);

        Assert.True(result.IsSuccess);
        Assert.Equal(0, registry.AuthenticationWriteCount);
        Assert.Equal(0, registry.ProtocolWriteCount);
    }

    [Fact]
    public async Task Explicit_none_writes_one_and_reads_it_back()
    {
        var registry = new FakeRegistry(2, ["ncacn_ip_tcp"]);
        var sut = new RegistryDcomBasicConfigurationStore(registry, new NullLogger());

        var result = await sut.ApplyAsync(
            new DcomBasicConfigurationRequest(DcomAuthenticationLevelChoice.None),
            default);

        Assert.True(result.IsSuccess);
        Assert.Equal(1, registry.AuthenticationLevel);
        Assert.Equal(1, registry.AuthenticationWriteCount);
    }

    [Fact]
    public async Task Preview_reports_only_actual_changes()
    {
        var registry = new FakeRegistry(2, ["ncacn_http"]);
        var sut = new RegistryDcomBasicConfigurationStore(registry, new NullLogger());

        var result = await sut.PreviewAsync(
            new DcomBasicConfigurationRequest(
                DcomAuthenticationLevelChoice.Connect,
                ["ncacn_http", "ncacn_ip_tcp"]),
            default);

        Assert.True(result.IsSuccess);
        var change = Assert.Single(result.Value!);
        Assert.Equal("默认协议", change.Target);
    }

    [Fact]
    public async Task Restore_reinstates_absent_authentication_and_empty_protocol_list()
    {
        var registry = new FakeRegistry(null, []);
        var sut = new RegistryDcomBasicConfigurationStore(registry, new NullLogger());
        var before = (await sut.ReadAsync(default)).Value!;

        Assert.True((await sut.ApplyAsync(new(
            DcomAuthenticationLevelChoice.Packet,
            ["ncacn_ip_tcp"]), default)).IsSuccess);
        var restored = await sut.RestoreAsync(before, default);

        Assert.True(restored.IsSuccess);
        Assert.Null(registry.AuthenticationLevel);
        Assert.Empty(registry.Protocols);
    }

    private sealed class FakeRegistry(
        int? authenticationLevel,
        IReadOnlyList<string> protocols) : IDcomBasicRegistryAccessor
    {
        public int? AuthenticationLevel { get; private set; } = authenticationLevel;
        public IReadOnlyList<string> Protocols { get; private set; } = protocols;
        public int AuthenticationWriteCount { get; private set; }
        public int ProtocolWriteCount { get; private set; }

        public DcomBasicConfigurationSnapshot Read() => new(
            AuthenticationLevel,
            AuthenticationLevel is null or >= 1 and <= 6,
            Protocols);

        public void WriteAuthenticationLevel(int value)
        {
            AuthenticationWriteCount++;
            AuthenticationLevel = value;
        }

        public void DeleteAuthenticationLevel() => AuthenticationLevel = null;

        public void WriteProtocols(IReadOnlyList<string> protocols)
        {
            ProtocolWriteCount++;
            Protocols = protocols.ToArray();
        }
    }

    private sealed class NullLogger : IAuditLogger
    {
        public Task WriteAsync(
            string eventName,
            IReadOnlyDictionary<string, object?> fields,
            CancellationToken cancellationToken) => Task.CompletedTask;
    }
}
