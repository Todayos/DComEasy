using DComEasy.Core.Localization;
using static DComEasy.Core.Common.BackendText;
using System.ComponentModel;
using System.ServiceProcess;
using DComEasy.Core.Common;
using DComEasy.Core.Environment;
using DComEasy.Core.OpcCoreComponents;
using Microsoft.Win32;

namespace DComEasy.Windows.Inspection;

internal sealed record OpcEnumConfiguration(
    bool ClassRegistered,
    bool InterfaceRegistered,
    string? LocalServerPath,
    bool ServiceExists,
    bool ServiceRunning,
    bool ServiceDisabled);

internal interface IOpcEnumConfigurationReader
{
    OpcEnumConfiguration Read();
}

internal sealed class WindowsOpcEnumConfigurationReader : IOpcEnumConfigurationReader
{
    private const string OpcServerListClsid = "{13486D51-4821-11D2-A494-3CB306C10000}";
    private const string OpcServerList2Iid = "{9DD0B56C-AD9E-43EE-8305-487F3188BF7A}";
    internal static string ServerListLocalServerSubKey =>
        $@"CLSID\{OpcServerListClsid}\LocalServer32";

    public OpcEnumConfiguration Read()
    {
        if (!OperatingSystem.IsWindows())
            throw TextException<PlatformNotSupportedException>(B("Platform.OpcEnum"));

        using var classes = RegistryKey.OpenBaseKey(RegistryHive.ClassesRoot, RegistryView.Registry32);
        var localServerPath = Convert.ToString(classes
            .OpenSubKey(ServerListLocalServerSubKey)?
            .GetValue(null));
        var proxyClsid = Convert.ToString(classes
            .OpenSubKey($@"Interface\{OpcServerList2Iid}\ProxyStubClsid32")?
            .GetValue(null));

        var serviceExists = false;
        var serviceRunning = false;
        var serviceDisabled = false;
        try
        {
            using var service = new ServiceController("OpcEnum");
            _ = service.Status;
            serviceExists = true;
            serviceRunning = service.Status == ServiceControllerStatus.Running;
            serviceDisabled = service.StartType == ServiceStartMode.Disabled;
        }
        catch (Exception exception) when (exception is InvalidOperationException or Win32Exception)
        {
            // ServiceController reports a missing or unreadable service through these exceptions.
        }

        return new OpcEnumConfiguration(
            ClassRegistered: !string.IsNullOrWhiteSpace(localServerPath),
            InterfaceRegistered: !string.IsNullOrWhiteSpace(proxyClsid),
            LocalServerPath: localServerPath,
            ServiceExists: serviceExists,
            ServiceRunning: serviceRunning,
            ServiceDisabled: serviceDisabled);
    }
}

internal sealed class OpcEnumInspectionSection : IInspectionSection
{
    private readonly Func<CancellationToken, Task<OperationResult<OpcCoreComponentsStatus>>> _check;

    internal OpcEnumInspectionSection(IOpcCoreComponentsService service)
    {
        _check = service.CheckAsync;
    }

    internal OpcEnumInspectionSection(IOpcEnumConfigurationReader reader)
    {
        _check = _ =>
        {
            var configuration = reader.Read();
            var action = configuration.ClassRegistered
                         && configuration.InterfaceRegistered
                         && configuration.ServiceExists
                         && !configuration.ServiceDisabled
                ? OpcCoreComponentsAction.None
                : OpcCoreComponentsAction.Install;
            var status = new OpcCoreComponentsStatus(
                null,
                null,
                configuration.ClassRegistered,
                configuration.InterfaceRegistered,
                configuration.LocalServerPath,
                configuration.ServiceExists,
                configuration.ServiceRunning,
                configuration.ServiceDisabled,
                action);
            return Task.FromResult(OperationResult<OpcCoreComponentsStatus>.Success(status));
        };
    }

    public string Name => "OPCEnum";

    public async Task<IReadOnlyList<InspectionItem>> InspectAsync(
        string? opcUserName,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var checkedStatus = await _check(cancellationToken).ConfigureAwait(false);
        if (!checkedStatus.IsSuccess)
        {
            return
            [
                new InspectionItem(
                    "OPCEnum",
                    B("Opc.Check"),
                    B("State.CheckFailed"),
                    InspectionStatus.Failed,
                    B("Display.GroupFailure", B("Display.RuntimeFailure"), checkedStatus.Error!.Stage,
                        checkedStatus.Error.Code, checkedStatus.Error))
                {
                    RequiredValueText = B("Opc.Requirement")
                }
            ];
        }

        var configuration = checkedStatus.Value!;
        var registrationReady = configuration.OpcEnumClassRegistered
                                && configuration.ServerListProxyRegistered;
        var serviceReady = configuration.ServiceReady;
        var versionReady = configuration.InstalledVersion is not null
                           && configuration.InstalledVersion >= new Version(3, 1, 4, 132);

        IReadOnlyList<InspectionItem> items =
        [
            new InspectionItem(
                "OPCEnum",
                B("Opc.Version"),
                (object?)configuration.InstalledVersion?.ToString() ?? B("Opc.NotDetected"),
                versionReady ? InspectionStatus.Passed : InspectionStatus.Failed,
                versionReady ? B("Opc.VersionReady")
                    : B(configuration.InstalledVersion is null ? "Opc.InstallAdvice" : "Opc.UpdateAdvice"))
            {
                RequiredValueText = B("Opc.VersionRequirement")
            },
            new InspectionItem(
                "OPCEnum",
                B("Opc.Registration"),
                RegistrationValue(configuration),
                registrationReady ? InspectionStatus.Passed : InspectionStatus.Failed,
                registrationReady
                    ? B("Opc.RegistrationReady")
                    : B("Opc.RegisterAdvice"))
            {
                RequiredValueText = B("Opc.RegistrationRequirement")
            },
            new InspectionItem(
                "OPCEnum",
                B("Opc.Service"),
                ServiceValue(configuration),
                !serviceReady ? InspectionStatus.Failed
                    : configuration.ServiceRunning ? InspectionStatus.Passed : InspectionStatus.Warning,
                serviceReady
                    ? configuration.ServiceRunning
                        ? B("Opc.ServiceRunning")
                        : B("Opc.StartRecommended")
                    : B(configuration.ServiceExists ? "Opc.ServiceEnableAdvice" : "Opc.ServiceInstallAdvice"))
            {
                RequiredValueText = B("Opc.ServiceRequirement")
            }
        ];
        return items;
    }

    private static object RegistrationValue(OpcCoreComponentsStatus configuration)
    {
        if (!configuration.OpcEnumClassRegistered) return B("Opc.ClassMissing");
        if (!configuration.ServerListProxyRegistered) return B("Opc.ProxyMissing");
        return (object?)configuration.OpcEnumPath ?? B("State.Registered");
    }

    private static object ServiceValue(OpcCoreComponentsStatus configuration)
    {
        if (!configuration.ServiceExists) return B("State.ServiceMissing");
        if (configuration.ServiceDisabled) return B("State.ServiceDisabled");
        return configuration.ServiceRunning ? B("State.Running") : B("State.InstalledStopped");
    }
}
