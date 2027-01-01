namespace DComEasy.Windows.Inspection;

internal sealed record FirewallRuleSnapshot(
    string Name,
    bool Enabled,
    int Direction,
    int Action,
    int Protocol,
    string? LocalPorts,
    string? ServiceName,
    int Profiles);

internal static class FirewallRuleClassifier
{
    private const int Inbound = 1;
    private const int Allow = 1;
    private const int Tcp = 6;
    private const int AnyProtocol = 256;

    internal static bool IsRelevant(
        FirewallRuleSnapshot rule,
        int currentProfiles)
    {
        if (!rule.Enabled
            || rule.Direction != Inbound
            || rule.Action != Allow
            || rule.Protocol is not (Tcp or AnyProtocol)
            || (rule.Profiles & currentProfiles) == 0)
        {
            return false;
        }

        return ContainsPortOrRpc(rule.LocalPorts)
               || string.Equals(rule.ServiceName, "RpcSs", StringComparison.OrdinalIgnoreCase)
               || rule.Name.Contains("RPC", StringComparison.OrdinalIgnoreCase)
               || rule.Name.Contains("DCOM", StringComparison.OrdinalIgnoreCase);
    }

    private static bool ContainsPortOrRpc(string? localPorts)
    {
        if (string.IsNullOrWhiteSpace(localPorts))
        {
            return false;
        }

        return localPorts.Split(',', StringSplitOptions.TrimEntries)
            .Any(value => value == "135"
                          || value.Contains("RPC", StringComparison.OrdinalIgnoreCase));
    }
}
