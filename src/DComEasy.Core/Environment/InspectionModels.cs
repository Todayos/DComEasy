namespace DComEasy.Core.Environment;

using DComEasy.Core.Common;
using DComEasy.Core.Dcom;
using DComEasy.Core.Localization;
using System.Text.Json.Serialization;

public enum InspectionStatus
{
    Information,
    Passed,
    Warning,
    Failed,
    Read,
    Unverified,
    ReadFailed
}

[method: JsonConstructor]
public sealed record InspectionItem(
    string Category,
    string Name,
    string Value,
    InspectionStatus Status,
    string? Detail)
{
    // Reference evidence is retained for troubleshooting, not counted as a configuration check.
    [JsonIgnore]
    public bool IsReferenceOnly => CategoryId == "Backend.OpcSecurity.Category"
        && Status is InspectionStatus.Read or InspectionStatus.Unverified;

    [JsonIgnore]
    public bool NeedsAttention => Status is InspectionStatus.Warning or InspectionStatus.Unverified
        or InspectionStatus.Failed or InspectionStatus.ReadFailed;

    private string _requiredValue = string.Empty;
    public string RequiredValue { get => RequiredValueText is null ? _requiredValue : BackendText.Legacy(RequiredValueText); init => _requiredValue = value; }
    public string CategoryId { get; init; } = Category;
    public LocalizedText? CategoryText { get; init; }
    public LocalizedText? NameText { get; init; }
    public LocalizedText? ValueText { get; init; }
    public LocalizedText? DetailText { get; init; }
    [JsonIgnore]
    public LocalizedText? TechnicalDetail { get; init; }
    public LocalizedText? RequiredValueText { get; init; }

    public InspectionItem(object Category, object Name, object Value, InspectionStatus Status, object? Detail)
        : this(BackendText.Legacy(Category), BackendText.Legacy(Name), BackendText.Legacy(Value), Status,
            Detail is null ? null : BackendText.Legacy(Detail))
    {
        CategoryText = BackendText.AsText(Category);
        CategoryId = CategoryText.Key ?? CategoryText.Literal ?? string.Empty;
        NameText = BackendText.AsText(Name);
        ValueText = BackendText.AsText(Value);
        DetailText = Detail is null ? null : BackendText.AsText(Detail);
    }
}

public readonly record struct InspectionCounts(int Configured, int Information, int Warnings, int Failures)
{
    public int Total => Configured + Information + Warnings + Failures;
    public string ConclusionKey => Total == 0 ? "App.MainForm.NotRead"
        : Failures > 0 ? "App.Inspection.EnvironmentNeedsAttention"
        : Warnings > 0 ? "App.Inspection.HasUnverified" : "App.Inspection.EnvironmentHealthy";
}

public sealed record MachineInspectionSnapshot(
    DateTimeOffset InspectedAt,
    IReadOnlyList<InspectionItem> Items)
{
    [JsonIgnore]
    public IReadOnlyList<InspectionItem> DiagnosticItems => Items.Where(item => !item.IsReferenceOnly).ToArray();

    public InspectionCounts CountResults()
    {
        var items = DiagnosticItems;
        return new(
            items.Count(i => i.Status == InspectionStatus.Passed) + DcomRolePermissions.Count(p => p.IsConfigured),
            items.Count(i => i.Status is InspectionStatus.Information or InspectionStatus.Read),
            items.Count(i => i.Status is InspectionStatus.Warning or InspectionStatus.Unverified),
            items.Count(i => i.Status is InspectionStatus.Failed or InspectionStatus.ReadFailed)
                + DcomRolePermissions.Count(p => !p.IsConfigured));
    }

    public bool HasFailures => DiagnosticItems.Any(item => item.Status is InspectionStatus.Failed or InspectionStatus.ReadFailed)
                               || DcomRolePermissions.Any(permission => !permission.IsConfigured);

    public IReadOnlyList<DcomPermissionState> DcomPermissions { get; init; } = [];

    public IReadOnlyList<DcomRolePermissionState> DcomRolePermissions { get; init; } = [];

    public IReadOnlyList<DcomRolePermissionState> DcomConfigurationPermissions { get; init; } = [];

    public IReadOnlyList<DcomProtocolState> DcomProtocols { get; init; } = [];
}

public sealed record DcomPermissionState(
    string PrincipalKey,
    SidValue Sid,
    DcomRights AccessRights,
    DcomRights LaunchRights);

public enum DcomPermissionArea
{
    Access,
    LaunchAndActivation
}

public enum DcomPermissionScope
{
    Restriction,
    Default
}

public enum DcomPermissionOrigin
{
    Absent,
    Explicit,
    WindowsDefault
}

public enum DcomPermissionApplicationState
{
    NotConfigured,
    WindowsDefault,
    Configured
}

public sealed record DcomRolePermissionState(
    DcomPermissionArea Area,
    DcomPermissionScope Scope,
    string PrincipalName,
    SidValue Sid,
    DcomPermissionOrigin Origin,
    DcomRights Rights,
    DcomRights RequiredRights,
    DcomRights ConfiguredRights,
    DcomPermissionApplicationState ApplicationState)
{
    public bool IsPresent => Origin != DcomPermissionOrigin.Absent;
    public bool IsConfigured => ApplicationState is
        DcomPermissionApplicationState.WindowsDefault or
        DcomPermissionApplicationState.Configured;
}

public sealed record MachineInspectionProgress(int CompletedSteps, int TotalSteps, LocalizedText Stage);

public interface IMachineInspector
{
    Task<OperationResult<MachineInspectionSnapshot>> InspectAsync(
        string? opcUserName,
        CancellationToken cancellationToken);

    Task<OperationResult<MachineInspectionSnapshot>> InspectAsync(
        string? opcUserName,
        CancellationToken cancellationToken,
        IProgress<MachineInspectionProgress>? progress) => InspectAsync(opcUserName, cancellationToken);
}
