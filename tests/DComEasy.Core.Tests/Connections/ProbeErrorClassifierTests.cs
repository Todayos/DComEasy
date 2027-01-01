using DComEasy.Core.Common;
using DComEasy.Core.Connections;

namespace DComEasy.Core.Tests.Connections;

public sealed class ProbeErrorClassifierTests
{
    [Theory]
    [InlineData(unchecked((int)0x80070005), "Probe.DiscoveryAccessDenied", "Probe.DiscoveryAccessCheck")]
    [InlineData(unchecked((int)0x800706BA), "Probe.DiscoveryUnavailable", "Probe.DiscoveryUnavailableCheck")]
    [InlineData(unchecked((int)0x80040154), "Probe.DiscoveryMissing", "Probe.DiscoveryMissingCheck")]
    public void Discovery_failures_explain_the_unmet_condition_and_target_server_action(
        int code, string messageKey, string suggestionKey)
    {
        var result = ProbeErrorClassifier.Classify(ProbeStage.ServerDiscovery, code, TimeSpan.Zero);
        Assert.Equal("Backend." + messageKey, result.MessageText?.Key);
        Assert.Equal("Backend." + suggestionKey, result.SuggestionText?.Key);
        var localizer = new DComEasy.Core.Localization.TextLocalizer();
        foreach (var language in new[] { "zh-CN", "en-US" })
        {
            var culture = System.Globalization.CultureInfo.GetCultureInfo(language);
            var advice = localizer.Render(result.SuggestionText!, culture);
            Assert.Contains("OPCEnum", advice);
            Assert.Contains("CLSID", advice);
            Assert.Contains(language == "zh-CN" ? "目标服务器" : "target server", advice);
            Assert.Contains("1.", advice);
            Assert.Contains("2.", advice);
            Assert.DoesNotContain("[Backend.", advice);
        }
        Assert.Equal(ErrorConfidence.Probable, result.Confidence);
    }

    [Fact]
    public void Port_defaults_to_135_and_accepts_a_custom_value()
    {
        Assert.Equal(135, new ConnectionProbeRequest("server", "Test.Server").Port);
        Assert.Equal(5000, new ConnectionProbeRequest("server", "Test.Server", port: 5000).Port);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(65536)]
    public void Invalid_ports_are_rejected(int port)
    {
        Assert.Throws<ArgumentException>(() => new ConnectionProbeRequest("server", "Test.Server", port: port));
    }

    [Fact]
    public void Request_allows_clsid_without_progid()
    {
        var clsid = Guid.NewGuid();

        var request = new ConnectionProbeRequest("opc-server", "", clsid);

        Assert.Equal("opc-server", request.Host);
        Assert.Equal(string.Empty, request.ProgId);
        Assert.Equal(clsid, request.Clsid);
    }

    [Fact]
    public void Request_requires_either_progid_or_clsid()
    {
        Assert.Throws<ArgumentException>(() =>
            new ConnectionProbeRequest("opc-server", "   "));
    }

    [Fact]
    public void Request_still_requires_host_when_clsid_is_present()
    {
        Assert.Throws<ArgumentException>(() =>
            new ConnectionProbeRequest(" ", "", Guid.NewGuid()));
    }

    [Fact]
    public void Existing_probe_stage_numeric_values_are_preserved()
    {
        Assert.Equal(0, (int)ProbeStage.Identity);
        Assert.Equal(6, (int)ProbeStage.Cleanup);
        Assert.True((int)ProbeStage.LocalAutomation > (int)ProbeStage.Cleanup);
        Assert.True((int)ProbeStage.Timeout > (int)ProbeStage.Cleanup);
    }

    [Theory]
    [InlineData(unchecked((int)0x80070005), ProbeStage.DcomActivation, "DCOM")]
    [InlineData(unchecked((int)0x800706BA), ProbeStage.RpcEndpoint, "RPC")]
    [InlineData(unchecked((int)0x80040154), ProbeStage.ClassResolution, "注册")]
    [InlineData(unchecked((int)0x80004002), ProbeStage.DcomActivation, "接口")]
    [InlineData(unchecked((int)0x80080005), ProbeStage.DcomActivation, "启动")]
    public void Maps_hresult_without_claiming_unique_cause(
        int hresult,
        ProbeStage stage,
        string expectedText)
    {
        var result = ProbeErrorClassifier.Classify(
            stage,
            hresult,
            TimeSpan.FromMilliseconds(25));

        Assert.False(result.Success);
        Assert.Equal(stage, result.Stage);
        Assert.Equal(ErrorConfidence.Probable, result.Confidence);
        Assert.Equal($"0x{unchecked((uint)hresult):X8}", result.Code);
        Assert.Contains(
            expectedText,
            result.Message + result.Suggestion,
            StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Unknown_hresult_is_preserved()
    {
        const int hresult = unchecked((int)0x81234567);

        var result = ProbeErrorClassifier.Classify(
            ProbeStage.DcomActivation,
            hresult,
            TimeSpan.Zero);

        Assert.Equal("0x81234567", result.Code);
        Assert.Equal(ErrorConfidence.Probable, result.Confidence);
    }

    [Theory]
    [InlineData(unchecked((int)0x80040154))]
    [InlineData(unchecked((int)0x80004002))]
    public void Opc_class_and_interface_errors_include_opcenum_guidance(int hresult)
    {
        var result = ProbeErrorClassifier.Classify(
            ProbeStage.ClassResolution,
            hresult,
            TimeSpan.Zero);

        Assert.Contains("OPCEnum", result.Suggestion, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Observed_dns_failure_is_confirmed()
    {
        var result = ProbeErrorClassifier.ObservedFailure(
            ProbeStage.NameResolution,
            "dns",
            "主机名解析失败",
            TimeSpan.Zero,
            "检查主机名和 DNS");

        Assert.Equal(ErrorConfidence.Confirmed, result.Confidence);
    }

    [Fact]
    public void Class_not_registered_distinguishes_local_automation_from_remote_activation()
    {
        const int classNotRegistered = unchecked((int)0x80040154);

        var local = ProbeErrorClassifier.Classify(
            ProbeStage.LocalAutomation,
            classNotRegistered,
            TimeSpan.Zero);
        var remote = ProbeErrorClassifier.Classify(
            ProbeStage.DcomActivation,
            classNotRegistered,
            TimeSpan.Zero);

        Assert.Contains("本机", local.Message + local.Suggestion);
        Assert.Contains("OPC.Automation", local.Message + local.Suggestion);
        Assert.Contains("远端", remote.Message + remote.Suggestion);
        Assert.DoesNotContain("本机 OPC.Automation", remote.Message + remote.Suggestion);
    }

    [Fact]
    public void Timeout_has_an_explicit_non_cleanup_stage()
    {
        var result = ProbeErrorClassifier.ObservedFailure(
            ProbeStage.Timeout,
            "timeout",
            "连接测试超时",
            TimeSpan.FromSeconds(60),
            null);

        Assert.Equal(ProbeStage.Timeout, result.Stage);
        Assert.NotEqual(ProbeStage.Cleanup, result.Stage);
    }
}
