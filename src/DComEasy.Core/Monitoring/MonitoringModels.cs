namespace DComEasy.Core.Monitoring;

public enum NumericComparison
{
    LessThan,
    LessThanOrEqual,
    GreaterThan,
    GreaterThanOrEqual,
    Equal
}

public enum MonitoringCollectionState
{
    Waiting,
    Starting,
    Collecting,
    Faulted,
    NotStarted,
    Stopped
}

public enum MonitoringDetectionState
{
    NotStarted,
    Detecting,
    CollectingPostTrigger,
    Stopped
}

public enum MonitoringEventState
{
    Collecting,
    PendingReport,
    PartiallyGenerated,
    Completed,
    Failed
}

public sealed record MonitoringServer
{
    public MonitoringServer(string host, int port, string progId, Guid? clsid)
    {
        Host = host?.Trim() ?? string.Empty;
        Port = port;
        ProgId = progId?.Trim() ?? string.Empty;
        Clsid = clsid;
    }

    public string Host { get; init; }
    public int Port { get; init; }
    public string ProgId { get; init; }
    public Guid? Clsid { get; init; }

    public string Identity => $"{Host.ToUpperInvariant()}|{Port}|{Clsid?.ToString("D") ?? ProgId.ToUpperInvariant()}";
}

public sealed record MonitoringPoint(string Name, string ItemId);

public sealed record NumericTriggerRule(
    string ItemId,
    NumericComparison Comparison,
    double Threshold);

public sealed record MonitoringTaskDefinition(
    Guid TaskId,
    string Name,
    MonitoringServer Server,
    IReadOnlyList<MonitoringPoint> Points,
    int SamplingIntervalSeconds,
    NumericTriggerRule? TriggerRule,
    int PreTriggerSeconds,
    int PostTriggerSeconds,
    string OutputDirectory,
    string UserName,
    DateTimeOffset CreatedAtUtc);

public sealed record MonitoringSample(
    long RoundId,
    DateTimeOffset RoundStartedAtUtc,
    DateTimeOffset SampledAtUtc,
    string ItemId,
    string DisplayValue,
    string RawType,
    double? NumericValue,
    int Quality,
    DateTimeOffset? OpcTimestamp,
    string? Error)
{
    public bool IsUsable => string.IsNullOrEmpty(Error)
        && NumericValue is { } number
        && double.IsFinite(number)
        && (Quality & 0xC0) == 0xC0;
}

public sealed record MonitoringBatch(
    Guid TaskId,
    Guid? RunId,
    long RoundId,
    DateTimeOffset RoundStartedAtUtc,
    DateTimeOffset SampledAtUtc,
    IReadOnlyList<MonitoringSample> Samples);

public sealed record MonitoringRunState(
    Guid TaskId,
    Guid? RunId,
    MonitoringCollectionState CollectionState,
    MonitoringDetectionState DetectionState,
    DateTimeOffset? DetectionStartedAtUtc,
    DateTimeOffset? LastSampledAtUtc,
    DateTimeOffset? LastTriggeredAtUtc,
    string? Error)
{
    public DateTimeOffset? TaskStartedAtUtc { get; init; }
}
