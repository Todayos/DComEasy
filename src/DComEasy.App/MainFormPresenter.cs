using DComEasy.Core.Localization;
using DComEasy.Core.Common;
using DComEasy.Core.Configuration;
using DComEasy.Core.Connections;
using DComEasy.Core.Dcom;
using DComEasy.Core.Environment;
using DComEasy.Core.Users;
using DComEasy.Core.Monitoring;
using DComEasy.Core.Network;

namespace DComEasy.App;

public interface IMainView
{
    string UserName { get; }
    string Password { get; }
    ConnectionProbeRequest GetProbeRequest();
    OpcServerDiscoveryRequest GetDiscoveryRequest() => throw new NotSupportedException();
    IReadOnlyList<DcomPermissionSelection> GetSelectedPermissions();
    bool IncludeEnvironmentRepairs => true;
    EnvironmentRepair SelectedRepairs => IncludeEnvironmentRepairs ? EnvironmentRepair.All : EnvironmentRepair.None;
    DcomBasicConfigurationRequest GetBasicConfigurationRequest() => new(
        DcomAuthenticationLevelChoice.KeepCurrent);
    ConfigurationTemplate CaptureConfigurationTemplateDraft(
        DateTimeOffset createdAtUtc,
        string createdByVersion) => throw new NotSupportedException();
    void ApplyConfigurationTemplateDraft(ConfigurationTemplate template) =>
        throw new NotSupportedException();
    bool ImportedConfigurationTemplateActive => false;
    void FocusCredentialCorrection(string userName) { }
    void ShowSnapshot(EnvironmentSnapshot snapshot);
    void ShowPlan(ConfigurationPlan plan);
    void ShowError(OperationError error);
    void ShowProbeResult(ConnectionProbeResult result);
    void ShowDiscoveredOpcServers(OpcServerDiscoveryResult result) { }
    void ShowOpcNodes(OpcNodeResult result, bool readingValue = false) { }
    void ShowOpcChildren(IReadOnlyList<string> path, OpcNodeResult result) { }
    void SetOpcNodeStatus(LocalizedText message) { }
    void ClearOpcNodes() { }
    void ShowInspection(MachineInspectionSnapshot snapshot);
    void ShowInspectionTab() { }
    void ConfigurationApplied(bool success) { }
    void SetOperationStage(string stage) { }
    void SetLocalizedOperationStage(Func<string> stage) => SetOperationStage(stage());
    void SetOperationStep(string step) { }
    void ShowExecutionResult(ConfigurationRunResult result) { }
    bool Confirm(string title, string message, bool highRisk = false);
    void SetCredentials(LocalCredential credential) { }
    void ClearCredentials() { }
    void ShowUserStatus(string message, bool canCreate, bool isSuccess) { }
    void ShowLocalizedUserStatus(Func<string> message, bool canCreate, bool isSuccess, bool neutral = false,
        string? errorStage = null, Func<string>? details = null) =>
        ShowUserStatus((details ?? message)(), canCreate, isSuccess);
    void ClearPasswords();
    void AppendLog(string message);
}

public sealed class MainFormPresenter
{
    private readonly IMainView _view;
    private readonly IConfigurationCoordinator _coordinator;
    private readonly IConnectionProbeLauncher _probeLauncher;
    private readonly IOpcServerDiscoveryLauncher? _discoveryLauncher;
    private readonly IMachineInspector _machineInspector;
    private readonly IOpcCredentialStore? _credentialStore;
    private readonly IRestartRequirementStore? _restartStore;
    private readonly ILocalUserDeletion? _userDeletion;
    private ConnectionProbeRequest? _nodeRequest;
    private long _nodeConnectionRevision;
    private long _configurationRevision;

    public MainFormPresenter(
        IMainView view,
        IConfigurationCoordinator coordinator,
        IConnectionProbeLauncher probeLauncher,
        IMachineInspector machineInspector,
        IOpcCredentialStore? credentialStore = null,
        IRestartRequirementStore? restartStore = null,
        IOpcServerDiscoveryLauncher? discoveryLauncher = null,
        ILocalUserDeletion? userDeletion = null)
    {
        _view = view;
        _coordinator = coordinator;
        _probeLauncher = probeLauncher;
        _discoveryLauncher = discoveryLauncher;
        _machineInspector = machineInspector;
        _credentialStore = credentialStore;
        _restartStore = restartStore;
        _userDeletion = userDeletion;
    }

    public bool ConfigurationReady { get; private set; }
    public bool UserVerified { get; private set; }
    private bool _restartRequired;

    // Credentials and the machine configuration have separate lifetimes.
    public void InvalidateConfiguration()
    {
        UserVerified = false;
        InvalidateOpcNodes();
    }

    public void InvalidateOpcNodes()
    {
        _nodeConnectionRevision++;
        _nodeRequest = null;
        _view.ClearOpcNodes();
    }

    public void InvalidateConfigurationPlan() => _configurationRevision++;

    public void LoadSavedCredential()
    {
        if (_credentialStore is null) return;
        var saved = _credentialStore.Read();
        if (!saved.IsSuccess)
        {
            _view.AppendLog(UiText.Get("App.MainFormPresenter.Warning", UiText.Render(saved.Error!.MessageText, saved.Error.Message), UiText.Render(saved.Error.SuggestionText, saved.Error.Suggestion)));
            return;
        }

        if (saved.Value is null) return;
        _view.SetCredentials(saved.Value);
        _view.ShowLocalizedUserStatus(() => UiText.Get("App.MainFormPresenter.SavedUserDetailsLoadedPleaseValidate"), canCreate: false, isSuccess: false, neutral: true);
        _view.AppendLog(string.IsNullOrEmpty(saved.Value.Password)
            ? UiText.Get("App.MainFormPresenter.LastOPCUsernameLoadedPleaseEnterThe")
            : UiText.Get("App.MainFormPresenter.PreviouslyValidatedOPCCredentialsLoaded"));
    }

    public void ClearSavedCredential()
    {
        if (!_view.Confirm(
                UiText.Get("App.MainFormPresenter.ClearUserDetails"),
                UiText.Get("App.MainFormPresenter.ClearTheCurrentOPCUsernameAndPassword")))
        {
            return;
        }

        if (_credentialStore is null)
        {
            _view.ClearCredentials();
            return;
        }

        var deleted = _credentialStore.Delete();
        if (!deleted.IsSuccess)
        {
            _view.ShowError(deleted.Error!);
            return;
        }

        _view.ClearCredentials();
        InvalidateConfiguration();
        _view.ShowLocalizedUserStatus(() => UiText.Get("App.MainFormPresenter.OPCUserDetailsAndSavedCredentialsCleared"), canCreate: false, isSuccess: false, neutral: true);
        _view.AppendLog(UiText.Get("App.MainFormPresenter.SavedOPCCredentialsCleared"));
    }

    public async Task DeleteLocalUserAsync(CancellationToken cancellationToken)
    {
        var name = _view.UserName.Trim();
        if (string.IsNullOrEmpty(name))
        {
            _view.ShowError(new OperationError("user.delete", "name-required",
                UiText.Get("App.MainFormPresenter.DeleteUserNameRequired"), ErrorConfidence.Confirmed));
            return;
        }
        if (_userDeletion is null)
            throw new InvalidOperationException("Local user deletion service is unavailable.");

        var target = await _userDeletion.InspectDeletionAsync(name, cancellationToken);
        if (!target.IsSuccess)
        {
            _view.ShowError(target.Error!);
            return;
        }
        if (!_view.Confirm(UiText.Get("App.MainFormPresenter.DeleteLocalUser"),
                UiText.Get("App.MainFormPresenter.DeleteLocalUserWarning", target.Value!.UserName, target.Value.Sid),
                highRisk: true)) return;

        var deleted = await _userDeletion.DeleteAsync(target.Value!, cancellationToken);
        if (!deleted.IsSuccess)
        {
            _view.ShowError(deleted.Error!);
            return;
        }

        if (_credentialStore is not null)
        {
            var saved = _credentialStore.Read();
            if (saved.IsSuccess && string.Equals(saved.Value?.UserName, name, StringComparison.OrdinalIgnoreCase))
            {
                var cleared = _credentialStore.Delete();
                if (!cleared.IsSuccess)
                    _view.ShowError(cleared.Error!);
            }
            else if (!saved.IsSuccess)
            {
                _view.ShowError(saved.Error!);
            }
        }
        InvalidateConfiguration();
        InvalidateConfigurationPlan();
        _view.ShowLocalizedUserStatus(() => UiText.Get("App.MainFormPresenter.LocalUserDeletedCanCreate"),
            canCreate: true, isSuccess: false);
        _view.AppendLog(UiText.Get("App.MainFormPresenter.LocalUserDeleted", name));
    }

    public Task VerifyUserAsync(CancellationToken cancellationToken) =>
        VerifyUserCoreAsync(cancellationToken, showErrorDialog: true);

    public Task VerifyUserSilentlyAsync(CancellationToken cancellationToken) =>
        VerifyUserCoreAsync(cancellationToken, showErrorDialog: false);

    private async Task VerifyUserCoreAsync(CancellationToken cancellationToken, bool showErrorDialog)
    {
        var credential = ValidateCredential();
        if (credential is null) return;

        var user = await Task.Run(() => _coordinator.EnsureUserAsync(credential, false, cancellationToken), cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        if (!CompleteUserOperation(credential, user, () => UiText.Get("App.MainFormPresenter.OPCCredentialsValidated"),
                showErrorDialog)) return;
        _view.AppendLog(UiText.Get("App.MainFormPresenter.OPCUserExistsAccountStatusAndPassword", credential.UserName));
    }

    public async Task CreateUserAsync(CancellationToken cancellationToken)
    {
        var credential = ValidateCredential();
        if (credential is null) return;
        if (!_view.Confirm(UiText.Get("App.MainFormPresenter.CreateUser"), UiText.Get("App.MainFormPresenter.CreateLocalUserExistingUsersPasswordsWill", credential.UserName))) return;

        var user = await _coordinator.EnsureUserAsync(credential, true, cancellationToken);
        if (!CompleteUserOperation(credential, user, () => UiText.Get("App.MainFormPresenter.OPCUserCreatedAndValidated"))) return;
        _view.AppendLog(UiText.Get("App.MainFormPresenter.OPCUserCreatedOrValidatedCredentialsSaved", credential.UserName));
    }

    public async Task CheckAsync(CancellationToken cancellationToken)
    {
        await RefreshInspectionAsync(cancellationToken);
    }

    public async Task CheckAsync(CancellationToken cancellationToken, IProgress<MachineInspectionProgress>? progress)
    {
        await RefreshInspectionAsync(cancellationToken, progress);
    }

    public async Task ConfigureAsync(CancellationToken cancellationToken)
    {
        var prepared = await PrepareConfigurationAsync(cancellationToken);
        if (prepared is null) return;
        var (request, plan, differentDlls) = prepared.Value;
        if (plan.Changes.Count == 0 && !request.IncludeEnvironmentRepairs) return;
        var denyConflicts = plan.Changes
            .Where(x => x.Category == "DCOM" && x.RequiresConfirmation)
            .ToArray();
        var preview = plan.Changes.Count == 0
            ? UiText.Get("App.MainFormPresenter.RequirementsAreAlreadyMetRunFinalVerification")
            : string.Join("\r\n", plan.Changes.Select(x => $"[{UiText.Render(OpcDisplay.PlanCategory(x))}] {UiText.Render(x.DescriptionText, x.Description)} -> {UiText.Render(OpcDisplay.PlanTarget(x))}"));
        if (differentDlls.Length > 0)
            preview += UiText.Get("App.MainFormPresenter.IncludesDLLReplacementFilesWillBeBacked");
        if (denyConflicts.Length > 0)
            preview += UiText.Get("App.MainFormPresenter.OverlappingDenyEntriesExistTheyWillNot");
        if (!_view.Confirm(UiText.Get("App.MainFormPresenter.ConfirmConfigurationPlan"), preview)) return;

        cancellationToken.ThrowIfCancellationRequested();
        _view.SetOperationStep("Apply");
        _view.SetLocalizedOperationStage(() => UiText.Get("App.Progress.Apply"));
        RememberCredential(request.Credential, null);

        if (plan.Changes.Any(change => change.DescriptionText?.Key == "Backend.Opc.StartPlan"))
            _view.AppendLog(UiText.Get("Backend.Opc.StartPlan"));
        else if (plan.Changes.Any(change => change.Category == "OPC Core Components"))
            _view.AppendLog(UiText.Get("App.MainFormPresenter.InstallingUpgradingOrRepairingOPCCoreComponents"));
        var run = await Task.Run(() => _coordinator.ExecuteAsync(plan.PlanId, request, cancellationToken), cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        if (!run.IsSuccess) { _view.ShowError(run.Error!); return; }
        var runResult = run.Value!;
        _view.ShowExecutionResult(runResult);
        var error = runResult.Steps.FirstOrDefault(x => !x.IsSuccess)?.Error;
        if (error is not null) _view.ShowError(error);

        _restartRequired |= runResult.RestartRequired;
        if (runResult.RestartRequired)
        {
            try { _restartStore?.MarkRequired(); }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or System.Security.SecurityException)
            { _view.AppendLog(UiText.Get("App.MainFormPresenter.CouldNotSaveTheRestartReminderRestart") + UiText.Render(BackendText.FromException(exception))); }
        }
        _view.ConfigurationApplied(runResult.Success);
        _view.SetOperationStep("Verify");
        _view.SetLocalizedOperationStage(() => UiText.Get("App.MainForm.CheckingCurrentConfiguration"));
        await RefreshInspectionAsync(cancellationToken);
        if (runResult.RestartRequired)
        {
            _view.AppendLog(UiText.Get("App.MainFormPresenter.OfficialComponentsInstalledWindowsInstallerRequiresA"));
        }
        else if (runResult.Success)
        {
            _view.AppendLog(UiText.Get("App.MainFormPresenter.SelectedChangesAppliedAndVerifiedDifferencesFrom"));
        }
        else
        {
            _view.AppendLog(UiText.Get("App.MainFormPresenter.SomeConfigurationStepsFailedCompletedStepsMay"));
        }
    }

    public async Task PreviewConfigurationAsync(CancellationToken cancellationToken)
    {
        await PrepareConfigurationAsync(cancellationToken);
    }

    private async Task<(ConfigurationRequest Request, ConfigurationPlan Plan, PlannedChange[] DifferentDlls)?> PrepareConfigurationAsync(
        CancellationToken cancellationToken)
    {
        var configurationRevision = _configurationRevision;
        _view.SetLocalizedOperationStage(() => UiText.Get("App.Progress.Prepare"));
        var credential = ValidateCredential();
        if (credential is null) return null;
        var user = await Task.Run(() => _coordinator.EnsureUserAsync(credential, false, cancellationToken), cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        if (!user.IsSuccess)
        {
            if (_view.ImportedConfigurationTemplateActive
                && user.Error!.Stage == "user.creation-required")
            {
                var confirmed = _view.Confirm(
                    UiText.Get("App.Template.CreateImportedUserTitle"),
                    UiText.Get("App.Template.CreateImportedUserMessage", credential.UserName));
                if (!confirmed) return null;
                user = await Task.Run(() => _coordinator.EnsureUserAsync(credential, true, cancellationToken), cancellationToken);
                cancellationToken.ThrowIfCancellationRequested();
            }

            if (!user.IsSuccess && _view.ImportedConfigurationTemplateActive
                                && user.Error!.Stage == "user.password")
            {
                _view.FocusCredentialCorrection(credential.UserName);
            }

            if (user.IsSuccess)
            {
                ShowUserSuccessStatus(credential.UserName,
                    () => UiText.Get("App.MainFormPresenter.OPCCredentialsValidated224"));
            }
            else
            {
                ShowUserErrorStatus(user.Error!);
                _view.ShowError(user.Error!);
                return null;
            }
        }
        else
        {
            ShowUserSuccessStatus(credential.UserName,
                () => UiText.Get("App.MainFormPresenter.OPCCredentialsValidated224"));
        }

        var permissions = _view.GetSelectedPermissions();
        var request = new ConfigurationRequest(credential, permissions, new HashSet<string>(StringComparer.OrdinalIgnoreCase))
        {
            SelectedRepairs = _view.SelectedRepairs,
            BasicConfiguration = _view.GetBasicConfigurationRequest(),
            LocalizedProgress = new Progress<LocalizedText>(text =>
            {
                if (!cancellationToken.IsCancellationRequested)
                    _view.SetLocalizedOperationStage(() => UiText.Render(text));
            })
        };
        var planned = await Task.Run(() => _coordinator.PlanAsync(request, cancellationToken), cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        if (!planned.IsSuccess) { _view.ShowError(planned.Error!); return null; }
        var differentDlls = planned.Value!.Changes
            .Where(x => x.Category == "DLL" && x.RequiresConfirmation)
            .ToArray();
        if (differentDlls.Length > 0)
        {
            request = request with
            {
                ConfirmedDllReplacements = differentDlls.Select(item => Path.GetFileName(item.Target))
                    .ToHashSet(StringComparer.OrdinalIgnoreCase)
            };
            planned = await Task.Run(() => _coordinator.PlanAsync(request, cancellationToken), cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            if (!planned.IsSuccess) { _view.ShowError(planned.Error!); return null; }
        }

        if (configurationRevision != _configurationRevision)
        {
            _view.ShowError(new OperationError(
                "configuration.plan",
                "stale",
                BackendText.B("Configuration.Stale"),
                ErrorConfidence.Confirmed));
            return null;
        }

        _view.ShowSnapshot(planned.Value!.Environment);
        _view.ShowPlan(planned.Value);
        return (request, planned.Value, differentDlls);
    }

    private async Task<MachineInspectionSnapshot?> RefreshInspectionAsync(
        CancellationToken cancellationToken, IProgress<MachineInspectionProgress>? progress = null)
    {
        // Capture UI input here; synchronous registry/COM readers run off the UI thread.
        // Keep the await on the UI context so only the completed snapshot touches controls.
        var userName = _view.UserName;
        var inspection = await Task.Run(
            () => _machineInspector.InspectAsync(userName, cancellationToken, progress), cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        if (!inspection.IsSuccess)
        {
            _view.ShowError(inspection.Error!);
            return null;
        }

        AcceptInspection(inspection.Value!);
        return inspection.Value;
    }

    private void AcceptInspection(MachineInspectionSnapshot snapshot)
    {
        try { _restartRequired |= _restartStore?.IsRestartRequired() == true; }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            _restartRequired = true;
            _view.AppendLog(UiText.Get("App.MainFormPresenter.CouldNotDetermineRestartRequirementsCheckApplication") + UiText.Render(BackendText.FromException(exception)));
        }
        ConfigurationReady = !_restartRequired && snapshot.Items.Count > 0
            && !snapshot.Items.Any(item => item.Status == InspectionStatus.Failed && item.CategoryId != "Backend.Category.Permissions" && item.Category != "DCOM 权限");
        _view.ShowInspection(snapshot);
    }

    internal async Task<InspectionItem[]> InspectOpcPortsAsync(string host, string server, CancellationToken token)
    {
        if (!UserVerified || string.IsNullOrWhiteSpace(_view.UserName) || string.IsNullOrEmpty(_view.Password))
            return OpcPortDiagnostics.Unchecked(host, "VerifyOpc");
        var credential = new LocalCredential(_view.UserName, _view.Password);
        return await Task.Run(async () =>
        {
            var user = await _coordinator.EnsureUserAsync(credential, false, token).ConfigureAwait(false);
            if (!user.IsSuccess || user.Value?.Sid is not { } sid)
                return OpcPortDiagnostics.Unchecked(host, "VerifyOpc");
            return await OpcPortDiagnostics.CheckAsync(host, server,
                request => _probeLauncher.RunAsync(credential, sid, request, token), token).ConfigureAwait(false);
        }, token);
    }

    public async Task TestConnectionAsync(CancellationToken cancellationToken)
    {
        InvalidateOpcNodes();
        ConnectionProbeRequest request;
        try { request = _view.GetProbeRequest(); }
        catch (ArgumentException exception)
        {
            _view.ShowError(new("probe.input", "invalid", BackendText.FromException(exception), ErrorConfidence.Confirmed));
            return;
        }

        var context = await GetExistingUserAsync(cancellationToken);
        if (context is null) return;
        _view.SetOperationStep("Connect");
        _view.SetLocalizedOperationStage(() => UiText.Get("App.MainFormPresenter.TestingAsTheSpecifiedOPCUserUp"));
        var result = await Task.Run(() => _probeLauncher.RunAsync(context.Value.Credential, context.Value.Sid, request, cancellationToken), cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        if (result.IsSuccess)
        {
            _view.ShowProbeResult(result.Value!);
            if (result.Value!.Success)
            {
                _nodeRequest = request;
                _view.SetOperationStep("Browse");
                await LoadOpcNodesAsync(request.ForNodes(OpcNodeOperation.Browse), context.Value, cancellationToken);
            }
        }
        else _view.ShowError(result.Error!);
    }

    public async Task DiscoverOpcServersAsync(CancellationToken cancellationToken)
    {
        if (_discoveryLauncher is null)
        {
            _view.ShowError(new("discovery.launch", "unavailable", UiText.Get("App.Discovery.Unavailable"),
                ErrorConfidence.Confirmed));
            return;
        }

        OpcServerDiscoveryRequest request;
        try { request = _view.GetDiscoveryRequest(); }
        catch (ArgumentException exception)
        {
            _view.ShowError(new("discovery.input", "invalid", BackendText.FromException(exception),
                ErrorConfidence.Confirmed));
            return;
        }

        var context = await GetExistingUserAsync(cancellationToken);
        if (context is null) return;
        _view.SetLocalizedOperationStage(() => UiText.Get("App.Discovery.InProgress"));
        var result = await Task.Run(() => _discoveryLauncher.RunAsync(
            context.Value.Credential, context.Value.Sid, request, cancellationToken), cancellationToken);
        if (!result.IsSuccess)
        {
            _view.ShowError(result.Error!);
            return;
        }

        _view.ShowDiscoveredOpcServers(result.Value!);
    }

    public async Task ReadOpcNodeAsync(string itemId, CancellationToken cancellationToken)
    {
        var request = _nodeRequest;
        if (request is null) return;
        var context = await GetExistingUserAsync(cancellationToken);
        if (context is null) return;
        await LoadOpcNodesAsync(request.ForNodes(OpcNodeOperation.Read, itemId), context.Value, cancellationToken);
    }

    public async Task RefreshOpcNodesAsync(CancellationToken cancellationToken)
    {
        var request = _nodeRequest;
        if (request is null) return;
        var context = await GetExistingUserAsync(cancellationToken);
        if (context is null) return;
        await LoadOpcNodesAsync(request.ForNodes(OpcNodeOperation.Browse), context.Value, cancellationToken);
    }

    public async Task BrowseOpcChildrenAsync(IReadOnlyList<string> path, CancellationToken token)
    {
        var request = _nodeRequest;
        if (request is null) return;
        var context = await GetExistingUserAsync(token);
        if (context is null) return;
        await LoadOpcNodesAsync(request.ForNodes(OpcNodeOperation.Browse, browsePath: path), context.Value, token);
    }

    public async Task RefreshOpcValuesAsync(IReadOnlyList<string> itemIds, CancellationToken token)
    {
        var request = _nodeRequest;
        if (request is null || itemIds.Count == 0) return;
        var context = await GetExistingUserAsync(token);
        if (context is null) return;
        await LoadOpcNodesAsync(request.ForNodes(OpcNodeOperation.Read, itemIds: itemIds), context.Value, token, quiet: true);
    }

    private static LocalizedText ProbeDetailText(string key, params object?[] arguments) =>
        LocalizedText.Resource(key, arguments.Select(BackendText.AsText).ToArray());

    private static LocalizedText OpcProbeFailureDetails(ConnectionProbeResult result)
    {
        var context = result.ExecutionContext;
        return ProbeDetailText("App.Nodes.ProbeFailureDetails",
            result.MessageText ?? LocalizedText.Raw(result.Message), result.Stage.ToString(), result.Code ?? "—",
            result.FailureDetail ?? "—", result.SuggestionText ?? LocalizedText.Raw(result.Suggestion ?? "—"),
            context is null ? LocalizedText.Raw("") : ProbeDetailText("App.Probe.ExecutionContext",
                context.AttemptId.ToString(), context.StartedAt.ToLocalTime().ToString("O"),
                context.FinishedAt.ToLocalTime().ToString("O"), context.ClientMachine, context.LocalAccount,
                context.LocalSid, context.ProcessId, context.ActivationPath), result.CleanupCode ?? "—");
    }

    private async Task LoadOpcNodesAsync(ConnectionProbeRequest request,
        (LocalCredential Credential, SidValue Sid) context, CancellationToken token, bool quiet = false)
    {
        var reading = request.NodeOperation == OpcNodeOperation.Read;
        var stage = LocalizedText.Resource(reading ? "App.Nodes.Reading" : "App.Nodes.Browsing");
        if (!quiet) _view.SetOpcNodeStatus(stage);
        _view.SetLocalizedOperationStage(() => UiText.Render(stage));
        OpcNodeResult nodes;
        try
        {
            var result = await Task.Run(() => _probeLauncher.RunAsync(context.Credential, context.Sid, request, token), token);
            token.ThrowIfCancellationRequested();
            nodes = result.IsSuccess && result.Value!.Success
                ? result.Value.NodeResult ?? new OpcNodeResult([], Error: LocalizedText.Resource("App.Nodes.NoResult"))
                : new OpcNodeResult([], Error: result.Value is { } failure ? OpcProbeFailureDetails(failure)
                    : result.Error is { } error ? ProbeDetailText("App.Nodes.TransportFailureDetails",
                        error.Stage, error.Code, error.MessageText ?? LocalizedText.Raw(error.Message))
                    : LocalizedText.Resource("App.Nodes.NoResult"));
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            token.ThrowIfCancellationRequested();
            nodes = new OpcNodeResult([], Error: BackendText.FromException(exception));
        }
        if (request.BrowsePath.Count > 0 && !reading) _view.ShowOpcChildren(request.BrowsePath, nodes);
        else _view.ShowOpcNodes(nodes, reading);
    }

    public async Task<MonitoringConnectionContext?> GetMonitoringBrowseContextAsync(MonitoringServer? expected, CancellationToken token)
    {
        var request = _view.GetProbeRequest();
        var revision = _nodeConnectionRevision;
        var server = new MonitoringServer(request.Host, request.Port, request.ProgId, request.Clsid);
        if (expected is not null && expected.Identity != server.Identity)
            throw new ArgumentException("The configured OPC server does not match this task.", "PointSourceServer");
        var credential = ValidateCredential();
        if (credential is null) return null;
        var context = await GetExistingUserAsync(credential, token);
        token.ThrowIfCancellationRequested();
        if (context is not { } user) return null;
        void CheckCurrentInputs()
        {
            token.ThrowIfCancellationRequested();
            var current = _view.GetProbeRequest();
            var currentServer = new MonitoringServer(current.Host, current.Port, current.ProgId, current.Clsid);
            if (revision != _nodeConnectionRevision || currentServer.Identity != server.Identity
                || _view.UserName != credential.UserName || _view.Password != credential.Password)
                throw new InvalidOperationException(UiText.Culture.Name.StartsWith("zh")
                    ? "连接配置已经改变，请重新添加点位。" : "The connection settings changed. Add tags again.");
        }
        CheckCurrentInputs();
        // Each add action tests the current settings; an earlier success is not a live connection.
        _view.SetLocalizedOperationStage(() => UiText.Get("App.MainFormPresenter.TestingAsTheSpecifiedOPCUserUp"));
        var result = await Task.Run(() => _probeLauncher.RunAsync(user.Credential, user.Sid, request, token), token);
        CheckCurrentInputs();
        if (!result.IsSuccess)
        {
            var error = result.Error!;
            throw BackendText.TextException<InvalidOperationException>(ProbeDetailText("App.Nodes.TransportFailureDetails",
                error.Stage, error.Code, error.MessageText ?? LocalizedText.Raw(error.Message)));
        }
        _view.ShowProbeResult(result.Value!);
        if (!result.Value!.Success) throw BackendText.TextException<InvalidOperationException>(OpcProbeFailureDetails(result.Value));
        _nodeRequest = request;
        return new(server, user.Credential, user.Sid);
    }

    public async Task<OpcNodeResult> BrowseMonitoringPointsAsync(MonitoringConnectionContext context,
        IReadOnlyList<string> path, CancellationToken token)
    {
        var request = new ConnectionProbeRequest(context.Server.Host, context.Server.ProgId, context.Server.Clsid,
            context.Server.Port, OpcNodeOperation.Browse, browsePath: path);
        var result = await Task.Run(() => _probeLauncher.RunAsync(context.Credential, context.Sid, request, token), token);
        token.ThrowIfCancellationRequested();
        return result.IsSuccess && result.Value!.Success
            ? result.Value.NodeResult ?? new OpcNodeResult([], Error: LocalizedText.Resource("App.Nodes.NoResult"))
            : new OpcNodeResult([], Error: result.Value is { } failure ? OpcProbeFailureDetails(failure)
                : result.Error is { } error ? ProbeDetailText("App.Nodes.TransportFailureDetails", error.Stage,
                    error.Code, error.MessageText ?? LocalizedText.Raw(error.Message))
                : LocalizedText.Resource("App.Nodes.NoResult"));
    }

    public async Task<MonitoringConnectionContext?> GetMonitoringConnectionContextAsync(CancellationToken token)
    {
        var request = _view.GetProbeRequest();
        var credential = ValidateCredential();
        if (credential is null) return null;
        var server = new MonitoringServer(request.Host, request.Port, request.ProgId, request.Clsid);
        var user = await GetExistingUserAsync(credential, token);
        return user is { } context ? new(server, context.Credential, context.Sid) : null;
    }

    private Task<(LocalCredential Credential, SidValue Sid)?> GetExistingUserAsync(CancellationToken token)
    {
        var credential = ValidateCredential();
        return credential is null ? Task.FromResult<(LocalCredential, SidValue)?>(null)
            : GetExistingUserAsync(credential, token);
    }

    private async Task<(LocalCredential Credential, SidValue Sid)?> GetExistingUserAsync(LocalCredential credential, CancellationToken token)
    {
        var user = await Task.Run(() => _coordinator.EnsureUserAsync(credential, false, token), token);
        token.ThrowIfCancellationRequested();
        if (!user.IsSuccess)
        {
            RememberCredential(credential, user.Error);
            ShowUserErrorStatus(user.Error!);
            _view.ShowError(user.Error!);
            return null;
        }
        RememberCredential(credential, null);
        ShowUserSuccessStatus(credential.UserName, () => UiText.Get("App.MainFormPresenter.OPCCredentialsValidated244"));
        return (credential, user.Value!.Sid!.Value);
    }

    private bool CompleteUserOperation(
        LocalCredential credential,
        OperationResult<LocalUserCheck> user,
        Func<string> successMessage,
        bool showErrorDialog = true)
    {
        if (!user.IsSuccess)
        {
            RememberCredential(credential, user.Error);
            ShowUserErrorStatus(user.Error!, includeDetails: !showErrorDialog);
            if (showErrorDialog) _view.ShowError(user.Error!);
            return false;
        }

        RememberCredential(credential, null);
        ShowUserSuccessStatus(credential.UserName, successMessage);
        return true;
    }

    private void ShowUserSuccessStatus(string userName, Func<string> message)
    {
        UserVerified = true;
        _view.ShowLocalizedUserStatus(() => userName == _view.UserName
            ? message()
            : UiText.Get("App.MainFormPresenter.OPCUser", message(), userName), canCreate: false, isSuccess: true);
    }

    private void ShowUserErrorStatus(OperationError error, bool includeDetails = false)
    {
        UserVerified = false;
        var canCreate = error.Stage == "user.creation-required";
        string Message() => error.Stage switch
        {
            "user.creation-required" => UiText.Get("App.MainFormPresenter.ThisOPCUserDoesNotExistLocally"),
            "user.password" => UiText.Get("App.MainFormPresenter.OPCUserExistsButThePasswordIs"),
            "user.disabled" => UiText.Get("App.MainFormPresenter.OPCUserExistsButTheAccountIs"),
            "user.locked" => UiText.Get("App.MainFormPresenter.OPCUserExistsButTheAccountIs249"),
            "user.expired" => UiText.Get("App.MainFormPresenter.OPCUserExistsButTheAccountHas"),
            "user.must-change-password" => UiText.Get("App.MainFormPresenter.TheOPCUserMustChangeTheirPassword"),
            _ => UiText.Render(error.MessageText, error.Message)
        };
        string DetailedMessage()
        {
            var result = UiText.Get("App.MainForm.StageCode", Message(), error.Stage, error.Code);
            if (error.Suggestion is not null)
                result += UiText.Get("App.MainForm.Suggestion", UiText.Render(error.SuggestionText, error.Suggestion));
            return result;
        }
        _view.ShowLocalizedUserStatus(Message, canCreate, isSuccess: false, errorStage: error.Stage,
            details: includeDetails ? DetailedMessage : null);
    }

    private void RememberCredential(LocalCredential credential, OperationError? validationError)
    {
        if (_credentialStore is null) return;
        if (validationError is not null && validationError.Stage != "user.password") return;

        var savedCredential = validationError is null
            ? credential
            : new LocalCredential(credential.UserName, string.Empty);
        var saved = _credentialStore.Save(savedCredential);
        if (!saved.IsSuccess)
        {
            _view.AppendLog(UiText.Get("App.MainFormPresenter.Warning252", UiText.Render(saved.Error!.MessageText, saved.Error.Message), UiText.Render(saved.Error.SuggestionText, saved.Error.Suggestion)));
            return;
        }

        if (validationError is not null)
        {
            _view.AppendLog(UiText.Get("App.MainFormPresenter.PasswordValidationFailedOnlyTheUsernameWas"));
        }
    }

    private LocalCredential? ValidateCredential()
    {
        if (string.IsNullOrWhiteSpace(_view.UserName) || string.IsNullOrEmpty(_view.Password))
        {
            _view.ShowError(new("user.input", "required", LocalizedText.Resource("App.MainFormPresenter.EnterTheOPCUsernameAndPassword"), ErrorConfidence.Confirmed));
            return null;
        }
        return new LocalCredential(_view.UserName, _view.Password);
    }

    private void ShowPlanOrError(OperationResult<ConfigurationPlan> plan)
    {
        if (!plan.IsSuccess) { _view.ShowError(plan.Error!); return; }
        _view.ShowSnapshot(plan.Value!.Environment);
        _view.ShowPlan(plan.Value);
    }
}
