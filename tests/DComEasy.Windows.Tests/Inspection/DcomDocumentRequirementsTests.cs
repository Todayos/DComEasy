using DComEasy.Core.Common;
using DComEasy.Core.Dcom;
using DComEasy.Core.Environment;
using DComEasy.Windows.Inspection;

namespace DComEasy.Windows.Tests.Inspection;

public sealed class DcomDocumentRequirementsTests
{
    [Theory]
    [InlineData(1, "无")]
    [InlineData(2, "连接")]
    [InlineData(5, "数据包完整性")]
    [InlineData(null, "Windows 系统默认（连接）")]
    public void Authentication_level_is_reported_without_forcing_a_value(
        int? registryValue,
        string expectedValue)
    {
        var item = DcomDocumentRequirements.AuthenticationLevel(registryValue);

        Assert.Equal(InspectionStatus.Information, item.Status);
        Assert.Equal(expectedValue, item.Value);
        Assert.Equal("由用户在执行配置页指定；默认保持当前值", item.RequiredValue);
    }

    [Fact]
    public void Protocol_list_passes_when_at_least_one_protocol_is_present()
    {
        var configured = DcomDocumentRequirements.Protocols(["ncacn_ip_tcp"]);
        var alternateProtocol = DcomDocumentRequirements.Protocols(["ncacn_np"]);
        var missing = DcomDocumentRequirements.Protocols([]);

        Assert.Equal(InspectionStatus.Passed, configured.Status);
        Assert.Equal(InspectionStatus.Passed, alternateProtocol.Status);
        Assert.Equal(InspectionStatus.Failed, missing.Status);
        Assert.Equal("至少配置一个由用户选择的默认协议", configured.RequiredValue);
    }

    [Fact]
    public void Access_acl_is_summarized_against_all_documented_principals()
    {
        DcomAclEntry[] entries =
        [
            new("S-1-5-32-544", true, 7),
            new("S-1-5-18", true, 7),
            new("S-1-1-0", true, 7),
            new("S-1-5-7", true, 7),
            new("S-1-5-4", true, 7),
            new("S-1-5-2", true, 7)
        ];

        var item = DcomDocumentRequirements.Acl(
            "访问权限（编辑限制）",
            entries,
            DcomRights.ExecuteLocal | DcomRights.ExecuteRemote);

        Assert.Equal(InspectionStatus.Passed, item.Status);
        Assert.Equal("6/6 个用户/组已配置", item.Value);
        Assert.Equal("6 个目标用户/组：本地访问、远程访问", item.RequiredValue);
    }

    [Fact]
    public void Existing_permission_matrix_excludes_rights_blocked_by_deny_aces()
    {
        var opcSid = SidValue.Parse("S-1-5-21-1-2-3-1001");
        DcomAclEntry[] access =
        [
            new(opcSid.Value, true, 7),
            new("S-1-1-0", false, 4)
        ];
        DcomAclEntry[] launch = [new(opcSid.Value, true, 31)];

        var states = DcomDocumentRequirements.PermissionMatrix(access, launch, opcSid);

        var opc = Assert.Single(states, state => state.PrincipalKey == "{OPC_USER}");
        Assert.True(opc.AccessRights.HasFlag(DcomRights.ExecuteLocal));
        Assert.False(opc.AccessRights.HasFlag(DcomRights.ExecuteRemote));
        Assert.True(opc.LaunchRights.HasFlag(DcomRights.ActivateRemote));
    }

    [Fact]
    public void Role_permission_matrix_is_ordered_by_area_scope_and_principal()
    {
        DcomAclEntry[] accessRestriction = [new("S-1-5-32-544", true, 7)];
        DcomAclEntry[] launchRestriction = [new("S-1-5-32-544", true, 31)];

        var rows = DcomDocumentRequirements.RolePermissionMatrix(
            accessRestriction,
            [],
            launchRestriction,
            []);

        Assert.Equal(24, rows.Count);
        Assert.Equal(
            (DcomPermissionArea.Access, DcomPermissionScope.Restriction, "Administrators"),
            (rows[0].Area, rows[0].Scope, rows[0].PrincipalName));
        Assert.Equal(
            (DcomPermissionArea.Access, DcomPermissionScope.Default, "Administrators"),
            (rows[6].Area, rows[6].Scope, rows[6].PrincipalName));
        Assert.Equal(
            (DcomPermissionArea.LaunchAndActivation, DcomPermissionScope.Restriction, "Administrators"),
            (rows[12].Area, rows[12].Scope, rows[12].PrincipalName));
        Assert.Equal(
            (DcomPermissionArea.LaunchAndActivation, DcomPermissionScope.Default, "Administrators"),
            (rows[18].Area, rows[18].Scope, rows[18].PrincipalName));
        Assert.True(rows[0].IsConfigured);
        Assert.False(rows[6].IsConfigured);
        Assert.True(rows[12].IsConfigured);
        Assert.False(rows[18].IsConfigured);
    }

    [Fact]
    public void Legacy_execute_only_aces_are_expanded_for_default_access_and_launch_permissions()
    {
        DcomAclEntry[] legacy = [new("S-1-5-32-544", true, (int)DcomRights.Execute)];

        var rows = DcomDocumentRequirements.RolePermissionMatrix([], legacy, [], legacy);

        var defaultAccess = rows[6];
        Assert.True(defaultAccess.Rights.HasFlag(DcomRights.ExecuteLocal));
        Assert.True(defaultAccess.Rights.HasFlag(DcomRights.ExecuteRemote));
        Assert.True(defaultAccess.IsConfigured);

        var defaultLaunch = rows[18];
        Assert.True(defaultLaunch.Rights.HasFlag(DcomRights.ExecuteLocal));
        Assert.True(defaultLaunch.Rights.HasFlag(DcomRights.ExecuteRemote));
        Assert.True(defaultLaunch.Rights.HasFlag(DcomRights.ActivateLocal));
        Assert.True(defaultLaunch.Rights.HasFlag(DcomRights.ActivateRemote));
        Assert.True(defaultLaunch.IsConfigured);
    }

    [Fact]
    public void Role_permission_matrix_distinguishes_absent_roles_from_incomplete_roles()
    {
        DcomAclEntry[] partialAccess =
        [
            new("S-1-5-32-544", true, (int)(DcomRights.Execute | DcomRights.ExecuteLocal))
        ];

        var rows = DcomDocumentRequirements.RolePermissionMatrix(partialAccess, [], [], []);

        Assert.True(rows[0].IsPresent);
        Assert.False(rows[0].IsConfigured);
        Assert.False(rows[1].IsPresent);
        Assert.False(rows[1].IsConfigured);
    }

    [Fact]
    public void System_default_access_marks_every_returned_principal_as_windows_default()
    {
        DcomAclEntry[] effectiveDefaultAccess =
        [
            new("S-1-5-32-544", true, 7),
            new("S-1-5-18", true, 7)
        ];

        var rows = DcomDocumentRequirements.RolePermissionMatrix(
            accessRestriction: [],
            accessDefault: effectiveDefaultAccess,
            launchRestriction: [],
            launchDefault: [],
            accessDefaultIsExplicit: false);

        var administrators = rows[6];
        var system = rows[7];

        Assert.Equal(DcomPermissionOrigin.WindowsDefault, administrators.Origin);
        Assert.True(administrators.IsPresent);
        Assert.True(administrators.IsConfigured);
        Assert.Equal(DcomPermissionOrigin.WindowsDefault, system.Origin);
        Assert.True(system.IsPresent);
        Assert.True(system.IsConfigured);
    }

    [Fact]
    public void Configuration_matrix_excludes_opc_user_from_permission_sections()
    {
        var opcSid = SidValue.Parse("S-1-5-21-1-2-3-1001");
        DcomAclEntry[] access = [new(opcSid.Value, true, 7)];
        DcomAclEntry[] launch = [new(opcSid.Value, true, 31)];

        var rows = DcomDocumentRequirements.ConfigurationPermissionMatrix(
            access,
            access,
            launch,
            launch,
            accessDefaultIsExplicit: true,
            launchDefaultIsExplicit: true);

        Assert.Equal(24, rows.Count);
        Assert.DoesNotContain(rows, row => row.PrincipalName == "OPC 用户");
        Assert.DoesNotContain(rows, row => row.Sid == opcSid);
    }

    [Fact]
    public void Saved_permissions_do_not_become_warnings_when_system_defaults_differ()
    {
        DcomAclEntry[] savedAccess = [new("S-1-5-32-544", true, 7)];

        var rows = DcomDocumentRequirements.ConfiguredRolePermissionMatrix(
            systemDefaultAccessRestriction: [],
            systemDefaultAccessDefault: [],
            systemDefaultLaunchRestriction: [],
            systemDefaultLaunchDefault: [],
            configuredAccessRestriction: savedAccess,
            configuredAccessDefault: null,
            configuredLaunchRestriction: null,
            configuredLaunchDefault: null);

        var administrators = rows[0];
        Assert.Equal(DcomPermissionApplicationState.Configured,
            administrators.ApplicationState);
        Assert.True(administrators.ConfiguredRights.HasFlag(DcomRights.ExecuteLocal));
        Assert.True(administrators.Rights.HasFlag(DcomRights.ExecuteLocal));
        Assert.True(administrators.IsConfigured);
    }

    [Fact]
    public void All_configured_roles_pass_when_system_defaults_only_contain_administrators()
    {
        string[] sids = ["S-1-5-32-544", "S-1-5-18", "S-1-1-0", "S-1-5-7", "S-1-5-4", "S-1-5-2"];
        var access = sids.Select(sid => new DcomAclEntry(sid, true, 7)).ToArray();
        var launch = sids.Select(sid => new DcomAclEntry(sid, true, 31)).ToArray();
        DcomAclEntry[] defaultAccess = [new(sids[0], true, 7)];
        DcomAclEntry[] defaultLaunch = [new(sids[0], true, 31)];

        var rows = DcomDocumentRequirements.ConfiguredRolePermissionMatrix(
            defaultAccess, defaultAccess, defaultLaunch, defaultLaunch,
            access, access, launch, launch);

        Assert.Equal(24, rows.Count);
        Assert.All(rows, row =>
        {
            Assert.Equal(DcomPermissionApplicationState.Configured, row.ApplicationState);
            Assert.Equal(DcomPermissionOrigin.Explicit, row.Origin);
            Assert.True(row.IsConfigured);
        });
    }

    [Fact]
    public void Empty_saved_acl_does_not_fall_back_to_more_permissive_system_defaults()
    {
        DcomAclEntry[] defaults = [new("S-1-5-32-544", true, 7)];
        var rows = DcomDocumentRequirements.ConfiguredRolePermissionMatrix(
            defaults, [], [], [], [], null, null, null);

        Assert.Equal(DcomPermissionApplicationState.NotConfigured, rows[0].ApplicationState);
        Assert.False(rows[0].IsPresent);
        Assert.Equal(DcomRights.None, rows[0].Rights);
    }

    [Fact]
    public void Defaults_with_denied_remote_access_do_not_pass_either_matrix()
    {
        DcomAclEntry[] defaults = [new("S-1-5-32-544", true, 7), new("S-1-1-0", false, 4)];
        var inspection = DcomDocumentRequirements.ConfiguredRolePermissionMatrix(
            [], defaults, [], [], null, null, null, null);
        var configuration = DcomDocumentRequirements.ConfigurationPermissionMatrix(
            [], defaults, [], [], accessDefaultIsExplicit: false, launchDefaultIsExplicit: false);

        foreach (var row in new[] { inspection[6], configuration[6] })
        {
            Assert.Equal(DcomPermissionOrigin.WindowsDefault, row.Origin);
            Assert.False(row.IsConfigured);
            Assert.False(row.Rights.HasFlag(DcomRights.ExecuteRemote));
        }
    }

    [Fact]
    public void Reconciled_matrix_distinguishes_effective_explicit_and_windows_default_permissions()
    {
        DcomAclEntry[] access = [new("S-1-5-32-544", true, 7)];

        var explicitRows = DcomDocumentRequirements.ConfiguredRolePermissionMatrix(
            access, [], [], [], access, null, null, null);
        var defaultRows = DcomDocumentRequirements.ConfiguredRolePermissionMatrix(
            access, [], [], [], null, null, null, null);

        Assert.Equal(DcomPermissionApplicationState.Configured,
            explicitRows[0].ApplicationState);
        Assert.Equal(DcomPermissionApplicationState.WindowsDefault,
            defaultRows[0].ApplicationState);
        Assert.True(explicitRows[0].IsConfigured);
        Assert.True(defaultRows[0].IsConfigured);
    }

    [Fact]
    public void Reconciled_matrix_does_not_accept_an_effective_value_when_saved_configuration_is_incomplete()
    {
        DcomAclEntry[] effectiveAccess = [new("S-1-5-32-544", true, 7)];
        DcomAclEntry[] incompleteSavedAccess = [new("S-1-5-32-544", true, 3)];

        var rows = DcomDocumentRequirements.ConfiguredRolePermissionMatrix(
            effectiveAccess, [], [], [], incompleteSavedAccess, null, null, null);

        Assert.Equal(DcomPermissionApplicationState.NotConfigured, rows[0].ApplicationState);
        Assert.False(rows[0].IsConfigured);
    }

}
