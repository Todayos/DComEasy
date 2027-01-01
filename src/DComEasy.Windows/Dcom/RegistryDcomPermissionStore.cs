using static DComEasy.Core.Common.BackendText;
using Microsoft.Win32;
using DComEasy.Core.Common;
using DComEasy.Core.Dcom;
using DComEasy.Core.Environment;

namespace DComEasy.Windows.Dcom;

public sealed class RegistryDcomPermissionStore : IDcomPermissionStore
{
    private const string OlePath = @"SOFTWARE\Microsoft\Ole";
    private readonly IBackupStore _backupStore;
    private readonly IAuditLogger _logger;

    public RegistryDcomPermissionStore(
        IBackupStore backupStore,
        IAuditLogger logger)
    {
        _backupStore = backupStore;
        _logger = logger;
    }

    public Task<OperationResult<IReadOnlyList<DcomAclSnapshot>>> ReadAsync(
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        try
        {
            using var ole = OpenOleKey(writable: false);
            var snapshots = Enum.GetValues<DcomAclKind>()
                .Select(kind => new DcomAclSnapshot(kind, ReadStoredDescriptor(ole, kind)))
                .ToArray();
            return Task.FromResult(OperationResult<IReadOnlyList<DcomAclSnapshot>>
                .Success(snapshots));
        }
        catch (Exception exception) when (IsRegistryFailure(exception))
        {
            return Task.FromResult(Failure<IReadOnlyList<DcomAclSnapshot>>(
                "dcom.read",
                exception));
        }
    }

    public async Task<OperationResult<DcomAclEditResult>> ApplyAsync(
        DcomAclKind kind,
        IReadOnlyCollection<DcomPermissionSelection> selections,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (selections.Count == 0)
        {
            return OperationResult<DcomAclEditResult>.Failure(new OperationError(
                "dcom.selection",
                "empty",
                B("Dcom.NoSelection"),
                ErrorConfidence.Confirmed));
        }

        if (selections.Any(selection => selection.Kind != kind))
        {
            return OperationResult<DcomAclEditResult>.Failure(new OperationError(
                "dcom.selection",
                "kind-mismatch",
                B("Dcom.KindMismatch"),
                ErrorConfidence.Confirmed));
        }

        try
        {
            using var ole = OpenOleKey(writable: true);
            var stored = ReadStoredDescriptor(ole, kind);
            var original = stored ?? DcomSystemSecurityPermissions.Read(kind);
            var edit = DcomAclEditor.Merge(original, selections);
            if (!edit.Changed)
            {
                return OperationResult<DcomAclEditResult>.Success(edit);
            }

            _ = await _backupStore.SaveAsync(
                stored is null ? $"{kind}.missing" : kind.ToString(),
                stored ?? [],
                cancellationToken).ConfigureAwait(false);
            ole.SetValue(kind.ToString(), edit.Updated, RegistryValueKind.Binary);

            var written = ReadStoredDescriptor(ole, kind)
                ?? throw TextException<InvalidDataException>(B("Dcom.ValueMissing", kind));
            var verification = DcomAclEditor.Merge(written, selections);
            if (verification.Changed)
            {
                RestoreValue(ole, kind, stored);
                return OperationResult<DcomAclEditResult>.Failure(new OperationError(
                    "dcom.verify",
                    "mismatch",
                    B("Dcom.VerifyRestored"),
                    ErrorConfidence.Confirmed));
            }

            _ = await _logger.TryWriteAsync(
                "dcom.applied",
                new Dictionary<string, object?>
                {
                    ["kind"] = kind.ToString(),
                    ["selectionCount"] = selections.Count,
                    ["hasConflictingDeny"] = edit.HasConflictingDeny
                },
                cancellationToken).ConfigureAwait(false);
            return OperationResult<DcomAclEditResult>.Success(edit);
        }
        catch (Exception exception) when (IsRegistryFailure(exception))
        {
            return Failure<DcomAclEditResult>("dcom.apply", exception);
        }
    }

    public Task<OperationResult<DcomAclEditResult>> PreviewAsync(
        DcomAclKind kind,
        IReadOnlyCollection<DcomPermissionSelection> selections,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (selections.Count == 0 || selections.Any(selection => selection.Kind != kind))
        {
            return Task.FromResult(OperationResult<DcomAclEditResult>.Failure(
                new OperationError(
                    "dcom.selection",
                    "invalid",
                    B("Dcom.PreviewInvalid"),
                    ErrorConfidence.Confirmed)));
        }

        try
        {
            using var ole = OpenOleKey(writable: false);
            var stored = ReadStoredDescriptor(ole, kind);
            var edit = DcomAclEditor.Merge(
                stored ?? DcomSystemSecurityPermissions.Read(kind),
                selections);
            return Task.FromResult(OperationResult<DcomAclEditResult>.Success(edit));
        }
        catch (Exception exception) when (IsRegistryFailure(exception))
        {
            return Task.FromResult(Failure<DcomAclEditResult>("dcom.preview", exception));
        }
    }

    public async Task<OperationResult<bool>> RestoreAsync(
        DcomAclSnapshot snapshot,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        cancellationToken.ThrowIfCancellationRequested();
        try
        {
            using var ole = OpenOleKey(writable: true);
            RestoreValue(ole, snapshot.Kind, snapshot.Descriptor);
            var restoredValue = ReadStoredDescriptor(ole, snapshot.Kind);
            var restored = snapshot.Descriptor is null
                ? restoredValue is null
                : restoredValue is not null
                  && restoredValue.AsSpan().SequenceEqual(snapshot.Descriptor);
            _ = await _logger.TryWriteAsync(
                "dcom.restored",
                new Dictionary<string, object?>
                {
                    ["kind"] = snapshot.Kind.ToString(),
                    ["verified"] = restored
                },
                cancellationToken).ConfigureAwait(false);
            return restored
                ? OperationResult<bool>.Success(true)
                : OperationResult<bool>.Failure(new OperationError(
                    "dcom.restore",
                    "mismatch",
                    B("Dcom.RestoreMismatch"),
                    ErrorConfidence.Confirmed));
        }
        catch (Exception exception) when (IsRegistryFailure(exception))
        {
            return Failure<bool>("dcom.restore", exception);
        }
    }

    private static RegistryKey OpenOleKey(bool writable)
    {
        if (!OperatingSystem.IsWindows())
        {
            throw TextException<PlatformNotSupportedException>(B("Platform.DcomRegistry"));
        }

        var view = global::System.Environment.Is64BitOperatingSystem
            ? RegistryView.Registry64
            : RegistryView.Registry32;
        var hklm = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, view);
        var ole = hklm.OpenSubKey(OlePath, writable);
        hklm.Dispose();
        return ole ?? throw TextException<InvalidOperationException>(B("Dcom.RegistryPathMissing"));
    }

    private static byte[]? ReadStoredDescriptor(RegistryKey ole, DcomAclKind kind)
    {
        var value = ole.GetValue(
            kind.ToString(),
            null,
            RegistryValueOptions.DoNotExpandEnvironmentNames);
        return value switch
        {
            null => null,
            byte[] descriptor => descriptor,
            _ => throw TextException<InvalidDataException>(B("Dcom.BinaryInvalid", kind))
        };
    }

    private static void RestoreValue(
        RegistryKey ole,
        DcomAclKind kind,
        byte[]? descriptor)
    {
        if (descriptor is null)
        {
            ole.DeleteValue(kind.ToString(), throwOnMissingValue: false);
            return;
        }

        ole.SetValue(kind.ToString(), descriptor, RegistryValueKind.Binary);
    }

    private static bool IsRegistryFailure(Exception exception) => exception is
        UnauthorizedAccessException
        or IOException
        or InvalidOperationException
        or PlatformNotSupportedException
        or System.Security.SecurityException
        or ArgumentException;

    private static OperationResult<T> Failure<T>(string stage, Exception exception) =>
        OperationResult<T>.Failure(new OperationError(
            stage,
            exception.HResult.ToString("X8"),
            B("Dcom.RegistryFailed", FromException(exception)),
            ErrorConfidence.Confirmed));
}
