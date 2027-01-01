using static DComEasy.Core.Common.BackendText;
using System.Security.Cryptography;
using System.Text.Json;
using DComEasy.Core.Environment;

namespace DComEasy.Windows.Storage;

public sealed class FileBackupStore : IBackupStore
{
    private readonly string _backupDirectory;

    public FileBackupStore(string? backupDirectory = null)
    {
        _backupDirectory = backupDirectory ?? Path.Combine(
            global::System.Environment.GetFolderPath(
                global::System.Environment.SpecialFolder.CommonApplicationData),
            "DComEasy",
            "Backups");
    }

    public async Task<string> SaveAsync(
        string category,
        ReadOnlyMemory<byte> data,
        CancellationToken cancellationToken)
    {
        ValidateCategory(category);
        Directory.CreateDirectory(_backupDirectory);

        var path = Path.Combine(
            _backupDirectory,
            $"{DateTime.UtcNow:yyyyMMdd-HHmmssfff}-{category}-{Guid.NewGuid():N}.bin");
        await File.WriteAllBytesAsync(path, data.ToArray(), cancellationToken)
            .ConfigureAwait(false);

        var digest = Convert.ToHexString(SHA256.HashData(data.Span));
        await File.WriteAllTextAsync(path + ".sha256", digest, cancellationToken)
            .ConfigureAwait(false);
        return path;
    }

    public async Task<string> SaveWithMetadataAsync(
        string category,
        ReadOnlyMemory<byte> data,
        BackupMetadata metadata,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(metadata);
        var actualDigest = Convert.ToHexString(SHA256.HashData(data.Span));
        if (!actualDigest.Equals(metadata.Sha256, StringComparison.OrdinalIgnoreCase))
        {
            throw TextException<InvalidDataException>(B("Backup.MetadataHash"));
        }

        var path = await SaveAsync(category, data, cancellationToken).ConfigureAwait(false);
        await File.WriteAllTextAsync(
            path + ".metadata.json",
            JsonSerializer.Serialize(metadata),
            cancellationToken).ConfigureAwait(false);
        return path;
    }

    public async Task<BackupMetadata?> ReadMetadataAsync(
        string backupId,
        CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(backupId);
        var backupRoot = Path.GetFullPath(_backupDirectory) + Path.DirectorySeparatorChar;
        var fullPath = Path.GetFullPath(backupId);
        if (!fullPath.StartsWith(backupRoot, StringComparison.OrdinalIgnoreCase)
            || !File.Exists(fullPath)
            || !File.Exists(fullPath + ".sha256")
            || !File.Exists(fullPath + ".metadata.json"))
        {
            return null;
        }

        var expectedDigest = (await File.ReadAllTextAsync(
            fullPath + ".sha256", cancellationToken).ConfigureAwait(false)).Trim();
        await using var stream = File.OpenRead(fullPath);
        var actualDigest = Convert.ToHexString(await SHA256.HashDataAsync(
            stream, cancellationToken).ConfigureAwait(false));
        if (!actualDigest.Equals(expectedDigest, StringComparison.OrdinalIgnoreCase))
        {
            throw TextException<InvalidDataException>(B("Backup.ContentHash"));
        }

        var metadata = JsonSerializer.Deserialize<BackupMetadata>(await File.ReadAllTextAsync(
            fullPath + ".metadata.json", cancellationToken).ConfigureAwait(false));
        if (metadata is null
            || !metadata.Sha256.Equals(actualDigest, StringComparison.OrdinalIgnoreCase))
        {
            throw TextException<InvalidDataException>(B("Backup.InvalidMetadata"));
        }

        return metadata;
    }

    private static void ValidateCategory(string category)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(category);
        if (category.Any(character =>
                !(char.IsAsciiLetterOrDigit(character)
                  || character is '-' or '_' or '.')))
        {
            throw TextException<ArgumentException>(B("Backup.UnsafeCategory"), nameof(category));
        }
    }
}
