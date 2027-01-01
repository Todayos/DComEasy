using DComEasy.Core.Common;
using DComEasy.Core.Monitoring;
using DComEasy.Core.Users;

namespace DComEasy.Core.Tests.Monitoring;

public sealed class MonitoringTrendPreviewTests
{
    [Fact]
    public async Task Preview_collects_all_points_without_enabling_triggers_and_disposes_its_session()
    {
        var server = new MonitoringServer("server", 135, "Test.Opc", null);
        var draft = new MonitoringTaskDraft(Guid.NewGuid(), "preview", [new("A", "A"), new("B", "B")], 1,
            new(true, "A", NumericComparison.LessThan, .9), 30, 30, "", DateTimeOffset.UtcNow, server);
        var launcher = new PreviewLauncher();
        var context = new MonitoringConnectionContext(server, new LocalCredential("user", "secret"), SidValue.Parse("S-1-5-21-1-2-3-1001"));
        var preview = await MonitoringTrendPreview.StartAsync(launcher, draft, context, CancellationToken.None);
        try
        {
            await launcher.Read.Task.WaitAsync(TimeSpan.FromSeconds(3));
            Assert.Null(launcher.Definition!.TriggerRule);
            Assert.Equal(new[] { "A", "B" }, launcher.Definition.Points.Select(point => point.ItemId));
            Assert.Equal(1, launcher.Definition.SamplingIntervalSeconds);
            Assert.Equal("user", launcher.User);
            Assert.True(draft.Trigger!.Enabled);
        }
        finally { await preview.DisposeAsync(); }
        Assert.True(launcher.Disposed);
    }

    private sealed class PreviewLauncher : IMonitoringSessionLauncher, IMonitoringSession
    {
        public MonitoringTaskDefinition? Definition { get; private set; }
        public string? User { get; private set; }
        public bool Disposed { get; private set; }
        public TaskCompletionSource Read { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public Task<IMonitoringSession> StartAsync(LocalCredential credential, SidValue sid, MonitoringTaskDefinition definition, CancellationToken token)
        { Definition = definition; User = credential.UserName; return Task.FromResult<IMonitoringSession>(this); }
        public Task<MonitoringBatch> ReadAsync(long round, DateTimeOffset at, CancellationToken token)
        {
            Read.TrySetResult();
            return Task.FromResult(new MonitoringBatch(Definition!.TaskId, Guid.NewGuid(), round, at, at,
                Definition.Points.Select(point => new MonitoringSample(round, at, at, point.ItemId, "0.5", "Double", .5, 0xC0, at, null)).ToArray()));
        }
        public ValueTask DisposeAsync() { Disposed = true; return ValueTask.CompletedTask; }
    }
}
