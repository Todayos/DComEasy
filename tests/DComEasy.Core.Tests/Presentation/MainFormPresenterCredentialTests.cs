using System.Runtime.InteropServices;
using DComEasy.App;
using DComEasy.Core.Common;
using DComEasy.Core.Configuration;
using DComEasy.Core.Connections;
using DComEasy.Core.Monitoring;
using DComEasy.Core.Dcom;
using DComEasy.Core.Environment;
using DComEasy.Core.Users;

namespace DComEasy.Core.Tests.Presentation;

public sealed class MainFormPresenterCredentialTests
{
    [Fact]
    public async Task Monitoring_browser_uses_captured_server_identity_and_exact_branch_path()
    {
        var view = new CredentialView("changed-user", "changed-secret") { ProbeHost = "other-server" };
        var probe = new MonitoringBrowseProbe();
        var presenter = new MainFormPresenter(view, new SuccessfulUserCoordinator(), probe, new EmptyInspector());
        var context = new MonitoringConnectionContext(new("captured-server", 136, "Captured.Opc", null),
            new("captured-user", "captured-secret"), SidValue.Parse("S-1-5-21-1-2-3-1001"));
        var nodes = await presenter.BrowseMonitoringPointsAsync(context, ["Area", "Sub"], default);
        Assert.Equal("captured-server", probe.Request!.Host);
        Assert.Equal(136, probe.Request.Port);
        Assert.Equal("Captured.Opc", probe.Request.ProgId);
        Assert.Equal(OpcNodeOperation.Browse, probe.Request.NodeOperation);
        Assert.Equal(new[] { "Area", "Sub" }, probe.Request.BrowsePath);
        Assert.Equal(context.Credential, probe.Credential);
        Assert.Equal(context.Sid, probe.Sid);
        Assert.Equal("A", Assert.Single(nodes.Nodes).ItemId);
        Assert.Null(view.Error);
        using var cancellation = new CancellationTokenSource(); cancellation.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => presenter.BrowseMonitoringPointsAsync(context, [], cancellation.Token));
        Assert.Equal(1, probe.Calls);
    }

    private sealed class MonitoringBrowseProbe : IConnectionProbeLauncher
    {
        internal ConnectionProbeRequest? Request { get; private set; }
        internal LocalCredential? Credential { get; private set; }
        internal SidValue? Sid { get; private set; }
        internal int Calls { get; private set; }
        internal bool Fail { get; init; }
        internal bool Transport { get; init; }
        public Task<OperationResult<ConnectionProbeResult>> RunAsync(LocalCredential credential, SidValue sid,
            ConnectionProbeRequest request, CancellationToken token)
        {
            Calls++; Request = request; Credential = credential; Sid = sid;
            if (Fail)
                return Task.FromResult(Transport
                    ? OperationResult<ConnectionProbeResult>.Failure(new("probe.transport", "80070005", "Access denied", ErrorConfidence.Confirmed))
                    : OperationResult<ConnectionProbeResult>.Success(new(false, ProbeStage.DcomActivation, TimeSpan.Zero,
                        "80070005", "Access denied", ErrorConfidence.Confirmed, "Check the configured account")));
            return Task.FromResult(OperationResult<ConnectionProbeResult>.Success(new(true, ProbeStage.ServerStatus,
                TimeSpan.Zero, null, "OK", ErrorConfidence.Confirmed, null)
                { NodeResult = new OpcNodeResult([new(1, null, "A", "A")]) }));
        }
    }

    [Fact]
    public async Task Monitoring_browser_tests_the_configured_connection_on_each_add_action()
    {
        var view = new CredentialView("user", "secret");
        var probe = new MonitoringBrowseProbe();
        var presenter = new MainFormPresenter(view, new SuccessfulUserCoordinator(), probe, new EmptyInspector());
        await Assert.ThrowsAsync<ArgumentException>(() => presenter.GetMonitoringBrowseContextAsync(
            new("other-server", 135, "Vendor.Server", null), default));
        Assert.Equal(0, probe.Calls);
        var context = await presenter.GetMonitoringBrowseContextAsync(new("server", 135, "Vendor.Server", null), default);
        Assert.Equal("server", context!.Server.Host);
        Assert.Equal("user", context.Credential.UserName);
        Assert.Equal(1, probe.Calls);
        Assert.Equal(OpcNodeOperation.None, probe.Request!.NodeOperation);
        Assert.True(view.ProbeResult!.Success);
        Assert.NotNull(await presenter.GetMonitoringBrowseContextAsync(context.Server, default));
        Assert.Equal(2, probe.Calls);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Monitoring_browser_connection_failure_reports_reason_stage_and_code_without_stack(bool transport)
    {
        var probe = new MonitoringBrowseProbe { Fail = true, Transport = transport };
        var presenter = new MainFormPresenter(new CredentialView("user", "secret"), new SuccessfulUserCoordinator(), probe, new EmptyInspector());
        var exception = await Assert.ThrowsAsync<InvalidOperationException>(() => presenter.GetMonitoringBrowseContextAsync(null, default));
        Assert.Contains("Access denied", exception.Message);
        Assert.Contains("80070005", exception.Message);
        Assert.Contains(transport ? "probe.transport" : "DcomActivation", exception.Message);
        Assert.DoesNotContain(" at DComEasy", exception.Message);
    }
    [Fact]
    public async Task Monitoring_uses_current_inputs_not_stale_saved_credential()
    {
        var view = new CredentialView("current", "new-secret");
        var store = new RecordingCredentialStore { SavedCredential = new("old", "old-secret") };
        var presenter = CreatePresenter(view, new SuccessfulUserCoordinator(), store);
        var context = await presenter.GetMonitoringConnectionContextAsync(default);
        Assert.Equal("current", context!.Credential.UserName);
        Assert.Equal("new-secret", context.Credential.Password);
        Assert.Equal("server", context.Server.Host);
    }

    [Fact]
    public async Task Input_change_during_validation_does_not_change_start_context()
    {
        var view = new CredentialView("first", "first-secret");
        var coordinator = new SuccessfulUserCoordinator { Release = new(TaskCreationOptions.RunContinuationsAsynchronously) };
        var presenter = CreatePresenter(view, coordinator, new RecordingCredentialStore());
        var operation = presenter.GetMonitoringConnectionContextAsync(default);
        await coordinator.Entered.Task.WaitAsync(TimeSpan.FromSeconds(2));
        view.SetCredentials(new("second", "second-secret"));
        view.ProbeHost = "other-server";
        coordinator.Release.SetResult();
        var context = await operation;
        Assert.Equal("first", context!.Credential.UserName);
        Assert.Equal("first-secret", context.Credential.Password);
        Assert.Equal("server", context.Server.Host);
    }

    [Fact]
    public async Task Missing_credentials_do_not_resolve_monitoring_context()
    {
        var view = new CredentialView();
        var presenter = CreatePresenter(view, new SuccessfulUserCoordinator(), new RecordingCredentialStore());
        Assert.Null(await presenter.GetMonitoringConnectionContextAsync(default));
        Assert.Equal("user.input", view.Error?.Stage);
    }

    [Fact]
    public void Load_saved_credential_populates_the_view()
    {
        var view = new CredentialView();
        var store = new RecordingCredentialStore
        {
            SavedCredential = new LocalCredential("opcuser", "saved-secret")
        };
        var presenter = CreatePresenter(view, new SuccessfulUserCoordinator(), store);

        presenter.LoadSavedCredential();

        Assert.Equal("opcuser", view.UserName);
        Assert.Equal("saved-secret", view.Password);
    }

    [Fact]
    public async Task Successful_user_validation_saves_user_name_and_password()
    {
        var view = new CredentialView("opcuser", "correct-secret");
        var store = new RecordingCredentialStore();
        var presenter = CreatePresenter(view, new SuccessfulUserCoordinator(), store);

        await presenter.VerifyUserAsync(default);

        Assert.Equal("opcuser", store.SavedCredential?.UserName);
        Assert.Equal("correct-secret", store.SavedCredential?.Password);
    }

    [Fact]
    public async Task Verification_names_the_validated_user_if_the_input_changed()
    {
        var view = new CredentialView("opcuser", "correct-secret");
        var coordinator = new SuccessfulUserCoordinator { Release = new(TaskCreationOptions.RunContinuationsAsynchronously) };
        var presenter = CreatePresenter(view, coordinator, new RecordingCredentialStore());

        var verification = presenter.VerifyUserAsync(default);
        await coordinator.Entered.Task;
        view.SetCredentials(new LocalCredential("other-user", "another-secret"));
        coordinator.Release.SetResult();
        await verification;

        Assert.Contains("opcuser", view.UserStatusMessage);
        Assert.DoesNotContain(view.UserName, view.UserStatusMessage);
    }

    [Fact]
    public async Task Invalid_password_saves_only_the_user_name()
    {
        var view = new CredentialView("opcuser", "wrong-secret");
        var store = new RecordingCredentialStore
        {
            SavedCredential = new LocalCredential("old-user", "old-secret")
        };
        var presenter = CreatePresenter(view, new InvalidPasswordCoordinator(), store);

        await presenter.VerifyUserAsync(default);

        Assert.Equal("opcuser", store.SavedCredential?.UserName);
        Assert.Equal(string.Empty, store.SavedCredential?.Password);
        Assert.Equal("user.password", view.Error?.Stage);
    }

    [Fact]
    public async Task Automatic_validation_shows_copyable_diagnostic_without_interrupting_with_a_dialog()
    {
        var view = new CredentialView("opcuser", "wrong-secret");
        var presenter = CreatePresenter(view, new InvalidPasswordCoordinator(), new RecordingCredentialStore());

        await presenter.VerifyUserSilentlyAsync(default);

        Assert.Null(view.Error);
        Assert.False(view.UserStatusSuccess);
        Assert.Contains("user.password", view.UserStatusMessage);
        Assert.Contains("1326", view.UserStatusMessage);
    }

    [Fact]
    public async Task Automatic_validation_of_missing_user_offers_creation_without_a_dialog()
    {
        var view = new CredentialView("new-opc-user", "new-secret");
        var presenter = CreatePresenter(view, new UserWorkflowCoordinator(userExists: false, passwordValid: true),
            new RecordingCredentialStore());

        await presenter.VerifyUserSilentlyAsync(default);

        Assert.True(view.UserCreationAvailable);
        Assert.Null(view.Error);
    }

    [Fact]
    public void Clear_saved_credential_deletes_it_and_clears_the_view()
    {
        var view = new CredentialView("opcuser", "secret");
        var store = new RecordingCredentialStore
        {
            SavedCredential = new LocalCredential("opcuser", "secret")
        };
        var presenter = CreatePresenter(view, new SuccessfulUserCoordinator(), store);

        presenter.ClearSavedCredential();

        Assert.Null(store.SavedCredential);
        Assert.Equal(string.Empty, view.UserName);
        Assert.Equal(string.Empty, view.Password);
        Assert.Contains("Clear User Details", view.ConfirmationTitles);
    }

    [Fact]
    public void Clear_saved_credential_is_cancelled_when_confirmation_is_declined()
    {
        var view = new CredentialView("opcuser", "secret")
        {
            ConfirmationResult = false
        };
        var store = new RecordingCredentialStore
        {
            SavedCredential = new LocalCredential("opcuser", "secret")
        };
        var presenter = CreatePresenter(view, new SuccessfulUserCoordinator(), store);

        presenter.ClearSavedCredential();

        Assert.Equal("opcuser", store.SavedCredential?.UserName);
        Assert.Equal("secret", view.Password);
        Assert.Equal(["Clear User Details"], view.ConfirmationTitles);
    }

    [Fact]
    public async Task Delete_local_user_requires_confirmation_and_then_enables_recreation()
    {
        var view = new CredentialView("opcuser", "secret");
        var store = new RecordingCredentialStore { SavedCredential = new LocalCredential("opcuser", "secret") };
        var deletion = new RecordingUserDeletion();
        var presenter = CreatePresenter(view, new SuccessfulUserCoordinator(), store, userDeletion: deletion);

        await presenter.DeleteLocalUserAsync(default);

        Assert.Equal(1, deletion.DeleteCalls);
        Assert.Null(store.SavedCredential);
        Assert.Equal("opcuser", view.UserName);
        Assert.True(view.UserCreationAvailable);
        Assert.Contains("Confirm local account deletion", view.ConfirmationTitles);
        Assert.True(view.LastConfirmationHighRisk);
    }

    [Fact]
    public async Task Delete_local_user_does_not_remove_account_when_confirmation_is_declined()
    {
        var view = new CredentialView("opcuser", "secret") { ConfirmationResult = false };
        var store = new RecordingCredentialStore { SavedCredential = new LocalCredential("opcuser", "secret") };
        var deletion = new RecordingUserDeletion();
        var presenter = CreatePresenter(view, new SuccessfulUserCoordinator(), store, userDeletion: deletion);

        await presenter.DeleteLocalUserAsync(default);

        Assert.Equal(0, deletion.DeleteCalls);
        Assert.NotNull(store.SavedCredential);
        Assert.False(view.UserCreationAvailable);
    }

    [Fact]
    public async Task Verify_user_checks_credentials_without_starting_configuration()
    {
        var view = new CredentialView("opcuser", "correct-secret");
        var store = new RecordingCredentialStore();
        var coordinator = new UserWorkflowCoordinator(userExists: true, passwordValid: true);
        var presenter = CreatePresenter(view, coordinator, store);

        await InvokePresenterOperation(presenter, "VerifyUserAsync");

        Assert.True(view.UserStatusSuccess);
        Assert.NotEmpty(view.UserStatusMessage);
        Assert.DoesNotContain(view.UserName, view.UserStatusMessage);
        Assert.False(view.UserCreationAvailable);
        Assert.Equal("correct-secret", store.SavedCredential?.Password);
        Assert.Equal(0, coordinator.ConfigurationCalls);
    }

    [Fact]
    public async Task Missing_user_can_be_created_by_the_explicit_user_action()
    {
        var view = new CredentialView("new-opc-user", "new-secret");
        var store = new RecordingCredentialStore();
        var coordinator = new UserWorkflowCoordinator(userExists: false, passwordValid: true);
        var presenter = CreatePresenter(view, coordinator, store);

        await InvokePresenterOperation(presenter, "CreateUserAsync");

        Assert.True(coordinator.UserExists);
        Assert.True(view.UserStatusSuccess);
        Assert.False(view.UserCreationAvailable);
        Assert.Equal("new-opc-user", store.SavedCredential?.UserName);
        Assert.Equal("new-secret", store.SavedCredential?.Password);
        Assert.Equal(0, coordinator.ConfigurationCalls);
    }

    [Fact]
    public async Task Verify_missing_user_makes_creation_available()
    {
        var view = new CredentialView("new-opc-user", "new-secret");
        var coordinator = new UserWorkflowCoordinator(userExists: false, passwordValid: true);
        var presenter = CreatePresenter(view, coordinator, new RecordingCredentialStore());

        await InvokePresenterOperation(presenter, "VerifyUserAsync");

        Assert.False(view.UserStatusSuccess);
        Assert.True(view.UserCreationAvailable);
        Assert.Equal("user.creation-required", view.Error?.Stage);
        Assert.Equal(0, coordinator.ConfigurationCalls);
    }

    [Fact]
    public async Task Discovery_reuses_the_validated_OPC_account_and_returns_servers_to_the_view()
    {
        var view = new CredentialView("opcsmart", "saved-secret");
        var discovery = new RecordingDiscoveryLauncher();
        var presenter = CreatePresenter(view, new SuccessfulUserCoordinator(), new RecordingCredentialStore(), discovery);

        await presenter.DiscoverOpcServersAsync(default);

        Assert.Equal("opcsmart", discovery.Credential?.UserName);
        Assert.Equal("server", discovery.Request?.Host);
        Assert.Single(view.DiscoveredServers);
    }

    private static async Task InvokePresenterOperation(MainFormPresenter presenter, string methodName)
    {
        var method = typeof(MainFormPresenter).GetMethod(methodName);
        Assert.NotNull(method);
        var operation = method.Invoke(presenter, [CancellationToken.None]);
        await Assert.IsAssignableFrom<Task>(operation);
    }

    private static MainFormPresenter CreatePresenter(
        CredentialView view,
        IConfigurationCoordinator coordinator,
        IOpcCredentialStore store,
        IOpcServerDiscoveryLauncher? discovery = null,
        ILocalUserDeletion? userDeletion = null) => new(
            view,
            coordinator,
            new RejectingProbeLauncher(),
            new EmptyInspector(),
            store,
            discoveryLauncher: discovery,
            userDeletion: userDeletion);

    private sealed class RecordingUserDeletion : ILocalUserDeletion
    {
        public int DeleteCalls { get; private set; }
        public Task<OperationResult<LocalUserDeletionTarget>> InspectDeletionAsync(string userName, CancellationToken token) =>
            Task.FromResult(OperationResult<LocalUserDeletionTarget>.Success(
                new LocalUserDeletionTarget(userName, SidValue.Parse("S-1-5-21-1-2-3-1001"))));
        public Task<OperationResult<bool>> DeleteAsync(LocalUserDeletionTarget target, CancellationToken token)
        {
            DeleteCalls++;
            return Task.FromResult(OperationResult<bool>.Success(true));
        }
    }

    private sealed class CredentialView : IMainView
    {
        public CredentialView(string userName = "", string password = "")
        {
            UserName = userName;
            Password = password;
        }

        public string UserName { get; private set; }
        public string Password { get; private set; }
        public OperationError? Error { get; private set; }
        public bool UserCreationAvailable { get; private set; }
        public bool UserStatusSuccess { get; private set; }
        public string UserStatusMessage { get; private set; } = string.Empty;
        public bool ConfirmationResult { get; init; } = true;
        public List<string> ConfirmationTitles { get; } = [];
        public bool LastConfirmationHighRisk { get; private set; }
        public IReadOnlyList<OpcServerDescriptor> DiscoveredServers { get; private set; } = [];
        public string ProbeHost { get; set; } = "server";
        public ConnectionProbeRequest GetProbeRequest() => new(ProbeHost, "Vendor.Server", null, 135);
        public OpcServerDiscoveryRequest GetDiscoveryRequest() => new("server");
        public IReadOnlyList<DcomPermissionSelection> GetSelectedPermissions() => [];
        public void ShowSnapshot(EnvironmentSnapshot snapshot) { }
        public void ShowPlan(ConfigurationPlan plan) { }
        public void ShowError(OperationError error) => Error = error;
        public ConnectionProbeResult? ProbeResult { get; private set; }
        public void ShowProbeResult(ConnectionProbeResult result) => ProbeResult = result;
        public void ShowDiscoveredOpcServers(OpcServerDiscoveryResult result) => DiscoveredServers = result.Servers;
        public void ShowInspection(MachineInspectionSnapshot snapshot) { }
        public bool Confirm(string title, string message, bool highRisk = false)
        {
            ConfirmationTitles.Add(title);
            LastConfirmationHighRisk = highRisk;
            return ConfirmationResult;
        }
        public void SetCredentials(LocalCredential credential)
        {
            UserName = credential.UserName;
            Password = credential.Password;
        }
        public void ClearCredentials()
        {
            UserName = string.Empty;
            Password = string.Empty;
        }
        public void ClearPasswords() => Password = string.Empty;
        public void ShowUserStatus(string message, bool canCreate, bool isSuccess)
        {
            UserStatusMessage = message;
            UserCreationAvailable = canCreate;
            UserStatusSuccess = isSuccess;
        }
        public void AppendLog(string message) { }
    }

    private sealed class RecordingDiscoveryLauncher : IOpcServerDiscoveryLauncher
    {
        public LocalCredential? Credential { get; private set; }
        public OpcServerDiscoveryRequest? Request { get; private set; }

        public Task<OperationResult<OpcServerDiscoveryResult>> RunAsync(LocalCredential credential,
            SidValue expectedSid, OpcServerDiscoveryRequest request, CancellationToken cancellationToken)
        {
            Credential = credential;
            Request = request;
            var server = new OpcServerDescriptor("Server", "Vendor.Server.1", null, Guid.NewGuid(),
                [OpcServerRegistrationCategory.Da20]);
            return Task.FromResult(OperationResult<OpcServerDiscoveryResult>.Success(
                new([server], [], [], TimeSpan.Zero, false)));
        }
    }

    private sealed class RecordingCredentialStore : IOpcCredentialStore
    {
        public LocalCredential? SavedCredential { get; set; }
        public OperationResult<LocalCredential?> Read() =>
            OperationResult<LocalCredential?>.Success(SavedCredential);
        public OperationResult<bool> Save(LocalCredential credential)
        {
            SavedCredential = credential;
            return OperationResult<bool>.Success(true);
        }
        public OperationResult<bool> Delete()
        {
            SavedCredential = null;
            return OperationResult<bool>.Success(true);
        }
    }

    private sealed class SuccessfulUserCoordinator : IConfigurationCoordinator
    {
        public TaskCompletionSource? Release { get; init; }
        public TaskCompletionSource Entered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public async Task<OperationResult<LocalUserCheck>> EnsureUserAsync(
            LocalCredential credential,
            bool userConfirmedCreation,
            CancellationToken cancellationToken)
        {
            Entered.TrySetResult();
            if (Release is not null) await Release.Task.WaitAsync(cancellationToken);
            return OperationResult<LocalUserCheck>.Success(new LocalUserCheck(
                credential.UserName,
                SidValue.Parse("S-1-5-21-1-2-3-1001"),
                LocalUserState.Enabled,
                PasswordValid: true));
        }

        public Task<OperationResult<ConfigurationPlan>> PlanAsync(
            ConfigurationRequest request,
            CancellationToken cancellationToken) =>
            Task.FromResult(OperationResult<ConfigurationPlan>.Failure(new OperationError(
                "test.stop", "planned", "Stop after credential validation.", ErrorConfidence.Confirmed)));

        public Task<OperationResult<ConfigurationRunResult>> ExecuteAsync(
            Guid acceptedPlanId,
            ConfigurationRequest request,
            CancellationToken cancellationToken) => throw new NotSupportedException();
    }

    private sealed class InvalidPasswordCoordinator : IConfigurationCoordinator
    {
        public Task<OperationResult<LocalUserCheck>> EnsureUserAsync(
            LocalCredential credential,
            bool userConfirmedCreation,
            CancellationToken cancellationToken) =>
            Task.FromResult(OperationResult<LocalUserCheck>.Failure(new OperationError(
                "user.password", "1326", "密码错误，请确认密码后重试。", ErrorConfidence.Confirmed)));

        public Task<OperationResult<ConfigurationPlan>> PlanAsync(
            ConfigurationRequest request,
            CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<OperationResult<ConfigurationRunResult>> ExecuteAsync(
            Guid acceptedPlanId,
            ConfigurationRequest request,
            CancellationToken cancellationToken) => throw new NotSupportedException();
    }

    private sealed class UserWorkflowCoordinator(bool userExists, bool passwordValid) : IConfigurationCoordinator
    {
        public bool UserExists { get; private set; } = userExists;
        public int ConfigurationCalls { get; private set; }

        public Task<OperationResult<LocalUserCheck>> EnsureUserAsync(
            LocalCredential credential,
            bool userConfirmedCreation,
            CancellationToken cancellationToken)
        {
            if (!UserExists && !userConfirmedCreation)
            {
                return Task.FromResult(OperationResult<LocalUserCheck>.Failure(new OperationError(
                    "user.creation-required",
                    "missing",
                    "用户不存在。",
                    ErrorConfidence.Confirmed)));
            }

            if (!UserExists)
            {
                UserExists = true;
            }

            if (!passwordValid)
            {
                return Task.FromResult(OperationResult<LocalUserCheck>.Failure(new OperationError(
                    "user.password",
                    "1326",
                    "密码错误。",
                    ErrorConfidence.Confirmed)));
            }

            return Task.FromResult(OperationResult<LocalUserCheck>.Success(new LocalUserCheck(
                credential.UserName,
                SidValue.Parse("S-1-5-21-1-2-3-1001"),
                LocalUserState.Enabled,
                PasswordValid: true)));
        }

        public Task<OperationResult<ConfigurationPlan>> PlanAsync(
            ConfigurationRequest request,
            CancellationToken cancellationToken)
        {
            ConfigurationCalls++;
            throw new Xunit.Sdk.XunitException("用户操作不应进入 DCOM 配置计划。 ");
        }

        public Task<OperationResult<ConfigurationRunResult>> ExecuteAsync(
            Guid acceptedPlanId,
            ConfigurationRequest request,
            CancellationToken cancellationToken)
        {
            ConfigurationCalls++;
            throw new Xunit.Sdk.XunitException("用户操作不应执行 DCOM 配置。 ");
        }
    }

    private sealed class EmptyInspector : IMachineInspector
    {
        public Task<OperationResult<MachineInspectionSnapshot>> InspectAsync(
            string? opcUserName,
            CancellationToken token) =>
            Task.FromResult(OperationResult<MachineInspectionSnapshot>.Success(
                new MachineInspectionSnapshot(DateTimeOffset.Now, [])));
    }

    private sealed class RejectingProbeLauncher : IConnectionProbeLauncher
    {
        public Task<OperationResult<ConnectionProbeResult>> RunAsync(
            LocalCredential credential,
            SidValue userSid,
            ConnectionProbeRequest request,
            CancellationToken cancellationToken) => throw new NotSupportedException();
    }
}
