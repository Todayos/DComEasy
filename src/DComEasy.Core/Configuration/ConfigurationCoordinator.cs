using System.Collections.Concurrent;
using DComEasy.Core.Common;
using DComEasy.Core.Dcom;
using DComEasy.Core.Dlls;
using DComEasy.Core.Environment;
using DComEasy.Core.OpcCoreComponents;
using DComEasy.Core.Users;
using DComEasy.Core.Localization;
using static DComEasy.Core.Common.BackendText;

namespace DComEasy.Core.Configuration;

public sealed record ConfigurationRequest(
    LocalCredential Credential,
    IReadOnlyList<DcomPermissionSelection> Permissions,
    IReadOnlySet<string> ConfirmedDllReplacements)
{
    public EnvironmentRepair SelectedRepairs { get; init; } = EnvironmentRepair.All;
    public bool IncludeEnvironmentRepairs
    {
        get => SelectedRepairs != EnvironmentRepair.None;
        init => SelectedRepairs = value ? EnvironmentRepair.All : EnvironmentRepair.None;
    }
    internal bool CheckComponents => (SelectedRepairs & (EnvironmentRepair.Components | EnvironmentRepair.StartOpcEnum)) != 0;
    internal bool ServiceOnly => CheckComponents && !SelectedRepairs.HasFlag(EnvironmentRepair.Components);
    internal bool CheckDlls => (SelectedRepairs & (EnvironmentRepair.GbdaAut | EnvironmentRepair.OpcDaAuto)) != 0;
    public static EnvironmentRepair DllRepair(string name) => name.ToLowerInvariant() switch
    {
        "gbda_aut.dll" => EnvironmentRepair.GbdaAut,
        "opcdaauto.dll" => EnvironmentRepair.OpcDaAuto,
        _ => EnvironmentRepair.None
    };
    public DcomBasicConfigurationRequest BasicConfiguration { get; init; } = new(
        DcomAuthenticationLevelChoice.KeepCurrent);
    public IProgress<string>? Progress { get; init; }
    public IProgress<LocalizedText>? LocalizedProgress { get; init; }
}

public sealed record PlannedChange(
    string Category,
    string Target,
    string Description,
    bool RequiresConfirmation)
{
    public LocalizedText? CategoryText { get; init; }
    public LocalizedText? TargetText { get; init; }
    public LocalizedText? DescriptionText { get; init; }

    public PlannedChange(object Category, object Target, object Description, bool RequiresConfirmation)
        : this(Legacy(Category), Legacy(Target), Legacy(Description), RequiresConfirmation)
    {
        CategoryText = AsText(Category);
        TargetText = AsText(Target);
        DescriptionText = AsText(Description);
    }
}

public sealed record ConfigurationPlan(
    Guid PlanId,
    DateTimeOffset ObservedAt,
    EnvironmentSnapshot Environment,
    LocalUserCheck User,
    IReadOnlyList<PlannedChange> Changes);

public sealed record ConfigurationRunResult(
    Guid PlanId,
    bool Success,
    IReadOnlyList<OperationResult<bool>> Steps)
{
    public bool RestartRequired { get; init; }
    public IReadOnlyList<ConfigurationStepDetail> Details { get; init; } = [];
    public IReadOnlyList<string> Warnings { get; init; } = [];
    public IReadOnlyList<LocalizedText> WarningTexts { get; init; } = [];
}

public enum ConfigurationStepState
{
    Succeeded,
    Failed,
    Skipped,
    Restored,
    RestoreFailed
}

public sealed record ConfigurationStepDetail(
    string Name,
    ConfigurationStepState State)
{
    public bool Changed { get; init; }
    private string? _detail;
    public string? Detail { get => DetailText is null ? _detail : Legacy(DetailText); init => _detail = value; }
    public OperationError? Error { get; init; }
    public LocalizedText? NameText { get; init; }
    public LocalizedText? DetailText { get; init; }

    public ConfigurationStepDetail(object Name, ConfigurationStepState State) : this(Legacy(Name), State)
    {
        NameText = AsText(Name);
    }
}

public interface IConfigurationCoordinator
{
    Task<OperationResult<LocalUserCheck>> EnsureUserAsync(
        LocalCredential credential,
        bool userConfirmedCreation,
        CancellationToken cancellationToken);

    Task<OperationResult<ConfigurationPlan>> PlanAsync(
        ConfigurationRequest request,
        CancellationToken cancellationToken);

    Task<OperationResult<ConfigurationRunResult>> ExecuteAsync(
        Guid acceptedPlanId,
        ConfigurationRequest request,
        CancellationToken cancellationToken);
}

public sealed class ConfigurationCoordinator : IConfigurationCoordinator
{
    private sealed record AcceptedPlan(
        string Fingerprint,
        IReadOnlySet<string>? DllFiles,
        DateTimeOffset ObservedAt,
        bool HasChanges,
        bool HasBasicChanges);

    private readonly IEnvironmentScanner _environment;
    private readonly ILocalUserService _users;
    private readonly IDcomPermissionStore _dcom;
    private readonly IOpcDllService _dlls;
    private readonly IDcomBasicConfigurationStore _basicConfiguration;
    private readonly IOpcCoreComponentsService _coreComponents;
    private readonly IAuditLogger _logger;
    private readonly ConcurrentDictionary<Guid, AcceptedPlan> _acceptedPlans = new();

    public ConfigurationCoordinator(
        IEnvironmentScanner environment,
        ILocalUserService users,
        IDcomPermissionStore dcom,
        IOpcDllService dlls,
        IAuditLogger logger,
        IDcomBasicConfigurationStore? basicConfiguration = null,
        IOpcCoreComponentsService? coreComponents = null)
    {
        _environment = environment;
        _users = users;
        _dcom = dcom;
        _dlls = dlls;
        _logger = logger;
        _basicConfiguration = basicConfiguration ?? new NoOpBasicConfigurationStore();
        _coreComponents = coreComponents ?? new NoOpCoreComponentsService();
    }

    public async Task<OperationResult<LocalUserCheck>> EnsureUserAsync(
        LocalCredential credential,
        bool userConfirmedCreation,
        CancellationToken cancellationToken)
    {
        var check = await _users.CheckReadOnlyAsync(credential, cancellationToken)
            .ConfigureAwait(false);
        if (!check.IsSuccess || check.Value!.State != LocalUserState.Missing)
        {
            return check;
        }

        if (!userConfirmedCreation)
        {
            return OperationResult<LocalUserCheck>.Failure(new OperationError(
                "user.creation-required",
                "confirmation",
                B("Configuration.ConfirmCreate", credential.UserName),
                ErrorConfidence.Confirmed));
        }

        return await _users.CreateAsync(credential, cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task<OperationResult<ConfigurationPlan>> PlanAsync(
        ConfigurationRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var user = await _users.CheckReadOnlyAsync(request.Credential, cancellationToken)
            .ConfigureAwait(false);
        if (!user.IsSuccess)
        {
            return OperationResult<ConfigurationPlan>.Failure(user.Error!);
        }

        if (user.Value!.State == LocalUserState.Missing)
        {
            return OperationResult<ConfigurationPlan>.Failure(new OperationError(
                "user.creation-required",
                "confirmation",
                B("Configuration.UserMissing", request.Credential.UserName),
                ErrorConfidence.Confirmed,
                B("Configuration.CreateHint")));
        }

        var environment = await _environment.ScanAsync(cancellationToken)
            .ConfigureAwait(false);
        if (!environment.IsSuccess)
        {
            return OperationResult<ConfigurationPlan>.Failure(environment.Error!);
        }

        if (!environment.Value!.IsLocallyReady)
        {
            return OperationResult<ConfigurationPlan>.Failure(new OperationError(
                "environment.readiness",
                "not-ready",
                B("Configuration.NotReady"),
                ErrorConfidence.Confirmed,
                B("Configuration.EnvironmentHint")));
        }

        OperationResult<OpcCoreComponentsStatus>? coreComponents = null;
        if (request.CheckComponents)
        {
            coreComponents = await _coreComponents.CheckAsync(cancellationToken)
                .ConfigureAwait(false);
            if (!coreComponents.IsSuccess)
                return OperationResult<ConfigurationPlan>.Failure(coreComponents.Error!);
            if (request.ServiceOnly && coreComponents.Value!.RequiredAction != OpcCoreComponentsAction.None)
                return OperationResult<ConfigurationPlan>.Failure(new OperationError(
                    "configuration.plan", "stale", B("Configuration.Stale"), ErrorConfidence.Confirmed));
        }

        var basicSnapshot = await _basicConfiguration.ReadAsync(cancellationToken)
            .ConfigureAwait(false);
        if (!basicSnapshot.IsSuccess)
        {
            return OperationResult<ConfigurationPlan>.Failure(basicSnapshot.Error!);
        }

        var basicConfiguration = await _basicConfiguration.PreviewAsync(
                request.BasicConfiguration,
                cancellationToken)
            .ConfigureAwait(false);
        if (!basicConfiguration.IsSuccess)
        {
            return OperationResult<ConfigurationPlan>.Failure(basicConfiguration.Error!);
        }

        var dcomChanges = new List<PlannedChange>();
        if (request.Permissions.Count > 0)
        {
            var dcom = await _dcom.ReadAsync(cancellationToken).ConfigureAwait(false);
            if (!dcom.IsSuccess)
            {
                return OperationResult<ConfigurationPlan>.Failure(dcom.Error!);
            }

            foreach (var group in request.Permissions.GroupBy(permission => permission.Kind))
            {
                var preview = await _dcom.PreviewAsync(
                    group.Key,
                    group.ToArray(),
                    cancellationToken).ConfigureAwait(false);
                if (!preview.IsSuccess)
                {
                    return OperationResult<ConfigurationPlan>.Failure(preview.Error!);
                }

                if (preview.Value!.Changed)
                {
                    dcomChanges.Add(new PlannedChange(
                        "DCOM",
                        B("Acl." + group.Key),
                        preview.Value.RemovesRights
                            ? B("Configuration.SyncRemoved")
                            : preview.Value.HasConflictingDeny
                            ? B("Configuration.SyncDeny")
                            : B("Configuration.Sync"),
                        RequiresConfirmation: preview.Value.HasConflictingDeny));
                }
            }
        }

        OperationResult<IReadOnlyList<OpcDllStatus>>? dlls = null;
        if (request.CheckDlls)
        {
            dlls = await _dlls.CheckAsync(cancellationToken).ConfigureAwait(false);
            if (!dlls.IsSuccess)
                return OperationResult<ConfigurationPlan>.Failure(dlls.Error!);
        }

        var changes = new List<PlannedChange>();
        if (coreComponents?.Value is { } coreStatus
            && (coreStatus.RequiredAction != OpcCoreComponentsAction.None || !coreStatus.ServiceRunning))
        {
            changes.Add(new PlannedChange(
                "OPC Core Components",
                B("Configuration.CoreTarget"),
                CoreComponentsChangeDescription(coreStatus),
                RequiresConfirmation: false));
        }

        changes.AddRange(basicConfiguration.Value!.Select(change => new PlannedChange(
            B("Category.Basic"),
            change.TargetText ?? AsText(change.Target),
            B("Configuration.ValueChange", change.CurrentValueText ?? AsText(change.CurrentValue), change.RequestedValueText ?? AsText(change.RequestedValue)),
            RequiresConfirmation: false)));
        changes.AddRange(dcomChanges);
        var plannedDlls = (dlls?.Value ?? [])
            .Where(status => status.State != OpcDllState.Ready &&
                (request.SelectedRepairs == EnvironmentRepair.All ||
                 (request.SelectedRepairs & ConfigurationRequest.DllRepair(status.Definition.FileName)) != 0))
            .ToArray();
        foreach (var status in plannedDlls)
        {
            if (status.State == OpcDllState.ReadFailed && status.CheckError is { } error)
                return OperationResult<ConfigurationPlan>.Failure(error);
        }
        changes.AddRange(plannedDlls
                .Select(status => new PlannedChange(
                    "DLL",
                    status.TargetPath,
                    DllChangeDescription(status.State),
                    status.State == OpcDllState.NeedsReplacementConfirmation)));

        var plan = new ConfigurationPlan(
            Guid.NewGuid(),
            DateTimeOffset.UtcNow,
            environment.Value,
            user.Value,
            changes);
        _acceptedPlans[plan.PlanId] = new AcceptedPlan(
            Fingerprint(request),
            request.SelectedRepairs == EnvironmentRepair.All ? null :
                plannedDlls.Select(s => s.Definition.FileName).ToHashSet(StringComparer.OrdinalIgnoreCase),
            plan.ObservedAt,
            changes.Count > 0,
            basicConfiguration.Value!.Count > 0);
        return OperationResult<ConfigurationPlan>.Success(plan);
    }

    public async Task<OperationResult<ConfigurationRunResult>> ExecuteAsync(
        Guid acceptedPlanId,
        ConfigurationRequest request,
        CancellationToken cancellationToken)
    {
        if (!_acceptedPlans.TryRemove(acceptedPlanId, out var accepted)
            || accepted.Fingerprint != Fingerprint(request)
            || DateTimeOffset.UtcNow - accepted.ObservedAt > TimeSpan.FromMinutes(10))
        {
            return OperationResult<ConfigurationRunResult>.Failure(new OperationError(
                "configuration.plan",
                "stale",
                B("Configuration.Stale"),
                ErrorConfidence.Confirmed));
        }

        if (!request.IncludeEnvironmentRepairs && !accepted.HasChanges)
            return OperationResult<ConfigurationRunResult>.Success(new ConfigurationRunResult(
                acceptedPlanId, true, []));

        var user = await _users.CheckAsync(request.Credential, cancellationToken)
            .ConfigureAwait(false);
        if (!user.IsSuccess)
        {
            return OperationResult<ConfigurationRunResult>.Failure(user.Error!);
        }

        var environment = await _environment.ScanAsync(cancellationToken)
            .ConfigureAwait(false);
        if (!environment.IsSuccess || !environment.Value!.IsLocallyReady)
        {
            return OperationResult<ConfigurationRunResult>.Failure(
                environment.Error ?? new OperationError(
                    "environment.readiness",
                    "changed",
                    B("Configuration.EnvironmentChanged"),
                    ErrorConfidence.Confirmed));
        }

        try
        {
            await _logger.ValidateWritableAsync(cancellationToken).ConfigureAwait(false);
            await _logger.WriteAsync("configuration.confirmed", new Dictionary<string, object?>
            {
                ["planId"] = acceptedPlanId,
                ["userName"] = request.Credential.UserName
            }, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return OperationResult<ConfigurationRunResult>.Failure(new OperationError(
                "audit.preflight",
                exception.HResult.ToString("X8"),
                B("Configuration.AuditPreflight", FromException(exception)),
                ErrorConfidence.Confirmed));
        }

        var steps = new List<OperationResult<bool>>();
        var details = new List<ConfigurationStepDetail>();
        var permissionGroups = request.Permissions
            .GroupBy(permission => permission.Kind)
            .Select(group => (Kind: group.Key, Selections: (IReadOnlyCollection<DcomPermissionSelection>)group.ToArray()))
            .ToArray();
        // The confirmed plan can predate external changes. Capture rollback state
        // again before the first configuration write, preserving those changes.
        DcomBasicConfigurationSnapshot? basicSnapshot = null;
        if (accepted.HasBasicChanges)
        {
            var currentBasic = await _basicConfiguration.ReadAsync(cancellationToken)
                .ConfigureAwait(false);
            if (!currentBasic.IsSuccess)
                return OperationResult<ConfigurationRunResult>.Failure(currentBasic.Error!);
            basicSnapshot = currentBasic.Value!;
        }

        IReadOnlyList<DcomAclSnapshot> dcomSnapshots = [];
        if (permissionGroups.Length > 0)
        {
            var currentDcom = await _dcom.ReadAsync(cancellationToken).ConfigureAwait(false);
            if (!currentDcom.IsSuccess)
                return OperationResult<ConfigurationRunResult>.Failure(currentDcom.Error!);
            dcomSnapshots = currentDcom.Value!;
        }

        var restartRequired = false;
        var runWarnings = new List<LocalizedText>();

        async Task<OperationResult<ConfigurationRunResult>> FinishAsync(bool success)
        {
            var warningTexts = runWarnings.Concat(_logger.DrainWarningTexts()).ToArray();
            var result = new ConfigurationRunResult(acceptedPlanId, success, steps.ToArray())
            {
                RestartRequired = restartRequired,
                Details = details.ToArray(),
                Warnings = warningTexts.Select(Legacy).ToArray(),
                WarningTexts = warningTexts
            };
            try
            {
                await _logger.WriteAsync(
                    "configuration.completed",
                    new Dictionary<string, object?>
                    {
                        ["planId"] = acceptedPlanId,
                        ["success"] = success,
                        ["stepCount"] = steps.Count,
                        ["restartRequired"] = restartRequired,
                        ["warnings"] = result.WarningTexts.Select(text => UiText.Render(text)).ToArray(),
                        ["details"] = details.Select(detail => new
                        {
                            Name = detail.Name is "OPC DLL" or "OPC Core Components" ? detail.Name : UiText.Render(detail.NameText, detail.Name),
                            detail.State,
                            detail.Changed,
                            Detail = UiText.Render(detail.DetailText, detail.Detail),
                            Error = detail.Error is null ? null : detail.Error with
                            {
                                Message = UiText.Render(detail.Error.MessageText, detail.Error.Message),
                                Suggestion = detail.Error.SuggestionText is null
                                    ? detail.Error.Suggestion
                                    : UiText.Render(detail.Error.SuggestionText)
                            }
                        }).ToArray()
                    },
                    success ? cancellationToken : CancellationToken.None).ConfigureAwait(false);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                result = result with
                {
                    Warnings = [.. result.Warnings, Legacy(B("Configuration.AuditFailure", FromException(exception)))],
                    WarningTexts = [.. result.WarningTexts, B("Configuration.AuditFailure", FromException(exception))]
                };
            }

            return OperationResult<ConfigurationRunResult>.Success(result);
        }

        var componentName = B(request.ServiceOnly ? "Display.ServiceFull" : "Display.Components");
        var automationName = accepted.DllFiles is { Count: > 0 }
            ? JoinText(" / ", accepted.DllFiles.Select(OpcDisplay.Interface)) : B("Display.Automation");

        void AddSkippedRemaining(int permissionStartIndex = 0, bool includeCore = true, bool includeDll = true)
        {
            for (var index = permissionStartIndex; index < permissionGroups.Length; index++)
            {
                details.Add(new(B("Configuration.DcomStep", B("Acl." + permissionGroups[index].Kind)), ConfigurationStepState.Skipped)
                {
                    DetailText = B("Configuration.Skipped")
                });
            }

            if (includeCore && request.CheckComponents)
            {
                details.Add(new("OPC Core Components", ConfigurationStepState.Skipped)
                {
                    NameText = componentName,
                    DetailText = B("Configuration.Skipped")
                });
            }

            if (includeDll && request.CheckDlls)
            {
                details.Add(new("OPC DLL", ConfigurationStepState.Skipped)
                {
                    NameText = automationName,
                    DetailText = B("Configuration.Skipped")
                });
            }
        }

        var appliedPermissionKinds = new List<DcomAclKind>();
        var basicChanged = false;

        async Task RollbackAppliedConfigurationAsync()
        {
            // Failure cleanup must finish even when the operation was cancelled.
            for (var index = appliedPermissionKinds.Count - 1; index >= 0; index--)
            {
                var kind = appliedPermissionKinds[index];
                var snapshot = dcomSnapshots.FirstOrDefault(item => item.Kind == kind);
                if (snapshot is null)
                {
                    var error = new OperationError(
                        "dcom.restore", "snapshot-missing", B("Configuration.NoSnapshot", kind),
                        ErrorConfidence.Confirmed);
                    steps.Add(OperationResult<bool>.Failure(error));
                    details.Add(new(B("Configuration.DcomStep", B("Acl." + kind)),
                        ConfigurationStepState.RestoreFailed)
                    {
                        Error = error,
                        DetailText = B("Configuration.NoSnapshot", error)
                    });
                    continue;
                }

                var restore = await _dcom.RestoreAsync(snapshot, CancellationToken.None)
                    .ConfigureAwait(false);
                steps.Add(restore);
                details.Add(new(B("Configuration.DcomStep", B("Acl." + kind)),
                    restore.IsSuccess
                        ? ConfigurationStepState.Restored
                        : ConfigurationStepState.RestoreFailed)
                {
                    Error = restore.Error,
                    DetailText = restore.IsSuccess
                        ? B("Configuration.RestoredConfiguration")
                        : B("Configuration.RestoreFailed", restore.Error!)
                });
            }

            if (!basicChanged) return;
            var basicRestore = await _basicConfiguration.RestoreAsync(
                    basicSnapshot!,
                    CancellationToken.None)
                .ConfigureAwait(false);
            steps.Add(basicRestore);
            details.Add(new(B("Category.Basic"), basicRestore.IsSuccess
                    ? ConfigurationStepState.Restored
                    : ConfigurationStepState.RestoreFailed)
            {
                Error = basicRestore.Error,
                DetailText = basicRestore.IsSuccess
                    ? B("Configuration.RestoredConfiguration")
                    : B("Configuration.RestoreFailed", basicRestore.Error!)
            });
        }

        async Task<T> RunStepAsync<T>(object name, Func<Task<T>> apply, Action? markUncertain = null)
        {
            var started = false;
            try
            {
                cancellationToken.ThrowIfCancellationRequested();
                request.Progress?.Report(Legacy(name));
                request.LocalizedProgress?.Report(AsText(name));
                cancellationToken.ThrowIfCancellationRequested();
                started = true;
                return await apply().ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                // A cancelled registry operation may already have written its value.
                if (started) markUncertain?.Invoke();
                details.Add(new(name, started ? ConfigurationStepState.Failed : ConfigurationStepState.Skipped)
                {
                    DetailText = B("Configuration.Cancelled")
                });
                await RollbackAppliedConfigurationAsync().ConfigureAwait(false);
                await FinishAsync(false).ConfigureAwait(false);
                throw;
            }
        }

        if (accepted.HasBasicChanges)
        {
            var basicConfiguration = await RunStepAsync(B("Category.Basic"),
                () => _basicConfiguration.ApplyAsync(request.BasicConfiguration, cancellationToken),
                () => basicChanged = true).ConfigureAwait(false);
            if (!basicConfiguration.IsSuccess)
            {
                steps.Add(OperationResult<bool>.Failure(basicConfiguration.Error!));
                details.Add(new(B("Category.Basic"), ConfigurationStepState.Failed)
                {
                    Error = basicConfiguration.Error
                });
                AddSkippedRemaining();
                // ApplyAsync can fail after one of the registry values was
                // already written. Treat its final state as uncertain and
                // restore the complete pre-execution snapshot.
                basicChanged = true;
                await RollbackAppliedConfigurationAsync().ConfigureAwait(false);
                return await FinishAsync(false).ConfigureAwait(false);
            }

            basicChanged = !BasicSnapshotsEqual(basicSnapshot!, basicConfiguration.Value!);
            steps.Add(OperationResult<bool>.Success(basicChanged));
            details.Add(new(B("Category.Basic"), ConfigurationStepState.Succeeded)
            {
                Changed = basicChanged
            });
        }

        for (var groupIndex = 0; groupIndex < permissionGroups.Length; groupIndex++)
        {
            var group = permissionGroups[groupIndex];
            var result = await RunStepAsync(B("Configuration.DcomStep", B("Acl." + group.Kind)),
                () => _dcom.ApplyAsync(group.Kind, group.Selections, cancellationToken),
                () => appliedPermissionKinds.Add(group.Kind)).ConfigureAwait(false);
            if (!result.IsSuccess)
            {
                steps.Add(OperationResult<bool>.Failure(result.Error!));
                details.Add(new(B("Configuration.DcomStep", B("Acl." + group.Kind)),
                    ConfigurationStepState.Failed)
                {
                    Error = result.Error,
                    DetailText = AsText(result.Error!)
                });
                // A failed registry write has an uncertain final state (for example,
                // verification may fail after the value was written). Restore its
                // pre-execution snapshot together with earlier successful groups.
                appliedPermissionKinds.Add(group.Kind);
                AddSkippedRemaining(groupIndex + 1);
                await RollbackAppliedConfigurationAsync().ConfigureAwait(false);
                return await FinishAsync(false).ConfigureAwait(false);
            }

            steps.Add(OperationResult<bool>.Success(result.Value!.Changed));
            details.Add(new(B("Configuration.DcomStep", B("Acl." + group.Kind)), ConfigurationStepState.Succeeded)
            {
                Changed = result.Value.Changed
            });
            if (result.Value.Changed) appliedPermissionKinds.Add(group.Kind);
        }

        if (request.CheckComponents)
        {
            var coreComponents = await RunStepAsync(request.ServiceOnly ? B("Opc.Service") : (object)"OPC Core Components",
                () => _coreComponents.InstallOrRepairAsync(cancellationToken, request.ServiceOnly)).ConfigureAwait(false);
            if (!coreComponents.IsSuccess)
            {
                steps.Add(OperationResult<bool>.Failure(coreComponents.Error!));
                details.Add(new("OPC Core Components", ConfigurationStepState.Failed)
                {
                    NameText = componentName,
                    Error = coreComponents.Error
                });
                AddSkippedRemaining(permissionGroups.Length, includeCore: false);
                await RollbackAppliedConfigurationAsync().ConfigureAwait(false);
                return await FinishAsync(false).ConfigureAwait(false);
            }

            restartRequired = coreComponents.Value!.RestartRequired;
            if (!string.IsNullOrWhiteSpace(coreComponents.Value.Warning))
                runWarnings.Add(coreComponents.Value.WarningText ?? AsText(coreComponents.Value.Warning));
            steps.Add(OperationResult<bool>.Success(coreComponents.Value.Changed));
            details.Add(new("OPC Core Components", ConfigurationStepState.Succeeded)
            {
                NameText = componentName,
                Changed = coreComponents.Value.Changed,
                DetailText = coreComponents.Value.WarningText
                             ?? (coreComponents.Value.Warning is not null
                                 ? AsText(coreComponents.Value.Warning)
                                 : null)
                             ?? (coreComponents.Value.ServiceStarted
                                 ? B("Opc.Started")
                                 : coreComponents.Value.Changed
                                     ? B("Configuration.CoreApplied")
                                     : B("Configuration.NoChanges"))
            });
        }

        if (request.CheckDlls && accepted.DllFiles is not { Count: 0 })
        {
            var dllResult = await RunStepAsync("OPC DLL", () => _dlls.InstallAndRegisterAsync(
                request.ConfirmedDllReplacements, cancellationToken, accepted.DllFiles)).ConfigureAwait(false);
            if (!dllResult.IsSuccess)
            {
                steps.Add(OperationResult<bool>.Failure(dllResult.Error!));
                details.Add(new("OPC DLL", dllResult.Error!.Stage == "dll.install-restore"
                        ? ConfigurationStepState.RestoreFailed
                        : ConfigurationStepState.Failed)
                {
                    NameText = automationName,
                    Error = dllResult.Error
                });
                await RollbackAppliedConfigurationAsync().ConfigureAwait(false);
                return await FinishAsync(false).ConfigureAwait(false);
            }

            var dllStatuses = dllResult.Value!;
            var dllReady = dllStatuses.All(status => status.State == OpcDllState.Ready);
            steps.Add(OperationResult<bool>.Success(dllReady));
            details.Add(new("OPC DLL", ConfigurationStepState.Succeeded)
            {
                NameText = automationName,
                Changed = dllStatuses.Any(status => status.State == OpcDllState.Ready),
                DetailText = dllReady ? null : B("Configuration.UnconfirmedDll")
            });
        }
        var success = steps.All(step => step.IsSuccess);
        return await FinishAsync(success).ConfigureAwait(false);
    }

    private static string Fingerprint(ConfigurationRequest request)
    {
        var permissions = string.Join(';', request.Permissions
            .OrderBy(item => item.Kind)
            .ThenBy(item => item.Sid.Value, StringComparer.Ordinal)
            .ThenBy(item => item.Rights)
            .Select(item => $"{item.Kind}:{item.Sid.Value}:{item.Rights}"));
        var replacements = string.Join(';', request.ConfirmedDllReplacements
            .OrderBy(item => item, StringComparer.OrdinalIgnoreCase));
        var protocols = request.BasicConfiguration.Protocols is null
            ? "<keep-current>"
            : string.Join(';', request.BasicConfiguration.Protocols);
        return $"{request.Credential.UserName}\n{request.SelectedRepairs}\n{request.BasicConfiguration.AuthenticationLevel}:" +
               $"{protocols}\n{permissions}\n{replacements}";
    }

    private static bool BasicSnapshotsEqual(
        DcomBasicConfigurationSnapshot left,
        DcomBasicConfigurationSnapshot right) =>
        left.AuthenticationLevelValueExists == right.AuthenticationLevelValueExists
        && left.AuthenticationLevelValueValid == right.AuthenticationLevelValueValid
        && left.ExplicitAuthenticationLevel == right.ExplicitAuthenticationLevel
        && left.Protocols.Count == right.Protocols.Count
        && left.Protocols.Zip(right.Protocols).All(pair =>
            string.Equals(pair.First, pair.Second, StringComparison.OrdinalIgnoreCase));

    private static LocalizedText DllChangeDescription(OpcDllState state) => state switch
    {
        OpcDllState.Missing => B("Configuration.CopyDll"),
        OpcDllState.NeedsReplacementConfirmation => B("Configuration.ReplaceDll"),
        OpcDllState.InvalidPayload => B("Configuration.InvalidDll"),
        OpcDllState.RegistrationFailed => B("Configuration.RegisterDll"),
        _ => B("Configuration.Unchanged")
    };

    private static LocalizedText CoreComponentsChangeDescription(OpcCoreComponentsStatus status) =>
        status.RequiredAction switch
        {
            OpcCoreComponentsAction.Install => B("Configuration.InstallCore"),
            OpcCoreComponentsAction.Upgrade =>
                B("Configuration.UpgradeCore", status.InstalledVersion),
            OpcCoreComponentsAction.Repair => B("Configuration.RepairCore"),
            _ => !status.ServiceRunning ? B("Opc.StartPlan") : B("Configuration.Unchanged")
        };

    private sealed class NoOpBasicConfigurationStore : IDcomBasicConfigurationStore
    {
        private static readonly DcomBasicConfigurationSnapshot Snapshot =
            new(null, true, ["ncacn_ip_tcp"]);

        public Task<OperationResult<DcomBasicConfigurationSnapshot>> ReadAsync(
            CancellationToken cancellationToken) =>
            Task.FromResult(OperationResult<DcomBasicConfigurationSnapshot>.Success(Snapshot));

        public Task<OperationResult<IReadOnlyList<DcomBasicConfigurationChange>>> PreviewAsync(
            DcomBasicConfigurationRequest request,
            CancellationToken cancellationToken) =>
            Task.FromResult(OperationResult<IReadOnlyList<DcomBasicConfigurationChange>>.Success([]));

        public Task<OperationResult<DcomBasicConfigurationSnapshot>> ApplyAsync(
            DcomBasicConfigurationRequest request,
            CancellationToken cancellationToken) =>
            Task.FromResult(OperationResult<DcomBasicConfigurationSnapshot>.Success(
                Snapshot));

        public Task<OperationResult<bool>> RestoreAsync(
            DcomBasicConfigurationSnapshot snapshot,
            CancellationToken cancellationToken) =>
            Task.FromResult(OperationResult<bool>.Success(true));
    }

    private sealed class NoOpCoreComponentsService : IOpcCoreComponentsService
    {
        private static readonly OpcCoreComponentsStatus Ready = new(
            new Version(3, 1, 4, 132), null, true, true, null,
            true, true, false, OpcCoreComponentsAction.None);

        public Task<OperationResult<OpcCoreComponentsStatus>> CheckAsync(
            CancellationToken cancellationToken) =>
            Task.FromResult(OperationResult<OpcCoreComponentsStatus>.Success(Ready));

        public Task<OperationResult<OpcCoreComponentsInstallResult>> InstallOrRepairAsync(
            CancellationToken cancellationToken, bool serviceOnly = false) =>
            Task.FromResult(OperationResult<OpcCoreComponentsInstallResult>.Success(
                new(Ready, false, false, null)));
    }
}
