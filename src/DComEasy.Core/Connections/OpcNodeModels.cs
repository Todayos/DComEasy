using DComEasy.Core.Localization;

namespace DComEasy.Core.Connections;

public enum OpcNodeOperation { None, Browse, Read }

public sealed record OpcNode(int Id, int? ParentId, string Name, string? ItemId)
{
    public IReadOnlyList<string> BrowsePath { get; init; } = [];
}

public sealed record OpcNodeValue(string ItemId, string Value, int Quality, DateTimeOffset? Timestamp);
public sealed record OpcItemReadResult(string ItemId, OpcNodeValue? Value, LocalizedText? Error = null);

public sealed record OpcNodeResult(
    IReadOnlyList<OpcNode> Nodes,
    OpcNodeValue? Value = null,
    LocalizedText? Error = null,
    bool Truncated = false)
{
    public IReadOnlyList<OpcItemReadResult> ReadResults { get; init; } = [];
}
