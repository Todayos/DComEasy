using System.Collections;
using System.Reflection;
using System.Runtime.InteropServices;
using static DComEasy.Core.Common.BackendText;

namespace DComEasy.Windows.Network;

internal sealed class WindowsLocalFirewall : ILocalFirewall
{
    internal static InvalidOperationException PolicyError(string key, Exception error)
    {
        var cause = error.GetBaseException();
        var reason = (uint)cause.HResult switch
        {
            0x80070057 => B("Firewall.InvalidParameter"),
            0x80070005 => B("Firewall.AccessDenied"),
            _ => FromException(cause)
        };
        return TextException<InvalidOperationException>(B(key, $"0x{cause.HResult:X8}", reason), error);
    }

    public LocalFirewallState Read()
    {
        object? policy = null;
        object? rules = null;
        try
        {
            policy = Create("HNetCfg.FwPolicy2");
            var current = Convert.ToInt32(Get(policy, "CurrentProfileTypes"));
            var modify = Convert.ToInt32(Get(policy, "LocalPolicyModifyState"));
            var profiles = new[] { 1, 2, 4 }.Select(profile => new FirewallProfileState(profile,
                Convert.ToBoolean(Get(policy, "FirewallEnabled", profile)),
                Convert.ToBoolean(Get(policy, "BlockAllInboundTraffic", profile)),
                Convert.ToInt32(Get(policy, "DefaultInboundAction", profile)))).ToArray();
            rules = Get(policy, "Rules");
            var snapshots = new List<LocalFirewallRule>();
            foreach (var rule in (IEnumerable)rules)
            {
                try
                {
                    snapshots.Add(ReadRule(rule));
                }
                finally { Release(rule); }
            }
            return new(current, modify, profiles, snapshots);
        }
        catch (Exception error) when (error is TargetInvocationException or COMException or UnauthorizedAccessException)
        { throw PolicyError("Firewall.ReadFailed", error); }
        finally { Release(rules); Release(policy); }
    }

    public void Add(LocalFirewallRule definition)
    {
        object? policy = null;
        object? rules = null;
        object? rule = null;
        try
        {
            policy = Create("HNetCfg.FwPolicy2");
            rules = Get(policy, "Rules");
            rule = CreateRule(definition);
            rules.GetType().InvokeMember("Add", BindingFlags.InvokeMethod, null, rules, [rule]);
        }
        catch (Exception error) when (error is TargetInvocationException or COMException or UnauthorizedAccessException)
        { throw PolicyError("Firewall.AddFailed", error); }
        finally { Release(rule); Release(rules); Release(policy); }
    }

    public void Remove(string name)
    {
        object? policy = null;
        object? rules = null;
        try
        {
            policy = Create("HNetCfg.FwPolicy2");
            rules = Get(policy, "Rules");
            rules.GetType().InvokeMember("Remove", BindingFlags.InvokeMethod, null, rules, [name]);
        }
        catch (Exception error) when (error is TargetInvocationException or COMException or UnauthorizedAccessException)
        { throw PolicyError("Firewall.RemoveFailed", error); }
        finally { Release(rules); Release(policy); }
    }

    internal static LocalFirewallRule ReadRule(object rule)
    {
        var protocol = Convert.ToInt32(Get(rule, "Protocol"));
        return new(Text(rule, "Name"), Text(rule, "Grouping"),
            Convert.ToBoolean(Get(rule, "Enabled")), Convert.ToInt32(Get(rule, "Direction")),
            Convert.ToInt32(Get(rule, "Action")), protocol,
            protocol is 6 or 17 ? Text(rule, "LocalPorts") : "*",
            Convert.ToInt32(Get(rule, "Profiles")), Text(rule, "ApplicationName"),
            Text(rule, "ServiceName"), Text(rule, "RemoteAddresses"), Text(rule, "LocalAddresses"),
            protocol is 6 or 17 ? Text(rule, "RemotePorts") : "*", Text(rule, "InterfaceTypes"));
    }

    internal static object CreateRule(LocalFirewallRule definition)
    {
        object? rule = null;
        try
        {
            rule = Create("HNetCfg.FWRule");
            Set(rule, "Name", definition.Name);
            Set(rule, "Grouping", definition.Grouping);
            Set(rule, "Description", "Local inbound port rule created by DComEasy.");
            Set(rule, "Protocol", definition.Protocol);
            Set(rule, "LocalPorts", definition.LocalPorts);
            Set(rule, "RemotePorts", definition.RemotePorts);
            Set(rule, "LocalAddresses", definition.LocalAddresses);
            Set(rule, "RemoteAddresses", definition.RemoteAddresses);
            Set(rule, "Direction", definition.Direction);
            Set(rule, "Action", definition.Action);
            Set(rule, "Profiles", definition.Profiles);
            Set(rule, "InterfaceTypes", definition.InterfaceTypes);
            Set(rule, "Enabled", definition.Enabled);
            return rule;
        }
        catch { Release(rule); throw; }
    }

    private static object Create(string progId) => Activator.CreateInstance(Type.GetTypeFromProgID(progId, true)!)!;
    private static object Get(object value, string name, params object[] indices) =>
        value.GetType().InvokeMember(name, BindingFlags.GetProperty, null, value, indices)!;
    private static string Text(object value, string name) => Convert.ToString(Get(value, name)) ?? "";
    private static void Set(object value, string name, object property) =>
        value.GetType().InvokeMember(name, BindingFlags.SetProperty, null, value, [property]);
    private static void Release(object? value) { if (value is not null && Marshal.IsComObject(value)) Marshal.FinalReleaseComObject(value); }
}
