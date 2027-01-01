using System.Text.Json;
using System.Collections.Concurrent;
using DComEasy.Core.Environment;
using DComEasy.Core.Localization;
using DComEasy.Windows.Storage;
using static DComEasy.Core.Common.BackendText;

namespace DComEasy.Windows.Logging;

public sealed class JsonLineAuditLogger : IAuditLogger
{
    private static readonly string[] SensitiveNameParts =
        ["password", "credential", "secret"];

    private readonly string _logDirectory;
    private readonly SemaphoreSlim _writeLock = new(1, 1);
    private readonly ConcurrentQueue<LocalizedText> _warnings = new();
    private readonly Action<string> _deleteFile;
    private const int MaximumWarnings = 32;
    internal static string DefaultLogDirectory => DComEasyDataPaths.LogsDirectory;

    public JsonLineAuditLogger(string? logDirectory = null)
        : this(logDirectory, File.Delete)
    {
    }

    internal JsonLineAuditLogger(string? logDirectory, Action<string> deleteFile)
    {
        _logDirectory = logDirectory ?? DefaultLogDirectory;
        _deleteFile = deleteFile;
    }

    public async Task ValidateWritableAsync(CancellationToken cancellationToken)
    {
        await _writeLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        string? probePath = null;
        try
        {
            Directory.CreateDirectory(_logDirectory);
            probePath = Path.Combine(_logDirectory, $".dcomeasy-write-test-{Guid.NewGuid():N}.tmp");
            await using var stream = new FileStream(
                probePath,
                FileMode.CreateNew,
                FileAccess.Write,
                FileShare.None,
                bufferSize: 1,
                FileOptions.Asynchronous | FileOptions.WriteThrough);
            await stream.WriteAsync(new byte[] { 0 }, cancellationToken).ConfigureAwait(false);
            await stream.FlushAsync(cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            try
            {
                if (probePath is not null && File.Exists(probePath))
                    _deleteFile(probePath);
            }
            finally
            {
                _writeLock.Release();
            }
        }
    }

    public async Task WriteAsync(
        string eventName,
        IReadOnlyDictionary<string, object?> fields,
        CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(eventName);
        ArgumentNullException.ThrowIfNull(fields);

        var sensitiveName = fields.Keys.FirstOrDefault(IsSensitiveName);
        if (sensitiveName is not null)
        {
            throw TextException<ArgumentException>(
                B("Audit.SensitiveField", sensitiveName),
                nameof(fields));
        }

        var entry = new
        {
            timestampUtc = DateTimeOffset.UtcNow,
            eventName,
            fields
        };
        var line = JsonSerializer.Serialize(entry) + global::System.Environment.NewLine;

        await _writeLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            Directory.CreateDirectory(_logDirectory);
            var path = Path.Combine(
                _logDirectory,
                $"dcomeasy-{DateTime.UtcNow:yyyyMMdd}.jsonl");
            await File.AppendAllTextAsync(path, line, cancellationToken)
                .ConfigureAwait(false);
        }
        finally
        {
            _writeLock.Release();
        }
    }

    public async Task<string?> TryWriteAsync(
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
            var warning = B("Audit.WriteFailed", FromException(exception));
            _warnings.Enqueue(warning);
            while (_warnings.Count > MaximumWarnings)
            {
                _warnings.TryDequeue(out _);
            }

            return UiText.Render(warning);
        }
    }

    public IReadOnlyList<string> DrainWarnings() => DrainWarningTexts().Select(Legacy).ToArray();

    public IReadOnlyList<LocalizedText> DrainWarningTexts()
    {
        var warnings = new List<LocalizedText>();
        while (_warnings.TryDequeue(out var warning))
        {
            warnings.Add(warning);
        }

        return warnings;
    }

    private static bool IsSensitiveName(string name) =>
        SensitiveNameParts.Any(part =>
            name.Contains(part, StringComparison.OrdinalIgnoreCase));
}
