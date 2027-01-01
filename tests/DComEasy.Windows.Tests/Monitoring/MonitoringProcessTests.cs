using System.Buffers.Binary;
using DComEasy.Core.Common;
using DComEasy.Windows.Connections;
using DComEasy.Windows.Monitoring;

namespace DComEasy.Windows.Tests.Monitoring;

public sealed class MonitoringProcessTests
{
    [Fact]
    public void Monitor_command_line_round_trips_the_secure_pipe_parameters()
    {
        var arguments = ProbeCommandLine.Build("pipe-name", "NONCE", "S-1-5-21-1-2-3-1001",
            ProbeOperationKind.Monitoring);

        Assert.Equal("--monitor", arguments[0]);
        Assert.True(ProbeCommandLine.TryParse(arguments, out var options));
        Assert.Equal(ProbeOperationKind.Monitoring, options!.Operation);
        Assert.Equal("pipe-name", options.PipeName);
        Assert.Equal("NONCE", options.Nonce);
    }

    [Fact]
    public async Task Monitoring_protocol_supports_multiple_messages_on_one_stream()
    {
        await using var stream = new MemoryStream();
        await MonitoringPipeProtocol.WriteAsync(stream, new MonitoringPipeCommand(MonitoringCommandKind.Read, 1,
            DateTimeOffset.UnixEpoch), default);
        await MonitoringPipeProtocol.WriteAsync(stream, new MonitoringPipeCommand(MonitoringCommandKind.Read, 2,
            DateTimeOffset.UnixEpoch.AddSeconds(1)), default);
        stream.Position = 0;

        var first = await MonitoringPipeProtocol.ReadAsync<MonitoringPipeCommand>(stream, default);
        var second = await MonitoringPipeProtocol.ReadAsync<MonitoringPipeCommand>(stream, default);

        Assert.Equal(1, first.RoundId);
        Assert.Equal(2, second.RoundId);
    }

    [Fact]
    public async Task Monitoring_protocol_rejects_a_declared_message_larger_than_its_limit()
    {
        await using var stream = new MemoryStream();
        var length = new byte[4];
        BinaryPrimitives.WriteInt32LittleEndian(length, MonitoringPipeProtocol.MaximumMessageBytes + 1);
        await stream.WriteAsync(length);
        stream.Position = 0;

        await Assert.ThrowsAsync<InvalidDataException>(() =>
            MonitoringPipeProtocol.ReadAsync<MonitoringPipeCommand>(stream, default));
    }
}
