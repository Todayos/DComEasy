using System.Globalization;
using DComEasy.Core.Monitoring;
using DComEasy.Windows.Connections;

namespace DComEasy.Windows.Monitoring;

internal sealed record OpcMonitoringItemRegistration(int? ServerHandle, string? Error);

internal sealed record OpcMonitoringNativeValue(
    object? Value,
    int Quality,
    DateTimeOffset? Timestamp,
    string? Error);

internal interface IOpcMonitoringNativeGroup : IDisposable
{
    IReadOnlyList<OpcMonitoringItemRegistration> AddItems(IReadOnlyList<string> itemIds);
    IReadOnlyList<OpcMonitoringNativeValue> Read(IReadOnlyList<int> serverHandles);
}

internal sealed class OpcMonitoringSession : IMonitoringSession
{
    private readonly MonitoringTaskDefinition _definition;
    private readonly IOpcMonitoringNativeGroup _native;
    private readonly IReadOnlyList<OpcMonitoringItemRegistration> _registrations;
    private readonly Func<DateTimeOffset> _utcNow;
    private bool _disposed;

    internal OpcMonitoringSession(
        MonitoringTaskDefinition definition,
        IOpcMonitoringNativeGroup native,
        Func<DateTimeOffset>? utcNow = null)
    {
        _definition = definition ?? throw new ArgumentNullException(nameof(definition));
        _native = native ?? throw new ArgumentNullException(nameof(native));
        _utcNow = utcNow ?? (() => DateTimeOffset.UtcNow);
        _registrations = _native.AddItems(definition.Points.Select(point => point.ItemId).ToArray());
        if (_registrations.Count != definition.Points.Count)
        {
            _native.Dispose();
            throw new InvalidDataException("OPC item registration count does not match the task point count.");
        }
    }

    internal static OpcMonitoringSession Create(object opcServer, MonitoringTaskDefinition definition)
    {
        var native = OpcMonitoringComGroup.Create(opcServer, definition);
        try { return new OpcMonitoringSession(definition, native); }
        catch { native.Dispose(); throw; }
    }

    public Task<MonitoringBatch> ReadAsync(
        long roundId,
        DateTimeOffset roundStartedAtUtc,
        CancellationToken cancellationToken)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        cancellationToken.ThrowIfCancellationRequested();

        IReadOnlyList<OpcMonitoringNativeValue> values;
        var readable = _registrations.Select((registration, index) => (registration, index))
            .Where(item => item.registration.ServerHandle.HasValue)
            .ToArray();
        try
        {
            values = readable.Length == 0
                ? []
                : _native.Read(readable.Select(item => item.registration.ServerHandle!.Value).ToArray());
            if (values.Count != readable.Length)
                throw new InvalidDataException("OPC batch result count does not match the requested handle count.");
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            var sampledAt = _utcNow();
            var detail = exception.ToString();
            return Task.FromResult(new MonitoringBatch(_definition.TaskId, null, roundId,
                roundStartedAtUtc, sampledAt, _definition.Points.Select(point =>
                    Failed(roundId, roundStartedAtUtc, sampledAt, point.ItemId, detail)).ToArray()));
        }

        var finishedAt = _utcNow();
        var mapped = new MonitoringSample[_definition.Points.Count];
        for (var index = 0; index < _registrations.Count; index++)
        {
            var registration = _registrations[index];
            if (registration.ServerHandle is null)
            {
                mapped[index] = Failed(roundId, roundStartedAtUtc, finishedAt,
                    _definition.Points[index].ItemId, registration.Error ?? "OPC item registration failed.");
            }
        }

        for (var valueIndex = 0; valueIndex < readable.Length; valueIndex++)
        {
            var pointIndex = readable[valueIndex].index;
            var point = _definition.Points[pointIndex];
            var value = values[valueIndex];
            mapped[pointIndex] = new MonitoringSample(
                roundId,
                roundStartedAtUtc,
                finishedAt,
                point.ItemId,
                value.Error is null ? OpcNodeReader.FormatValue(value.Value) : string.Empty,
                value.Value?.GetType().Name ?? "Null",
                value.Error is null ? Numeric(value.Value) : null,
                value.Quality,
                value.Timestamp,
                value.Error);
        }

        return Task.FromResult(new MonitoringBatch(_definition.TaskId, null, roundId,
            roundStartedAtUtc, finishedAt, mapped));
    }

    public ValueTask DisposeAsync()
    {
        if (_disposed) return ValueTask.CompletedTask;
        _disposed = true;
        _native.Dispose();
        return ValueTask.CompletedTask;
    }

    private static MonitoringSample Failed(long roundId, DateTimeOffset startedAt, DateTimeOffset sampledAt,
        string itemId, string error) => new(roundId, startedAt, sampledAt, itemId, string.Empty,
        "Error", null, 0, null, error);

    private static double? Numeric(object? value)
    {
        if (value is bool state) return state ? 1d : 0d;
        if (value is not (sbyte or byte or short or ushort or int or uint or long or ulong or float or double or decimal))
            return null;
        try
        {
            var number = Convert.ToDouble(value, CultureInfo.InvariantCulture);
            return double.IsFinite(number) ? number : null;
        }
        catch (Exception exception) when (exception is InvalidCastException or FormatException or OverflowException)
        {
            return null;
        }
    }
}
