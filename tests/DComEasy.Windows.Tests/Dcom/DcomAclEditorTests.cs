using System.Security.AccessControl;
using System.Security.Principal;
using DComEasy.Core.Common;
using DComEasy.Core.Dcom;
using DComEasy.Windows.Dcom;

namespace DComEasy.Windows.Tests.Dcom;

public sealed class DcomAclEditorTests
{
    [Fact]
    public void Merge_adds_execute_to_remote_access_and_preserves_owner_group_and_deny()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        var original = Descriptor("O:BAG:BAD:(D;;0x4;;;WD)(A;;0x3;;;SY)");
        var selection = new DcomPermissionSelection(
            SidValue.Parse("S-1-5-2"),
            DcomAclKind.MachineAccessRestriction,
            DcomRights.ExecuteRemote);

        var result = DcomAclEditor.Merge(original, [selection]);

        Assert.True(result.Changed);
        Assert.True(result.HasConflictingDeny);
        AssertAce(result.Updated, "S-1-5-2", AceQualifier.AccessAllowed, mask: 5);
        AssertAce(result.Updated, "S-1-1-0", AceQualifier.AccessDenied, mask: 4);
        var before = new RawSecurityDescriptor(original, 0);
        var after = new RawSecurityDescriptor(result.Updated, 0);
        Assert.Equal(before.Owner, after.Owner);
        Assert.Equal(before.Group, after.Group);
    }

    [Fact]
    public void Merge_is_idempotent_and_does_not_duplicate_ace()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        var original = Descriptor("O:BAG:BAD:(A;;0x1;;;SY)");
        var selection = new DcomPermissionSelection(
            SidValue.Parse("S-1-5-2"),
            DcomAclKind.MachineLaunchRestriction,
            DcomRights.ExecuteRemote | DcomRights.ActivateRemote);

        var first = DcomAclEditor.Merge(original, [selection]);
        var second = DcomAclEditor.Merge(first.Updated, [selection]);

        Assert.True(first.Changed);
        Assert.False(second.Changed);
        Assert.Equal(first.Updated, second.Updated);
        Assert.Equal(1, CountAllowAces(second.Updated, "S-1-5-2"));
        AssertAce(second.Updated, "S-1-5-2", AceQualifier.AccessAllowed, mask: 21);
    }

    [Fact]
    public void Empty_selection_returns_original_bytes()
    {
        var original = new byte[] { 1, 2, 3 };

        var result = DcomAclEditor.Merge(original, []);

        Assert.False(result.Changed);
        Assert.Equal(original, result.Updated);
    }

    [Fact]
    public void Access_restriction_rejects_activation_rights()
    {
        var original = new byte[] { 1, 2, 3 };
        var selection = new DcomPermissionSelection(
            SidValue.Parse("S-1-5-2"),
            DcomAclKind.MachineAccessRestriction,
            DcomRights.ActivateRemote);

        Assert.Throws<ArgumentException>(() =>
            DcomAclEditor.Merge(original, [selection]));
    }

    [Theory]
    [InlineData(DcomAclKind.DefaultLaunchPermission)]
    [InlineData(DcomAclKind.DefaultAccessPermission)]
    [InlineData(DcomAclKind.MachineLaunchRestriction)]
    [InlineData(DcomAclKind.MachineAccessRestriction)]
    public void Reads_valid_effective_system_security_descriptor(DcomAclKind kind)
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        var descriptor = DcomSystemSecurityPermissions.Read(kind);

        Assert.NotNull(new RawSecurityDescriptor(descriptor, 0).DiscretionaryAcl);
    }

    [Fact]
    public void Merge_converts_legacy_aces_before_adding_new_format_permissions()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        var original = Descriptor("O:BAG:BAD:(A;;0x1;;;SY)");
        var selection = new DcomPermissionSelection(
            SidValue.Parse("S-1-5-2"),
            DcomAclKind.DefaultAccessPermission,
            DcomRights.ExecuteRemote);

        var result = DcomAclEditor.Merge(original, [selection]);

        AssertAce(result.Updated, "S-1-5-18", AceQualifier.AccessAllowed, mask: 7);
        AssertAce(result.Updated, "S-1-5-2", AceQualifier.AccessAllowed, mask: 5);
    }

    [Fact]
    public void Desired_state_can_remove_one_existing_permission_without_removing_others()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        var original = Descriptor("O:BAG:BAD:(A;;0x7;;;NU)");
        var desired = new DcomPermissionSelection(
            SidValue.Parse("S-1-5-2"),
            DcomAclKind.DefaultAccessPermission,
            DcomRights.ExecuteLocal,
            ReplaceExisting: true);

        var result = DcomAclEditor.Merge(original, [desired]);

        Assert.True(result.Changed);
        Assert.True(result.RemovesRights);
        AssertAce(result.Updated, "S-1-5-2", AceQualifier.AccessAllowed, mask: 3);
    }

    [Fact]
    public void Desired_empty_state_removes_allow_ace_but_preserves_deny_ace()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        var original = Descriptor("O:BAG:BAD:(D;;0x4;;;NU)(A;;0x7;;;NU)");
        var desired = new DcomPermissionSelection(
            SidValue.Parse("S-1-5-2"),
            DcomAclKind.DefaultAccessPermission,
            DcomRights.None,
            ReplaceExisting: true);

        var result = DcomAclEditor.Merge(original, [desired]);

        Assert.True(result.Changed);
        Assert.True(result.RemovesRights);
        Assert.DoesNotContain(CommonAces(result.Updated), ace =>
            ace.SecurityIdentifier.Value == "S-1-5-2"
            && ace.AceQualifier == AceQualifier.AccessAllowed);
        AssertAce(result.Updated, "S-1-5-2", AceQualifier.AccessDenied, mask: 4);
    }

    private static byte[] Descriptor(string sddl)
    {
        var descriptor = new RawSecurityDescriptor(sddl);
        var bytes = new byte[descriptor.BinaryLength];
        descriptor.GetBinaryForm(bytes, 0);
        return bytes;
    }

    private static IEnumerable<CommonAce> CommonAces(byte[] bytes)
    {
        var descriptor = new RawSecurityDescriptor(bytes, 0);
        return descriptor.DiscretionaryAcl!
            .Cast<GenericAce>()
            .OfType<CommonAce>();
    }

    private static void AssertAce(
        byte[] bytes,
        string sid,
        AceQualifier qualifier,
        int mask) => Assert.Contains(
            CommonAces(bytes),
            ace => ace.SecurityIdentifier.Value == sid
                   && ace.AceQualifier == qualifier
                   && ace.AccessMask == mask);

    private static int CountAllowAces(byte[] bytes, string sid) =>
        CommonAces(bytes).Count(ace =>
            ace.SecurityIdentifier.Value == sid
            && ace.AceQualifier == AceQualifier.AccessAllowed);
}
