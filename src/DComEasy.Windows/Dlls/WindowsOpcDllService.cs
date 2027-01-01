using static DComEasy.Core.Common.BackendText;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using Microsoft.Win32;
using DComEasy.Core.Common;
using DComEasy.Core.Dlls;
using DComEasy.Core.Configuration;
using DComEasy.Core.Environment;

namespace DComEasy.Windows.Dlls;

internal interface IProcessRunner
{
    Task<int> RunAsync(
        string executable,
        IReadOnlyList<string> arguments,
        CancellationToken cancellationToken);
}

internal interface IComActivator
{
    OperationResult<bool> ActivateAndRelease(string progId);
}

internal interface IOpcRegistrationVerifier
{
    bool PointsTo(OpcDllDefinition definition, string expectedPath);
}

public sealed class WindowsOpcDllService : IOpcDllService
{
    private readonly string _baseDirectory;
    private readonly OpcDllPathSet _paths;
    private readonly IReadOnlyList<OpcDllDefinition> _definitions;
    private readonly IBackupStore _backupStore;
    private readonly IAuditLogger _logger;
    private readonly IProcessRunner _processRunner;
    private readonly IOpcRegistrationVerifier _registrationVerifier;
    private readonly IComActivator _comActivator;
    private sealed record RememberedBackup(string TargetPath, string Sha256);

    private readonly ConcurrentDictionary<string, RememberedBackup> _backupTargets =
        new(StringComparer.OrdinalIgnoreCase);

    public WindowsOpcDllService(
        IBackupStore backupStore,
        IAuditLogger logger)
        : this(
            AppContext.BaseDirectory,
            OpcDllPaths.Resolve(
                global::System.Environment.GetFolderPath(
                    global::System.Environment.SpecialFolder.Windows),
                global::System.Environment.Is64BitOperatingSystem),
            OpcDllManifest.Files,
            backupStore,
            logger,
            new ProcessRunner(),
            new OpcRegistrationVerifier(),
            new ComActivator())
    {
    }

    internal WindowsOpcDllService(
        string baseDirectory,
        OpcDllPathSet paths,
        IReadOnlyList<OpcDllDefinition> definitions,
        IBackupStore backupStore,
        IAuditLogger logger,
        IProcessRunner processRunner,
        IOpcRegistrationVerifier registrationVerifier,
        IComActivator comActivator)
    {
        _baseDirectory = baseDirectory;
        _paths = paths;
        _definitions = definitions;
        _backupStore = backupStore;
        _logger = logger;
        _processRunner = processRunner;
        _registrationVerifier = registrationVerifier;
        _comActivator = comActivator;
    }

    public Task<OperationResult<IReadOnlyList<OpcDllStatus>>> CheckAsync(
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var statuses = new List<OpcDllStatus>();
        foreach (var definition in _definitions)
        {
            var status = InspectOne(definition);
            statuses.Add(status.IsSuccess ? status.Value! : new OpcDllStatus(
                definition, Path.Combine(_baseDirectory, definition.FileName),
                Path.Combine(_paths.TargetDirectory, definition.FileName),
                OpcDllState.ReadFailed, RegistryValid: false, ActivationValid: false)
            {
                CheckError = status.Error
            });
        }
        return Task.FromResult(OperationResult<IReadOnlyList<OpcDllStatus>>.Success(statuses));
    }

    private OperationResult<OpcDllStatus> InspectOne(OpcDllDefinition definition)
    {
        try { return OperationResult<OpcDllStatus>.Success(CheckOne(definition)); }
        catch (Exception exception) when (IsFileFailure(exception))
        {
            var file = definition.FileName;
            return OperationResult<OpcDllStatus>.Failure(new OperationError(
                "dll.check", exception.HResult.ToString("X8"),
                B("Display.ReadFailed", OpcDisplay.Interface(file), Path.Combine(_paths.TargetDirectory, file),
                    definition.ProgId, FromException(exception)), ErrorConfidence.Confirmed));
        }
    }

    public async Task<OperationResult<IReadOnlyList<OpcDllStatus>>> InstallAndRegisterAsync(
        IReadOnlySet<string> confirmedReplacementFileNames,
        CancellationToken cancellationToken, IReadOnlySet<string>? selectedFiles = null)
    {
        ArgumentNullException.ThrowIfNull(confirmedReplacementFileNames);
        var statuses = new List<OpcDllStatus>();

        foreach (var definition in _definitions)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (selectedFiles is not null && !selectedFiles.Contains(definition.FileName)) continue;
            var check = InspectOne(definition);
            if (!check.IsSuccess)
                return OperationResult<IReadOnlyList<OpcDllStatus>>.Failure(check.Error!);
            var before = check.Value!;
            if (before.State == OpcDllState.InvalidPayload)
            {
                return OperationResult<IReadOnlyList<OpcDllStatus>>.Failure(
                    new OperationError(
                        "dll.payload",
                        definition.FileName,
                        B("Display.Payload", OpcDisplay.Interface(definition.FileName), before.SourcePath, before.TargetPath, definition.ProgId),
                        ErrorConfidence.Confirmed,
                        B("Dll.Repackage")));
            }

            if (before.State == OpcDllState.NeedsReplacementConfirmation
                && !confirmedReplacementFileNames.Contains(definition.FileName))
            {
                statuses.Add(before);
                continue;
            }

            if (before.State == OpcDllState.Ready)
            {
                statuses.Add(before);
                continue;
            }

            var install = await InstallOneAsync(definition, cancellationToken)
                .ConfigureAwait(false);
            if (!install.IsSuccess)
            {
                return OperationResult<IReadOnlyList<OpcDllStatus>>.Failure(install.Error!);
            }

            statuses.Add(install.Value!);
        }

        return OperationResult<IReadOnlyList<OpcDllStatus>>.Success(statuses);
    }

    public async Task<OperationResult<bool>> RestoreAsync(
        string backupId,
        CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(backupId);
        if (!File.Exists(backupId))
        {
            return OperationResult<bool>.Failure(new OperationError(
                "dll.restore",
                "backup-not-found",
                B("Dll.BackupMissing"),
                ErrorConfidence.Confirmed));
        }

        try
        {
            var metadata = await _backupStore.ReadMetadataAsync(backupId, cancellationToken)
                .ConfigureAwait(false);
            var target = metadata?.TargetPath;
            var expectedHash = metadata?.Sha256;
            if (target is null && _backupTargets.TryGetValue(backupId, out var remembered))
            {
                target = remembered.TargetPath;
                expectedHash = remembered.Sha256;
            }

            if (target is null || !IsAllowedTarget(target))
            {
                return OperationResult<bool>.Failure(new OperationError(
                    "dll.restore",
                    "unsafe-target",
                    B("Dll.BackupTargetInvalid"),
                    ErrorConfidence.Confirmed));
            }

            if (string.IsNullOrWhiteSpace(expectedHash) || !HashEquals(backupId, expectedHash))
            {
                return OperationResult<bool>.Failure(new OperationError(
                    "dll.restore",
                    "hash-mismatch",
                    B("Dll.BackupHashInvalid"),
                    ErrorConfidence.Confirmed));
            }

            // An activated COM server can still be mapped. Replace the directory entry
            // instead of opening the loaded image for writing.
            var temporary = target + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                File.Copy(backupId, temporary);
                if (!HashEquals(temporary, expectedHash))
                    return OperationResult<bool>.Failure(new OperationError(
                        "dll.restore", "hash-mismatch", B("Dll.BackupHashInvalid"), ErrorConfidence.Confirmed));

                cancellationToken.ThrowIfCancellationRequested();
                if (File.Exists(target))
                    File.Replace(temporary, target, null);
                else
                    File.Move(temporary, target);
            }
            finally
            {
                DeleteIfExists(temporary);
            }
            var exitCode = await _processRunner.RunAsync(
                _paths.Regsvr32Path,
                ["/s", target],
                cancellationToken).ConfigureAwait(false);
            return exitCode == 0
                ? OperationResult<bool>.Success(true)
                : OperationResult<bool>.Failure(new OperationError(
                    "dll.restore-register",
                    exitCode.ToString(),
                    B("Display.RestoreRegister", OpcDisplay.Interface(Path.GetFileName(target)), target),
                    ErrorConfidence.Confirmed));
        }
        catch (Exception exception) when (IsFileFailure(exception))
        {
            if (exception.HResult is unchecked((int)0x80070020) or unchecked((int)0x80070021))
                return OperationResult<bool>.Failure(new OperationError(
                    "dll.restore", exception.HResult.ToString("X8"), B("Dll.RestoreBusy"),
                    ErrorConfidence.Confirmed, B("Dll.CloseAndRetry")));
            return Failure<bool>("dll.restore", exception);
        }
    }

    private OpcDllStatus CheckOne(OpcDllDefinition definition)
    {
        ValidateFileName(definition.FileName);
        var source = Path.Combine(
            _baseDirectory,
            definition.FileName);
        var target = Path.Combine(_paths.TargetDirectory, definition.FileName);
        if (!IsValidPayload(source, definition.Sha256))
        {
            return new OpcDllStatus(
                definition,
                source,
                target,
                OpcDllState.InvalidPayload,
                RegistryValid: false,
                ActivationValid: false);
        }

        if (!File.Exists(target))
        {
            return new OpcDllStatus(
                definition,
                source,
                target,
                OpcDllState.Missing,
                RegistryValid: false,
                ActivationValid: false);
        }

        if (!HashEquals(target, definition.Sha256))
        {
            return new OpcDllStatus(
                definition,
                source,
                target,
                OpcDllState.NeedsReplacementConfirmation,
                RegistryValid: false,
                ActivationValid: false);
        }

        var registryValid = _registrationVerifier.PointsTo(definition, target);
        var activation = registryValid
            ? _comActivator.ActivateAndRelease(definition.ProgId)
            : null;
        var activationValid = activation?.IsSuccess == true && activation.Value == true;
        return new OpcDllStatus(
            definition,
            source,
            target,
            registryValid && activationValid
                ? OpcDllState.Ready
                : OpcDllState.RegistrationFailed,
            registryValid,
            activationValid) { CheckError = activation?.Error };
    }

    private async Task<OperationResult<OpcDllStatus>> InstallOneAsync(
        OpcDllDefinition definition,
        CancellationToken cancellationToken)
    {
        var source = Path.Combine(_baseDirectory, definition.FileName);
        var target = Path.Combine(_paths.TargetDirectory, definition.FileName);
        var temporary = Path.Combine(
            _paths.TargetDirectory,
            $".{definition.FileName}.dcomeasy-{Guid.NewGuid():N}.tmp");
        var rollback = temporary + ".rollback";
        byte[]? original = null;
        var targetChanged = false;

        try
        {
            Directory.CreateDirectory(_paths.TargetDirectory);
            if (File.Exists(target))
            {
                original = await File.ReadAllBytesAsync(target, cancellationToken)
                    .ConfigureAwait(false);
                var originalHash = Convert.ToHexString(SHA256.HashData(original));
                var backupId = await _backupStore.SaveWithMetadataAsync(
                    $"dll-{definition.FileName}",
                    original,
                    new BackupMetadata(target, originalHash),
                    cancellationToken).ConfigureAwait(false);
                _backupTargets[backupId] = new(target, originalHash);
            }

            File.Copy(source, temporary, overwrite: true);
            if (!HashEquals(temporary, definition.Sha256))
            {
                throw TextException<InvalidDataException>(B("Dll.CopyHash"));
            }

            if (File.Exists(target))
            {
                File.Replace(temporary, target, rollback, ignoreMetadataErrors: true);
            }
            else
            {
                File.Move(temporary, target);
            }

            targetChanged = true;
            var exitCode = await _processRunner.RunAsync(
                _paths.Regsvr32Path,
                ["/s", target],
                cancellationToken).ConfigureAwait(false);
            if (exitCode != 0)
            {
                throw TextException<InvalidOperationException>(B("Dll.RegisterExit", exitCode));
            }

            if (!_registrationVerifier.PointsTo(definition, target))
            {
                throw TextException<InvalidOperationException>(B("Dll.RegistryCheck"));
            }

            var activation = _comActivator.ActivateAndRelease(definition.ProgId);
            if (!activation.IsSuccess || activation.Value != true)
            {
                throw TextException<InvalidOperationException>(
                    activation.Error is null ? B("Dll.LocalActivation")
                        : B("Display.Cause", activation.Error.Stage, activation.Error.Code, activation.Error));
            }

            DeleteIfExists(rollback);
            _ = await _logger.TryWriteAsync(
                "dll.registered",
                new Dictionary<string, object?>
                {
                    ["fileName"] = definition.FileName,
                    ["targetPath"] = target,
                    ["progId"] = definition.ProgId
                },
                cancellationToken).ConfigureAwait(false);
            return OperationResult<OpcDllStatus>.Success(new OpcDllStatus(
                definition,
                source,
                target,
                OpcDllState.Ready,
                RegistryValid: true,
                ActivationValid: true));
        }
        catch (Exception exception) when (IsFileFailure(exception) || exception is OperationCanceledException)
        {
            Exception? restoreFailure = null;
            try
            {
                DeleteIfExists(temporary);
                if (targetChanged && original is null)
                {
                    DeleteIfExists(target);
                }
                else if (targetChanged)
                {
                    await File.WriteAllBytesAsync(target, original!, CancellationToken.None)
                        .ConfigureAwait(false);
                    var restoreExitCode = await _processRunner.RunAsync(
                        _paths.Regsvr32Path,
                        ["/s", target],
                        CancellationToken.None).ConfigureAwait(false);
                    if (restoreExitCode != 0)
                    {
                        throw TextException<InvalidOperationException>(B("Dll.RestoreRegisterExit", restoreExitCode));
                    }
                }
            }
            catch (Exception restoreException) when (IsFileFailure(restoreException) || restoreException is OperationCanceledException)
            {
                restoreFailure = restoreException;
            }

            try
            {
                DeleteIfExists(rollback);
            }
            catch (Exception cleanupException) when (IsFileFailure(cleanupException))
            {
                restoreFailure ??= cleanupException;
            }

            if (restoreFailure is not null)
            {
                return OperationResult<OpcDllStatus>.Failure(new OperationError(
                    "dll.install-restore",
                    restoreFailure.HResult.ToString("X8"),
                    B("Display.RestoreFailure", OpcDisplay.Interface(definition.FileName), target, definition.ProgId,
                        FromException(exception), FromException(restoreFailure), exception.HResult.ToString("X8")),
                    ErrorConfidence.Confirmed,
                    B("Dll.ManualVerify")));
            }

            if (exception is OperationCanceledException)
            {
                throw;
            }

            return OperationResult<OpcDllStatus>.Failure(new OperationError(
                "dll.install", exception.HResult.ToString("X8"),
                B(FromException(exception).Key is "Backend.Dll.RegisterExit" or "Backend.Dll.RegistryCheck"
                    ? "Display.RegisterFailed" : "Display.RepairFailed",
                    OpcDisplay.Interface(definition.FileName), target, definition.ProgId, FromException(exception),
                    targetChanged ? B(original is null ? "Display.Removed" : "Display.Restored") : AsText("")),
                ErrorConfidence.Confirmed));
        }
    }

    private static bool IsValidPayload(string path, string expectedHash)
    {
        if (!File.Exists(path)
            || (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
        {
            return false;
        }

        return HashEquals(path, expectedHash) && PeArchitectureReader.IsX86(path);
    }

    private static bool HashEquals(string path, string expectedHash)
    {
        using var stream = File.OpenRead(path);
        var actual = Convert.ToHexString(SHA256.HashData(stream));
        return actual.Equals(expectedHash, StringComparison.OrdinalIgnoreCase);
    }

    private bool IsAllowedTarget(string target)
    {
        var fullTarget = Path.GetFullPath(target);
        return _definitions.Any(definition =>
            string.Equals(
                fullTarget,
                Path.GetFullPath(Path.Combine(_paths.TargetDirectory, definition.FileName)),
                StringComparison.OrdinalIgnoreCase));
    }

    private static void ValidateFileName(string fileName)
    {
        if (Path.GetFileName(fileName) != fileName
            || fileName.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
        {
            throw TextException<InvalidDataException>(B("Dll.UnsafeName"));
        }
    }

    private static void DeleteIfExists(string path)
    {
        if (File.Exists(path))
        {
            File.Delete(path);
        }
    }

    private static bool IsFileFailure(Exception exception) => exception is
        IOException
        or UnauthorizedAccessException
        or InvalidOperationException
        or InvalidDataException
        or TimeoutException
        or System.ComponentModel.Win32Exception
        or PlatformNotSupportedException;

    private static OperationResult<T> Failure<T>(string stage, Exception exception) =>
        OperationResult<T>.Failure(new OperationError(
            stage,
            exception.HResult.ToString("X8"),
            B("Dll.Failed", FromException(exception)),
            ErrorConfidence.Confirmed));
}

internal sealed class ProcessRunner(TimeSpan? timeout = null) : IProcessRunner
{
    internal static TimeSpan DefaultTimeout { get; } = TimeSpan.FromMinutes(2);
    private readonly TimeSpan _timeout = timeout ?? DefaultTimeout;

    public async Task<int> RunAsync(
        string executable,
        IReadOnlyList<string> arguments,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var startInfo = new ProcessStartInfo(executable)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            WindowStyle = ProcessWindowStyle.Hidden
        };
        foreach (var argument in arguments)
        {
            startInfo.ArgumentList.Add(argument);
        }

        using var process = Process.Start(startInfo)
            ?? throw TextException<InvalidOperationException>(B("Dll.StartRegistrar"));
        using var timeoutSource = new CancellationTokenSource(_timeout);
        using var linkedSource = CancellationTokenSource.CreateLinkedTokenSource(
            cancellationToken, timeoutSource.Token);
        try
        {
            await process.WaitForExitAsync(linkedSource.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            if (!process.HasExited)
            {
                try
                {
                    process.Kill(entireProcessTree: true);
                }
                catch (InvalidOperationException) when (process.HasExited)
                {
                    // The process may exit between HasExited and Kill.
                }
            }

            await process.WaitForExitAsync(CancellationToken.None).ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();
            throw TextException<TimeoutException>(B("Dll.Timeout", _timeout.TotalSeconds.ToString("0")));
        }

        return process.ExitCode;
    }
}

internal sealed class OpcRegistrationVerifier : IOpcRegistrationVerifier
{
    public bool PointsTo(OpcDllDefinition definition, string expectedPath)
    {
        if (!OperatingSystem.IsWindows())
        {
            return false;
        }

        using var classes = RegistryKey.OpenBaseKey(
            RegistryHive.LocalMachine,
            RegistryView.Registry32).OpenSubKey(@"SOFTWARE\Classes");
        var clsid = classes?
            .OpenSubKey(definition.ProgId + @"\CLSID")?
            .GetValue(null) as string;
        if (string.IsNullOrWhiteSpace(clsid)
            || !Guid.TryParse(clsid, out _))
        {
            return false;
        }

        var registered = classes?
            .OpenSubKey($@"CLSID\{clsid}\InprocServer32")?
            .GetValue(null) as string;
        return string.Equals(
            Path.GetFullPath(registered ?? string.Empty),
            Path.GetFullPath(expectedPath),
            StringComparison.OrdinalIgnoreCase);
    }
}

internal sealed class ComActivator : IComActivator
{
    public OperationResult<bool> ActivateAndRelease(string progId)
    {
        if (!OperatingSystem.IsWindows())
        {
            return OperationResult<bool>.Failure(new OperationError(
                "dll.activate",
                "unsupported",
                B("Dll.ActivationPlatform"),
                ErrorConfidence.Confirmed));
        }

        OperationResult<bool>? result = null;
        using var completed = new ManualResetEventSlim();
        var thread = new Thread(() =>
        {
            object? instance = null;
            try
            {
                var type = Type.GetTypeFromProgID(progId, throwOnError: true)!;
                instance = Activator.CreateInstance(type);
                result = OperationResult<bool>.Success(instance is not null);
            }
            catch (Exception exception) when (
                exception is COMException
                or InvalidOperationException
                or TypeLoadException)
            {
                result = OperationResult<bool>.Failure(new OperationError(
                    "dll.activate",
                    exception.HResult.ToString("X8"),
                    B("Dll.ActivateFailed", FromException(exception)),
                    ErrorConfidence.Confirmed));
            }
            finally
            {
                if (instance is not null && Marshal.IsComObject(instance))
                {
                    _ = Marshal.FinalReleaseComObject(instance);
                }

                completed.Set();
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.IsBackground = true;
        thread.Start();
        completed.Wait();
        return result ?? OperationResult<bool>.Failure(new OperationError(
            "dll.activate",
            "unknown",
            B("Dll.NoActivationResult"),
            ErrorConfidence.Probable));
    }
}
