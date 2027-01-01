using DComEasy.Core.Dcom;
using DComEasy.Core.Environment;

namespace DComEasy.App;

internal sealed record DcomPermissionGridRowDefinition(
    DcomPermissionArea Area,
    DcomPermissionScope Scope,
    string PrincipalName,
    string PrincipalKey);

internal static class DcomPermissionGridLayout
{
    private static readonly IReadOnlyList<(string Name, string Key)> Principals =
    [
        ("Administrators", "S-1-5-32-544"),
        ("SYSTEM", "S-1-5-18"),
        ("Everyone", "S-1-1-0"),
        ("ANONYMOUS LOGON", "S-1-5-7"),
        ("INTERACTIVE", "S-1-5-4"),
        ("NETWORK", "S-1-5-2")
    ];

    internal static IReadOnlyList<DcomPermissionGridRowDefinition> Rows { get; } =
        CreateRows();

    internal static DcomAclKind AclKind(
        DcomPermissionArea area,
        DcomPermissionScope scope) => (area, scope) switch
    {
        (DcomPermissionArea.Access, DcomPermissionScope.Restriction) =>
            DcomAclKind.MachineAccessRestriction,
        (DcomPermissionArea.Access, DcomPermissionScope.Default) =>
            DcomAclKind.DefaultAccessPermission,
        (DcomPermissionArea.LaunchAndActivation, DcomPermissionScope.Restriction) =>
            DcomAclKind.MachineLaunchRestriction,
        (DcomPermissionArea.LaunchAndActivation, DcomPermissionScope.Default) =>
            DcomAclKind.DefaultLaunchPermission,
        _ => throw new ArgumentOutOfRangeException(nameof(area))
    };

    internal static IReadOnlyList<string> ApplicableColumns(DcomPermissionArea area) =>
        area switch
        {
            DcomPermissionArea.Access => ["LocalAccess", "RemoteAccess"],
            DcomPermissionArea.LaunchAndActivation =>
            ["LocalLaunch", "RemoteLaunch", "LocalActivation", "RemoteActivation"],
            _ => throw new ArgumentOutOfRangeException(nameof(area), area, null)
        };

    internal static bool BulkSelectionTarget(IEnumerable<bool> editableValues)
    {
        ArgumentNullException.ThrowIfNull(editableValues);
        var values = editableValues.ToArray();
        return values.Length > 0 && values.Any(value => !value);
    }

    private static IReadOnlyList<DcomPermissionGridRowDefinition> CreateRows()
    {
        var rows = new List<DcomPermissionGridRowDefinition>(Principals.Count * 4);
        foreach (var (area, scope) in new[]
                 {
                     (DcomPermissionArea.Access, DcomPermissionScope.Restriction),
                     (DcomPermissionArea.Access, DcomPermissionScope.Default),
                     (DcomPermissionArea.LaunchAndActivation, DcomPermissionScope.Restriction),
                     (DcomPermissionArea.LaunchAndActivation, DcomPermissionScope.Default)
                 })
        {
            rows.AddRange(Principals.Select(principal =>
                new DcomPermissionGridRowDefinition(
                    area,
                    scope,
                    principal.Name,
                    principal.Key)));
        }

        return rows;
    }
}
