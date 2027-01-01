using DComEasy.Core.Common;
using DComEasy.Core.Users;

namespace DComEasy.Core.Monitoring;

public sealed record MonitoringTriggerDraft(bool Enabled, string? ItemId, NumericComparison Comparison, double? Threshold);

public sealed record MonitoringTaskDraft(
    Guid TaskId, string Name, IReadOnlyList<MonitoringPoint> Points, int SamplingIntervalSeconds,
    MonitoringTriggerDraft? Trigger, int PreTriggerSeconds, int PostTriggerSeconds,
    string OutputDirectory, DateTimeOffset CreatedAtUtc, MonitoringServer? PointSourceServer = null)
{
    public static MonitoringTaskDraft FromDefinition(MonitoringTaskDefinition task) => new(
        task.TaskId, task.Name, task.Points.ToArray(), task.SamplingIntervalSeconds,
        task.TriggerRule is { } rule ? new(true, rule.ItemId, rule.Comparison, rule.Threshold) : null,
        task.PreTriggerSeconds, task.PostTriggerSeconds, task.OutputDirectory, task.CreatedAtUtc, task.Server);
}

// Only held in memory; never persisted alongside task drafts or report data.
public sealed record MonitoringConnectionContext(MonitoringServer Server, LocalCredential Credential, SidValue Sid);
