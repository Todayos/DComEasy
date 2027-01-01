using DComEasy.Core.Monitoring;

namespace DComEasy.App.Monitoring;

public sealed record MonitoringEventSnapshot(
    Guid EventId,
    Guid TaskId,
    Guid RunId,
    string TaskName,
    MonitoringServer Server,
    IReadOnlyList<MonitoringPoint> Points,
    int SamplingIntervalSeconds,
    DateTimeOffset DetectionStartedAtUtc,
    MonitoringEventSeed Trigger,
    DateTimeOffset ActualStartUtc,
    DateTimeOffset ActualEndUtc,
    bool PreTriggerIncomplete,
    bool PostTriggerIncomplete,
    IReadOnlyList<MonitoringBatch> Batches,
    string OutputDirectory);

public sealed record MonitoringEventIndexEntry(
    Guid EventId,
    Guid TaskId,
    MonitoringEventState State,
    string? PdfPath = null,
    string? CsvPath = null,
    string? LastError = null,
    int RetryCount = 0,
    DateTimeOffset? GeneratedAtUtc = null,
    DateTimeOffset? TriggeredAtUtc = null,
    string? TaskName = null,
    bool PreTriggerIncomplete = false,
    bool PostTriggerIncomplete = false,
    string? EventDirectory = null,
    string? ReportLanguage = null);

public sealed record StoredMonitoringEvent(
    MonitoringEventSnapshot Snapshot,
    MonitoringEventIndexEntry Index);

internal sealed record MonitoringTaskFile(int SchemaVersion, MonitoringTaskDraft Task);
internal sealed record MonitoringEventSnapshotFile(int SchemaVersion, MonitoringEventSnapshot Snapshot);
internal sealed record MonitoringEventIndexFile(int SchemaVersion, MonitoringEventIndexEntry Index);
