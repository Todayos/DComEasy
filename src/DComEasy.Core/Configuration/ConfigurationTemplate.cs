using DComEasy.Core.Dcom;

namespace DComEasy.Core.Configuration;

[Flags]
public enum EnvironmentRepair
{
    None = 0,
    Components = 1,
    StartOpcEnum = 2,
    GbdaAut = 4,
    OpcDaAuto = 8,
    DefaultProtocol = 16,
    All = Components | StartOpcEnum | GbdaAut | OpcDaAuto | DefaultProtocol
}

public enum ConfigurationProtocolMode
{
    KeepCurrent,
    Replace
}

public sealed record ConfigurationTemplateCredential(
    string UserName,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    string? Password = null)
{
    public override string ToString() => nameof(ConfigurationTemplateCredential);
}

public sealed record ConfigurationTemplateBasic(
    DcomAuthenticationLevelChoice AuthenticationLevel,
    ConfigurationProtocolMode ProtocolMode,
    IReadOnlyList<string> Protocols);

public sealed record ConfigurationTemplatePermission(
    string PrincipalKey,
    DcomAclKind Kind,
    DcomRights Rights);

public sealed record ConfigurationTemplate(
    string SchemaFingerprint,
    DateTimeOffset CreatedAtUtc,
    string CreatedByVersion,
    ConfigurationTemplateCredential Credential,
    ConfigurationTemplateBasic BasicConfiguration,
    IReadOnlyList<ConfigurationTemplatePermission> Permissions,
    bool IncludeEnvironmentRepairs)
{
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public EnvironmentRepair? SelectedRepairs { get; init; }
}
