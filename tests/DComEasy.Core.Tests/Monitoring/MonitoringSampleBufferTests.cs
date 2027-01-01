using DComEasy.Core.Monitoring;

namespace DComEasy.Core.Tests.Monitoring;

public sealed class MonitoringSampleBufferTests
{
    private readonly Guid _taskId = Guid.NewGuid();
    private readonly Guid _runId = Guid.NewGuid();
    private readonly DateTimeOffset _epoch = DateTimeOffset.UnixEpoch;

    [Fact]
    public void Window_is_closed_and_uses_client_sample_time()
    {
        var buffer = new MonitoringSampleBuffer();
        foreach (var second in Enumerable.Range(0, 5)) buffer.Append(Batch(second));

        var result = buffer.Window(_epoch.AddSeconds(1), _epoch.AddSeconds(3), _runId);

        Assert.Equal([1L, 2L, 3L], result.Select(batch => batch.RoundId));
    }

    [Fact]
    public void Window_never_mixes_samples_from_another_detection_run()
    {
        var buffer = new MonitoringSampleBuffer();
        buffer.Append(Batch(1));
        buffer.Append(Batch(2, Guid.NewGuid()));

        var result = buffer.Window(_epoch, _epoch.AddSeconds(10), _runId);

        Assert.Single(result);
        Assert.Equal(1, result[0].RoundId);
    }

    [Fact]
    public void Trim_removes_expired_unpinned_data_but_keeps_an_active_event_range()
    {
        var buffer = new MonitoringSampleBuffer(maxSamples: 10);
        foreach (var second in Enumerable.Range(0, 6)) buffer.Append(Batch(second));

        var result = buffer.Trim(_epoch.AddSeconds(10), TimeSpan.FromSeconds(2),
            [new TimeRange(_epoch.AddSeconds(1), _epoch.AddSeconds(2))]);

        Assert.Equal([1L, 2L], buffer.Batches.Select(batch => batch.RoundId));
        Assert.Equal(4, result.RemovedSamples);
        Assert.False(result.PinnedDataTruncated);
    }

    [Fact]
    public void Hard_limit_discards_oldest_unpinned_batches_first()
    {
        var buffer = new MonitoringSampleBuffer(maxSamples: 4);
        foreach (var second in Enumerable.Range(0, 6)) buffer.Append(Batch(second));

        var result = buffer.Trim(_epoch.AddSeconds(5), TimeSpan.FromHours(1),
            [new TimeRange(_epoch, _epoch.AddSeconds(1))]);

        Assert.Equal([0L, 1L, 4L, 5L], buffer.Batches.Select(batch => batch.RoundId));
        Assert.Equal(2, result.RemovedSamples);
        Assert.False(result.PinnedDataTruncated);
    }

    [Fact]
    public void Hard_limit_reports_when_pinned_data_itself_must_be_truncated()
    {
        var buffer = new MonitoringSampleBuffer(maxSamples: 3);
        foreach (var second in Enumerable.Range(0, 5)) buffer.Append(Batch(second));

        var result = buffer.Trim(_epoch.AddSeconds(4), TimeSpan.FromHours(1),
            [new TimeRange(_epoch, _epoch.AddSeconds(4))]);

        Assert.Equal([2L, 3L, 4L], buffer.Batches.Select(batch => batch.RoundId));
        Assert.True(result.PinnedDataTruncated);
    }

    private MonitoringBatch Batch(int second, Guid? runId = null)
    {
        var at = _epoch.AddSeconds(second);
        var samples = new[]
        {
            new MonitoringSample(second, at, at, "A", second.ToString(), "VT_I4", second, 0xC0, at, null)
        };
        return new(_taskId, runId ?? _runId, second, at, at, samples);
    }
}
