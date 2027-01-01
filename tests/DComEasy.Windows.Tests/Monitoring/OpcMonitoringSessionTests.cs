using DComEasy.Core.Monitoring;
using DComEasy.Windows.Monitoring;

namespace DComEasy.Windows.Tests.Monitoring;

public sealed class OpcMonitoringSessionTests
{
    [Fact]
    public async Task Sixty_four_points_are_added_once_and_read_in_one_array_call_per_round()
    {
        var definition = Definition(64);
        var native = new NativeGroup(definition.Points);
        await using var session = new OpcMonitoringSession(definition, native,
            () => new DateTimeOffset(2026, 10, 10, 1, 0, 1, TimeSpan.Zero));

        var first = await session.ReadAsync(1,
            new DateTimeOffset(2026, 10, 10, 1, 0, 0, TimeSpan.Zero), default);
        var second = await session.ReadAsync(2,
            new DateTimeOffset(2026, 10, 10, 1, 0, 1, TimeSpan.Zero), default);

        Assert.Equal(1, native.AddCalls);
        Assert.Equal(2, native.ReadCalls);
        Assert.All(native.ReadHandleCounts, count => Assert.Equal(64, count));
        Assert.Equal(64, first.Samples.Count);
        Assert.Equal(64, second.Samples.Count);
        Assert.Equal(1, first.RoundId);
        Assert.Equal(new DateTimeOffset(2026, 10, 10, 1, 0, 1, TimeSpan.Zero), first.SampledAtUtc);
    }

    [Fact]
    public async Task Values_quality_timestamp_type_and_per_item_error_are_mapped_independently()
    {
        var definition = Definition(3);
        var timestamp = new DateTimeOffset(2026, 10, 10, 2, 3, 4, 567, TimeSpan.Zero);
        var native = new NativeGroup(definition.Points)
        {
            ReadValues =
            [
                new OpcMonitoringNativeValue(12.5m, 0xC0, timestamp, null),
                new OpcMonitoringNativeValue("manual", 0x40, timestamp.AddSeconds(-1), null),
                new OpcMonitoringNativeValue(null, 0, null, "0x80004005: item failed")
            ]
        };
        await using var session = new OpcMonitoringSession(definition, native, () => timestamp.AddMilliseconds(10));

        var batch = await session.ReadAsync(7, timestamp, default);

        var numeric = batch.Samples[0];
        Assert.Equal("12.5", numeric.DisplayValue);
        Assert.Equal("Decimal", numeric.RawType);
        Assert.Equal(12.5, numeric.NumericValue);
        Assert.Equal(0xC0, numeric.Quality);
        Assert.Equal(timestamp, numeric.OpcTimestamp);
        Assert.True(numeric.IsUsable);

        var text = batch.Samples[1];
        Assert.Equal("manual", text.DisplayValue);
        Assert.Equal("String", text.RawType);
        Assert.Null(text.NumericValue);
        Assert.False(text.IsUsable);

        var failed = batch.Samples[2];
        Assert.Equal("0x80004005: item failed", failed.Error);
        Assert.Null(failed.NumericValue);
        Assert.False(failed.IsUsable);
    }

    [Fact]
    public async Task Boolean_values_are_numeric_zero_and_one_for_trends_and_triggers()
    {
        var definition = Definition(3);
        var native = new NativeGroup(definition.Points)
        {
            ReadValues =
            [
                new OpcMonitoringNativeValue(false, 0xC0, null, null),
                new OpcMonitoringNativeValue(true, 0xC0, null, null),
                new OpcMonitoringNativeValue(true, 0x00, null, null)
            ]
        };
        await using var session = new OpcMonitoringSession(definition, native);

        var batch = await session.ReadAsync(1, DateTimeOffset.UtcNow, default);

        Assert.Equal("0", batch.Samples[0].DisplayValue);
        Assert.Equal("Boolean", batch.Samples[0].RawType);
        Assert.Equal(0d, batch.Samples[0].NumericValue);
        Assert.True(batch.Samples[0].IsUsable);
        Assert.Equal("1", batch.Samples[1].DisplayValue);
        Assert.Equal(1d, batch.Samples[1].NumericValue);
        Assert.True(batch.Samples[1].IsUsable);
        Assert.Equal("1", batch.Samples[2].DisplayValue);
        Assert.Equal(1d, batch.Samples[2].NumericValue);
        Assert.False(batch.Samples[2].IsUsable);
    }

    [Fact]
    public async Task Item_that_failed_to_add_does_not_prevent_other_points_from_being_read()
    {
        var definition = Definition(3);
        var native = new NativeGroup(definition.Points)
        {
            Registrations =
            [
                new OpcMonitoringItemRegistration(10, null),
                new OpcMonitoringItemRegistration(null, "0xC0040007: unknown item"),
                new OpcMonitoringItemRegistration(30, null)
            ],
            ReadValues =
            [
                new OpcMonitoringNativeValue(1, 0xC0, null, null),
                new OpcMonitoringNativeValue(3, 0xC0, null, null)
            ]
        };
        await using var session = new OpcMonitoringSession(definition, native, () => DateTimeOffset.UtcNow);

        var batch = await session.ReadAsync(1, DateTimeOffset.UtcNow, default);

        Assert.Equal([10, 30], native.LastHandles);
        Assert.Null(batch.Samples[0].Error);
        Assert.Contains("unknown item", batch.Samples[1].Error);
        Assert.Null(batch.Samples[2].Error);
    }

    [Fact]
    public async Task Whole_batch_failure_returns_one_error_sample_for_every_point()
    {
        var definition = Definition(4);
        var native = new NativeGroup(definition.Points) { ReadException = new InvalidOperationException("server offline") };
        await using var session = new OpcMonitoringSession(definition, native, () => DateTimeOffset.UtcNow);

        var batch = await session.ReadAsync(1, DateTimeOffset.UtcNow, default);

        Assert.Equal(4, batch.Samples.Count);
        Assert.All(batch.Samples, sample =>
        {
            Assert.Contains("server offline", sample.Error);
            Assert.Null(sample.NumericValue);
        });
    }

    [Fact]
    public async Task Dispose_releases_exactly_the_owned_native_group_once()
    {
        var definition = Definition(1);
        var native = new NativeGroup(definition.Points);
        var session = new OpcMonitoringSession(definition, native, () => DateTimeOffset.UtcNow);

        await session.DisposeAsync();
        await session.DisposeAsync();

        Assert.Equal(1, native.DisposeCalls);
    }

    private static MonitoringTaskDefinition Definition(int pointCount) => new(
        Guid.NewGuid(), "任务", new MonitoringServer("server", 135, "Vendor.Server", Guid.NewGuid()),
        Enumerable.Range(0, pointCount).Select(index => new MonitoringPoint($"P{index}", $"Item.{index}")).ToArray(),
        1, null, 60, 60, "", "opc-user", DateTimeOffset.UtcNow);

    private sealed class NativeGroup : IOpcMonitoringNativeGroup
    {
        private readonly IReadOnlyList<MonitoringPoint> _points;
        public int AddCalls { get; private set; }
        public int ReadCalls { get; private set; }
        public int DisposeCalls { get; private set; }
        public List<int> ReadHandleCounts { get; } = [];
        public IReadOnlyList<int> LastHandles { get; private set; } = [];
        public IReadOnlyList<OpcMonitoringItemRegistration>? Registrations { get; init; }
        public IReadOnlyList<OpcMonitoringNativeValue>? ReadValues { get; init; }
        public Exception? ReadException { get; init; }

        public NativeGroup(IReadOnlyList<MonitoringPoint> points) => _points = points;

        public IReadOnlyList<OpcMonitoringItemRegistration> AddItems(IReadOnlyList<string> itemIds)
        {
            AddCalls++;
            Assert.Equal(_points.Select(point => point.ItemId), itemIds);
            return Registrations ?? itemIds.Select((_, index) =>
                new OpcMonitoringItemRegistration(index + 100, null)).ToArray();
        }

        public IReadOnlyList<OpcMonitoringNativeValue> Read(IReadOnlyList<int> serverHandles)
        {
            ReadCalls++;
            LastHandles = serverHandles.ToArray();
            ReadHandleCounts.Add(serverHandles.Count);
            if (ReadException is not null) throw ReadException;
            return ReadValues ?? serverHandles.Select(handle =>
                new OpcMonitoringNativeValue(handle, 0xC0, DateTimeOffset.UnixEpoch, null)).ToArray();
        }

        public void Dispose() => DisposeCalls++;
    }
}
