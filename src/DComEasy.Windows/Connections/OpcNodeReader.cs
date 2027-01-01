using System.Diagnostics;
using System.Globalization;
using System.Reflection;
using DComEasy.Core.Connections;
using static DComEasy.Core.Common.BackendText;

namespace DComEasy.Windows.Connections;

internal interface IOpcNodeAccess : IDisposable
{
    bool IsFlat { get; }
    IEnumerable<string> Names(bool branches);
    string ItemId(string name);
    void Down(string name);
    void Up();
    OpcNodeValue Read(string itemId);
}

internal static class OpcNodeReader
{
    // Bound both the UI tree and the escaped JSON response. Never silently claim a complete list.
    internal const int MaximumNodes = 10_000;
    private const int MaximumCharacters = 500_000;

    internal static OpcNodeResult Run(Func<IOpcNodeAccess> create, ConnectionProbeRequest request,
        CancellationToken token, int maximumNodes = MaximumNodes)
    {
        var nodes = new List<OpcNode>();
        var clock = Stopwatch.StartNew();
        var characters = 0;
        try
        {
            token.ThrowIfCancellationRequested();
            using var access = create();
            if (request.NodeOperation == OpcNodeOperation.Read)
            {
                if (request.ItemIds.Count == 0) return new(nodes, access.Read(request.ItemId!));
                var reads = new List<OpcItemReadResult>();
                foreach (var id in request.ItemIds.Distinct(StringComparer.Ordinal))
                {
                    token.ThrowIfCancellationRequested();
                    try { reads.Add(new(id, access.Read(id))); }
                    catch (OperationCanceledException) { throw; }
                    catch (Exception exception) { reads.Add(new(id, null, Error(exception))); }
                }
                return new(nodes) { ReadResults = reads };
            }
            foreach (var branch in request.BrowsePath)
            {
                token.ThrowIfCancellationRequested();
                access.Down(branch);
            }
            // Query only this directory. A branch's children are fetched on expansion.
            if (!access.IsFlat)
                foreach (var name in access.Names(branches: true)) Add(name, null);
            foreach (var name in access.Names(branches: false))
            {
                CheckLimit();
                Add(name, access.ItemId(name));
            }
            return new(nodes);

            void CheckLimit()
            {
                token.ThrowIfCancellationRequested();
                if (nodes.Count >= maximumNodes || clock.Elapsed > TimeSpan.FromSeconds(40))
                    throw new BrowseLimitException();
            }

            void Add(string name, string? itemId)
            {
                CheckLimit();
                characters += name.Length * 2 + (itemId?.Length ?? 0) + request.BrowsePath.Sum(part => part.Length);
                if (characters > MaximumCharacters || name.Length > 4096 || itemId?.Length > 4096)
                    throw new BrowseLimitException();
                nodes.Add(new(nodes.Count, null, name, itemId)
                {
                    BrowsePath = itemId is null ? [.. request.BrowsePath, name] : request.BrowsePath.ToArray()
                });
            }
        }
        catch (BrowseLimitException) { return new(nodes, Truncated: true); }
        catch (OperationCanceledException) { throw; }
        catch (Exception exception)
        {
            return new(nodes, Error: Error(exception));
        }
    }

    private static DComEasy.Core.Localization.LocalizedText Error(Exception exception)
    {
        while (exception is TargetInvocationException { InnerException: not null } invocation)
            exception = invocation.InnerException!;
        return B("Nodes.Failed", $"0x{exception.HResult:X8}", FromException(exception));
    }

    internal static string FormatValue(object? value)
    {
        var text = value is Array array
            ? "[" + string.Join(", ", array.Cast<object?>().Take(128).Select(FormatValue))
                + (array.Length > 128 ? ", …" : "") + "]"
            : value is bool state ? (state ? "1" : "0")
            : value is null ? "(null)" : Convert.ToString(value, CultureInfo.InvariantCulture) ?? "";
        return text.Length > 4096 ? text[..4096] + "…" : text;
    }

    private sealed class BrowseLimitException : Exception;
}
