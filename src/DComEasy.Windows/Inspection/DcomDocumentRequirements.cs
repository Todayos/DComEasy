using DComEasy.Core.Localization;
using static DComEasy.Core.Common.BackendText;
using System.Security.AccessControl;
using System.Security.Principal;
using DComEasy.Core.Common;
using DComEasy.Core.Dcom;
using DComEasy.Core.Environment;

namespace DComEasy.Windows.Inspection;

internal sealed record DcomAclEntry(string Sid, bool Allow, int AccessMask);

internal static class DcomDocumentRequirements
{
    private const string EveryoneSid = "S-1-1-0";
    private static readonly IReadOnlyList<(string Name, string Sid)> RequiredPrincipals =
    [
        ("Administrators", "S-1-5-32-544"),
        ("SYSTEM", "S-1-5-18"),
        ("Everyone", EveryoneSid),
        ("ANONYMOUS LOGON", "S-1-5-7"),
        ("INTERACTIVE", "S-1-5-4"),
        ("NETWORK", "S-1-5-2")
    ];

    internal static InspectionItem AuthenticationLevel(int? registryValue)
    {
        return new InspectionItem(
            "DCOM",
            B("Dcom.Authentication"),
            DcomAuthenticationLevels.RegistryValueMessage(registryValue),
            InspectionStatus.Information,
            B("Dcom.AuthenticationDetail"))
        {
            RequiredValueText = B("Dcom.AuthenticationRequirement")
        };
    }

    internal static InspectionItem Protocols(IReadOnlyCollection<string> protocols)
    {
        ArgumentNullException.ThrowIfNull(protocols);
        var normalized = protocols
            .Where(protocol => !string.IsNullOrWhiteSpace(protocol))
            .Select(protocol => protocol.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
        var configured = normalized.Length > 0;
        return new InspectionItem(
            "DCOM",
            B("Dcom.Protocols"),
            normalized.Length == 0 ? B("State.NotConfigured") : string.Join(", ", normalized),
            configured ? InspectionStatus.Passed : InspectionStatus.Failed,
            configured
                ? B("Dcom.ProtocolsReady")
                : B("Dcom.ProtocolsRequired"))
        {
            RequiredValueText = B("Dcom.ProtocolRequirement")
        };
    }

    internal static InspectionItem Acl(
        string name,
        byte[]? descriptorBytes,
        DcomRights requiredRights)
    {
        RawAcl? acl = null;
        object? descriptorError = null;
        if (descriptorBytes is null)
        {
            descriptorError = B("Dcom.RegistryMissing");
        }
        else
        {
            try
            {
                acl = new RawSecurityDescriptor(descriptorBytes, 0).DiscretionaryAcl;
                if (acl is null) descriptorError = B("Dcom.NoDacl");
            }
            catch (ArgumentException exception)
            {
                descriptorError = B("Dcom.InvalidDescriptor", FromException(exception));
            }
        }

        var entries = acl is null
            ? []
            : acl.Cast<GenericAce>()
                .OfType<CommonAce>()
                .Select(ace => new DcomAclEntry(
                    ace.SecurityIdentifier.Value,
                    ace.AceQualifier == AceQualifier.AccessAllowed,
                    ace.AccessMask))
                .ToArray();
        return Acl(name, entries, requiredRights, descriptorError);
    }

    internal static InspectionItem Acl(
        string name,
        IReadOnlyCollection<DcomAclEntry> entries,
        DcomRights requiredRights) =>
        Acl(name, entries, requiredRights, descriptorError: null);

    private static InspectionItem Acl(
        string name,
        IReadOnlyCollection<DcomAclEntry> entries,
        DcomRights requiredRights,
        object? descriptorError)
    {
        ArgumentNullException.ThrowIfNull(entries);
        var requiredMask = (int)(requiredRights | DcomRights.Execute);
        var missing = new List<string>();

        foreach (var principal in RequiredPrincipals)
        {
            var allowMask = 0;
            var denyMask = 0;
            foreach (var entry in entries)
            {
                if (entry.Allow && entry.Sid == principal.Sid)
                {
                    allowMask |= entry.AccessMask;
                }
                else if (!entry.Allow
                         && (entry.Sid == principal.Sid || entry.Sid == EveryoneSid))
                {
                    denyMask |= entry.AccessMask;
                }
            }

            if ((allowMask & requiredMask) != requiredMask
                || (denyMask & requiredMask) != 0)
            {
                missing.Add(principal.Name);
            }
        }

        var configuredCount = RequiredPrincipals.Count - missing.Count;
        var configured = missing.Count == 0 && descriptorError is null;
        var accessRights = (requiredRights & (DcomRights.ActivateLocal | DcomRights.ActivateRemote)) == 0
            ? B("Dcom.AccessRights")
            : B("Dcom.LaunchRights");
        var detail = configured
            ? B("Dcom.MeetsRequirements")
            : JoinText("；", new object?[]
            {
                descriptorError,
                missing.Count == 0 ? null : B("Dcom.MissingRights", string.Join("、", missing))
            }.Where(part => part is not null));

        return new InspectionItem(
            B("Category.Permissions"),
            name,
            B("Dcom.ConfiguredCount", configuredCount, RequiredPrincipals.Count),
            configured ? InspectionStatus.Passed : InspectionStatus.Failed,
            detail)
        {
            RequiredValueText = B("Dcom.AclRequirement", RequiredPrincipals.Count, accessRights)
        };
    }

    internal static IReadOnlyList<DcomPermissionState> PermissionMatrix(
        byte[]? accessDescriptor,
        byte[]? launchDescriptor,
        SidValue? opcSid) =>
        PermissionMatrix(
            Entries(accessDescriptor),
            Entries(launchDescriptor),
            opcSid);

    internal static IReadOnlyList<DcomRolePermissionState> RolePermissionMatrix(
        byte[]? accessRestriction,
        byte[]? accessDefault,
        byte[]? launchRestriction,
        byte[]? launchDefault) =>
        RolePermissionMatrix(
            accessRestriction,
            accessDefault,
            launchRestriction,
            launchDefault,
            accessDefaultIsExplicit: accessDefault is not null,
            launchDefaultIsExplicit: launchDefault is not null);

    internal static IReadOnlyList<DcomRolePermissionState> RolePermissionMatrix(
        byte[]? accessRestriction,
        byte[]? accessDefault,
        byte[]? launchRestriction,
        byte[]? launchDefault,
        bool accessDefaultIsExplicit,
        bool launchDefaultIsExplicit) =>
        RolePermissionMatrix(
            Entries(accessRestriction),
            Entries(accessDefault),
            Entries(launchRestriction),
            Entries(launchDefault),
            accessDefaultIsExplicit,
            launchDefaultIsExplicit);

    internal static IReadOnlyList<DcomRolePermissionState> RolePermissionMatrix(
        IReadOnlyCollection<DcomAclEntry> accessRestriction,
        IReadOnlyCollection<DcomAclEntry> accessDefault,
        IReadOnlyCollection<DcomAclEntry> launchRestriction,
        IReadOnlyCollection<DcomAclEntry> launchDefault)
        => RolePermissionMatrix(
            accessRestriction,
            accessDefault,
            launchRestriction,
            launchDefault,
            accessDefaultIsExplicit: true,
            launchDefaultIsExplicit: true);

    internal static IReadOnlyList<DcomRolePermissionState> RolePermissionMatrix(
        IReadOnlyCollection<DcomAclEntry> accessRestriction,
        IReadOnlyCollection<DcomAclEntry> accessDefault,
        IReadOnlyCollection<DcomAclEntry> launchRestriction,
        IReadOnlyCollection<DcomAclEntry> launchDefault,
        bool accessDefaultIsExplicit,
        bool launchDefaultIsExplicit = true) =>
        BuildRolePermissionMatrix(
            accessRestriction,
            accessDefault,
            launchRestriction,
            launchDefault,
            accessDefaultIsExplicit,
            launchDefaultIsExplicit,
            RequiredPrincipals);

    internal static IReadOnlyList<DcomRolePermissionState> ConfigurationPermissionMatrix(
        byte[]? accessRestriction,
        byte[]? accessDefault,
        byte[]? launchRestriction,
        byte[]? launchDefault,
        bool accessDefaultIsExplicit,
        bool launchDefaultIsExplicit) =>
        ConfigurationPermissionMatrix(
            Entries(accessRestriction),
            Entries(accessDefault),
            Entries(launchRestriction),
            Entries(launchDefault),
            accessDefaultIsExplicit,
            launchDefaultIsExplicit);

    internal static IReadOnlyList<DcomRolePermissionState> ConfigurationPermissionMatrix(
        IReadOnlyCollection<DcomAclEntry> accessRestriction,
        IReadOnlyCollection<DcomAclEntry> accessDefault,
        IReadOnlyCollection<DcomAclEntry> launchRestriction,
        IReadOnlyCollection<DcomAclEntry> launchDefault,
        bool accessDefaultIsExplicit,
        bool launchDefaultIsExplicit) =>
        BuildRolePermissionMatrix(
            accessRestriction,
            accessDefault,
            launchRestriction,
            launchDefault,
            accessDefaultIsExplicit,
            launchDefaultIsExplicit,
            RequiredPrincipals);

    internal static IReadOnlyList<DcomRolePermissionState> ConfiguredRolePermissionMatrix(
        IReadOnlyCollection<DcomAclEntry> systemDefaultAccessRestriction,
        IReadOnlyCollection<DcomAclEntry> systemDefaultAccessDefault,
        IReadOnlyCollection<DcomAclEntry> systemDefaultLaunchRestriction,
        IReadOnlyCollection<DcomAclEntry> systemDefaultLaunchDefault,
        IReadOnlyCollection<DcomAclEntry>? configuredAccessRestriction,
        IReadOnlyCollection<DcomAclEntry>? configuredAccessDefault,
        IReadOnlyCollection<DcomAclEntry>? configuredLaunchRestriction,
        IReadOnlyCollection<DcomAclEntry>? configuredLaunchDefault)
    {
        const DcomRights requiredAccess = DcomRights.ExecuteLocal | DcomRights.ExecuteRemote;
        const DcomRights requiredLaunch = DcomRights.ExecuteLocal | DcomRights.ExecuteRemote |
                                          DcomRights.ActivateLocal | DcomRights.ActivateRemote;

        var result = new List<DcomRolePermissionState>(RequiredPrincipals.Count * 4);
        AddRows(DcomPermissionArea.Access, DcomPermissionScope.Restriction,
            systemDefaultAccessRestriction, configuredAccessRestriction, requiredAccess);
        AddRows(DcomPermissionArea.Access, DcomPermissionScope.Default,
            systemDefaultAccessDefault, configuredAccessDefault, requiredAccess);
        AddRows(DcomPermissionArea.LaunchAndActivation, DcomPermissionScope.Restriction,
            systemDefaultLaunchRestriction, configuredLaunchRestriction, requiredLaunch);
        AddRows(DcomPermissionArea.LaunchAndActivation, DcomPermissionScope.Default,
            systemDefaultLaunchDefault, configuredLaunchDefault, requiredLaunch);
        return result;

        void AddRows(
            DcomPermissionArea area,
            DcomPermissionScope scope,
            IReadOnlyCollection<DcomAclEntry> systemDefaultEntries,
            IReadOnlyCollection<DcomAclEntry>? configuredEntries,
            DcomRights requiredRights)
        {
            foreach (var principal in RequiredPrincipals)
            {
                // CoGetSystemSecurityPermissions supplies system defaults, not a readback
                // of configured permissions. Only use those defaults when no ACL is saved.
                var entries = configuredEntries ?? systemDefaultEntries;
                var rights = EffectiveRights(entries, principal.Sid, requiredRights);
                var configuredRights = configuredEntries is null
                    ? DcomRights.None
                    : rights;
                var isPresent = entries.Any(entry => entry.Sid == principal.Sid);

                var state = !HasRequiredRights(rights, requiredRights)
                    ? DcomPermissionApplicationState.NotConfigured
                    : configuredEntries is null
                        ? DcomPermissionApplicationState.WindowsDefault
                        : DcomPermissionApplicationState.Configured;
                var origin = !isPresent ? DcomPermissionOrigin.Absent
                    : configuredEntries is null ? DcomPermissionOrigin.WindowsDefault
                    : DcomPermissionOrigin.Explicit;

                result.Add(new DcomRolePermissionState(
                    area,
                    scope,
                    principal.Name,
                    SidValue.Parse(principal.Sid),
                    origin,
                    rights,
                    requiredRights,
                    configuredRights,
                    state));
            }
        }
    }

    internal static IReadOnlyList<DcomRolePermissionState> ConfiguredRolePermissionMatrixFromDescriptors(
        byte[]? systemDefaultAccessRestriction,
        byte[]? systemDefaultAccessDefault,
        byte[]? systemDefaultLaunchRestriction,
        byte[]? systemDefaultLaunchDefault,
        byte[]? configuredAccessRestriction,
        byte[]? configuredAccessDefault,
        byte[]? configuredLaunchRestriction,
        byte[]? configuredLaunchDefault) =>
        ConfiguredRolePermissionMatrix(
            Entries(systemDefaultAccessRestriction),
            Entries(systemDefaultAccessDefault),
            Entries(systemDefaultLaunchRestriction),
            Entries(systemDefaultLaunchDefault),
            configuredAccessRestriction is null ? null : Entries(configuredAccessRestriction),
            configuredAccessDefault is null ? null : Entries(configuredAccessDefault),
            configuredLaunchRestriction is null ? null : Entries(configuredLaunchRestriction),
            configuredLaunchDefault is null ? null : Entries(configuredLaunchDefault));

    private static IReadOnlyList<DcomRolePermissionState> BuildRolePermissionMatrix(
        IReadOnlyCollection<DcomAclEntry> accessRestriction,
        IReadOnlyCollection<DcomAclEntry> accessDefault,
        IReadOnlyCollection<DcomAclEntry> launchRestriction,
        IReadOnlyCollection<DcomAclEntry> launchDefault,
        bool accessDefaultIsExplicit,
        bool launchDefaultIsExplicit,
        IReadOnlyList<(string Name, string Sid)> principals)
    {
        const DcomRights requiredAccess = DcomRights.ExecuteLocal | DcomRights.ExecuteRemote;
        const DcomRights requiredLaunch = DcomRights.ExecuteLocal | DcomRights.ExecuteRemote |
                                          DcomRights.ActivateLocal | DcomRights.ActivateRemote;

        var result = new List<DcomRolePermissionState>(principals.Count * 4);
        AddRows(DcomPermissionArea.Access, DcomPermissionScope.Restriction,
            accessRestriction, requiredAccess, usesWindowsDefault: false);
        AddRows(DcomPermissionArea.Access, DcomPermissionScope.Default,
            accessDefault, requiredAccess, usesWindowsDefault: !accessDefaultIsExplicit);
        AddRows(DcomPermissionArea.LaunchAndActivation, DcomPermissionScope.Restriction,
            launchRestriction, requiredLaunch, usesWindowsDefault: false);
        AddRows(DcomPermissionArea.LaunchAndActivation, DcomPermissionScope.Default,
            launchDefault, requiredLaunch, usesWindowsDefault: !launchDefaultIsExplicit);
        return result;

        void AddRows(
            DcomPermissionArea area,
            DcomPermissionScope scope,
            IReadOnlyCollection<DcomAclEntry> entries,
            DcomRights requiredRights,
            bool usesWindowsDefault)
        {
            foreach (var principal in principals)
            {
                var isPresent = entries.Any(entry => entry.Sid == principal.Sid);
                result.Add(new DcomRolePermissionState(
                    area,
                    scope,
                    principal.Name,
                    SidValue.Parse(principal.Sid),
                    !isPresent
                        ? DcomPermissionOrigin.Absent
                        : usesWindowsDefault
                            ? DcomPermissionOrigin.WindowsDefault
                            : DcomPermissionOrigin.Explicit,
                    EffectiveRights(entries, principal.Sid, requiredRights),
                    requiredRights,
                    EffectiveRights(entries, principal.Sid, requiredRights),
                    !isPresent || !HasRequiredRights(
                        EffectiveRights(entries, principal.Sid, requiredRights), requiredRights)
                        ? DcomPermissionApplicationState.NotConfigured
                        : usesWindowsDefault
                            ? DcomPermissionApplicationState.WindowsDefault
                            : DcomPermissionApplicationState.Configured));
            }
        }
    }

    private static bool HasRequiredRights(DcomRights rights, DcomRights requiredRights) =>
        (rights & requiredRights) == requiredRights;

    internal static IReadOnlyList<DcomPermissionState> PermissionMatrix(
        IReadOnlyCollection<DcomAclEntry> accessEntries,
        IReadOnlyCollection<DcomAclEntry> launchEntries,
        SidValue? opcSid)
    {
        ArgumentNullException.ThrowIfNull(accessEntries);
        ArgumentNullException.ThrowIfNull(launchEntries);
        var principals = RequiredPrincipals
            .Select(principal => (Key: principal.Sid, Sid: SidValue.Parse(principal.Sid)))
            .ToList();
        if (opcSid is not null)
        {
            principals.Insert(0, ("{OPC_USER}", opcSid.Value));
        }

        return principals.Select(principal => new DcomPermissionState(
            principal.Key,
            principal.Sid,
            EffectiveRights(
                accessEntries,
                principal.Sid.Value,
                DcomRights.ExecuteLocal | DcomRights.ExecuteRemote),
            EffectiveRights(
                launchEntries,
                principal.Sid.Value,
                DcomRights.ExecuteLocal | DcomRights.ExecuteRemote |
                DcomRights.ActivateLocal | DcomRights.ActivateRemote))).ToArray();
    }

    private static DcomRights EffectiveRights(
        IReadOnlyCollection<DcomAclEntry> entries,
        string principalSid,
        DcomRights legacyExpandedRights = DcomRights.None)
    {
        var allowMask = entries
            .Where(entry => entry.Allow && entry.Sid == principalSid)
            .Aggregate(0, (mask, entry) => mask | NormalizeLegacyMask(entry.AccessMask, legacyExpandedRights));
        var denyMask = entries
            .Where(entry => !entry.Allow
                            && (entry.Sid == principalSid || entry.Sid == EveryoneSid))
            .Aggregate(0, (mask, entry) => mask | NormalizeLegacyMask(entry.AccessMask, legacyExpandedRights));
        return (DcomRights)(allowMask & ~denyMask);
    }

    private static int NormalizeLegacyMask(int accessMask, DcomRights expandedRights)
    {
        const DcomRights specificRights = DcomRights.ExecuteLocal | DcomRights.ExecuteRemote |
                                          DcomRights.ActivateLocal | DcomRights.ActivateRemote;
        var rights = (DcomRights)accessMask;
        if (rights.HasFlag(DcomRights.Execute) && (rights & specificRights) == DcomRights.None)
        {
            rights |= expandedRights;
        }

        return (int)rights;
    }

    private static IReadOnlyList<DcomAclEntry> Entries(byte[]? descriptorBytes)
    {
        if (descriptorBytes is null) return [];
        var acl = new RawSecurityDescriptor(descriptorBytes, 0).DiscretionaryAcl;
        if (acl is null) return [];
        return acl.Cast<GenericAce>()
            .OfType<CommonAce>()
            .Select(ace => new DcomAclEntry(
                ace.SecurityIdentifier.Value,
                ace.AceQualifier == AceQualifier.AccessAllowed,
                ace.AccessMask))
            .ToArray();
    }

    private static string AuthenticationLevelText(int? value) =>
        DcomAuthenticationLevels.RegistryValueText(value);
}
