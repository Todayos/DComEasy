using DComEasy.Windows.Inspection;

namespace DComEasy.Windows.Tests.Inspection;

public sealed class FirewallRuleClassifierTests
{
    [Fact]
    public void Enabled_inbound_tcp_135_allow_rule_is_relevant()
    {
        var rule = new FirewallRuleSnapshot(
            "RPC Endpoint Mapper", true, 1, 1, 6, "135", null, 7);

        Assert.True(FirewallRuleClassifier.IsRelevant(rule, currentProfiles: 4));
    }

    [Fact]
    public void Disabled_or_block_rules_are_not_reported_as_allowing_dcom()
    {
        var disabled = new FirewallRuleSnapshot("RPC", false, 1, 1, 6, "135", null, 7);
        var block = new FirewallRuleSnapshot("RPC", true, 1, 0, 6, "135", null, 7);

        Assert.False(FirewallRuleClassifier.IsRelevant(disabled, 1));
        Assert.False(FirewallRuleClassifier.IsRelevant(block, 1));
    }

    [Fact]
    public void Rpc_service_rule_is_relevant_for_active_profile()
    {
        var rule = new FirewallRuleSnapshot(
            "Remote Service Management", true, 1, 1, 256, "RPC", "RpcSs", 2);

        Assert.True(FirewallRuleClassifier.IsRelevant(rule, currentProfiles: 2));
        Assert.False(FirewallRuleClassifier.IsRelevant(rule, currentProfiles: 4));
    }
}
