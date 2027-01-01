using DComEasy.Core.Localization;
using static DComEasy.Core.Common.BackendText;
using System.Globalization;
using DComEasy.Core.Environment;

namespace DComEasy.Windows.Inspection;

internal static class RpcPortConfigurationParser
{
    internal static InspectionItem Parse(
        IReadOnlyList<string>? ports,
        string? portsInternetAvailable,
        string? useInternetPorts)
    {
        if (ports is null || ports.Count == 0)
        {
            return new InspectionItem(
                B("Category.Port"),
                B("Rpc.Range"),
                "49152-65535",
                InspectionStatus.Information,
                B("Rpc.DefaultRange"));
        }

        if (ports.Any(port => !IsValidRange(port)))
        {
            return new InspectionItem(
                B("Category.Port"),
                B("Rpc.Range"),
                string.Join(", ", ports),
                InspectionStatus.Failed,
                B("Rpc.InvalidRange"));
        }

        var available = string.Equals(portsInternetAvailable, "Y", StringComparison.OrdinalIgnoreCase);
        var used = string.Equals(useInternetPorts, "Y", StringComparison.OrdinalIgnoreCase);
        return new InspectionItem(
            B("Category.Port"),
            B("Rpc.Range"),
            string.Join(", ", ports),
            available && used ? InspectionStatus.Passed : InspectionStatus.Warning,
            B("Rpc.CustomRange", (object?)portsInternetAvailable ?? B("State.Unset"), (object?)useInternetPorts ?? B("State.Unset")));
    }

    private static bool IsValidRange(string value)
    {
        var parts = value.Split('-', StringSplitOptions.TrimEntries);
        if (parts.Length is < 1 or > 2
            || !TryPort(parts[0], out var start))
        {
            return false;
        }

        if (parts.Length == 1)
        {
            return true;
        }

        return TryPort(parts[1], out var end) && end >= start;
    }

    private static bool TryPort(string value, out int port) =>
        int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out port)
        && port is >= 1024 and <= 65535;
}
