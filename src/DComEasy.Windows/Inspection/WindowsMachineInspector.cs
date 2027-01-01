using DComEasy.Core.Localization;
using static DComEasy.Core.Common.BackendText;
using DComEasy.Core.Common;
using DComEasy.Core.Environment;
using DComEasy.Core.Dlls;
using DComEasy.Core.Dcom;
using DComEasy.Core.OpcCoreComponents;
using DComEasy.Core.Users;

namespace DComEasy.Windows.Inspection;

internal interface IInspectionSection
{
    string Name { get; }
    LocalizedText NameText => LocalizedText.Raw(Name);

    Task<IReadOnlyList<InspectionItem>> InspectAsync(
        string? opcUserName,
        CancellationToken cancellationToken);
}

public sealed class WindowsMachineInspector : IMachineInspector
{
    private readonly IReadOnlyList<IInspectionSection> _sections;
    private Func<string?, CancellationToken, Task<IReadOnlyList<DcomPermissionState>>> _readPermissions =
        static (_, _) => Task.FromResult<IReadOnlyList<DcomPermissionState>>([]);
    private Func<IReadOnlyList<DcomRolePermissionState>> _readRolePermissions = static () => [];
    private Func<IReadOnlyList<DcomProtocolState>> _readProtocols = static () => [];
    private Func<string?, CancellationToken, Task<IReadOnlyList<DcomRolePermissionState>>>
        _readConfigurationPermissions =
            static (_, _) => Task.FromResult<IReadOnlyList<DcomRolePermissionState>>([]);

    internal WindowsMachineInspector(IReadOnlyList<IInspectionSection> sections)
    {
        _sections = sections;
    }

    public WindowsMachineInspector(
        ILocalUserLookup users,
        IOpcDllService dlls)
        : this(
            users,
            dlls,
            new WindowsDcomDocumentConfigurationReader(),
            new WindowsCurrentUserReader(),
            new WindowsOpcEnumConfigurationReader())
    {
        _sections = _sections.Append(new OpcEnumSecurityInspectionSection()).ToArray();
    }

    public WindowsMachineInspector(
        ILocalUserLookup users,
        IOpcDllService dlls,
        IOpcCoreComponentsService coreComponents)
        : this(
            users,
            dlls,
            new WindowsDcomDocumentConfigurationReader(),
            new WindowsCurrentUserReader(),
            coreComponents)
    {
        _sections = _sections.Append(new OpcEnumSecurityInspectionSection()).ToArray();
    }

    internal WindowsMachineInspector(
        ILocalUserLookup users,
        IOpcDllService dlls,
        IDcomDocumentConfigurationReader dcom,
        ICurrentUserReader currentUser,
        IOpcEnumConfigurationReader opcEnum)
        : this(
        [
            new CurrentUserInspectionSection(currentUser),
            new DcomInspectionSection(dcom),
            new OpcEnumInspectionSection(opcEnum),
            new DllInspectionSection(dlls)
        ])
    {
        ConfigureDcomReaders(users, dcom);
    }

    internal WindowsMachineInspector(
        ILocalUserLookup users,
        IOpcDllService dlls,
        IDcomDocumentConfigurationReader dcom,
        ICurrentUserReader currentUser,
        IOpcCoreComponentsService coreComponents)
        : this(
        [
            new CurrentUserInspectionSection(currentUser),
            new DcomInspectionSection(dcom),
            new OpcEnumInspectionSection(coreComponents),
            new DllInspectionSection(dlls)
        ])
    {
        ConfigureDcomReaders(users, dcom);
    }

    private void ConfigureDcomReaders(
        ILocalUserLookup users,
        IDcomDocumentConfigurationReader dcom)
    {
        _readProtocols = () =>
        {
            var configured = dcom.ReadProtocols().ToArray();
            return configured
                .Concat(dcom.ReadAvailableProtocols())
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .Select(protocol => new DcomProtocolState(
                    protocol,
                    DcomProtocols.DisplayName(protocol),
                    configured.Contains(protocol, StringComparer.OrdinalIgnoreCase))
                {
                    DisplayNameText = DcomProtocols.DisplayMessage(protocol)
                })
                .ToArray();
        };
        _readPermissions = async (opcUserName, cancellationToken) =>
        {
            SidValue? opcSid = null;
            if (!string.IsNullOrWhiteSpace(opcUserName))
            {
                var user = await users.LookupAsync(opcUserName.Trim(), cancellationToken)
                    .ConfigureAwait(false);
                if (user.IsSuccess) opcSid = user.Value!.Sid;
            }

            return DcomDocumentRequirements.PermissionMatrix(
                dcom.ReadConfiguredAcl("MachineAccessRestriction") ?? dcom.ReadSystemDefaultAcl("MachineAccessRestriction"),
                dcom.ReadConfiguredAcl("MachineLaunchRestriction") ?? dcom.ReadSystemDefaultAcl("MachineLaunchRestriction"),
                opcSid);
        };
        _readRolePermissions = () =>
        {
            var configuredAccessRestriction = dcom.ReadConfiguredAcl("MachineAccessRestriction");
            var configuredAccessDefault = dcom.ReadConfiguredAcl("DefaultAccessPermission");
            var configuredLaunchRestriction = dcom.ReadConfiguredAcl("MachineLaunchRestriction");
            var configuredLaunchDefault = dcom.ReadConfiguredAcl("DefaultLaunchPermission");
            return DcomDocumentRequirements.ConfiguredRolePermissionMatrixFromDescriptors(
                configuredAccessRestriction is null ? dcom.ReadSystemDefaultAcl("MachineAccessRestriction") : null,
                configuredAccessDefault is null ? dcom.ReadSystemDefaultAcl("DefaultAccessPermission") : null,
                configuredLaunchRestriction is null ? dcom.ReadSystemDefaultAcl("MachineLaunchRestriction") : null,
                configuredLaunchDefault is null ? dcom.ReadSystemDefaultAcl("DefaultLaunchPermission") : null,
                configuredAccessRestriction,
                configuredAccessDefault,
                configuredLaunchRestriction,
                configuredLaunchDefault);
        };
        _readConfigurationPermissions = (_, _) => Task.FromResult(_readRolePermissions());
    }

    public Task<OperationResult<MachineInspectionSnapshot>> InspectAsync(
        string? opcUserName,
        CancellationToken cancellationToken) => InspectAsync(opcUserName, cancellationToken, null);

    public async Task<OperationResult<MachineInspectionSnapshot>> InspectAsync(
        string? opcUserName,
        CancellationToken cancellationToken,
        IProgress<MachineInspectionProgress>? progress)
    {
        var completed = 0;
        var total = _sections.Count + 4;
        void Report(LocalizedText stage)
        {
            cancellationToken.ThrowIfCancellationRequested();
            progress?.Report(new(completed, total, stage));
        }
        var items = new List<InspectionItem>();
        foreach (var section in _sections)
        {
            Report(section.NameText);
            try
            {
                items.AddRange(await section.InspectAsync(opcUserName, cancellationToken)
                    .ConfigureAwait(false));
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception exception)
            {
                items.Add(new InspectionItem(
                    section.NameText,
                    B("Inspection.Section"),
                    B("State.CheckFailed"),
                    InspectionStatus.Failed,
                    B("Error.WithHresult", FromException(exception), $"{unchecked((uint)exception.HResult):X8}")));
            }
            completed++;
        }

        Report(B("Category.Permissions"));
        IReadOnlyList<DcomPermissionState> permissions;
        try
        {
            permissions = await _readPermissions(opcUserName, cancellationToken)
                .ConfigureAwait(false);
        }
        catch (Exception) when (!cancellationToken.IsCancellationRequested)
        {
            permissions = [];
        }

        completed++;
        Report(B("Inspection.RoleMatrix"));
        IReadOnlyList<DcomRolePermissionState> rolePermissions;
        try
        {
            rolePermissions = _readRolePermissions();
        }
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
        {
            rolePermissions = [];
            items.Add(new InspectionItem(
                B("Category.Permissions"),
                B("Inspection.RoleMatrix"),
                B("State.ReadFailed"),
                InspectionStatus.Failed,
                B("Error.WithHresult", FromException(exception), $"{unchecked((uint)exception.HResult):X8}"))
            {
                RequiredValueText = B("Inspection.RoleRequirement")
            });
        }

        completed++;
        Report(B("Category.Permissions"));
        IReadOnlyList<DcomRolePermissionState> configurationPermissions;
        try
        {
            configurationPermissions = await _readConfigurationPermissions(
                    opcUserName,
                    cancellationToken)
                .ConfigureAwait(false);
        }
        catch (Exception) when (!cancellationToken.IsCancellationRequested)
        {
            configurationPermissions = [];
        }

        completed++;
        Report(B("Inspection.AvailableProtocols"));
        IReadOnlyList<DcomProtocolState> protocols;
        try
        {
            protocols = _readProtocols();
        }
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
        {
            protocols = [];
            items.Add(new InspectionItem(
                "DCOM",
                B("Inspection.AvailableProtocols"),
                B("State.ReadFailed"),
                InspectionStatus.Failed,
                B("Error.WithHresult", FromException(exception), $"{unchecked((uint)exception.HResult):X8}"))
            {
                RequiredValueText = B("Inspection.ProtocolReadRequirement")
            });
        }

        completed++;
        Report(B("Inspection.AvailableProtocols"));
        return OperationResult<MachineInspectionSnapshot>.Success(
            new MachineInspectionSnapshot(DateTimeOffset.Now, items)
            {
                DcomPermissions = permissions,
                DcomRolePermissions = rolePermissions,
                DcomConfigurationPermissions = configurationPermissions,
                DcomProtocols = protocols
            });
    }
}
