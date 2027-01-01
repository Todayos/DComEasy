using System.Runtime.InteropServices;
using System.Reflection;
using DComEasy.Core.Common;
using DComEasy.Core.Localization;
using DComEasy.Windows.Network;

namespace DComEasy.Windows.Tests.Connections;

public sealed class WindowsLocalFirewallTests
{
    [Theory]
    [InlineData(0x80070057u, "参数", "parameter")]
    [InlineData(0x80070005u, "权限", "access")]
    [InlineData(0x80004005u, "system detail", "system detail")]
    public void Firewall_errors_show_the_inner_code_and_localized_cause(uint code, string chinese, string english)
    {
        var failure = new TargetInvocationException(new COMException("system detail", (int)code));
        var error = WindowsLocalFirewall.PolicyError("Firewall.AddFailed", failure);
        Assert.Same(failure, error.InnerException);
        var result = BackendText.FromException(error);
        foreach (var (language, cause) in new[] { ("zh-CN", chinese), ("en-US", english) })
        {
            var text = new TextLocalizer().Render(result, System.Globalization.CultureInfo.GetCultureInfo(language));
            Assert.Contains($"0x{code:X8}", text);
            Assert.Contains(cause, text, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("target of an invocation", text);
        }
    }

    [Theory]
    [InlineData(6)]
    [InlineData(17)]
    public void Detached_windows_rule_roundtrips_the_requested_port_and_scope(int protocol)
    {
        if (!OperatingSystem.IsWindows()) return;
        var expected = new LocalFirewallRule("DComEasy test - detached", "DComEasy.PortRules", true,
            1, 1, protocol, "5000", 2, "", "", "*");
        var rule = WindowsLocalFirewall.CreateRule(expected);
        try { Assert.Equal(expected, WindowsLocalFirewall.ReadRule(rule)); }
        finally { Marshal.FinalReleaseComObject(rule); }
    }

    [Fact]
    public void Local_firewall_can_be_read_without_writing_rules()
    {
        if (!OperatingSystem.IsWindows()) return;
        var state = new WindowsLocalFirewall().Read();
        Assert.Contains(state.Profiles, profile => profile.Profile == 2);
        Assert.All(state.Rules, rule => Assert.NotNull(rule.Name));
    }
}
