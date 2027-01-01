using DComEasy.Core.Dcom;
using DComEasy.Windows.Dcom;

namespace DComEasy.Windows.Tests.Dcom;

public sealed class DcomSystemSecurityPermissionsTests
{
    [Theory]
    [InlineData(DcomAclKind.DefaultLaunchPermission)]
    [InlineData(DcomAclKind.DefaultAccessPermission)]
    [InlineData(DcomAclKind.MachineLaunchRestriction)]
    [InlineData(DcomAclKind.MachineAccessRestriction)]
    public async Task Background_inspection_can_read_a_valid_native_security_descriptor(DcomAclKind kind)
    {
        if (!OperatingSystem.IsWindows()) return;

        var descriptor = await Task.Run(() => DcomSystemSecurityPermissions.Read(kind));

        Assert.NotEmpty(descriptor);
        var parsed = new System.Security.AccessControl.RawSecurityDescriptor(descriptor, 0);
        Assert.Equal(descriptor.Length, parsed.BinaryLength);
    }

    [Theory]
    [InlineData(DcomAclKind.DefaultLaunchPermission, 0)]
    [InlineData(DcomAclKind.DefaultAccessPermission, 1)]
    [InlineData(DcomAclKind.MachineLaunchRestriction, 2)]
    [InlineData(DcomAclKind.MachineAccessRestriction, 3)]
    public void Maps_acl_kind_to_com_system_descriptor_type(
        DcomAclKind kind,
        int expectedType)
    {
        Assert.Equal(expectedType, DcomSystemSecurityPermissions.TypeFor(kind));
    }
}
