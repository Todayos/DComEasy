using DComEasy.Core.Common;
using DComEasy.Core.Users;
using DComEasy.Core.Localization;
using System.Text.Json.Serialization;

namespace DComEasy.Core.Connections;

public enum ProbeStage
{
    Identity,
    NameResolution,
    RpcEndpoint,
    ClassResolution,
    DcomActivation,
    ServerStatus,
    Cleanup,
    // Appended to preserve the serialized numeric values of existing stages.
    LocalAutomation,
    Timeout,
    ServerDiscovery
}

public sealed record ConnectionProbeRequest
{
    public static TimeSpan TestTimeout { get; } = TimeSpan.FromSeconds(30);

    public ConnectionProbeRequest(string host, string progId, Guid? clsid = null, int port = 135,
        OpcNodeOperation nodeOperation = OpcNodeOperation.None, string? itemId = null,
        IReadOnlyList<string>? browsePath = null, IReadOnlyList<string>? itemIds = null)
    {
        if (!Enum.IsDefined(nodeOperation)) throw new ArgumentOutOfRangeException(nameof(nodeOperation));
        if (nodeOperation == OpcNodeOperation.Read && itemIds is not { Count: > 0 }) ValidateText(itemId!, nameof(itemId), 4096);
        if (browsePath is { Count: > 64 } || itemIds is { Count: > 64 }) throw new ArgumentOutOfRangeException(nameof(browsePath));
        foreach (var part in browsePath ?? []) ValidateText(part, nameof(browsePath), 4096);
        foreach (var id in itemIds ?? []) ValidateText(id, nameof(itemIds), 4096);
        BrowsePath = browsePath?.ToArray() ?? [];
        ItemIds = itemIds?.ToArray() ?? [];
        NodeOperation = nodeOperation;
        ItemId = itemId;
        if (port is < 1 or > 65535)
            throw BackendText.TextException<ArgumentException>(BackendText.B("Probe.InvalidPort"), nameof(port));
        ValidateText(host, nameof(host), 255);
        if (clsid is null)
        {
            ValidateText(progId, nameof(progId), 255);
        }
        else if (!string.IsNullOrWhiteSpace(progId))
        {
            ValidateText(progId, nameof(progId), 255);
        }

        Host = host.Trim();
        ProgId = progId?.Trim() ?? string.Empty;
        Clsid = clsid;
        Port = port;
    }

    public string Host { get; }

    public string ProgId { get; }

    public int Port { get; }

    // One isolated COM activation per process so the observed socket has a single owner.
    public bool InspectRpcPort { get; init; }

    public OpcNodeOperation NodeOperation { get; }
    public string? ItemId { get; }
    public IReadOnlyList<string> BrowsePath { get; }
    public IReadOnlyList<string> ItemIds { get; }

    public ConnectionProbeRequest ForNodes(OpcNodeOperation operation, string? itemId = null,
        IReadOnlyList<string>? browsePath = null, IReadOnlyList<string>? itemIds = null) =>
        new(Host, ProgId, Clsid, Port, operation, itemId, browsePath, itemIds);

    /// <summary>
    /// Gets the explicit remote COM class identifier. When present, probing uses
    /// this value directly and does not use <see cref="ProgId"/>.
    /// </summary>
    public Guid? Clsid { get; }

    private static void ValidateText(string value, string parameterName, int maxLength)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(value, parameterName);
        if (value.Length > maxLength || value.Any(char.IsControl))
        {
            throw BackendText.TextException<ArgumentException>(BackendText.B("Validation.Input"), parameterName);
        }
    }
}

[method: JsonConstructor]
public sealed record ConnectionProbeResult(
    bool Success,
    ProbeStage Stage,
    TimeSpan Elapsed,
    string? Code,
    string Message,
    ErrorConfidence Confidence,
    string? Suggestion)
{
    public Guid? ResolvedClsid { get; init; }
    public RpcConnection? RpcConnection { get; init; }
    public ProbeExecutionContext? ExecutionContext { get; init; }
    public string? FailureDetail { get; init; }
    public string? CleanupCode { get; init; }
    public OpcNodeResult? NodeResult { get; init; }
    public IReadOnlyList<NetworkCheckResult> NetworkChecks { get; init; } = [];
    public IReadOnlyList<string> VerifiedInterfaces { get; init; } = [];
    public LocalizedText? MessageText { get; init; }
    public LocalizedText? SuggestionText { get; init; }

    public ConnectionProbeResult(bool Success, ProbeStage Stage, TimeSpan Elapsed, string? Code,
        object Message, ErrorConfidence Confidence, object? Suggestion)
        : this(Success, Stage, Elapsed, Code, BackendText.Legacy(Message), Confidence,
            Suggestion is null ? null : BackendText.Legacy(Suggestion))
    {
        MessageText = BackendText.AsText(Message);
        SuggestionText = Suggestion is null ? null : BackendText.AsText(Suggestion);
    }
}

public sealed record NetworkCheckResult(string Name, bool Success, LocalizedText Detail);

public sealed record RpcConnection(int Port, bool Connected);

public interface IConnectionProbeLauncher
{
    Task<OperationResult<ConnectionProbeResult>> RunAsync(
        LocalCredential credential,
        SidValue expectedSid,
        ConnectionProbeRequest request,
        CancellationToken cancellationToken);
}

public sealed record ProbeExecutionContext(Guid AttemptId, DateTimeOffset StartedAt, DateTimeOffset FinishedAt,
    string ClientMachine, string LocalAccount, string LocalSid, int ProcessId, string ActivationPath);
