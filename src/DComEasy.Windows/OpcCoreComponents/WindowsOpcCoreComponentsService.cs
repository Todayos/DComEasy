using static DComEasy.Core.Common.BackendText;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using Microsoft.Win32;
using DComEasy.Core.Common;
using DComEasy.Core.Environment;
using DComEasy.Core.OpcCoreComponents;
using DComEasy.Windows.Inspection;
using DComEasy.Windows.Interop;

namespace DComEasy.Windows.OpcCoreComponents;

internal sealed record OpcCoreComponentsRawState(
    Version? InstalledVersion,
    string? ProductCode,
    bool OpcEnumClassRegistered,
    bool ServerListProxyRegistered,
    string? OpcEnumPath,
    bool ServiceExists,
    bool ServiceRunning,
    bool ServiceDisabled);

internal sealed record OpcCoreComponentsInstalledProduct(
    Version Version,
    string ProductCode);

internal interface IOpcCoreComponentsStateReader
{
    OpcCoreComponentsRawState Read();
}

internal interface IOpcInstallerPayloadVerifier
{
    OperationResult<bool> Verify(string path, OpcCoreComponentsPayload payload);
}

internal sealed class WindowsOpcCoreComponentsStateReader : IOpcCoreComponentsStateReader
{
    private const string UninstallPath = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall";
    private readonly IOpcEnumConfigurationReader _opcEnum;

    internal WindowsOpcCoreComponentsStateReader()
        : this(new WindowsOpcEnumConfigurationReader())
    {
    }

    internal WindowsOpcCoreComponentsStateReader(IOpcEnumConfigurationReader opcEnum)
    {
        _opcEnum = opcEnum;
    }

    public OpcCoreComponentsRawState Read()
    {
        if (!OperatingSystem.IsWindows())
            throw TextException<PlatformNotSupportedException>(B("Platform.OpcCheck"));

        var opcEnum = _opcEnum.Read();
        var product = ReadProducts()
            .OrderByDescending(item => item.Version)
            .FirstOrDefault();
        return new OpcCoreComponentsRawState(
            product?.Version,
            product?.ProductCode,
            opcEnum.ClassRegistered,
            opcEnum.InterfaceRegistered,
            opcEnum.LocalServerPath,
            opcEnum.ServiceExists,
            opcEnum.ServiceRunning,
            opcEnum.ServiceDisabled);
    }

    private static IEnumerable<OpcCoreComponentsInstalledProduct> ReadProducts()
    {
        var views = global::System.Environment.Is64BitOperatingSystem
            ? new[] { RegistryView.Registry64, RegistryView.Registry32 }
            : new[] { RegistryView.Registry32 };
        foreach (var view in views)
        {
            using var machine = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, view);
            using var uninstall = machine.OpenSubKey(UninstallPath);
            if (uninstall is null) continue;
            foreach (var productCode in uninstall.GetSubKeyNames())
            {
                using var product = uninstall.OpenSubKey(productCode);
                var displayName = Convert.ToString(product?.GetValue("DisplayName"));
                if (displayName?.StartsWith(
                        "OPC Core Components Redistributable",
                        StringComparison.OrdinalIgnoreCase) != true)
                {
                    continue;
                }

                if (Version.TryParse(Convert.ToString(product?.GetValue("DisplayVersion")), out var version))
                    yield return new OpcCoreComponentsInstalledProduct(version, productCode);
            }
        }
    }
}

internal sealed class OpcInstallerPayloadVerifier : IOpcInstallerPayloadVerifier
{
    public OperationResult<bool> Verify(string path, OpcCoreComponentsPayload payload)
    {
        if (!OperatingSystem.IsWindows())
            return Failure("platform", B("Platform.PayloadCheck"));
        if (!File.Exists(path))
            return Failure("missing-payload", B("Opc.PayloadMissing", path));

        using var stream = File.OpenRead(path);
        var actualHash = Convert.ToHexString(SHA256.HashData(stream));
        if (!actualHash.Equals(payload.Sha256, StringComparison.OrdinalIgnoreCase))
            return Failure("hash-mismatch", B("Opc.HashMismatch", Path.GetFileName(path)));
        if (!WinTrustNative.VerifyEmbeddedSignature(path))
            return Failure("signature-invalid", B("Opc.SignatureInvalid", Path.GetFileName(path)));

        return OperationResult<bool>.Success(true);
    }

    private static OperationResult<bool> Failure(string code, object message) =>
        OperationResult<bool>.Failure(new OperationError(
            "opc-core-components", code, message, ErrorConfidence.Confirmed,
            B("Opc.Repackage")));
}

public sealed class WindowsOpcCoreComponentsService : IOpcCoreComponentsService
{
    private readonly Architecture _architecture;
    private readonly string _baseDirectory;
    private readonly IOpcCoreComponentsStateReader _reader;
    private readonly IOpcInstallerPayloadVerifier _verifier;
    private readonly IMsiProcessRunner _runner;
    private readonly IAuditLogger _logger;
    private readonly IOpcEnumServiceStarter _starter;

    public WindowsOpcCoreComponentsService(IAuditLogger logger, string? baseDirectory = null)
        : this(
            RuntimeInformation.OSArchitecture,
            baseDirectory ?? AppContext.BaseDirectory,
            new WindowsOpcCoreComponentsStateReader(),
            new OpcInstallerPayloadVerifier(),
            new MsiProcessRunner(),
            logger,
            new OpcEnumServiceStarter())
    {
    }

    internal WindowsOpcCoreComponentsService(
        Architecture architecture,
        string baseDirectory,
        IOpcCoreComponentsStateReader reader,
        IOpcInstallerPayloadVerifier verifier,
        IMsiProcessRunner runner,
        IAuditLogger logger,
        IOpcEnumServiceStarter starter)
    {
        _architecture = architecture;
        _baseDirectory = baseDirectory;
        _reader = reader;
        _verifier = verifier;
        _runner = runner;
        _logger = logger;
        _starter = starter;
    }

    public Task<OperationResult<OpcCoreComponentsStatus>> CheckAsync(
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        try
        {
            return Task.FromResult(OperationResult<OpcCoreComponentsStatus>.Success(ToStatus(_reader.Read())));
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            return Task.FromResult(OperationResult<OpcCoreComponentsStatus>.Failure(new OperationError(
                "opc-core-components", "check-failed",
                B("Opc.CheckFailed", FromException(exception)),
                ErrorConfidence.Confirmed)));
        }
    }

    public async Task<OperationResult<OpcCoreComponentsInstallResult>> InstallOrRepairAsync(
        CancellationToken cancellationToken, bool serviceOnly = false)
    {
        var checkedStatus = await CheckAsync(cancellationToken).ConfigureAwait(false);
        if (!checkedStatus.IsSuccess)
            return OperationResult<OpcCoreComponentsInstallResult>.Failure(checkedStatus.Error!);

        var before = checkedStatus.Value!;
        if (before.RequiredAction == OpcCoreComponentsAction.None)
            return await EnsureServiceRunningAsync(new(before, false, false, null), cancellationToken).ConfigureAwait(false);
        if (serviceOnly)
            return OperationResult<OpcCoreComponentsInstallResult>.Failure(new OperationError(
                "configuration.plan", "stale", B("Configuration.Stale"), ErrorConfidence.Confirmed));

        string? payloadPath = null;
        if (before.RequiredAction is OpcCoreComponentsAction.Install or OpcCoreComponentsAction.Upgrade)
        {
            var payload = OpcCoreComponentsManifest.ForArchitecture(_architecture);
            payloadPath = Path.Combine(_baseDirectory, payload.FileName);
            var verified = _verifier.Verify(payloadPath, payload);
            if (!verified.IsSuccess)
                return OperationResult<OpcCoreComponentsInstallResult>.Failure(verified.Error!);
        }
        else if (string.IsNullOrWhiteSpace(before.ProductCode))
        {
            return OperationResult<OpcCoreComponentsInstallResult>.Failure(new OperationError(
                "opc-core-components", "product-code-missing",
                B("Opc.ProductCodeMissing"),
                ErrorConfidence.Confirmed,
                B("Opc.Reinstall")));
        }

        MsiExecutionOutcome outcome;
        try
        {
            outcome = await _runner.RunAsync(
                before.RequiredAction,
                payloadPath,
                before.ProductCode,
                cancellationToken).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            return OperationResult<OpcCoreComponentsInstallResult>.Failure(new OperationError(
                "opc-core-components", "installer-start-failed",
                B("Opc.LaunchFailed", FromException(exception)),
                ErrorConfidence.Confirmed));
        }

        _ = await _logger.TryWriteAsync(
            "opc-core-components.installer-completed",
            new Dictionary<string, object?>
            {
                ["action"] = before.RequiredAction.ToString(),
                ["exitCode"] = outcome.ExitCode,
                ["success"] = outcome.Success,
                ["restartRequired"] = outcome.RestartRequired,
                ["logPath"] = outcome.LogPath
            },
            CancellationToken.None).ConfigureAwait(false);
        if (!outcome.Success)
        {
            return OperationResult<OpcCoreComponentsInstallResult>.Failure(new OperationError(
                "opc-core-components", outcome.ExitCode.ToString(),
                outcome.ErrorText ?? (object?)outcome.ErrorMessage ?? B("Opc.InstallFailed"),
                ErrorConfidence.Confirmed,
                B("Opc.InstallerLog", outcome.LogPath)));
        }

        var afterCheck = await CheckAsync(cancellationToken).ConfigureAwait(false);
        if (!afterCheck.IsSuccess)
        {
            if (!outcome.RestartRequired)
                return OperationResult<OpcCoreComponentsInstallResult>.Failure(afterCheck.Error!);

            return OperationResult<OpcCoreComponentsInstallResult>.Success(new(
                before, true, true, outcome.LogPath)
            {
                WarningText = B("Opc.RestartCheckFailed", afterCheck.Error!)
            });
        }
        if (!afterCheck.Value!.IsReady && !outcome.RestartRequired)
        {
            return OperationResult<OpcCoreComponentsInstallResult>.Failure(new OperationError(
                "opc-core-components", "verification-failed",
                B("Opc.PostCheckFailed"),
                ErrorConfidence.Confirmed,
                B("Opc.InstallerLog", outcome.LogPath)));
        }

        return await EnsureServiceRunningAsync(new(
            afterCheck.Value, true, outcome.RestartRequired, outcome.LogPath), cancellationToken).ConfigureAwait(false);
    }

    private async Task<OperationResult<OpcCoreComponentsInstallResult>> EnsureServiceRunningAsync(
        OpcCoreComponentsInstallResult result, CancellationToken cancellationToken)
    {
        if (result.RestartRequired)
            return OperationResult<OpcCoreComponentsInstallResult>.Success(result with { WarningText = B("Opc.StartAfterRestart") });
        if (result.Status.ServiceRunning)
            return OperationResult<OpcCoreComponentsInstallResult>.Success(result);
        var started = await _starter.EnsureRunningAsync(cancellationToken).ConfigureAwait(false);
        _ = await _logger.TryWriteAsync("opcenum.start", new Dictionary<string, object?>
        {
            ["success"] = started.IsSuccess,
            ["code"] = started.Error?.Code,
            ["message"] = started.Error is null ? null : DComEasy.Core.Localization.UiText.Render(started.Error.MessageText, started.Error.Message)
        }, CancellationToken.None).ConfigureAwait(false);
        if (!started.IsSuccess) return OperationResult<OpcCoreComponentsInstallResult>.Failure(started.Error!);
        var verified = await CheckAsync(cancellationToken).ConfigureAwait(false);
        if (!verified.IsSuccess) return OperationResult<OpcCoreComponentsInstallResult>.Failure(verified.Error!);
        if (!verified.Value!.IsReady || !verified.Value.ServiceRunning)
            return OperationResult<OpcCoreComponentsInstallResult>.Failure(new("opcenum.start", "verification-failed",
                B("Opc.StartNotRunning"), ErrorConfidence.Confirmed, B("Opc.StartHint")));
        return OperationResult<OpcCoreComponentsInstallResult>.Success(result with
        {
            Status = verified.Value,
            Changed = result.Changed || started.Value,
            ServiceStarted = true
        });
    }

    private static OpcCoreComponentsStatus ToStatus(OpcCoreComponentsRawState state)
    {
        var serviceReady = state.ServiceExists && !state.ServiceDisabled;
        return new OpcCoreComponentsStatus(
            state.InstalledVersion,
            state.ProductCode,
            state.OpcEnumClassRegistered,
            state.ServerListProxyRegistered,
            state.OpcEnumPath,
            state.ServiceExists,
            state.ServiceRunning,
            state.ServiceDisabled,
            OpcCoreComponentsDecision.Decide(
                state.InstalledVersion,
                state.OpcEnumClassRegistered,
                state.ServerListProxyRegistered,
                serviceReady));
    }
}
