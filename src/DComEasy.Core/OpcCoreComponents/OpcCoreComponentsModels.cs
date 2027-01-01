using DComEasy.Core.Common;
using DComEasy.Core.Localization;

namespace DComEasy.Core.OpcCoreComponents;

public enum OpcCoreComponentsAction
{
    None,
    Install,
    Upgrade,
    Repair
}

public sealed record OpcCoreComponentsStatus(
    Version? InstalledVersion,
    string? ProductCode,
    bool OpcEnumClassRegistered,
    bool ServerListProxyRegistered,
    string? OpcEnumPath,
    bool ServiceExists,
    bool ServiceRunning,
    bool ServiceDisabled,
    OpcCoreComponentsAction RequiredAction)
{
    public bool ServiceReady => ServiceExists && !ServiceDisabled;

    public bool IsReady =>
        OpcEnumClassRegistered
        && ServerListProxyRegistered
        && ServiceReady
        && RequiredAction == OpcCoreComponentsAction.None;
}

public sealed record OpcCoreComponentsInstallResult(
    OpcCoreComponentsStatus Status,
    bool Changed,
    bool RestartRequired,
    string? InstallerLogPath)
{
    public bool ServiceStarted { get; init; }
    private string? _warning;
    public string? Warning { get => WarningText is null ? _warning : BackendText.Legacy(WarningText); init => _warning = value; }
    public LocalizedText? WarningText { get; init; }
}

public interface IOpcCoreComponentsService
{
    Task<OperationResult<OpcCoreComponentsStatus>> CheckAsync(
        CancellationToken cancellationToken);

    Task<OperationResult<OpcCoreComponentsInstallResult>> InstallOrRepairAsync(
        CancellationToken cancellationToken, bool serviceOnly = false);
}
