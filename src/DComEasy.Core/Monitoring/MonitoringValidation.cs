namespace DComEasy.Core.Monitoring;

public enum MonitoringTrendPreviewIssue
{
    None,
    MissingPoints,
    MissingHost,
    InvalidHost,
    InvalidPort,
    MissingServerId,
    InvalidServerId,
    InvalidClsid,
    MissingCredentials,
    ServerMismatch
}

public static class MonitoringValidation
{
    public const int MaximumWindowSeconds = 60;

    public static MonitoringTrendPreviewIssue CheckTrendPreview(MonitoringTaskDraft draft,
        string host, string portText, string progId, string clsidText, string userName, string password)
    {
        ArgumentNullException.ThrowIfNull(draft);
        if (draft.Points.Count == 0) return MonitoringTrendPreviewIssue.MissingPoints;
        if (string.IsNullOrWhiteSpace(host)) return MonitoringTrendPreviewIssue.MissingHost;
        if (host.Length > 255 || host.Any(char.IsControl)) return MonitoringTrendPreviewIssue.InvalidHost;
        if (!int.TryParse(portText?.Trim(), out var port) || port is < 1 or > 65535)
            return MonitoringTrendPreviewIssue.InvalidPort;
        var clsid = (Guid?)null;
        if (!string.IsNullOrWhiteSpace(clsidText))
        {
            if (!Guid.TryParse(clsidText, out var parsed)) return MonitoringTrendPreviewIssue.InvalidClsid;
            clsid = parsed;
        }
        if (clsid is null && string.IsNullOrWhiteSpace(progId)) return MonitoringTrendPreviewIssue.MissingServerId;
        if (progId?.Length > 255 || progId?.Any(char.IsControl) == true)
            return MonitoringTrendPreviewIssue.InvalidServerId;
        if (string.IsNullOrWhiteSpace(userName) || string.IsNullOrEmpty(password))
            return MonitoringTrendPreviewIssue.MissingCredentials;
        var current = new MonitoringServer(host, port, progId ?? string.Empty, clsid);
        if (draft.PointSourceServer is { } source && source.Identity != current.Identity)
            return MonitoringTrendPreviewIssue.ServerMismatch;
        return MonitoringTrendPreviewIssue.None;
    }

    public static void ValidateDraft(MonitoringTaskDraft draft, IReadOnlyCollection<MonitoringTaskDraft> existing)
    {
        ArgumentNullException.ThrowIfNull(draft);
        ArgumentNullException.ThrowIfNull(existing);
        if (draft.TaskId == Guid.Empty) throw new ArgumentException("Task identity cannot be empty.", "TaskId");
        if (string.IsNullOrWhiteSpace(draft.Name)) throw new ArgumentException("Task name is required.", "Name");
        if (existing.Any(item => item.TaskId != draft.TaskId && string.Equals(item.Name.Trim(), draft.Name.Trim(), StringComparison.OrdinalIgnoreCase)))
            throw new ArgumentException("Task name must be unique.", "Name");
        ValidatePoints(draft.Points, allowEmpty: true);
        if (draft.PointSourceServer is { } source) ValidateServer(source);
        if (draft.SamplingIntervalSeconds is < 1 or > 3600) throw new ArgumentOutOfRangeException("SamplingIntervalSeconds");
        if (draft.PreTriggerSeconds is < 0 or > MaximumWindowSeconds) throw new ArgumentOutOfRangeException("PreTriggerSeconds");
        if (draft.PostTriggerSeconds is < 0 or > MaximumWindowSeconds) throw new ArgumentOutOfRangeException("PostTriggerSeconds");
        if (draft.Trigger is { } trigger && (!Enum.IsDefined(trigger.Comparison)
            || trigger.Threshold is { } threshold && !double.IsFinite(threshold)
            || !string.IsNullOrEmpty(trigger.ItemId) && !draft.Points.Any(point => point.ItemId == trigger.ItemId)))
            throw new ArgumentException("Trigger must reference a task point and a finite threshold when provided.", "Trigger");
    }

    public static MonitoringTaskDefinition Resolve(MonitoringTaskDraft draft, MonitoringConnectionContext context)
    {
        ValidateDraft(draft, []);
        ArgumentNullException.ThrowIfNull(context);
        ValidateServer(context.Server);
        if (draft.Points.Count == 0) throw new ArgumentException("Add at least one point before starting the task.", "Points");
        if (draft.PointSourceServer is { } source && source.Identity != context.Server.Identity)
            throw new ArgumentException("The current OPC server does not match the task point source.", "PointSourceServer");
        NumericTriggerRule? rule = null;
        if (draft.Trigger is { Enabled: true } trigger)
        {
            if (string.IsNullOrWhiteSpace(trigger.ItemId) || trigger.Threshold is null)
                throw new ArgumentException("Select a trigger point and enter a threshold before starting.", "Trigger");
            rule = new(trigger.ItemId, trigger.Comparison, trigger.Threshold.Value);
        }
        var definition = new MonitoringTaskDefinition(draft.TaskId, draft.Name, context.Server,
            draft.Points.ToArray(), draft.SamplingIntervalSeconds, rule, draft.PreTriggerSeconds,
            draft.PostTriggerSeconds, draft.OutputDirectory, context.Credential.UserName, draft.CreatedAtUtc);
        Validate(definition, []);
        return definition;
    }

    public static void Validate(
        MonitoringTaskDefinition definition,
        IReadOnlyCollection<MonitoringTaskDefinition> existing)
    {
        ArgumentNullException.ThrowIfNull(definition);
        ArgumentNullException.ThrowIfNull(existing);

        if (definition.TaskId == Guid.Empty)
            throw new ArgumentException("Task identity cannot be empty.", nameof(definition.TaskId));
        if (string.IsNullOrWhiteSpace(definition.Name))
            throw new ArgumentException("Task name is required.", nameof(definition.Name));
        if (existing.Any(item => item.TaskId != definition.TaskId
            && string.Equals(item.Name.Trim(), definition.Name.Trim(), StringComparison.OrdinalIgnoreCase)))
            throw new ArgumentException("Task name must be unique.", nameof(definition.Name));

        ValidateServer(definition.Server);
        ValidatePoints(definition.Points);

        if (definition.SamplingIntervalSeconds is < 1 or > 3600)
            throw new ArgumentOutOfRangeException(nameof(definition.SamplingIntervalSeconds));
        if (definition.PreTriggerSeconds is < 0 or > MaximumWindowSeconds)
            throw new ArgumentOutOfRangeException(nameof(definition.PreTriggerSeconds));
        if (definition.PostTriggerSeconds is < 0 or > MaximumWindowSeconds)
            throw new ArgumentOutOfRangeException(nameof(definition.PostTriggerSeconds));

        if (definition.TriggerRule is { } rule)
        {
            if (!Enum.IsDefined(rule.Comparison)
                || !double.IsFinite(rule.Threshold)
                || !definition.Points.Any(point => string.Equals(point.ItemId, rule.ItemId, StringComparison.Ordinal)))
                throw new ArgumentException("Trigger rule must reference a task point and a finite threshold.", nameof(definition.TriggerRule));
            if (string.IsNullOrWhiteSpace(definition.OutputDirectory))
                throw new ArgumentException("Report output directory is required when a trigger is configured.", nameof(definition.OutputDirectory));
        }
    }

    private static void ValidateServer(MonitoringServer server)
    {
        ArgumentNullException.ThrowIfNull(server);
        if (string.IsNullOrWhiteSpace(server.Host))
            throw new ArgumentException("Server host is required.", nameof(MonitoringTaskDefinition.Server));
        if (server.Port is < 1 or > 65535)
            throw new ArgumentOutOfRangeException(nameof(MonitoringTaskDefinition.Server));
        if (server.Clsid is null && string.IsNullOrWhiteSpace(server.ProgId))
            throw new ArgumentException("Server ProgID or CLSID is required.", nameof(MonitoringTaskDefinition.Server));
    }

    private static void ValidatePoints(IReadOnlyList<MonitoringPoint> points, bool allowEmpty = false)
    {
        ArgumentNullException.ThrowIfNull(points);
        if (points.Count > 64 || !allowEmpty && points.Count < 1)
            throw new ArgumentOutOfRangeException(nameof(MonitoringTaskDefinition.Points));
        if (points.Any(point => point is null || string.IsNullOrWhiteSpace(point.ItemId))
            || points.Select(point => point.ItemId).Distinct(StringComparer.Ordinal).Count() != points.Count)
            throw new ArgumentException("Point ItemIDs must be non-empty and unique.", nameof(MonitoringTaskDefinition.Points));
    }
}
