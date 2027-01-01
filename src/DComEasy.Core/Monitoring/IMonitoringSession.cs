namespace DComEasy.Core.Monitoring;

public interface IMonitoringSession : IAsyncDisposable
{
    Task<MonitoringBatch> ReadAsync(
        long roundId,
        DateTimeOffset roundStartedAtUtc,
        CancellationToken cancellationToken);
}
