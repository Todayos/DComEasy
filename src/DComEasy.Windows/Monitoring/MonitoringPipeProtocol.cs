using System.Buffers.Binary;
using System.Text.Json;
using DComEasy.Core.Monitoring;

namespace DComEasy.Windows.Monitoring;

internal enum MonitoringCommandKind
{
    Read,
    Stop
}

internal sealed record MonitoringInitialization(MonitoringTaskDefinition Definition);
internal sealed record MonitoringPipeCommand(MonitoringCommandKind Kind, long RoundId, DateTimeOffset RoundStartedAtUtc);
internal sealed record MonitoringPipeResponse(bool Success, MonitoringBatch? Batch = null, string? Error = null);

internal static class MonitoringPipeProtocol
{
    internal const int MaximumMessageBytes = 16 * 1024 * 1024;
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web);

    internal static async Task WriteAsync<T>(Stream stream, T message, CancellationToken cancellationToken)
    {
        var payload = JsonSerializer.SerializeToUtf8Bytes(message, Options);
        if (payload.Length > MaximumMessageBytes)
            throw new InvalidDataException("Monitoring pipe message exceeds the configured limit.");
        var length = new byte[sizeof(int)];
        BinaryPrimitives.WriteInt32LittleEndian(length, payload.Length);
        await stream.WriteAsync(length, cancellationToken).ConfigureAwait(false);
        await stream.WriteAsync(payload, cancellationToken).ConfigureAwait(false);
        await stream.FlushAsync(cancellationToken).ConfigureAwait(false);
    }

    internal static async Task<T> ReadAsync<T>(Stream stream, CancellationToken cancellationToken)
    {
        var lengthBytes = new byte[sizeof(int)];
        await stream.ReadExactlyAsync(lengthBytes, cancellationToken).ConfigureAwait(false);
        var length = BinaryPrimitives.ReadInt32LittleEndian(lengthBytes);
        if (length <= 0 || length > MaximumMessageBytes)
            throw new InvalidDataException("Monitoring pipe message length is invalid.");
        var payload = new byte[length];
        await stream.ReadExactlyAsync(payload, cancellationToken).ConfigureAwait(false);
        return JsonSerializer.Deserialize<T>(payload, Options)
            ?? throw new InvalidDataException("Monitoring pipe message contains no JSON value.");
    }
}
