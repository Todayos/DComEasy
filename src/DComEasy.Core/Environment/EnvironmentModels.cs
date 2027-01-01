using System.Runtime.InteropServices;
using DComEasy.Core.Common;
using DComEasy.Core.Localization;
using static DComEasy.Core.Common.BackendText;

namespace DComEasy.Core.Environment;

public sealed record ServiceState(string Name, bool Exists, bool IsRunning);

public sealed record EnvironmentSnapshot(
    string WindowsVersion,
    Architecture OsArchitecture,
    bool IsAdministrator,
    IReadOnlyList<ServiceState> Services)
{
    public bool IsLocallyReady =>
        IsAdministrator
        && Services.All(service => service.Exists && service.IsRunning);
}

public interface IEnvironmentScanner
{
    Task<OperationResult<EnvironmentSnapshot>> ScanAsync(
        CancellationToken cancellationToken);
}

public interface IAuditLogger
{
    Task ValidateWritableAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    Task WriteAsync(
        string eventName,
        IReadOnlyDictionary<string, object?> fields,
        CancellationToken cancellationToken);

    async Task<string?> TryWriteAsync(
        string eventName,
        IReadOnlyDictionary<string, object?> fields,
        CancellationToken cancellationToken)
    {
        try
        {
            await WriteAsync(eventName, fields, cancellationToken).ConfigureAwait(false);
            return null;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return UiText.Render(B("Audit.WriteFailed", FromException(exception)));
        }
    }

    IReadOnlyList<string> DrainWarnings() => [];
    IReadOnlyList<LocalizedText> DrainWarningTexts() => DrainWarnings().Select(AsText).ToArray();
}

public interface IBackupStore
{
    Task<string> SaveAsync(
        string category,
        ReadOnlyMemory<byte> data,
        CancellationToken cancellationToken);

    async Task<string> SaveWithMetadataAsync(
        string category,
        ReadOnlyMemory<byte> data,
        BackupMetadata metadata,
        CancellationToken cancellationToken) =>
        await SaveAsync(category, data, cancellationToken).ConfigureAwait(false);

    Task<BackupMetadata?> ReadMetadataAsync(
        string backupId,
        CancellationToken cancellationToken) => Task.FromResult<BackupMetadata?>(null);
}

public sealed record BackupMetadata(string TargetPath, string Sha256);
