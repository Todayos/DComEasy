using DComEasy.Core.Common;

namespace DComEasy.Windows.Connections;

public sealed record ProbeChildOptions(
    string PipeName,
    string Nonce,
    SidValue ExpectedSid,
    ProbeOperationKind Operation = ProbeOperationKind.Connection);

public enum ProbeOperationKind
{
    Connection,
    Discovery,
    Monitoring
}

public static class ProbeCommandLine
{
    public static IReadOnlyList<string> Build(
        string pipeName,
        string nonce,
        string expectedSid,
        ProbeOperationKind operation = ProbeOperationKind.Connection)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(pipeName);
        ArgumentException.ThrowIfNullOrWhiteSpace(nonce);
        _ = SidValue.Parse(expectedSid);
        return
        [
            operation switch
            {
                ProbeOperationKind.Discovery => "--discover-opc",
                ProbeOperationKind.Monitoring => "--monitor",
                _ => "--probe"
            },
            "--pipe", pipeName,
            "--nonce", nonce,
            "--expected-sid", expectedSid
        ];
    }

    public static bool TryParse(
        IReadOnlyList<string> args,
        out ProbeChildOptions? options)
    {
        options = null;
        if (args.Count != 7
            || !(string.Equals(args[0], "--probe", StringComparison.Ordinal)
                 || string.Equals(args[0], "--discover-opc", StringComparison.Ordinal)
                 || string.Equals(args[0], "--monitor", StringComparison.Ordinal))
            || !string.Equals(args[1], "--pipe", StringComparison.Ordinal)
            || !string.Equals(args[3], "--nonce", StringComparison.Ordinal)
            || !string.Equals(args[5], "--expected-sid", StringComparison.Ordinal))
        {
            return false;
        }

        try
        {
            options = new ProbeChildOptions(
                args[2],
                args[4],
                SidValue.Parse(args[6]),
                string.Equals(args[0], "--discover-opc", StringComparison.Ordinal)
                    ? ProbeOperationKind.Discovery
                    : string.Equals(args[0], "--monitor", StringComparison.Ordinal)
                        ? ProbeOperationKind.Monitoring
                        : ProbeOperationKind.Connection);
            return !string.IsNullOrWhiteSpace(options.PipeName)
                   && !string.IsNullOrWhiteSpace(options.Nonce);
        }
        catch (FormatException)
        {
            return false;
        }
    }
}
