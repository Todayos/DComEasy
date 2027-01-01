namespace DComEasy.Core.Monitoring;

public readonly record struct TimeRange(DateTimeOffset StartUtc, DateTimeOffset EndUtc)
{
    public bool Contains(DateTimeOffset value) => value >= StartUtc && value <= EndUtc;
}

public readonly record struct MonitoringTrimResult(int RemovedSamples, bool PinnedDataTruncated);

public sealed class MonitoringSampleBuffer
{
    public const int DefaultMaximumSamples = 250_000;
    private readonly int _maxSamples;
    private readonly List<MonitoringBatch> _batches = [];
    private int _sampleCount;

    public MonitoringSampleBuffer(int maxSamples = DefaultMaximumSamples)
    {
        if (maxSamples < 1) throw new ArgumentOutOfRangeException(nameof(maxSamples));
        _maxSamples = maxSamples;
    }

    public IReadOnlyList<MonitoringBatch> Batches => _batches;

    public void Append(MonitoringBatch batch)
    {
        ArgumentNullException.ThrowIfNull(batch);
        _batches.Add(batch);
        _sampleCount += batch.Samples.Count;
    }

    public IReadOnlyList<MonitoringBatch> Window(
        DateTimeOffset fromUtc,
        DateTimeOffset toUtc,
        Guid runId)
    {
        if (toUtc < fromUtc) throw new ArgumentOutOfRangeException(nameof(toUtc));
        return _batches.Where(batch => batch.RunId == runId
                && batch.SampledAtUtc >= fromUtc
                && batch.SampledAtUtc <= toUtc)
            .ToArray();
    }

    public MonitoringTrimResult Trim(
        DateTimeOffset nowUtc,
        TimeSpan retention,
        IReadOnlyCollection<TimeRange> pinned)
    {
        if (retention < TimeSpan.Zero) throw new ArgumentOutOfRangeException(nameof(retention));
        ArgumentNullException.ThrowIfNull(pinned);
        var removed = 0;
        var cutoff = nowUtc - retention;

        for (var index = _batches.Count - 1; index >= 0; index--)
        {
            var batch = _batches[index];
            if (batch.SampledAtUtc >= cutoff || IsPinned(batch, pinned)) continue;
            removed += RemoveAt(index);
        }

        var pinnedTruncated = false;
        while (_sampleCount > _maxSamples && _batches.Count > 0)
        {
            var index = _batches.FindIndex(batch => !IsPinned(batch, pinned));
            if (index < 0)
            {
                index = 0;
                pinnedTruncated = true;
            }
            removed += RemoveAt(index);
        }

        return new MonitoringTrimResult(removed, pinnedTruncated);
    }

    private int RemoveAt(int index)
    {
        var count = _batches[index].Samples.Count;
        _batches.RemoveAt(index);
        _sampleCount -= count;
        return count;
    }

    private static bool IsPinned(MonitoringBatch batch, IReadOnlyCollection<TimeRange> pinned) =>
        pinned.Any(range => range.Contains(batch.SampledAtUtc));
}
