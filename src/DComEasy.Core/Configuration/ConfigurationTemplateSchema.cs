using System.Security.Cryptography;
using System.Text;
using DComEasy.Core.Common;
using DComEasy.Core.Dcom;

namespace DComEasy.Core.Configuration;

public static class ConfigurationTemplateSchema
{
    public static readonly IReadOnlyList<string> SupportedPrincipalKeys =
    [
        "S-1-5-32-544",
        "S-1-5-18",
        "S-1-1-0",
        "S-1-5-7",
        "S-1-5-4",
        "S-1-5-2"
    ];

    public static readonly IReadOnlyList<string> SupportedProtocols =
    [
        "ncacn_ip_tcp",
        "ncacn_http",
        "ncacn_np",
        "ncadg_ip_udp",
        "ncacn_spx",
        "ncadg_ipx"
    ];

    public static string Fingerprint { get; } = Convert.ToHexString(
        SHA256.HashData(Encoding.UTF8.GetBytes(BuildSchemaDescription())));

    public static OperationResult<bool> Validate(ConfigurationTemplate? template)
    {
        if (template is null || !string.Equals(template.SchemaFingerprint, Fingerprint,
                StringComparison.Ordinal))
        {
            return Failure("schema-mismatch", "配置项与当前客户端不一致。");
        }

        if (template.Credential is null
            || !HasLength(template.Credential.UserName, 1, 256)
            || (template.Credential.Password is { } password && !HasLength(password, 1, 256)))
        {
            return Failure("credential-invalid", "用户名或密码不符合配置模板要求。");
        }

        if (!HasLength(template.CreatedByVersion, 1, 64)
            || template.CreatedAtUtc.Offset != TimeSpan.Zero
            || template.BasicConfiguration is null
            || (template.SelectedRepairs is { } repairs && ((repairs & ~EnvironmentRepair.All) != 0
                || template.IncludeEnvironmentRepairs != (repairs != EnvironmentRepair.None)))
            || !Enum.IsDefined(template.BasicConfiguration.AuthenticationLevel)
            || !Enum.IsDefined(template.BasicConfiguration.ProtocolMode))
        {
            return Failure("schema-mismatch", "配置项与当前客户端不一致。");
        }

        var protocols = template.BasicConfiguration.Protocols;
        if (protocols is null || protocols.Count > 32)
        {
            return Failure("protocol-invalid", "协议配置无效。");
        }

        if (template.BasicConfiguration.ProtocolMode == ConfigurationProtocolMode.Replace
            && protocols.Count == 0)
        {
            return Failure("protocol-required", "替换协议时至少需要选择一个协议。");
        }

        if (!ProtocolsAreValid(protocols))
        {
            return Failure("protocol-invalid", "协议配置无效。");
        }

        if (!PermissionsAreValid(template.Permissions))
        {
            return Failure("schema-mismatch", "权限矩阵与当前客户端不一致。");
        }

        return OperationResult<bool>.Success(true);
    }

    private static bool ProtocolsAreValid(IReadOnlyList<string> protocols)
    {
        if (protocols.Any(protocol => !HasLength(protocol, 1, 64)
                                      || !SupportedProtocols.Contains(
                                          protocol,
                                          StringComparer.Ordinal)))
        {
            return false;
        }

        var normalized = DcomProtocols.Normalize(protocols);
        return normalized.Count == protocols.Count
               && normalized.SequenceEqual(protocols, StringComparer.Ordinal);
    }

    private static bool PermissionsAreValid(
        IReadOnlyList<ConfigurationTemplatePermission>? permissions)
    {
        if (permissions is null || permissions.Count != SupportedPrincipalKeys.Count * 4)
        {
            return false;
        }

        var expected = SupportedPrincipalKeys
            .SelectMany(principal => Enum.GetValues<DcomAclKind>()
                .Select(kind => (Principal: principal, Kind: kind)))
            .ToHashSet();
        var actual = new HashSet<(string Principal, DcomAclKind Kind)>();

        foreach (var permission in permissions)
        {
            if (permission is null
                || !Enum.IsDefined(permission.Kind)
                || !expected.Contains((permission.PrincipalKey, permission.Kind))
                || !actual.Add((permission.PrincipalKey, permission.Kind))
                || !RightsAreValid(permission.Kind, permission.Rights))
            {
                return false;
            }
        }

        return actual.SetEquals(expected);
    }

    private static bool RightsAreValid(DcomAclKind kind, DcomRights rights)
    {
        const DcomRights access = DcomRights.Execute
                                  | DcomRights.ExecuteLocal
                                  | DcomRights.ExecuteRemote;
        const DcomRights launch = access
                                  | DcomRights.ActivateLocal
                                  | DcomRights.ActivateRemote;
        var allowed = kind is DcomAclKind.MachineAccessRestriction
            or DcomAclKind.DefaultAccessPermission
            ? access
            : launch;
        return (rights & ~allowed) == 0;
    }

    private static bool HasLength(string? value, int minimum, int maximum) =>
        value is not null && value.Length >= minimum && value.Length <= maximum;

    private static OperationResult<bool> Failure(string code, string message) =>
        OperationResult<bool>.Failure(new OperationError(
            "configuration-template",
            code,
            message,
            ErrorConfidence.Confirmed));

    private static string BuildSchemaDescription()
    {
        var authenticationLevels = string.Join(',', Enum.GetNames<DcomAuthenticationLevelChoice>());
        var protocolModes = string.Join(',', Enum.GetNames<ConfigurationProtocolMode>());
        var aclKinds = string.Join(',', Enum.GetNames<DcomAclKind>());
        var principals = string.Join(',', SupportedPrincipalKeys);
        var protocols = string.Join(',', SupportedProtocols);
        return string.Join('\n',
            "schemaFingerprint:string",
            "createdAtUtc:datetime-offset-utc",
            "createdByVersion:string:1..64",
            "credential.userName:string:1..256",
            "credential.password:optional:string:1..256",
            $"basicConfiguration.authenticationLevel:enum:{authenticationLevels}",
            $"basicConfiguration.protocolMode:enum:{protocolModes}",
            $"basicConfiguration.protocols:array:0..32:item-string:1..64:allowed:{protocols}",
            $"permissions:matrix:principals:{principals}:kinds:{aclKinds}",
            $"permissions.accessRights:flags:{(int)(DcomRights.Execute | DcomRights.ExecuteLocal | DcomRights.ExecuteRemote)}",
            $"permissions.launchRights:flags:{(int)(DcomRights.Execute | DcomRights.ExecuteLocal | DcomRights.ExecuteRemote | DcomRights.ActivateLocal | DcomRights.ActivateRemote)}",
            "includeEnvironmentRepairs:boolean");
    }
}
