using DComEasy.Core.Common;
using DComEasy.Core.Users;

namespace DComEasy.Core.Connections;

public enum OpcServerRegistrationCategory
{
    Da10,
    Da20,
    Da30
}

public sealed record OpcServerDiscoveryRequest
{
    public OpcServerDiscoveryRequest(string host, int port = 135)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(host);
        if (host.Length > 255 || host.Any(char.IsControl))
            throw BackendText.TextException<ArgumentException>(BackendText.B("Validation.Input"), nameof(host));
        if (port is < 1 or > 65535)
            throw BackendText.TextException<ArgumentException>(BackendText.B("Probe.InvalidPort"), nameof(port));
        Host = host.Trim();
        Port = port;
    }

    public string Host { get; }
    public int Port { get; }
}

public sealed record OpcServerDescriptor
{
    public OpcServerDescriptor(string displayName, string progId, string? versionIndependentProgId,
        Guid clsid, IReadOnlyList<OpcServerRegistrationCategory> categories)
    {
        DisplayName = displayName?.Trim() ?? string.Empty;
        ProgId = progId?.Trim() ?? string.Empty;
        VersionIndependentProgId = string.IsNullOrWhiteSpace(versionIndependentProgId)
            ? null : versionIndependentProgId.Trim();
        Clsid = clsid;
        Categories = categories.Distinct().OrderBy(category => category).ToArray();
    }

    public string DisplayName { get; }
    public string ProgId { get; }
    public string? VersionIndependentProgId { get; }
    public Guid Clsid { get; }
    public IReadOnlyList<OpcServerRegistrationCategory> Categories { get; }
}

public sealed record OpcServerDiscoveryIssue(
    OpcServerRegistrationCategory? Category,
    string Code,
    string Message);

public sealed record OpcServerDiscoveryResult(
    IReadOnlyList<OpcServerDescriptor> Servers,
    IReadOnlyList<NetworkCheckResult> NetworkChecks,
    IReadOnlyList<OpcServerDiscoveryIssue> Issues,
    TimeSpan Elapsed,
    bool Truncated);

public interface IOpcServerDiscoveryLauncher
{
    Task<OperationResult<OpcServerDiscoveryResult>> RunAsync(
        LocalCredential credential,
        SidValue expectedSid,
        OpcServerDiscoveryRequest request,
        CancellationToken cancellationToken);
}
