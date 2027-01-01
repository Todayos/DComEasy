using System.Runtime.InteropServices;
using DComEasy.App;
using DComEasy.Core.Common;
using DComEasy.Core.Configuration;
using DComEasy.Core.Connections;
using DComEasy.Core.Dcom;
using DComEasy.Core.Environment;
using DComEasy.Core.Users;

namespace DComEasy.Core.Tests.Presentation;

public sealed class MainFormPresenterInspectionTests
{
    [Fact]
    public async Task Check_runs_read_only_inventory_without_user_name_or_password()
    {
        var view = new InspectionView();
        var coordinator = new RejectingCoordinator();
        var snapshot = new MachineInspectionSnapshot(
            DateTimeOffset.Parse("2026-09-03T10:00:00+08:00"),
            [new("系统", "计算机名", "TEST-PC", InspectionStatus.Passed, null)]);
        var inspector = new FixedInspector(snapshot);
        var presenter = new MainFormPresenter(
            view,
            coordinator,
            new RejectingProbeLauncher(),
            inspector);

        await presenter.CheckAsync(default);

        Assert.Same(snapshot, view.Inspection);
        Assert.Equal(0, coordinator.Calls);
        Assert.Equal(string.Empty, inspector.ReceivedOpcUserName);
    }

    [Fact]
    public async Task Configure_uses_a_single_password_field()
    {
        var view = new SinglePasswordView();
        var coordinator = new SinglePasswordCoordinator();
        var presenter = new MainFormPresenter(
            view,
            coordinator,
            new RejectingProbeLauncher(),
            new FixedInspector(new MachineInspectionSnapshot(DateTimeOffset.Now, [])));

        await presenter.ConfigureAsync(default);

        Assert.Equal("opcuser", coordinator.Credential?.UserName);
        Assert.Equal("secret", coordinator.Credential?.Password);
    }

    [Fact]
    public async Task Configure_only_previews_when_detailed_confirmation_is_declined()
    {
        var view = new SuccessfulConfigurationView
        {
            ConfirmationResult = false
        };
        var coordinator = new SuccessfulCoordinator();
        var presenter = new MainFormPresenter(
            view,
            coordinator,
            new RejectingProbeLauncher(),
            new FixedInspector(EffectivePermissionSnapshot()));

        await presenter.ConfigureAsync(default);

        Assert.Equal(["Confirm Changes"], view.ConfirmationTitles);
        Assert.Equal(1, coordinator.EnsureUserCalls);
        Assert.NotNull(coordinator.LastRequest);
        Assert.Equal(0, coordinator.ExecuteCalls);
    }

    [Fact]
    public async Task Preview_configuration_shows_the_plan_without_confirmation_or_execution()
    {
        var view = new SuccessfulConfigurationView();
        var coordinator = new SuccessfulCoordinator();
        var presenter = new MainFormPresenter(
            view,
            coordinator,
            new RejectingProbeLauncher(),
            new FixedInspector(EffectivePermissionSnapshot()));

        await presenter.PreviewConfigurationAsync(default);

        Assert.Equal(1, coordinator.EnsureUserCalls);
        Assert.Equal(1, view.PlanCount);
        Assert.Empty(view.ConfirmationTitles);
        Assert.Equal(0, coordinator.ExecuteCalls);
    }

    [Fact]
    public async Task No_selected_changes_or_environment_repairs_do_not_confirm_or_execute()
    {
        var view = new SuccessfulConfigurationView { IncludeEnvironmentRepairs = false };
        var coordinator = new SuccessfulCoordinator();
        var presenter = new MainFormPresenter(view, coordinator,
            new RejectingProbeLauncher(), new FixedInspector(EffectivePermissionSnapshot()));

        await presenter.ConfigureAsync(default);

        Assert.Equal(1, view.PlanCount);
        Assert.False(coordinator.LastRequest?.IncludeEnvironmentRepairs);
        Assert.Empty(view.ConfirmationTitles);
        Assert.Equal(0, coordinator.ExecuteCalls);
    }

    [Fact]
    public async Task Successful_configuration_refreshes_the_inspection_snapshot()
    {
        var view = new SuccessfulConfigurationView();
        var coordinator = new SuccessfulCoordinator();
        var snapshot = new MachineInspectionSnapshot(DateTimeOffset.Now, []);
        var inspector = new CountingInspector(snapshot);
        var presenter = new MainFormPresenter(
            view,
            coordinator,
            new RejectingProbeLauncher(),
            inspector);

        await presenter.ConfigureAsync(default);

        Assert.Equal(1, inspector.Calls);
        Assert.Same(snapshot, view.Inspection);
        Assert.False(view.InspectionTabShown);
    }

    [Fact]
    public async Task Configure_passes_user_selected_authentication_level()
    {
        var view = new SuccessfulConfigurationView
        {
            BasicConfiguration = new DcomBasicConfigurationRequest(
                DcomAuthenticationLevelChoice.None)
        };
        var coordinator = new SuccessfulCoordinator();
        var presenter = new MainFormPresenter(
            view,
            coordinator,
            new RejectingProbeLauncher(),
            new FixedInspector(EffectivePermissionSnapshot()));

        await presenter.ConfigureAsync(default);

        Assert.Equal(
            DcomAuthenticationLevelChoice.None,
            coordinator.LastRequest!.BasicConfiguration.AuthenticationLevel);
    }

    [Fact]
    public async Task Saved_permissions_allow_connection_test_without_system_default_difference_notice()
    {
        var view = new SuccessfulConfigurationView();
        var pending = new DcomRolePermissionState(
            DcomPermissionArea.Access,
            DcomPermissionScope.Restriction,
            "Administrators",
            SidValue.Parse("S-1-5-32-544"),
            DcomPermissionOrigin.Explicit,
            DcomRights.ExecuteLocal | DcomRights.ExecuteRemote,
            DcomRights.ExecuteLocal | DcomRights.ExecuteRemote,
            DcomRights.ExecuteLocal | DcomRights.ExecuteRemote,
            DcomPermissionApplicationState.Configured);
        var snapshot = new MachineInspectionSnapshot(DateTimeOffset.Now,
            [new("OPCEnum", "组件", "正常", InspectionStatus.Passed, null)])
        {
            DcomRolePermissions = [pending]
        };
        var presenter = new MainFormPresenter(
            view,
            new SuccessfulCoordinator(),
            new RejectingProbeLauncher(),
            new FixedInspector(snapshot));

        await presenter.ConfigureAsync(default);

        Assert.True(presenter.ConfigurationReady);
        Assert.DoesNotContain(view.Logs, message =>
            message.Contains("系统接口返回值不同", StringComparison.Ordinal));
        Assert.False(view.InspectionTabShown);
    }

    [Fact]
    public async Task Everyone_permission_does_not_trigger_an_extra_risk_confirmation()
    {
        var view = new SuccessfulConfigurationView
        {
            Permissions =
            [
                new DcomPermissionSelection(
                    SidValue.Parse("S-1-1-0"),
                    DcomAclKind.MachineAccessRestriction,
                    DcomRights.ExecuteRemote)
            ]
        };
        var coordinator = new SuccessfulCoordinator();
        var presenter = new MainFormPresenter(
            view,
            coordinator,
            new RejectingProbeLauncher(),
            new FixedInspector(new MachineInspectionSnapshot(DateTimeOffset.Now, [])));

        await presenter.ConfigureAsync(default);

        Assert.DoesNotContain("高风险权限确认", view.ConfirmationTitles);
        Assert.Equal(["Confirm Changes"], view.ConfirmationTitles);
    }

    [Fact]
    public async Task Credential_change_invalidates_only_user_validation()
    {
        var presenter = new MainFormPresenter(
            new SuccessfulConfigurationView(),
            new SuccessfulCoordinator(),
            new RejectingProbeLauncher(),
            new FixedInspector(EffectivePermissionSnapshot()));
        await presenter.ConfigureAsync(default);
        Assert.True(presenter.ConfigurationReady);

        var invalidate = typeof(MainFormPresenter).GetMethod("InvalidateConfiguration");

        Assert.NotNull(invalidate);
        invalidate.Invoke(presenter, null);
        Assert.True(presenter.ConfigurationReady);
        Assert.False(presenter.UserVerified);
    }

    private static MachineInspectionSnapshot EffectivePermissionSnapshot()
    {
        var required = DcomRights.ExecuteLocal | DcomRights.ExecuteRemote;
        return new MachineInspectionSnapshot(DateTimeOffset.Now,
            [new("OPCEnum", "组件", "正常", InspectionStatus.Passed, null)])
        {
            DcomRolePermissions =
            [
                new DcomRolePermissionState(
                    DcomPermissionArea.Access,
                    DcomPermissionScope.Restriction,
                    "Administrators",
                    SidValue.Parse("S-1-5-32-544"),
                    DcomPermissionOrigin.Explicit,
                    required,
                    required,
                    required,
                    DcomPermissionApplicationState.Configured)
            ]
        };
    }

    private sealed class InspectionView : IMainView
    {
        public string UserName => string.Empty;
        public string Password => string.Empty;
        public MachineInspectionSnapshot? Inspection { get; private set; }
        public ConnectionProbeRequest GetProbeRequest() => throw new NotSupportedException();
        public IReadOnlyList<DcomPermissionSelection> GetSelectedPermissions() => [];
        public void ShowSnapshot(EnvironmentSnapshot snapshot) => throw new NotSupportedException();
        public void ShowPlan(ConfigurationPlan plan) => throw new NotSupportedException();
        public void ShowError(OperationError error) => throw new Xunit.Sdk.XunitException(error.Message);
        public void ShowProbeResult(ConnectionProbeResult result) => throw new NotSupportedException();
        public void ShowInspection(MachineInspectionSnapshot snapshot) => Inspection = snapshot;
        public bool Confirm(string title, string message, bool highRisk = false) => false;
        public void ClearPasswords() { }
        public void AppendLog(string message) { }
    }

    private sealed class SinglePasswordView : IMainView
    {
        public string UserName => "opcuser";
        public string Password => "secret";
        public ConnectionProbeRequest GetProbeRequest() => throw new NotSupportedException();
        public IReadOnlyList<DcomPermissionSelection> GetSelectedPermissions() => [];
        public void ShowSnapshot(EnvironmentSnapshot snapshot) => throw new NotSupportedException();
        public void ShowPlan(ConfigurationPlan plan) => throw new NotSupportedException();
        public void ShowError(OperationError error) { }
        public void ShowProbeResult(ConnectionProbeResult result) => throw new NotSupportedException();
        public void ShowInspection(MachineInspectionSnapshot snapshot) => throw new NotSupportedException();
        public bool Confirm(string title, string message, bool highRisk = false) => true;
        public void ClearPasswords() { }
        public void AppendLog(string message) { }
    }

    private sealed class SinglePasswordCoordinator : IConfigurationCoordinator
    {
        public LocalCredential? Credential { get; private set; }

        public Task<OperationResult<LocalUserCheck>> EnsureUserAsync(
            LocalCredential credential,
            bool userConfirmedCreation,
            CancellationToken cancellationToken)
        {
            Credential = credential;
            return Task.FromResult(OperationResult<LocalUserCheck>.Success(
                new LocalUserCheck(
                    credential.UserName,
                    SidValue.Parse("S-1-5-21-1-2-3-1001"),
                    LocalUserState.Enabled,
                    PasswordValid: true)));
        }

        public Task<OperationResult<ConfigurationPlan>> PlanAsync(
            ConfigurationRequest request,
            CancellationToken cancellationToken) =>
            Task.FromResult(OperationResult<ConfigurationPlan>.Failure(
                new OperationError("test", "stop", "stop after credential validation", ErrorConfidence.Confirmed)));

        public Task<OperationResult<ConfigurationRunResult>> ExecuteAsync(
            Guid acceptedPlanId,
            ConfigurationRequest request,
            CancellationToken cancellationToken) => throw new NotSupportedException();
    }

    private sealed class SuccessfulConfigurationView : IMainView
    {
        public string UserName => "opcuser";
        public string Password => "secret";
        public MachineInspectionSnapshot? Inspection { get; private set; }
        public IReadOnlyList<DcomPermissionSelection> Permissions { get; init; } = [];
        public DcomBasicConfigurationRequest BasicConfiguration { get; init; } = new(
            DcomAuthenticationLevelChoice.KeepCurrent);
        public bool IncludeEnvironmentRepairs { get; init; } = true;
        public List<string> ConfirmationTitles { get; } = [];
        public List<string> Logs { get; } = [];
        public bool ConfirmationResult { get; init; } = true;
        public bool InspectionTabShown { get; private set; }
        public int PlanCount { get; private set; }
        public ConnectionProbeRequest GetProbeRequest() => throw new NotSupportedException();
        public IReadOnlyList<DcomPermissionSelection> GetSelectedPermissions() => Permissions;
        public DcomBasicConfigurationRequest GetBasicConfigurationRequest() => BasicConfiguration;
        public void ShowSnapshot(EnvironmentSnapshot snapshot) { }
        public void ShowPlan(ConfigurationPlan plan) => PlanCount++;
        public void ShowError(OperationError error) => throw new Xunit.Sdk.XunitException(error.Message);
        public void ShowProbeResult(ConnectionProbeResult result) => throw new NotSupportedException();
        public void ShowInspection(MachineInspectionSnapshot snapshot) => Inspection = snapshot;
        public void ShowInspectionTab() => InspectionTabShown = true;
        public bool Confirm(string title, string message, bool highRisk = false)
        {
            ConfirmationTitles.Add(title);
            return ConfirmationResult;
        }
        public void ClearPasswords() { }
        public void AppendLog(string message) => Logs.Add(message);
    }

    private sealed class SuccessfulCoordinator : IConfigurationCoordinator
    {
        private readonly LocalUserCheck _user = new(
            "opcuser",
            SidValue.Parse("S-1-5-21-1-2-3-1001"),
            LocalUserState.Enabled,
            PasswordValid: true);
        public ConfigurationRequest? LastRequest { get; private set; }
        public int EnsureUserCalls { get; private set; }
        public int ExecuteCalls { get; private set; }

        public Task<OperationResult<LocalUserCheck>> EnsureUserAsync(
            LocalCredential credential,
            bool userConfirmedCreation,
            CancellationToken cancellationToken)
        {
            EnsureUserCalls++;
            return Task.FromResult(OperationResult<LocalUserCheck>.Success(_user));
        }

        public Task<OperationResult<ConfigurationPlan>> PlanAsync(
            ConfigurationRequest request,
            CancellationToken cancellationToken)
        {
            LastRequest = request;
            return Task.FromResult(OperationResult<ConfigurationPlan>.Success(new ConfigurationPlan(
                Guid.NewGuid(),
                DateTimeOffset.UtcNow,
                new EnvironmentSnapshot("Windows", Architecture.X64, true, []),
                _user,
                [])));
        }

        public Task<OperationResult<ConfigurationRunResult>> ExecuteAsync(
            Guid acceptedPlanId,
            ConfigurationRequest request,
            CancellationToken cancellationToken)
        {
            ExecuteCalls++;
            return Task.FromResult(OperationResult<ConfigurationRunResult>.Success(
                new ConfigurationRunResult(acceptedPlanId, Success: true, [])));
        }
    }

    private sealed class CountingInspector(MachineInspectionSnapshot snapshot) : IMachineInspector
    {
        public int Calls { get; private set; }

        public Task<OperationResult<MachineInspectionSnapshot>> InspectAsync(
            string? opcUserName,
            CancellationToken token)
        {
            Calls++;
            return Task.FromResult(OperationResult<MachineInspectionSnapshot>.Success(snapshot));
        }
    }

    private sealed class FixedInspector(MachineInspectionSnapshot snapshot) : IMachineInspector
    {
        public string? ReceivedOpcUserName { get; private set; }
        public Task<OperationResult<MachineInspectionSnapshot>> InspectAsync(string? opcUserName, CancellationToken token)
        {
            ReceivedOpcUserName = opcUserName;
            return Task.FromResult(OperationResult<MachineInspectionSnapshot>.Success(snapshot));
        }
    }

    private sealed class RejectingCoordinator : IConfigurationCoordinator
    {
        public int Calls { get; private set; }
        public Task<OperationResult<DComEasy.Core.Users.LocalUserCheck>> EnsureUserAsync(DComEasy.Core.Users.LocalCredential c, bool confirm, CancellationToken t) { Calls++; throw new NotSupportedException(); }
        public Task<OperationResult<ConfigurationPlan>> PlanAsync(ConfigurationRequest r, CancellationToken t) { Calls++; throw new NotSupportedException(); }
        public Task<OperationResult<ConfigurationRunResult>> ExecuteAsync(Guid id, ConfigurationRequest r, CancellationToken t) { Calls++; throw new NotSupportedException(); }
    }

    private sealed class RejectingProbeLauncher : IConnectionProbeLauncher
    {
        public Task<OperationResult<ConnectionProbeResult>> RunAsync(DComEasy.Core.Users.LocalCredential c, SidValue sid, ConnectionProbeRequest r, CancellationToken t) => throw new NotSupportedException();
    }
}
