using DComEasy.App;
using DComEasy.Core.Dcom;
using DComEasy.Core.Environment;

namespace DComEasy.Core.Tests.Presentation;

public sealed class DcomPermissionGridLayoutTests
{
    [Fact]
    public void Creates_four_sections_with_only_the_six_document_roles()
    {
        var rows = DcomPermissionGridLayout.Rows;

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
        Assert.DoesNotContain(rows, row => row.PrincipalName == "OPC 用户");
    }

    [Theory]
    [InlineData(DcomPermissionArea.Access, DcomPermissionScope.Restriction, DcomAclKind.MachineAccessRestriction)]
    [InlineData(DcomPermissionArea.Access, DcomPermissionScope.Default, DcomAclKind.DefaultAccessPermission)]
    [InlineData(DcomPermissionArea.LaunchAndActivation, DcomPermissionScope.Restriction, DcomAclKind.MachineLaunchRestriction)]
    [InlineData(DcomPermissionArea.LaunchAndActivation, DcomPermissionScope.Default, DcomAclKind.DefaultLaunchPermission)]
    public void Maps_each_visual_section_to_its_own_acl(
        DcomPermissionArea area,
        DcomPermissionScope scope,
        DcomAclKind expected)
    {
        Assert.Equal(expected, DcomPermissionGridLayout.AclKind(area, scope));
    }

    [Fact]
    public void Access_and_launch_sections_expose_only_their_applicable_columns()
    {
        Assert.Equal(
            ["LocalAccess", "RemoteAccess"],
            DcomPermissionGridLayout.ApplicableColumns(DcomPermissionArea.Access));
        Assert.Equal(
            ["LocalLaunch", "RemoteLaunch", "LocalActivation", "RemoteActivation"],
            DcomPermissionGridLayout.ApplicableColumns(DcomPermissionArea.LaunchAndActivation));
    }

    [Theory]
    [InlineData(new[] { false, false }, true)]
    [InlineData(new[] { true, false }, true)]
    [InlineData(new[] { true, true }, false)]
    public void Column_header_toggles_only_from_editable_checkbox_values(
        bool[] editableValues,
        bool expected)
    {
        Assert.Equal(expected, DcomPermissionGridLayout.BulkSelectionTarget(editableValues));
    }
}
