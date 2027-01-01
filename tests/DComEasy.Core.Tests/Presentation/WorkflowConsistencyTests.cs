using DComEasy.App;
using DComEasy.Core.Common;
using DComEasy.Core.Configuration;
using DComEasy.Core.Connections;
using DComEasy.Core.Dcom;
using DComEasy.Core.Environment;
using DComEasy.Core.Users;

namespace DComEasy.Core.Tests.Presentation;

public sealed class WorkflowConsistencyTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Configuration_credentials_are_saved_only_after_confirmation(bool accept)
    {
        var store = new CredentialStore();
        var view = new View { Accept = accept, AtConfirmation = () => Assert.Null(store.Saved) };
        var coordinator = new Coordinator();
        await new MainFormPresenter(view, coordinator, new Probe(), new Inspector(), store).ConfigureAsync(default);
        Assert.Equal(accept, store.Saved is not null);
        Assert.Equal(accept ? 1 : 0, coordinator.Executions);
    }

    private sealed class CredentialStore : IOpcCredentialStore
    {
        public LocalCredential? Saved { get; private set; }
        public OperationResult<LocalCredential?> Read() => OperationResult<LocalCredential?>.Success(Saved);
        public OperationResult<bool> Save(LocalCredential credential)
        { Saved = credential; return OperationResult<bool>.Success(true); }
        public OperationResult<bool> Delete() => throw new NotSupportedException();
    }
    [Fact]
    public async Task Document_role_difference_does_not_invalidate_successful_requested_configuration()
    {
        var presenter = new MainFormPresenter(new View(), new Coordinator(), new Probe(), new Inspector());
        await presenter.ConfigureAsync(default);
        Assert.True(presenter.ConfigurationReady);
    }

    [Fact]
    public async Task Saved_restart_requirement_does_not_gate_connection_testing()
    {
        var view = new View();
        var probe = new Probe();
        var presenter = new MainFormPresenter(view, new Coordinator(), probe, new Inspector(),
            restartStore: new RestartStore());
        await presenter.TestConnectionAsync(default);
        Assert.Equal(2, probe.Calls);
        Assert.Empty(view.Errors);
    }

    private sealed class RestartStore : IRestartRequirementStore
    {
        public bool IsRestartRequired() => true;
        public void MarkRequired() { }
    }
    [Fact]
    public async Task Connection_testing_does_not_run_diagnosis_or_configuration()
    {
        var view = new View();
        var coordinator = new Coordinator();
        var probe = new Probe();
        var inspector = new Inspector();
        var presenter = new MainFormPresenter(view, coordinator, probe, inspector);
        await presenter.TestConnectionAsync(default);
        Assert.Empty(view.Errors);
        Assert.Equal(2, probe.Calls);
        Assert.Equal([OpcNodeOperation.None, OpcNodeOperation.Browse], probe.Requests.Select(r => r.NodeOperation));
        Assert.Equal(0, inspector.Calls);
        Assert.False(presenter.ConfigurationReady);
        Assert.Equal(0, coordinator.Executions);
    }

    [Fact]
    public async Task Probe_can_be_retried_without_configuration_or_password_reentry()
    {
        var view = new View();
        var probe = new Probe();
        var presenter = new MainFormPresenter(view, new Coordinator(), probe, new Inspector());
        await presenter.TestConnectionAsync(default);
        await presenter.TestConnectionAsync(default);
        Assert.Equal(4, probe.Calls);
        Assert.Equal("test-password", view.Password);
    }

    [Fact]
    public async Task Credential_change_does_not_erase_machine_inspection()
    {
        var presenter = new MainFormPresenter(new View(), new Coordinator(), new Probe(), new Inspector());
        await presenter.CheckAsync(default);
        Assert.True(presenter.ConfigurationReady);
        presenter.InvalidateConfiguration();
        Assert.True(presenter.ConfigurationReady);
    }

    [Fact]
    public async Task Failed_diagnosis_does_not_prevent_probe_or_trigger_another_diagnosis()
    {
        var view = new View();
        var probe = new Probe();
        var coordinator = new Coordinator();
        var inspector = new Inspector(failed: true);
        var presenter = new MainFormPresenter(view, coordinator, probe, inspector);
        await presenter.CheckAsync(default);
        Assert.False(presenter.ConfigurationReady);
        await presenter.TestConnectionAsync(default);
        Assert.Equal(2, probe.Calls);
        Assert.Equal(1, inspector.Calls);
        Assert.Equal(0, coordinator.Executions);
        Assert.Empty(view.Errors);
    }

    [Fact]
    public async Task Invalid_user_still_prevents_connection_without_creating_a_user()
    {
        var view = new View();
        var probe = new Probe();
        var coordinator = new Coordinator { Missing = true };
        var inspector = new Inspector();
        await new MainFormPresenter(view, coordinator, probe, inspector).TestConnectionAsync(default);
        Assert.Equal(0, probe.Calls);
        Assert.Equal(0, inspector.Calls);
        Assert.False(coordinator.Created);
        Assert.Contains(view.Errors, e => e.Stage == "user.creation-required");
    }

    [Fact]
    public async Task Declining_detailed_plan_never_executes_or_creates_a_user()
    {
        var view = new View { Accept = false };
        var coordinator = new Coordinator();
        var presenter = new MainFormPresenter(view, coordinator, new Probe(), new Inspector());
        await presenter.ConfigureAsync(default);
        Assert.Equal(["Confirm Changes"], view.Confirmations);
        Assert.Equal(0, coordinator.Executions);
        Assert.False(coordinator.Created);
    }

    [Fact]
    public async Task Missing_user_is_not_implicitly_created_by_configuration()
    {
        var view = new View();
        var coordinator = new Coordinator { Missing = true };
        var presenter = new MainFormPresenter(view, coordinator, new Probe(), new Inspector());
        await presenter.ConfigureAsync(default);
        Assert.False(coordinator.Created);
        Assert.Equal(0, coordinator.Executions);
        Assert.Contains(view.Errors, e => e.Stage == "user.creation-required");
    }

    [Fact]
    public async Task Imported_missing_user_requires_separate_confirmation_before_preview()
    {
        var view = new View { ImportedConfigurationTemplateActive = true, Accept = true };
        var coordinator = new Coordinator { Missing = true };

        await new MainFormPresenter(view, coordinator, new Probe(), new Inspector())
            .PreviewConfigurationAsync(default);

        Assert.True(coordinator.Created);
        Assert.Equal(["Create imported configuration user"], view.Confirmations);
        Assert.Equal(1, coordinator.Plans);
    }

    [Fact]
    public async Task Imported_wrong_password_displays_username_and_focuses_editable_credentials()
    {
        var view = new View { ImportedConfigurationTemplateActive = true };
        var coordinator = new Coordinator { PasswordMismatch = true };

        await new MainFormPresenter(view, coordinator, new Probe(), new Inspector())
            .PreviewConfigurationAsync(default);

        Assert.Equal("opcuser", view.CredentialCorrectionUser);
        Assert.Equal(0, coordinator.Plans);
        Assert.Contains(view.Errors, error => error.Stage == "user.password");
    }

    private sealed class View : IMainView
    {
        public string UserName => "opcuser";
        public string Password { get; private set; } = "test-password";
        public bool Accept { get; init; } = true;
        public bool ImportedConfigurationTemplateActive { get; set; }
        public string? CredentialCorrectionUser { get; private set; }
        public Action? AtConfirmation { get; init; }
        public List<OperationError> Errors { get; } = [];
        public List<string> Confirmations { get; } = [];
        public ConnectionProbeResult? ConnectionResult { get; private set; }
        public OpcNodeResult? Nodes { get; private set; }
        public ConnectionProbeRequest GetProbeRequest() => new("localhost", "Test.Server");
        public IReadOnlyList<DcomPermissionSelection> GetSelectedPermissions() => [];
        public void ShowSnapshot(EnvironmentSnapshot s) { }
        public void ShowPlan(ConfigurationPlan p) { }
        public void ShowError(OperationError e) => Errors.Add(e);
        public void ShowProbeResult(ConnectionProbeResult r) => ConnectionResult = r;
        public void ShowOpcNodes(OpcNodeResult r, bool readingValue = false) => Nodes = r;
        public void ClearOpcNodes() => Nodes = null;
        public void ShowInspection(MachineInspectionSnapshot s) { }
        public bool Confirm(string title, string message, bool highRisk = false)
        { Confirmations.Add(title); AtConfirmation?.Invoke(); return Accept; }
        public void ClearPasswords() => Password = "";
        public void FocusCredentialCorrection(string userName) => CredentialCorrectionUser = userName;
        public void AppendLog(string message) { }
    }

    private sealed class Inspector(bool failed = false) : IMachineInspector
    {
        public int Calls { get; private set; }
        public Task<OperationResult<MachineInspectionSnapshot>> InspectAsync(string? name, CancellationToken token)
        {
            Calls++;
            return Task.FromResult(OperationResult<MachineInspectionSnapshot>.Success(new(DateTimeOffset.Now,
                [new("OPCEnum", "组件", failed ? "缺失" : "正常", failed ? InspectionStatus.Failed : InspectionStatus.Passed, null)])
            {
                DcomRolePermissions = [new(DcomPermissionArea.Access, DcomPermissionScope.Restriction,
                    "Everyone", SidValue.Parse("S-1-1-0"), DcomPermissionOrigin.Absent, DcomRights.None,
                    DcomRights.ExecuteRemote, DcomRights.None, DcomPermissionApplicationState.NotConfigured)]
            }));
        }
    }

    private sealed class Coordinator : IConfigurationCoordinator
    {
        public bool Missing { get; init; }
        public bool PasswordMismatch { get; init; }
        public bool Created { get; private set; }
        public int Executions { get; private set; }
        public int Plans { get; private set; }
        private static LocalUserCheck User => new("opcuser", SidValue.Parse("S-1-5-21-1-2-3-1001"), LocalUserState.Enabled, true);
        public Task<OperationResult<LocalUserCheck>> EnsureUserAsync(LocalCredential c, bool create, CancellationToken t)
        {
            Created |= create;
            return Task.FromResult(PasswordMismatch
                ? OperationResult<LocalUserCheck>.Failure(new(
                    "user.password", "1326", "密码不一致", ErrorConfidence.Confirmed))
                : Missing && !create
                ? OperationResult<LocalUserCheck>.Failure(new("user.creation-required", "missing", "请先创建用户", ErrorConfidence.Confirmed))
                : OperationResult<LocalUserCheck>.Success(User));
        }
        public Task<OperationResult<ConfigurationPlan>> PlanAsync(ConfigurationRequest r, CancellationToken t)
        {
            Plans++;
            return Task.FromResult(OperationResult<ConfigurationPlan>.Success(new(Guid.NewGuid(), DateTimeOffset.Now,
                new("Windows", System.Runtime.InteropServices.Architecture.X64, true, []), User, [])));
        }
        public Task<OperationResult<ConfigurationRunResult>> ExecuteAsync(Guid id, ConfigurationRequest r, CancellationToken t)
        { Executions++; return Task.FromResult(OperationResult<ConfigurationRunResult>.Success(new(id, true, []))); }
    }

    private sealed class Probe : IConnectionProbeLauncher
    {
        public int Calls { get; private set; }
        public bool FailBrowse { get; init; }
        public bool ThrowOnBrowse { get; init; }
        public bool FailConnection { get; init; }
        public List<ConnectionProbeRequest> Requests { get; } = [];
        public Task<OperationResult<ConnectionProbeResult>> RunAsync(LocalCredential c, SidValue sid, ConnectionProbeRequest r, CancellationToken t)
        {
            Calls++; Requests.Add(r);
            if (ThrowOnBrowse && r.NodeOperation == OpcNodeOperation.Browse)
                throw new IOException("probe disconnected");
            var result = FailConnection || (FailBrowse && r.NodeOperation == OpcNodeOperation.Browse)
                ? ProbeErrorClassifier.ObservedFailure(ProbeStage.Timeout, "timeout", "timeout", TimeSpan.Zero, null)
                : ProbeErrorClassifier.Succeeded(TimeSpan.Zero) with { NodeResult = new([]) };
            return Task.FromResult(OperationResult<ConnectionProbeResult>.Success(result));
        }
    }

    [Fact]
    public async Task Browse_timeout_does_not_erase_connection_success_and_read_remains_explicit()
    {
        var view = new View();
        var probe = new Probe { FailBrowse = true };
        var presenter = new MainFormPresenter(view, new Coordinator(), probe, new Inspector());
        await presenter.TestConnectionAsync(default);
        Assert.True(view.ConnectionResult!.Success);
        Assert.NotNull(view.Nodes!.Error);
        Assert.DoesNotContain(probe.Requests, r => r.NodeOperation == OpcNodeOperation.Read);
        await presenter.ReadOpcNodeAsync("opaque/tag.1", default);
        Assert.Equal(OpcNodeOperation.Read, probe.Requests[^1].NodeOperation);
        Assert.Equal("opaque/tag.1", probe.Requests[^1].ItemId);
        Assert.Equal("localhost", probe.Requests[^1].Host);
        presenter.InvalidateConfiguration();
        await presenter.ReadOpcNodeAsync("opaque/tag.1", default);
        Assert.Equal(3, probe.Calls);
        Assert.Null(view.Nodes);
    }

    [Fact]
    public async Task A_thrown_browse_error_reaches_the_directory_after_connection_succeeds()
    {
        var view = new View();
        var probe = new Probe { ThrowOnBrowse = true };
        await new MainFormPresenter(view, new Coordinator(), probe, new Inspector()).TestConnectionAsync(default);
        Assert.True(view.ConnectionResult!.Success);
        Assert.NotNull(view.Nodes?.Error);
    }

    [Fact]
    public async Task Failed_connection_does_not_browse_nodes()
    {
        var view = new View();
        var probe = new Probe { FailConnection = true };
        await new MainFormPresenter(view, new Coordinator(), probe, new Inspector()).TestConnectionAsync(default);
        Assert.False(view.ConnectionResult!.Success);
        Assert.Single(probe.Requests);
        Assert.Null(view.Nodes);
    }
}
