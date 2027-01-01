using System.Globalization;
using DComEasy.Core.Connections;
using DComEasy.Core.Localization;
using DComEasy.Windows.Connections;

namespace DComEasy.Windows.Tests.Connections;

public sealed class ProbePipeLocalizationTests
{
    [Fact]
    public async Task Execution_context_and_original_failure_survive_the_child_protocol()
    {
        var context = new ProbeExecutionContext(Guid.NewGuid(), DateTimeOffset.UtcNow, DateTimeOffset.UtcNow,
            "CLIENT", @"CLIENT\opcuser", "S-1-5-21-1", 1234, "OPC.Automation.Connect / ProgID");
        var original = ProbeErrorClassifier.Classify(ProbeStage.DcomActivation, unchecked((int)0x80070005), TimeSpan.Zero)
            with { ExecutionContext = context, FailureDetail = "Access denied", CleanupCode = "0x80004005" };
        using var stream = new MemoryStream();
        await ProbePipeProtocol.WriteAsync(stream, original, default);
        stream.Position = 0;
        var received = await ProbePipeProtocol.ReadAsync<ConnectionProbeResult>(stream, default);
        Assert.Equal(context, received.ExecutionContext);
        Assert.Equal(original.FailureDetail, received.FailureDetail);
        Assert.Equal(original.CleanupCode, received.CleanupCode);
        Assert.Equal(original.Code, received.Code);
    }

    [Fact]
    public async Task Custom_port_and_network_checks_survive_the_child_protocol()
    {
        var request = new ConnectionProbeRequest("server", "Test.Server", port: 5000);
        NetworkCheckResult[] checks = [new("TCP 5000", true, DComEasy.Core.Common.BackendText.B("Probe.PortOpen"))];
        using var stream = new MemoryStream();
        await ProbePipeProtocol.WriteAsync(stream, request, default);
        await ProbePipeProtocol.WriteAsync(stream, checks, default);
        await ProbePipeProtocol.WriteAsync(stream, ProbeErrorClassifier.Succeeded(TimeSpan.Zero) with { NetworkChecks = checks }, default);
        stream.Position = 0;

        Assert.Equal(5000, (await ProbePipeProtocol.ReadAsync<ConnectionProbeRequest>(stream, default)).Port);
        var received = await ProbePipeProtocol.ReadAsync<NetworkCheckResult[]>(stream, default);
        Assert.Equal("TCP 5000", Assert.Single(received).Name);
        Assert.Equal("Reachable", new TextLocalizer().Render(received[0].Detail, CultureInfo.GetCultureInfo("en-US")));
        Assert.Equal("连接成功", new TextLocalizer().Render(received[0].Detail, CultureInfo.GetCultureInfo("zh-CN")));
        Assert.Single((await ProbePipeProtocol.ReadAsync<ConnectionProbeResult>(stream, default)).NetworkChecks);
    }

    [Fact]
    public async Task Nested_diagnosis_and_external_text_survive_the_actual_pipe_protocol()
    {
        const string external = @"设备返回：E:\现场\OPC.Automation {0}";
        var original = ProbeErrorClassifier.ObservedFailure(
            ProbeStage.NameResolution, "dns",
            DComEasy.Core.Common.BackendText.B("Probe.DnsFailed", external), TimeSpan.Zero,
            DComEasy.Core.Common.BackendText.B("Probe.DnsCheck"));
        using var stream = new MemoryStream();
        await ProbePipeProtocol.WriteAsync(stream, original, default);
        stream.Position = 0;
        var received = await ProbePipeProtocol.ReadAsync<ConnectionProbeResult>(stream, default);
        var localizer = new TextLocalizer();
        Assert.Equal("Host name resolution failed: " + external,
            localizer.Render(received.MessageText!, CultureInfo.GetCultureInfo("en-US")));
        Assert.Equal("主机名解析失败：" + external,
            localizer.Render(received.MessageText!, CultureInfo.GetCultureInfo("zh-CN")));
        Assert.Equal(original.Confidence, received.Confidence);
        Assert.Equal("dns", received.Code);
    }

    [Fact]
    public async Task Probe_result_crosses_pipe_with_resource_metadata_for_parent_language()
    {
        var original = ProbeErrorClassifier.Classify(ProbeStage.LocalAutomation, unchecked((int)0x80040154), TimeSpan.Zero);
        using var stream = new MemoryStream();
        await ProbePipeProtocol.WriteAsync(stream, original, CancellationToken.None);
        stream.Position = 0;
        var received = await ProbePipeProtocol.ReadAsync<ConnectionProbeResult>(stream, CancellationToken.None);
        var message = Assert.IsType<LocalizedText>(received.GetType().GetProperty("MessageText")?.GetValue(received));
        var rendered = new TextLocalizer().Render(message, CultureInfo.GetCultureInfo("en-US"));
        Assert.Contains("OPC.Automation", rendered);
        Assert.DoesNotMatch("[\\p{IsCJKUnifiedIdeographs}]", rendered);
        Assert.Equal(original.Code, received.Code);
        Assert.Equal(original.Stage, received.Stage);
        Assert.Equal(original.Confidence, received.Confidence);
    }
}
