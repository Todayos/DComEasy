using DComEasy.Core.Configuration;
using DComEasy.Windows.Connections;
using DComEasy.Windows.Dcom;
using DComEasy.Windows.Dlls;
using DComEasy.Windows.Environment;
using DComEasy.Windows.Logging;
using DComEasy.Windows.Inspection;
using DComEasy.Windows.OpcCoreComponents;
using DComEasy.Windows.Storage;
using DComEasy.Windows.Users;
using DComEasy.Windows.Monitoring;
using DComEasy.App.Monitoring;

namespace DComEasy.App;

internal static class CompositionRoot
{
    internal static MainForm CreateMainForm()
    {
        var logger = new JsonLineAuditLogger();
        var backups = new FileBackupStore();
        var environment = new WindowsEnvironmentScanner();
        var users = new WindowsLocalUserService(logger);
        var dcom = new RegistryDcomPermissionStore(backups, logger);
        var basicDcom = new RegistryDcomBasicConfigurationStore(logger);
        var dlls = new WindowsOpcDllService(backups, logger);
        var coreComponents = new WindowsOpcCoreComponentsService(logger);
        var coordinator = new ConfigurationCoordinator(
            environment,
            users,
            dcom,
            dlls,
            logger,
            basicDcom,
            coreComponents);
        var probe = new WindowsProbeProcessLauncher(logger);
        var discovery = new WindowsOpcServerDiscoveryLauncher(logger);
        var inspector = new WindowsMachineInspector(users, dlls, coreComponents);
        var credentialStore = new WindowsCredentialStore();
        var monitoring = new MonitoringApplicationServices(new WindowsMonitoringProcessLauncher());
        return new MainForm(coordinator, probe, inspector, credentialStore, new WindowsRestartRequirementStore(),
            networkTools: new DComEasy.Windows.Network.WindowsNetworkToolsService(),
            readBasicConfiguration: basicDcom.Read, discoveryLauncher: discovery,
            templatePackageService: new ConfigurationTemplatePackageService(),
            templateFileStore: new ConfigurationTemplateFileStore(), monitoringServices: monitoring,
            userDeletion: users);
    }
}
