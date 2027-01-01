using DComEasy.Core.Configuration;
using DComEasy.Core.Dcom;

namespace DComEasy.Core.Tests.Configuration;

internal static class ConfigurationTemplateTestData
{
    public static ConfigurationTemplate Valid(
        string userName = "opcuser",
        string password = "Secret-123!") =>
        new(
            ConfigurationTemplateSchema.Fingerprint,
            new DateTimeOffset(2026, 9, 24, 8, 0, 0, TimeSpan.Zero),
            "1.2.3",
            new ConfigurationTemplateCredential(userName, password),
            new ConfigurationTemplateBasic(
                DcomAuthenticationLevelChoice.KeepCurrent,
                ConfigurationProtocolMode.KeepCurrent,
                []),
            ConfigurationTemplateSchema.SupportedPrincipalKeys
                .SelectMany(principal => Enum.GetValues<DcomAclKind>()
                    .Select(kind => new ConfigurationTemplatePermission(
                        principal,
                        kind,
                        DcomRights.None)))
                .ToArray(),
            IncludeEnvironmentRepairs: true);
}
