using System.Runtime.InteropServices;
using DComEasy.Core.Common;
using DComEasy.Core.Configuration;
using DComEasy.Core.Dcom;
using DComEasy.Core.Dlls;
using DComEasy.Core.Environment;
using DComEasy.Core.OpcCoreComponents;
using DComEasy.Core.Users;

namespace DComEasy.Core.Tests.Configuration;

public sealed class ConfigurationCoordinatorTests
{
    [Fact]
    public async Task Service_only_does_not_repair_components_or_dlls_and_cannot_widen_after_preview()
    {
        var calls = new List<string>();
        var dlls = new StubDlls(calls);
        var stopped = new OpcCoreComponentsStatus(new Version(3, 1, 4, 132), null, true, true, null,
            true, false, false, OpcCoreComponentsAction.None);
        var sut = new ConfigurationCoordinator(new ReadyEnvironment(), EnabledUsers(), new StubDcom(),
            dlls, new NullLogger(), coreComponents: new StubCoreComponents(calls, status: stopped));
        var request = new ConfigurationRequest(new LocalCredential("OPCUser", "password"), [], new HashSet<string>())
            { SelectedRepairs = EnvironmentRepair.StartOpcEnum };
        var plan = (await sut.PlanAsync(request, default)).Value!;
        Assert.Equal("Backend.Opc.StartPlan", Assert.Single(plan.Changes).DescriptionText?.Key);
        var result = await sut.ExecuteAsync(plan.PlanId, request, default);
        Assert.True(result.Value!.Success);
        Assert.Equal(["service.start"], calls);
        Assert.Equal(0, dlls.CheckCalls);
        var second = (await sut.PlanAsync(request, default)).Value!;
        var wider = request with { SelectedRepairs = EnvironmentRepair.Components };
        Assert.False((await sut.ExecuteAsync(second.PlanId, wider, default)).IsSuccess);
        Assert.Equal(["service.start"], calls);
    }

    [Theory]
    [InlineData(EnvironmentRepair.GbdaAut, "gbda_aut.dll")]
    [InlineData(EnvironmentRepair.OpcDaAuto, "OPCDAAuto.dll")]
    public async Task Only_the_selected_dll_is_planned_and_submitted(EnvironmentRepair selection, string fileName)
    {
        var calls = new List<string>();
        var dlls = new StubDlls(calls)
        {
            Statuses = OpcDllManifest.Files.Select(file =>
                new OpcDllStatus(file, file.FileName, file.FileName, OpcDllState.Missing, false, false)).ToArray()
        };
        var sut = new ConfigurationCoordinator(new ReadyEnvironment(), EnabledUsers(), new StubDcom(),
            dlls, new NullLogger(), coreComponents: new StubCoreComponents(calls));
        var request = new ConfigurationRequest(new LocalCredential("OPCUser", "password"), [], new HashSet<string>())
            { SelectedRepairs = selection };
        var plan = (await sut.PlanAsync(request, default)).Value!;
        Assert.Equal(fileName, Assert.Single(plan.Changes).Target);
        Assert.True((await sut.ExecuteAsync(plan.PlanId, request, default)).Value!.Success);
        Assert.Equal(["dll.install"], calls);
        Assert.Equal(fileName, Assert.Single(dlls.SelectedFiles!));
    }

    [Fact]
    public async Task Unreadable_interface_blocks_only_its_own_repair_plan()
    {
        var error = new OperationError("dll.check", "80070020", "busy", ErrorConfidence.Confirmed);
        var calls = new List<string>();
        var dlls = new StubDlls(calls)
        {
            Statuses = OpcDllManifest.Files.Select(file =>
                file.FileName == "gbda_aut.dll"
                    ? new OpcDllStatus(file, file.FileName, file.FileName, OpcDllState.ReadFailed, false, false)
                        { CheckError = error }
                    : new OpcDllStatus(file, file.FileName, file.FileName, OpcDllState.Missing, false, false)).ToArray()
        };
        var sut = new ConfigurationCoordinator(new ReadyEnvironment(), EnabledUsers(), new StubDcom(),
            dlls, new NullLogger(), coreComponents: new StubCoreComponents(calls));
        var request = new ConfigurationRequest(new LocalCredential("OPCUser", "password"), [], new HashSet<string>())
            { SelectedRepairs = EnvironmentRepair.GbdaAut };
        Assert.Equal(error, (await sut.PlanAsync(request, default)).Error);
        var plan = await sut.PlanAsync(request with { SelectedRepairs = EnvironmentRepair.OpcDaAuto }, default);
        Assert.Equal("OPCDAAuto.dll", Assert.Single(plan.Value!.Changes).Target);
    }

    [Fact]
    public async Task Unselected_environment_repairs_are_absent_from_preview_and_execution()
    {
        var calls = new List<string>();
        var sut = new ConfigurationCoordinator(new ReadyEnvironment(), EnabledUsers(), new StubDcom(),
            new StubDlls(calls), new NullLogger(), coreComponents: new StubCoreComponents(calls));
        var request = new ConfigurationRequest(new LocalCredential("OPCUser", "password"), [], new HashSet<string>())
        {
            IncludeEnvironmentRepairs = false
        };

        var plan = await sut.PlanAsync(request, default);
        Assert.True(plan.IsSuccess);
        Assert.Empty(plan.Value!.Changes);
        var run = await sut.ExecuteAsync(plan.Value.PlanId, request, default);
        Assert.True(run.IsSuccess);
        Assert.Empty(run.Value!.Steps);
        Assert.Empty(calls);
    }

    [Fact]
    public async Task Manual_dcom_edit_does_not_install_unselected_environment_repairs()
    {
        var calls = new List<string>();
        var sut = new ConfigurationCoordinator(new ReadyEnvironment(), EnabledUsers(), new StubDcom(),
            new StubDlls(calls), new NullLogger(), coreComponents: new StubCoreComponents(calls));
        var request = new ConfigurationRequest(new LocalCredential("OPCUser", "password"),
            [new DcomPermissionSelection(SidValue.Parse("S-1-5-32-544"),
                DcomAclKind.MachineAccessRestriction, DcomRights.ExecuteLocal, ReplaceExisting: true)],
            new HashSet<string>()) { IncludeEnvironmentRepairs = false };

        var plan = await sut.PlanAsync(request, default);
        Assert.True(plan.IsSuccess);
        Assert.Single(plan.Value!.Changes);
        Assert.Equal("DCOM", plan.Value.Changes[0].Category);
        var run = await sut.ExecuteAsync(plan.Value.PlanId, request, default);
        Assert.True(run.IsSuccess);
        Assert.Single(run.Value!.Steps);
        Assert.Empty(calls);
    }

    [Fact]
    public async Task Plan_discloses_service_start_when_components_are_already_installed()
    {
        var calls = new List<string>();
        var users = new StubUsers
        {
            CheckResult = OperationResult<LocalUserCheck>.Success(new("OPCUser", SidValue.Parse("S-1-5-21-1"), LocalUserState.Enabled, true))
        };
        var status = new OpcCoreComponentsStatus(new Version(3, 1, 4, 132), "{PRODUCT}", true, true, "OpcEnum.exe", true, false, false, OpcCoreComponentsAction.None);
        var sut = new ConfigurationCoordinator(new ReadyEnvironment(), users, new StubDcom(), new StubDlls(calls), new NullLogger(),
            new StubBasicConfiguration(calls), new StubCoreComponents(calls, status: status));
        var result = await sut.PlanAsync(new(new LocalCredential("OPCUser", "password"), [], new HashSet<string>()), default);
        Assert.True(result.IsSuccess);
        Assert.Contains(result.Value!.Changes, change => change.DescriptionText?.Key == "Backend.Opc.StartPlan");
        Assert.DoesNotContain("core.install", calls);
    }
    [Fact]
    public async Task Planning_does_not_write_audit_or_apply_configuration()
    {
        var calls = new List<string>();
        var logger = new RecordingLogger();
        var sut = new ConfigurationCoordinator(new ReadyEnvironment(), EnabledUsers(), new StubDcom(),
            new StubDlls(calls), logger, new StubBasicConfiguration(calls), new StubCoreComponents(calls));
        var request = new ConfigurationRequest(new LocalCredential("OPCUser", "password"), [], new HashSet<string>());
        var plan = await sut.PlanAsync(request, default);
        Assert.True(plan.IsSuccess);
        Assert.Empty(logger.Events);
        Assert.Empty(calls);
        var result = await sut.ExecuteAsync(plan.Value!.PlanId, request, default);
        Assert.True(result.IsSuccess);
        Assert.Contains("configuration.confirmed", logger.Events);
    }
    [Fact]
    public async Task Wrong_existing_password_stops_before_dcom_and_dll()
    {
        var users = new StubUsers
        {
            CheckResult = OperationResult<LocalUserCheck>.Failure(new OperationError(
                "user.password", "1326", "密码验证失败", ErrorConfidence.Confirmed))
        };
        var dcom = new StubDcom();
        var dlls = new StubDlls();
        var sut = new ConfigurationCoordinator(
            new ReadyEnvironment(), users, dcom, dlls, new NullLogger());
        var credential = new LocalCredential("OPCUser", "WrongPassword");

        var result = await sut.PlanAsync(
            new ConfigurationRequest(credential, [], new HashSet<string>()),
            default);

        Assert.False(result.IsSuccess);
        Assert.Equal("user.password", result.Error!.Stage);
        Assert.Equal(0, dcom.ReadCalls);
        Assert.Equal(0, dlls.CheckCalls);
    }

    [Fact]
    public async Task Missing_user_requires_confirmation_before_create()
    {
        var users = new StubUsers
        {
            CheckResult = OperationResult<LocalUserCheck>.Success(new LocalUserCheck(
                "OPCUser", null, LocalUserState.Missing, false)),
            CreateResult = OperationResult<LocalUserCheck>.Success(new LocalUserCheck(
                "OPCUser", SidValue.Parse("S-1-5-21-1"), LocalUserState.Enabled, true))
        };
        var sut = new ConfigurationCoordinator(
            new ReadyEnvironment(), users, new StubDcom(), new StubDlls(), new NullLogger());
        var credential = new LocalCredential("OPCUser", "password");

        var declined = await sut.EnsureUserAsync(credential, false, default);
        var accepted = await sut.EnsureUserAsync(credential, true, default);

        Assert.False(declined.IsSuccess);
        Assert.Equal("user.creation-required", declined.Error!.Stage);
        Assert.NotNull(declined.Error.MessageText);
        var english = new DComEasy.Core.Localization.TextLocalizer().Render(declined.Error.MessageText,
            System.Globalization.CultureInfo.GetCultureInfo("en-US"));
        Assert.Contains("OPCUser", english);
        Assert.DoesNotContain("password", System.Text.Json.JsonSerializer.Serialize(declined.Error.MessageText), StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotMatch("[\\p{IsCJKUnifiedIdeographs}]", english);
        Assert.True(accepted.IsSuccess);
        Assert.Equal(1, users.CreateCalls);
    }

    [Fact]
    public async Task Plan_and_execute_put_reversible_configuration_before_components()
    {
        var calls = new List<string>();
        var users = new StubUsers
        {
            CheckResult = OperationResult<LocalUserCheck>.Success(new LocalUserCheck(
                "OPCUser", SidValue.Parse("S-1-5-21-1"), LocalUserState.Enabled, true))
        };
        var coreComponents = new StubCoreComponents(calls);
        var basic = new StubBasicConfiguration(calls);
        var dlls = new StubDlls(calls);
        var sut = new ConfigurationCoordinator(
            new ReadyEnvironment(), users, new StubDcom(), dlls, new NullLogger(),
            basic, coreComponents);
        var request = new ConfigurationRequest(
            new LocalCredential("OPCUser", "password"), [], new HashSet<string>())
        {
            BasicConfiguration = new DcomBasicConfigurationRequest(
                DcomAuthenticationLevelChoice.None)
        };

        var plan = await sut.PlanAsync(request, default);

        Assert.True(plan.IsSuccess);
        Assert.Equal(
            ["OPC Core Components", "DCOM 基础配置"],
            plan.Value!.Changes.Select(change => change.Category).ToArray());

        calls.Clear();
        var run = await sut.ExecuteAsync(plan.Value.PlanId, request, default);

        Assert.True(run.IsSuccess);
        Assert.True(run.Value!.Success);
        Assert.Equal(["basic.apply", "core.install", "dll.install"], calls);
    }

    [Fact]
    public async Task Later_dcom_failure_restores_basic_and_all_prior_acl_groups_in_reverse_order()
    {
        var calls = new List<string>();
        var basic = new StubBasicConfiguration(calls) { Changed = true };
        var dcom = new StubDcom(calls)
        {
            FailApplyAt = 3,
            Snapshots = Enum.GetValues<DcomAclKind>()
                .Select(kind => new DcomAclSnapshot(kind, [(byte)kind]))
                .ToArray()
        };
        var sut = new ConfigurationCoordinator(
            new ReadyEnvironment(), EnabledUsers(), dcom, new StubDlls(calls),
            new NullLogger(), basic, new StubCoreComponents(calls));
        var sid = SidValue.Parse("S-1-5-21-1");
        var request = new ConfigurationRequest(
            new LocalCredential("OPCUser", "password"),
            [
                new(sid, DcomAclKind.MachineAccessRestriction, DcomRights.ExecuteLocal),
                new(sid, DcomAclKind.DefaultAccessPermission, DcomRights.ExecuteLocal),
                new(sid, DcomAclKind.MachineLaunchRestriction, DcomRights.ExecuteLocal)
            ],
            new HashSet<string>())
        {
            IncludeEnvironmentRepairs = false,
            BasicConfiguration = new(DcomAuthenticationLevelChoice.None)
        };

        var plan = await sut.PlanAsync(request, default);
        var run = await sut.ExecuteAsync(plan.Value!.PlanId, request, default);

        Assert.False(run.Value!.Success);
        Assert.Equal(new[]
        {
            "basic.apply", "dcom.apply.1", "dcom.apply.2", "dcom.apply.3",
            "dcom.restore.2", "dcom.restore.1", "dcom.restore.0", "basic.restore"
        }, calls.Where(call => call.Contains("apply") || call.Contains("restore")));
        Assert.Contains(run.Value.Details,
            detail => detail.State == ConfigurationStepState.Restored);
        Assert.Equal(3, dcom.RestoreCalls);
    }

    [Fact]
    public async Task Restore_failure_does_not_stop_remaining_restores_and_preserves_original_failure()
    {
        var calls = new List<string>();
        var kinds = new[]
        {
            DcomAclKind.MachineAccessRestriction,
            DcomAclKind.DefaultAccessPermission,
            DcomAclKind.MachineLaunchRestriction
        };
        var dcom = new StubDcom(calls)
        {
            FailApplyAt = 3,
            FailRestoreKind = kinds[1],
            Snapshots = kinds.Select(kind => new DcomAclSnapshot(kind, [(byte)kind])).ToArray()
        };
        var sut = new ConfigurationCoordinator(
            new ReadyEnvironment(), EnabledUsers(), dcom, new StubDlls(calls),
            new NullLogger(), new StubBasicConfiguration(calls), new StubCoreComponents(calls));
        var sid = SidValue.Parse("S-1-5-21-1");
        var request = new ConfigurationRequest(
            new LocalCredential("OPCUser", "password"),
            kinds.Select(kind => new DcomPermissionSelection(
                sid, kind, DcomRights.ExecuteLocal)).ToArray(),
            new HashSet<string>())
        {
            IncludeEnvironmentRepairs = false,
            BasicConfiguration = new(DcomAuthenticationLevelChoice.None)
        };

        var plan = await sut.PlanAsync(request, default);
        var run = await sut.ExecuteAsync(plan.Value!.PlanId, request, default);

        Assert.Contains(run.Value!.Details,
            detail => detail.State == ConfigurationStepState.Failed
                      && detail.Error?.Stage == "dcom.apply");
        Assert.Contains(run.Value.Details,
            detail => detail.State == ConfigurationStepState.RestoreFailed
                      && detail.Error?.Stage == "dcom.restore");
        Assert.Equal("basic.restore", calls.Last());
    }

    [Fact]
    public async Task Component_failure_rolls_back_reversible_configuration_and_invalidates_plan()
    {
        var calls = new List<string>();
        var core = new StubCoreComponents(calls)
        {
            InstallResult = OperationResult<OpcCoreComponentsInstallResult>.Failure(
                new OperationError("opc-core-components", "simulated", "安装失败",
                    ErrorConfidence.Confirmed))
        };
        var sut = new ConfigurationCoordinator(
            new ReadyEnvironment(), EnabledUsers(), new StubDcom(), new StubDlls(calls),
            new NullLogger(), new StubBasicConfiguration(calls), core);
        var request = new ConfigurationRequest(
            new LocalCredential("OPCUser", "password"), [], new HashSet<string>())
        {
            BasicConfiguration = new(DcomAuthenticationLevelChoice.None)
        };

        var plan = await sut.PlanAsync(request, default);
        var run = await sut.ExecuteAsync(plan.Value!.PlanId, request, default);
        var repeated = await sut.ExecuteAsync(plan.Value.PlanId, request, default);

        Assert.False(run.Value!.Success);
        Assert.Contains(run.Value.Details,
            detail => detail.Name == "OPC Core Components"
                      && detail.State == ConfigurationStepState.Failed);
        Assert.Contains(run.Value.Details,
            detail => detail.Name == "DCOM 基础配置"
                      && detail.State == ConfigurationStepState.Restored);
        Assert.Equal("stale", repeated.Error?.Code);
        Assert.DoesNotContain("dll.install", calls);
    }

    [Fact]
    public async Task Failed_first_dcom_step_is_preserved_and_restores_prior_basic_configuration()
    {
        var calls = new List<string>();
        var users = EnabledUsers();
        var failedKind = DcomAclKind.MachineLaunchRestriction;
        var skippedKind = DcomAclKind.MachineAccessRestriction;
        var dcom = new StubDcom
        {
            Snapshots =
            [
                new(failedKind, new byte[] { 1 }),
                new(skippedKind, new byte[] { 2 })
            ],
            ApplyResults = new Dictionary<DcomAclKind, OperationResult<DcomAclEditResult>>
            {
                [failedKind] = OperationResult<DcomAclEditResult>.Failure(new OperationError(
                    "dcom.apply", "denied", "写入失败", ErrorConfidence.Confirmed))
            },
            RestoreResult = OperationResult<bool>.Failure(new OperationError(
                "dcom.restore", "denied", "恢复失败", ErrorConfidence.Confirmed))
        };
        var sut = new ConfigurationCoordinator(
            new ReadyEnvironment(), users, dcom, new StubDlls(calls), new NullLogger(),
            new StubBasicConfiguration(calls), new StubCoreComponents(calls));
        var sid = SidValue.Parse("S-1-5-21-1");
        var request = new ConfigurationRequest(
            new LocalCredential("OPCUser", "password"),
            [
                new(sid, failedKind, DcomRights.ExecuteLocal),
                new(sid, skippedKind, DcomRights.ExecuteLocal)
            ],
            new HashSet<string>());
        var plan = await sut.PlanAsync(request, default);

        var run = await sut.ExecuteAsync(plan.Value!.PlanId, request, default);

        Assert.True(run.IsSuccess);
        Assert.False(run.Value!.Success);
        Assert.Equal(ConfigurationStepState.Failed, run.Value.Details[1].State);
        Assert.Equal("dcom.apply", run.Value.Details[1].Error!.Stage);
        Assert.Contains(run.Value.Details,
            detail => detail.Name == "DCOM 基础配置"
                      && detail.State == ConfigurationStepState.Restored);
        Assert.Equal(1, dcom.RestoreCalls);
        Assert.DoesNotContain("dll.install", calls);
    }

    [Fact]
    public async Task Failed_basic_write_restores_its_pre_execution_snapshot()
    {
        var calls = new List<string>();
        var basic = new StubBasicConfiguration(calls)
        {
            ApplyError = new OperationError(
                "dcom.basic", "partial-write", "协议写入失败", ErrorConfidence.Confirmed)
        };
        var sut = new ConfigurationCoordinator(
            new ReadyEnvironment(), EnabledUsers(), new StubDcom(), new StubDlls(calls),
            new NullLogger(), basic, new StubCoreComponents(calls));
        var request = new ConfigurationRequest(
            new LocalCredential("OPCUser", "password"), [], new HashSet<string>())
        {
            IncludeEnvironmentRepairs = false,
            BasicConfiguration = new(DcomAuthenticationLevelChoice.None)
        };
        var plan = await sut.PlanAsync(request, default);

        var run = await sut.ExecuteAsync(plan.Value!.PlanId, request, default);

        Assert.False(run.Value!.Success);
        Assert.Equal(["basic.apply", "basic.restore"], calls);
        Assert.Contains(run.Value.Details, detail =>
            detail.Name == "DCOM 基础配置"
            && detail.State == ConfigurationStepState.Failed
            && detail.Error?.Code == "partial-write");
        Assert.Contains(run.Value.Details, detail =>
            detail.Name == "DCOM 基础配置"
            && detail.State == ConfigurationStepState.Restored);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Basic_rollback_preserves_updates_made_after_planning(bool basicWriteFails)
    {
        var calls = new List<string>();
        var basic = new StubBasicConfiguration(calls)
        {
            ApplyError = basicWriteFails
                ? new OperationError("dcom.basic", "partial-write", "协议写入失败", ErrorConfidence.Confirmed)
                : null
        };
        var dlls = new StubDlls(calls)
        {
            InstallResult = OperationResult<IReadOnlyList<OpcDllStatus>>.Failure(
                new OperationError("dll.install", "failed", "注册失败", ErrorConfidence.Confirmed))
        };
        var sut = new ConfigurationCoordinator(new ReadyEnvironment(), EnabledUsers(), new StubDcom(),
            dlls, new NullLogger(), basic, new StubCoreComponents(calls));
        var request = new ConfigurationRequest(new LocalCredential("OPCUser", "password"), [], new HashSet<string>())
        {
            BasicConfiguration = new(DcomAuthenticationLevelChoice.None)
        };
        var plan = await sut.PlanAsync(request, default);
        basic.Snapshot = new(6, true, ["ncacn_ip_tcp", "ncacn_np"]);

        var run = await sut.ExecuteAsync(plan.Value!.PlanId, request, default);

        Assert.False(run.Value!.Success);
        Assert.Equal(6, basic.Snapshot.ExplicitAuthenticationLevel);
        Assert.Equal(["ncacn_ip_tcp", "ncacn_np"], basic.Snapshot.Protocols);
        Assert.Contains("basic.restore", calls);
    }

    [Fact]
    public async Task Acl_rollback_preserves_updates_made_after_planning_for_every_attempted_group()
    {
        var calls = new List<string>();
        var kinds = Enum.GetValues<DcomAclKind>();
        var dcom = new StubDcom(calls)
        {
            FailApplyAt = kinds.Length,
            Snapshots = kinds.Select(kind => new DcomAclSnapshot(kind, [(byte)kind])).ToArray()
        };
        var sut = new ConfigurationCoordinator(new ReadyEnvironment(), EnabledUsers(), dcom,
            new StubDlls(calls), new NullLogger());
        var request = new ConfigurationRequest(new LocalCredential("OPCUser", "password"),
            kinds.Select(kind => new DcomPermissionSelection(SidValue.Parse("S-1-5-21-1"),
                kind, DcomRights.ExecuteLocal)).ToArray(), new HashSet<string>())
        {
            IncludeEnvironmentRepairs = false
        };
        var plan = await sut.PlanAsync(request, default);
        dcom.Snapshots = kinds.Select(kind => new DcomAclSnapshot(kind, [(byte)(10 + (int)kind)])).ToArray();

        var run = await sut.ExecuteAsync(plan.Value!.PlanId, request, default);

        Assert.False(run.Value!.Success);
        Assert.Equal(new byte[] { 10, 11, 12, 13 }, dcom.Snapshots.Select(snapshot => snapshot.Descriptor![0]));
        Assert.Equal(4, dcom.RestoreCalls);
    }

    [Fact]
    public async Task Rollback_skips_configuration_that_was_already_satisfied_when_execution_started()
    {
        var calls = new List<string>();
        var basic = new StubBasicConfiguration(calls);
        var kind = DcomAclKind.MachineAccessRestriction;
        var dcom = new StubDcom(calls)
        {
            Snapshots = [new(kind, [1])],
            ApplyResults = new Dictionary<DcomAclKind, OperationResult<DcomAclEditResult>>
            {
                [kind] = OperationResult<DcomAclEditResult>.Success(new([2], [2], false, false))
            }
        };
        var dlls = new StubDlls(calls)
        {
            OnInstall = () =>
            {
                basic.Snapshot = new(6, true, ["ncacn_ip_tcp", "ncacn_np"]);
                dcom.Snapshots = [new(kind, [3])];
            },
            InstallResult = OperationResult<IReadOnlyList<OpcDllStatus>>.Failure(
                new OperationError("dll.install", "failed", "注册失败", ErrorConfidence.Confirmed))
        };
        var sut = new ConfigurationCoordinator(new ReadyEnvironment(), EnabledUsers(), dcom,
            dlls, new NullLogger(), basic, new StubCoreComponents(calls));
        var request = new ConfigurationRequest(new LocalCredential("OPCUser", "password"),
            [new(SidValue.Parse("S-1-5-21-1"), kind, DcomRights.ExecuteLocal)], new HashSet<string>())
        {
            BasicConfiguration = new(DcomAuthenticationLevelChoice.None)
        };
        var plan = await sut.PlanAsync(request, default);
        basic.Snapshot = new(1, true, ["ncacn_ip_tcp"]);
        dcom.Snapshots = [new(kind, [2])];

        var run = await sut.ExecuteAsync(plan.Value!.PlanId, request, default);

        Assert.False(run.Value!.Success);
        Assert.Equal(6, basic.Snapshot.ExplicitAuthenticationLevel);
        Assert.Equal(["ncacn_ip_tcp", "ncacn_np"], basic.Snapshot.Protocols);
        Assert.Equal(new byte[] { 3 }, dcom.Snapshots.Single().Descriptor);
        Assert.DoesNotContain(run.Value.Details, detail => detail.State == ConfigurationStepState.Restored);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Failed_execution_snapshot_read_stops_before_configuration_is_written(bool basicReadFails)
    {
        var calls = new List<string>();
        var basic = new StubBasicConfiguration(calls);
        var dcom = new StubDcom(calls);
        var sut = new ConfigurationCoordinator(new ReadyEnvironment(), EnabledUsers(), dcom,
            new StubDlls(calls), new NullLogger(), basic, new StubCoreComponents(calls));
        var request = new ConfigurationRequest(new LocalCredential("OPCUser", "password"),
            [new(SidValue.Parse("S-1-5-21-1"), DcomAclKind.MachineAccessRestriction, DcomRights.ExecuteLocal)], new HashSet<string>());
        var plan = await sut.PlanAsync(request, default);
        var error = new OperationError(basicReadFails ? "dcom.basic.read" : "dcom.read", "denied",
            "读取失败", ErrorConfidence.Confirmed);
        if (basicReadFails) basic.ReadError = error;
        else dcom.ReadError = error;

        var run = await sut.ExecuteAsync(plan.Value!.PlanId, request, default);

        Assert.False(run.IsSuccess);
        Assert.Equal(error, run.Error);
        Assert.Empty(calls);
    }

    [Fact]
    public async Task Unwritable_audit_log_stops_before_first_system_write()
    {
        var calls = new List<string>();
        var logger = new FailingLogger { FailValidation = true };
        var sut = new ConfigurationCoordinator(
            new ReadyEnvironment(), EnabledUsers(), new StubDcom(), new StubDlls(calls), logger,
            new StubBasicConfiguration(calls), new StubCoreComponents(calls));
        var request = new ConfigurationRequest(
            new LocalCredential("OPCUser", "password"), [], new HashSet<string>());
        var plan = await sut.PlanAsync(request, default);

        var run = await sut.ExecuteAsync(plan.Value!.PlanId, request, default);

        Assert.False(run.IsSuccess);
        Assert.Equal("audit.preflight", run.Error!.Stage);
        Assert.Empty(calls);
    }

    [Fact]
    public async Task Completion_log_failure_is_a_warning_not_a_write_failure()
    {
        var calls = new List<string>();
        var logger = new FailingLogger { FailCompletionWrite = true };
        var sut = new ConfigurationCoordinator(
            new ReadyEnvironment(), EnabledUsers(), new StubDcom(), new StubDlls(calls), logger,
            new StubBasicConfiguration(calls), new StubCoreComponents(calls));
        var request = new ConfigurationRequest(
            new LocalCredential("OPCUser", "password"), [], new HashSet<string>());
        var plan = await sut.PlanAsync(request, default);

        var run = await sut.ExecuteAsync(plan.Value!.PlanId, request, default);

        Assert.True(run.IsSuccess);
        Assert.True(run.Value!.Success);
        Assert.Single(run.Value.Warnings);
        Assert.Contains("日志", run.Value.Warnings[0]);
    }

    [Fact]
    public async Task Cancellation_between_permission_groups_restores_only_completed_writes()
    {
        using var cancellation = new CancellationTokenSource();
        var calls = new List<string>();
        var dcom = new StubDcom(calls)
        {
            Snapshots = Enum.GetValues<DcomAclKind>().Select(kind => new DcomAclSnapshot(kind, [(byte)kind])).ToArray()
        };
        var sut = new ConfigurationCoordinator(new ReadyEnvironment(), EnabledUsers(), dcom,
            new StubDlls(calls), new NullLogger(), new StubBasicConfiguration(calls) { Changed = true },
            new StubCoreComponents(calls));
        var sid = SidValue.Parse("S-1-5-21-1");
        var request = new ConfigurationRequest(new LocalCredential("OPCUser", "password"),
            [new(sid, DcomAclKind.MachineAccessRestriction, DcomRights.ExecuteLocal),
             new(sid, DcomAclKind.DefaultAccessPermission, DcomRights.ExecuteLocal)], new HashSet<string>())
        {
            BasicConfiguration = new(DcomAuthenticationLevelChoice.None),
            Progress = new InlineProgress<string>(_ => { if (dcom.ApplyCalls == 1) cancellation.Cancel(); })
        };
        var plan = await sut.PlanAsync(request, default);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            sut.ExecuteAsync(plan.Value!.PlanId, request, cancellation.Token));
        Assert.Equal(["basic.apply", "dcom.apply.1", "dcom.restore.0", "basic.restore"],
            calls.Where(call => call.Contains("apply") || call.Contains("restore")));
        Assert.DoesNotContain(calls, call => call.Contains("install"));
    }

    [Fact]
    public async Task Execute_reports_each_actual_write_stage_and_progress_is_not_fingerprinted()
    {
        var calls = new List<string>();
        var reported = new List<string>();
        var localizedStages = new List<DComEasy.Core.Localization.LocalizedText>();
        var sut = new ConfigurationCoordinator(
            new ReadyEnvironment(), EnabledUsers(), new StubDcom(), new StubDlls(calls),
            new NullLogger(), new StubBasicConfiguration(calls), new StubCoreComponents(calls));
        var request = new ConfigurationRequest(
            new LocalCredential("OPCUser", "password"), [], new HashSet<string>())
        {
            Progress = new Progress<string>(reported.Add)
        };
        var plan = await sut.PlanAsync(request, default);
        var executionRequest = request with
        {
            Progress = new InlineProgress<string>(reported.Add),
            LocalizedProgress = new InlineProgress<DComEasy.Core.Localization.LocalizedText>(localizedStages.Add)
        };

        var run = await sut.ExecuteAsync(plan.Value!.PlanId, executionRequest, default);

        Assert.True(run.IsSuccess);
        Assert.Equal(["DCOM 基础配置", "OPC Core Components", "OPC DLL"], reported);
        var localizer = new DComEasy.Core.Localization.TextLocalizer();
        Assert.Equal(["DCOM settings", "OPC Core Components", "OPC DLL"],
            localizedStages.Select(text => localizer.Render(text, System.Globalization.CultureInfo.GetCultureInfo("en-US"))));
    }

    [Fact]
    public async Task Dll_restore_failure_is_returned_as_a_complete_run_result()
    {
        var calls = new List<string>();
        var dlls = new StubDlls(calls)
        {
            InstallResult = OperationResult<IReadOnlyList<OpcDllStatus>>.Failure(new OperationError(
                "dll.install-restore", "timeout", "原始失败；恢复失败", ErrorConfidence.Confirmed))
        };
        var logger = new RecordingLogger();
        var sut = new ConfigurationCoordinator(
            new ReadyEnvironment(), EnabledUsers(), new StubDcom(), dlls,
            logger, new StubBasicConfiguration(calls), new StubCoreComponents(calls, true));
        var request = new ConfigurationRequest(
            new LocalCredential("OPCUser", "password"), [], new HashSet<string>());
        var plan = await sut.PlanAsync(request, default);

        var run = await sut.ExecuteAsync(plan.Value!.PlanId, request, default);

        Assert.True(run.IsSuccess);
        Assert.False(run.Value!.Success);
        Assert.True(run.Value.RestartRequired);
        var dllDetail = Assert.Single(run.Value.Details, detail => detail.Name == "OPC DLL");
        Assert.Equal(ConfigurationStepState.RestoreFailed, dllDetail.State);
        Assert.Equal("dll.install-restore", dllDetail.Error!.Stage);
        Assert.Equal(true, logger.CompletedFields!["restartRequired"]);
        Assert.NotNull(logger.CompletedFields["warnings"]);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Cancelled_dll_restore_failure_preserves_error_and_finishes_configuration_cleanup(bool hasPriorChanges)
    {
        using var cancellation = new CancellationTokenSource();
        var calls = new List<string>();
        var basic = new StubBasicConfiguration(calls);
        var kind = DcomAclKind.MachineAccessRestriction;
        var dcom = new StubDcom(calls) { Snapshots = [new(kind, [10])] };
        var error = new OperationError("dll.install-restore", "failed", "取消安装后恢复注册失败",
            ErrorConfidence.Confirmed);
        var dlls = new StubDlls(calls)
        {
            OnInstall = cancellation.Cancel,
            InstallResult = OperationResult<IReadOnlyList<OpcDllStatus>>.Failure(error)
        };
        var logger = new RecordingLogger();
        var sut = new ConfigurationCoordinator(new ReadyEnvironment(), EnabledUsers(), dcom,
            dlls, logger, hasPriorChanges ? basic : null);
        var request = new ConfigurationRequest(new LocalCredential("OPCUser", "password"),
            hasPriorChanges ? [new(SidValue.Parse("S-1-5-21-1"), kind, DcomRights.ExecuteLocal)] : [],
            new HashSet<string>())
        {
            BasicConfiguration = new(DcomAuthenticationLevelChoice.None)
        };
        var plan = await sut.PlanAsync(request, default);

        var run = await sut.ExecuteAsync(plan.Value!.PlanId, request, cancellation.Token);

        Assert.True(cancellation.IsCancellationRequested);
        Assert.True(run.IsSuccess);
        Assert.False(run.Value!.Success);
        Assert.Equal(error, Assert.Single(run.Value.Steps, step => !step.IsSuccess).Error);
        var failedDll = Assert.Single(run.Value.Details, detail => detail.Name == "OPC DLL");
        Assert.Equal(ConfigurationStepState.RestoreFailed, failedDll.State);
        Assert.Equal(error, failedDll.Error);
        Assert.Equal(2, basic.Snapshot.ExplicitAuthenticationLevel);
        Assert.Equal(new byte[] { 10 }, dcom.Snapshots.Single().Descriptor);
        Assert.Equal(hasPriorChanges ? 2 : 0,
            run.Value.Details.Count(detail => detail.State == ConfigurationStepState.Restored));
        Assert.Contains("configuration.completed", logger.Events);
        Assert.Equal(false, logger.CompletedFields!["success"]);
    }

    private static StubUsers EnabledUsers() => new()
    {
        CheckResult = OperationResult<LocalUserCheck>.Success(new LocalUserCheck(
            "OPCUser", SidValue.Parse("S-1-5-21-1"), LocalUserState.Enabled, true))
    };

    private sealed class ReadyEnvironment : IEnvironmentScanner
    {
        public Task<OperationResult<EnvironmentSnapshot>> ScanAsync(CancellationToken token) =>
            Task.FromResult(OperationResult<EnvironmentSnapshot>.Success(new EnvironmentSnapshot(
                "Windows", Architecture.X64, true,
                [
                    new("RpcSs", true, true),
                    new("DcomLaunch", true, true),
                    new("RpcEptMapper", true, true)
                ])));
    }

    private sealed class StubUsers : ILocalUserService
    {
        public required OperationResult<LocalUserCheck> CheckResult { get; init; }
        public OperationResult<LocalUserCheck>? CreateResult { get; init; }
        public int CreateCalls { get; private set; }
        public Task<OperationResult<LocalUserCheck>> CheckAsync(LocalCredential c, CancellationToken t) =>
            Task.FromResult(CheckResult);
        public Task<OperationResult<LocalUserCheck>> CreateAsync(LocalCredential c, CancellationToken t)
        {
            CreateCalls++;
            return Task.FromResult(CreateResult ?? CheckResult);
        }
    }

    private sealed class StubDcom(List<string>? calls = null) : IDcomPermissionStore
    {
        public IReadOnlyList<DcomAclSnapshot> Snapshots { get; set; } = [];
        public OperationError? ReadError { get; set; }
        public IReadOnlyDictionary<DcomAclKind, OperationResult<DcomAclEditResult>> ApplyResults { get; init; }
            = new Dictionary<DcomAclKind, OperationResult<DcomAclEditResult>>();
        public OperationResult<bool> RestoreResult { get; init; } = OperationResult<bool>.Success(true);
        public DcomAclKind? FailRestoreKind { get; init; }
        public OperationResult<DcomAclEditResult> PreviewResult { get; init; } =
            OperationResult<DcomAclEditResult>.Success(new([], [], true, false));
        public int ReadCalls { get; private set; }
        public int ApplyCalls { get; private set; }
        public int RestoreCalls { get; private set; }
        public int? FailApplyAt { get; init; }
        public Task<OperationResult<IReadOnlyList<DcomAclSnapshot>>> ReadAsync(CancellationToken t)
        {
            ReadCalls++;
            return Task.FromResult(ReadError is null
                ? OperationResult<IReadOnlyList<DcomAclSnapshot>>.Success(Snapshots)
                : OperationResult<IReadOnlyList<DcomAclSnapshot>>.Failure(ReadError));
        }
        public Task<OperationResult<DcomAclEditResult>> ApplyAsync(
            DcomAclKind k, IReadOnlyCollection<DcomPermissionSelection> s, CancellationToken t)
        {
            ApplyCalls++;
            calls?.Add($"dcom.apply.{ApplyCalls}");
            if (!ApplyResults.TryGetValue(k, out var configuredResult) || !configuredResult.IsSuccess
                || configuredResult.Value!.Changed)
                Snapshots = Snapshots.Select(snapshot => snapshot.Kind == k
                    ? new DcomAclSnapshot(k, [200])
                    : snapshot).ToArray();
            if (ApplyCalls == FailApplyAt)
            {
                return Task.FromResult(OperationResult<DcomAclEditResult>.Failure(new OperationError(
                    "dcom.apply", "simulated", "写入失败", ErrorConfidence.Confirmed)));
            }
            return Task.FromResult(ApplyResults.TryGetValue(k, out var result)
                ? result
                : OperationResult<DcomAclEditResult>.Success(new([], [], true, false)));
        }
        public Task<OperationResult<DcomAclEditResult>> PreviewAsync(
            DcomAclKind k, IReadOnlyCollection<DcomPermissionSelection> s, CancellationToken t) =>
            Task.FromResult(PreviewResult);
        public Task<OperationResult<bool>> RestoreAsync(DcomAclSnapshot s, CancellationToken t)
        {
            t.ThrowIfCancellationRequested();
            RestoreCalls++;
            calls?.Add($"dcom.restore.{ApplyCalls - RestoreCalls}");
            if (s.Kind == FailRestoreKind)
            {
                return Task.FromResult(OperationResult<bool>.Failure(new OperationError(
                    "dcom.restore", "simulated", "恢复失败", ErrorConfidence.Confirmed)));
            }
            if (RestoreResult.IsSuccess)
                Snapshots = Snapshots.Select(snapshot => snapshot.Kind == s.Kind ? s : snapshot).ToArray();
            return Task.FromResult(RestoreResult);
        }
    }

    private sealed class StubDlls(List<string>? calls = null) : IOpcDllService
    {
        public IReadOnlyList<OpcDllStatus> Statuses { get; init; } = [];
        public IReadOnlySet<string>? SelectedFiles { get; private set; }
        public OperationResult<IReadOnlyList<OpcDllStatus>> InstallResult { get; init; } =
            OperationResult<IReadOnlyList<OpcDllStatus>>.Success([]);
        public int CheckCalls { get; private set; }
        public Action? OnInstall { get; init; }
        public Task<OperationResult<IReadOnlyList<OpcDllStatus>>> CheckAsync(CancellationToken t)
        {
            CheckCalls++;
            return Task.FromResult(OperationResult<IReadOnlyList<OpcDllStatus>>.Success(Statuses));
        }
        public Task<OperationResult<IReadOnlyList<OpcDllStatus>>> InstallAndRegisterAsync(
            IReadOnlySet<string> c,
            CancellationToken t, IReadOnlySet<string>? selectedFiles = null)
        {
            SelectedFiles = selectedFiles;
            calls?.Add("dll.install");
            OnInstall?.Invoke();
            return Task.FromResult(InstallResult);
        }
        public Task<OperationResult<bool>> RestoreAsync(string b, CancellationToken t) => throw new NotSupportedException();
    }

    private sealed class StubBasicConfiguration(List<string> calls) : IDcomBasicConfigurationStore
    {
        public bool Changed { get; init; } = true;
        public OperationError? ApplyError { get; init; }
        public OperationError? ReadError { get; set; }
        public DcomBasicConfigurationSnapshot Snapshot { get; set; } = new(2, true, ["ncacn_ip_tcp"]);

        public Task<OperationResult<DcomBasicConfigurationSnapshot>> ReadAsync(
            CancellationToken cancellationToken) =>
            Task.FromResult(ReadError is null
                ? OperationResult<DcomBasicConfigurationSnapshot>.Success(Snapshot)
                : OperationResult<DcomBasicConfigurationSnapshot>.Failure(ReadError));

        public Task<OperationResult<IReadOnlyList<DcomBasicConfigurationChange>>> PreviewAsync(
            DcomBasicConfigurationRequest request,
            CancellationToken cancellationToken) =>
            Task.FromResult(OperationResult<IReadOnlyList<DcomBasicConfigurationChange>>.Success(
                [new("默认身份验证级别", "连接", "无")]));

        public Task<OperationResult<DcomBasicConfigurationSnapshot>> ApplyAsync(
            DcomBasicConfigurationRequest request,
            CancellationToken cancellationToken)
        {
            calls.Add("basic.apply");
            if (Changed) Snapshot = new(1, true, ["ncacn_ip_tcp"]);
            if (ApplyError is not null)
                return Task.FromResult(
                    OperationResult<DcomBasicConfigurationSnapshot>.Failure(ApplyError));
            return Task.FromResult(OperationResult<DcomBasicConfigurationSnapshot>.Success(
                Snapshot));
        }

        public Task<OperationResult<bool>> RestoreAsync(
            DcomBasicConfigurationSnapshot snapshot,
            CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            calls.Add("basic.restore");
            Snapshot = snapshot;
            return Task.FromResult(OperationResult<bool>.Success(true));
        }
    }

    private sealed class StubCoreComponents(List<string> calls, bool restartRequired = false, OpcCoreComponentsStatus? status = null) : IOpcCoreComponentsService
    {
        public OperationResult<OpcCoreComponentsInstallResult>? InstallResult { get; init; }

        public Task<OperationResult<OpcCoreComponentsStatus>> CheckAsync(
            CancellationToken cancellationToken) =>
            Task.FromResult(OperationResult<OpcCoreComponentsStatus>.Success(status ?? new(
                null, null, false, false, null, false, false, false,
                OpcCoreComponentsAction.Install)));

        public Task<OperationResult<OpcCoreComponentsInstallResult>> InstallOrRepairAsync(
            CancellationToken cancellationToken, bool serviceOnly = false)
        {
            calls.Add(serviceOnly ? "service.start" : "core.install");
            if (InstallResult is not null) return Task.FromResult(InstallResult);
            var ready = new OpcCoreComponentsStatus(
                new Version(3, 1, 4, 132), "{PRODUCT}", true, true, "OpcEnum.exe",
                true, true, false, OpcCoreComponentsAction.None);
            return Task.FromResult(OperationResult<OpcCoreComponentsInstallResult>.Success(
                new(ready, true, restartRequired, "install.log")));
        }
    }

    private sealed class NullLogger : IAuditLogger
    {
        public Task WriteAsync(string e, IReadOnlyDictionary<string, object?> f, CancellationToken t) => Task.CompletedTask;
    }

    private sealed class FailingLogger : IAuditLogger
    {
        public bool FailValidation { get; init; }
        public bool FailCompletionWrite { get; init; }

        public Task ValidateWritableAsync(CancellationToken cancellationToken) =>
            FailValidation
                ? Task.FromException(new IOException("日志目录不可写"))
                : Task.CompletedTask;

        public Task WriteAsync(string eventName, IReadOnlyDictionary<string, object?> fields, CancellationToken token) =>
            FailCompletionWrite && eventName == "configuration.completed"
                ? Task.FromException(new IOException("日志写入失败"))
                : Task.CompletedTask;
    }

    private sealed class InlineProgress<T>(Action<T> report) : IProgress<T>
    {
        public void Report(T value) => report(value);
    }

    private sealed class RecordingLogger : IAuditLogger
    {
        public List<string> Events { get; } = [];
        public IReadOnlyDictionary<string, object?>? CompletedFields { get; private set; }

        public Task WriteAsync(
            string eventName,
            IReadOnlyDictionary<string, object?> fields,
            CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            Events.Add(eventName);
            if (eventName == "configuration.completed")
                CompletedFields = fields;
            return Task.CompletedTask;
        }
    }
}
