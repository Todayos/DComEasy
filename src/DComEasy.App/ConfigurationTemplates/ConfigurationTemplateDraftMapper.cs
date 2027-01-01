using DComEasy.Core.Configuration;
using DComEasy.Core.Dcom;

namespace DComEasy.App;

internal static class ConfigurationTemplateDraftMapper
{
    internal static IReadOnlyList<string>? ResolveRequestedProtocols(
        bool includeEnvironmentRepairs,
        bool selectionChanged,
        IReadOnlyList<string> selectedProtocols)
    {
        ArgumentNullException.ThrowIfNull(selectedProtocols);
        if (!includeEnvironmentRepairs && !selectionChanged) return null;
        if (selectedProtocols.Count > 0) return selectedProtocols.ToArray();
        return selectionChanged
            ? []
            : [DcomProtocols.ConnectionOrientedTcpIp];
    }

    internal static ConfigurationTemplate Create(
        string userName,
        string? password,
        DcomAuthenticationLevelChoice authenticationLevel,
        ConfigurationProtocolMode protocolMode,
        IReadOnlyList<string> protocols,
        IReadOnlyList<ConfigurationTemplatePermission> permissions,
        bool includeEnvironmentRepairs,
        DateTimeOffset createdAtUtc,
        string createdByVersion)
    {
        ArgumentNullException.ThrowIfNull(protocols);
        ArgumentNullException.ThrowIfNull(permissions);
        var template = new ConfigurationTemplate(
            ConfigurationTemplateSchema.Fingerprint,
            createdAtUtc.ToUniversalTime(),
            createdByVersion,
            new ConfigurationTemplateCredential(userName, password),
            new ConfigurationTemplateBasic(
                authenticationLevel,
                protocolMode,
                protocols.ToArray()),
            permissions.ToArray(),
            includeEnvironmentRepairs);
        var validation = ConfigurationTemplateSchema.Validate(template);
        if (validation.IsSuccess) return template;

        var parameter = validation.Error?.Code switch
        {
            "credential-invalid" => nameof(userName),
            "protocol-required" or "protocol-invalid" => nameof(protocols),
            "schema-mismatch" when permissions.Count != 24 => nameof(permissions),
            _ => nameof(permissions)
        };
        throw new ArgumentException(validation.Error?.Message, parameter);
    }
}
