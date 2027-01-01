using DComEasy.Core.Common;
using static DComEasy.Core.Common.BackendText;

namespace DComEasy.Core.Configuration;

public interface IConfigurationTemplateFileStore
{
    Task<OperationResult<byte[]>> ReadAsync(string path, CancellationToken token);

    Task<OperationResult<bool>> WriteAtomicAsync(
        string path,
        ReadOnlyMemory<byte> data,
        CancellationToken token);
}

public interface IAtomicFileWriter
{
    Task WriteAsync(
        string temporaryPath,
        ReadOnlyMemory<byte> data,
        CancellationToken token);
}

public sealed class ConfigurationTemplateFileStore : IConfigurationTemplateFileStore
{
    private const int MaximumPackageBytes = 1024 * 1024;
    private readonly IAtomicFileWriter _writer;

    public ConfigurationTemplateFileStore() : this(new AtomicFileWriter())
    {
    }

    public ConfigurationTemplateFileStore(IAtomicFileWriter writer)
    {
        _writer = writer ?? throw new ArgumentNullException(nameof(writer));
    }

    public async Task<OperationResult<byte[]>> ReadAsync(
        string path,
        CancellationToken token)
    {
        if (string.IsNullOrWhiteSpace(path)) return PathFailure<byte[]>();
        try
        {
            var info = new FileInfo(path);
            if (!info.Exists)
                return Failure<byte[]>("file-missing", B("Template.FileMissing"));
            if (info.Length > MaximumPackageBytes)
                return Failure<byte[]>("package-too-large", B("Template.PackageTooLarge"));

            var bytes = await File.ReadAllBytesAsync(path, token).ConfigureAwait(false);
            return bytes.Length <= MaximumPackageBytes
                ? OperationResult<byte[]>.Success(bytes)
                : Failure<byte[]>("package-too-large", B("Template.PackageTooLarge"));
        }
        catch (Exception exception) when (exception is IOException
                                          or UnauthorizedAccessException
                                          or ArgumentException
                                          or NotSupportedException)
        {
            return Failure<byte[]>("read-failed", B("Template.ReadFailed", FromException(exception)));
        }
    }

    public async Task<OperationResult<bool>> WriteAtomicAsync(
        string path,
        ReadOnlyMemory<byte> data,
        CancellationToken token)
    {
        if (string.IsNullOrWhiteSpace(path)) return PathFailure<bool>();
        if (data.Length > MaximumPackageBytes)
            return Failure<bool>("package-too-large", B("Template.PackageTooLarge"));

        string? temporaryPath = null;
        try
        {
            var fullPath = Path.GetFullPath(path);
            var directory = Path.GetDirectoryName(fullPath);
            if (string.IsNullOrEmpty(directory) || !Directory.Exists(directory))
                return Failure<bool>("directory-missing", B("Template.DirectoryMissing"));

            temporaryPath = Path.Combine(
                directory,
                $".{Path.GetFileName(fullPath)}.{Guid.NewGuid():N}.tmp");
            await _writer.WriteAsync(temporaryPath, data, token).ConfigureAwait(false);
            File.Move(temporaryPath, fullPath, overwrite: true);
            temporaryPath = null;
            return OperationResult<bool>.Success(true);
        }
        catch (Exception exception) when (exception is IOException
                                          or UnauthorizedAccessException
                                          or ArgumentException
                                          or NotSupportedException)
        {
            return Failure<bool>("write-failed", B("Template.WriteFailed", FromException(exception)));
        }
        finally
        {
            if (temporaryPath is not null)
            {
                try
                {
                    File.Delete(temporaryPath);
                }
                catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
                {
                    // The original write error remains authoritative.
                }
            }
        }
    }

    private static OperationResult<T> PathFailure<T>() =>
        Failure<T>("path-invalid", B("Template.PathInvalid"));

    private static OperationResult<T> Failure<T>(string code, object message) =>
        OperationResult<T>.Failure(new OperationError(
            "configuration-template-file",
            code,
            message,
            ErrorConfidence.Confirmed));
}

internal sealed class AtomicFileWriter : IAtomicFileWriter
{
    public async Task WriteAsync(
        string temporaryPath,
        ReadOnlyMemory<byte> data,
        CancellationToken token)
    {
        await using var stream = new FileStream(
            temporaryPath,
            FileMode.CreateNew,
            FileAccess.Write,
            FileShare.None,
            bufferSize: 4096,
            FileOptions.Asynchronous | FileOptions.WriteThrough);
        await stream.WriteAsync(data, token).ConfigureAwait(false);
        await stream.FlushAsync(token).ConfigureAwait(false);
    }
}
