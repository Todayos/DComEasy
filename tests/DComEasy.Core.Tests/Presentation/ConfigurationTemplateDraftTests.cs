using DComEasy.App;
using DComEasy.Core.Configuration;
using DComEasy.Core.Dcom;

namespace DComEasy.Core.Tests.Presentation;

public sealed class ConfigurationTemplateDraftTests
{
    [Fact]
    public void Environment_repair_uses_tcp_when_protocols_have_not_been_loaded()
    {
        var protocols = ConfigurationTemplateDraftMapper.ResolveRequestedProtocols(
            includeEnvironmentRepairs: true,
            selectionChanged: false,
            selectedProtocols: []);

        Assert.Equal(["ncacn_ip_tcp"], protocols);
    }

    [Fact]
    public void Explicitly_clearing_all_loaded_protocols_remains_invalid()
    {
        var protocols = ConfigurationTemplateDraftMapper.ResolveRequestedProtocols(
            includeEnvironmentRepairs: true,
            selectionChanged: true,
            selectedProtocols: []);

        Assert.Empty(protocols!);
    }

    [Fact]
    public void Draft_capture_keeps_all_24_absolute_rows_including_values_equal_to_source_baseline()
    {
        var permissions = DcomPermissionGridLayout.Rows.Select(row =>
            new ConfigurationTemplatePermission(
                row.PrincipalKey,
                DcomPermissionGridLayout.AclKind(row.Area, row.Scope),
                row.PrincipalName == "Everyone"
                    ? DcomRights.ExecuteRemote
                    : DcomRights.None)).ToArray();

        var template = ConfigurationTemplateDraftMapper.Create(
            "opc-field",
            "Secret-123!",
            DcomAuthenticationLevelChoice.Connect,
            ConfigurationProtocolMode.Replace,
            ["ncacn_ip_tcp"],
            permissions,
            true,
            DateTimeOffset.UnixEpoch,
            "2.0.0");

        Assert.Equal(24, template.Permissions.Count);
        Assert.Contains(template.Permissions, row => row.PrincipalKey == "S-1-1-0"
                                                     && row.Rights == DcomRights.ExecuteRemote);
        Assert.Equal(ConfigurationTemplateSchema.Fingerprint, template.SchemaFingerprint);
    }

    [Fact]
    public void Draft_mapping_rejects_incomplete_permission_matrix()
    {
        var permissions = DcomPermissionGridLayout.Rows.Skip(1).Select(row =>
            new ConfigurationTemplatePermission(
                row.PrincipalKey,
                DcomPermissionGridLayout.AclKind(row.Area, row.Scope),
                DcomRights.None)).ToArray();

        var exception = Assert.Throws<ArgumentException>(() =>
            ConfigurationTemplateDraftMapper.Create(
                "opc-field", "Secret-123!", DcomAuthenticationLevelChoice.KeepCurrent,
                ConfigurationProtocolMode.KeepCurrent, [], permissions, false,
                DateTimeOffset.UnixEpoch, "2.0.0"));

        Assert.Equal("permissions", exception.ParamName);
    }
}
