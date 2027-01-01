using System.Security.AccessControl;
using DComEasy.Core.Environment;
using DComEasy.Windows.Inspection;

namespace DComEasy.Windows.Tests.Inspection;

public sealed class OpcEnumSecurityInspectionTests
{
    private const string AppId = "{11111111-1111-1111-1111-111111111111}";
    private static byte[] Acl(string sddl)
    {
        var sd = new RawSecurityDescriptor(sddl);
        var bytes = new byte[sd.BinaryLength];
        sd.GetBinaryForm(bytes, 0);
        return bytes;
    }

    [WindowsFact]
    public async Task Explicit_acl_preserves_denials_without_claiming_effective_access()
    {
        var section = new OpcEnumSecurityInspectionSection((path, name) => name switch
        {
            "AppID" => AppId,
            "AccessPermission" or "LaunchPermission" => Acl("O:SYG:SYD:(D;;0x4;;;AN)(A;;0x1f;;;BA)"),
            "AuthenticationLevel" => 5,
            _ => null
        }, _ => throw new Exception("Do not use defaults"), () => 1);
        var items = await section.InspectAsync("opcsmart", default);
        var access = items.Single(i => i.NameText?.Key == "Backend.OpcSecurity.Access");
        Assert.Equal(InspectionStatus.Read, access.Status);
        Assert.Contains("S-1-5-7", access.Detail);
        Assert.Contains("0x4", access.Detail);
        Assert.Contains("拒绝", access.Detail);
        Assert.DoesNotContain("HKCR", access.Value);
        Assert.Contains("AccessPermission", access.Detail);
        Assert.DoesNotContain(items, i => i.Status == InspectionStatus.Passed);
        Assert.DoesNotContain(items, i => i.CategoryId == "Backend.Evidence.Category");
    }

    [WindowsFact]
    public async Task Absent_acl_uses_named_defaults_and_authentication_source()
    {
        var section = new OpcEnumSecurityInspectionSection((_, name) => name == "AppID" ? AppId : null,
            name => new(name == "DefaultAccessPermission" ? Acl("D:(A;;0x3;;;SY)") : Acl("D:(A;;0x1f;;;BA)"), false), () => 2);
        var items = await section.InspectAsync(null, default);
        Assert.Contains(items, i => i.Detail?.Contains("DefaultAccessPermission") == true);
        Assert.Contains(items, i => i.Detail?.Contains("DefaultLaunchPermission") == true);
        Assert.Contains(items, i => i.NameText?.Key == "Backend.OpcSecurity.Authentication"
            && i.Detail?.Contains("LegacyAuthenticationLevel") == true
            && i.ValueText?.Key == "Backend.Authentication.Connect");
    }

    [WindowsTheory]
    [InlineData("D:")]
    [InlineData("D:NO_ACCESS_CONTROL")]
    public async Task Empty_or_null_dacl_is_not_a_pass(string sddl)
    {
        var section = new OpcEnumSecurityInspectionSection((_, name) => name == "AppID" ? AppId
            : name.EndsWith("Permission") ? Acl(sddl) : null, _ => new(null, false), () => null);
        var items = await section.InspectAsync(null, default);
        Assert.Equal(InspectionStatus.Warning, items.Single(i => i.NameText?.Key == "Backend.OpcSecurity.Access").Status);
    }

    [Fact]
    public async Task Missing_mapping_does_not_guess_defaults()
    {
        var section = new OpcEnumSecurityInspectionSection((_, _) => null,
            _ => throw new Exception("Do not guess"), () => null);
        var item = Assert.Single(await section.InspectAsync(null, default));
        Assert.Equal(InspectionStatus.Warning, item.Status);
    }

    [WindowsFact]
    public async Task Unreadable_and_malformed_acls_do_not_hide_authentication()
    {
        var section = new OpcEnumSecurityInspectionSection((_, name) => name switch
        {
            "AppID" => AppId,
            "AccessPermission" => throw new UnauthorizedAccessException(),
            "LaunchPermission" => new byte[] { 1, 2, 3 },
            "AuthenticationLevel" => 6,
            _ => null
        }, _ => new(null, false), () => null);
        var items = await section.InspectAsync(null, default);
        Assert.Equal(2, items.Count(i => i.Status == InspectionStatus.ReadFailed));
        Assert.Equal(InspectionStatus.Read, items.Single(i => i.NameText?.Key == "Backend.OpcSecurity.Authentication").Status);
    }

    [WindowsFact]
    public async Task Windows_default_descriptor_is_not_reported_as_an_existing_registry_value()
    {
        var section = new OpcEnumSecurityInspectionSection((_, name) => name == "AppID" ? AppId : null,
            _ => new(Acl("D:(A;;0x1f;;;BA)"), true), () => 2);
        var items = await section.InspectAsync(null, default);
        var access = items.Single(i => i.NameText?.Key == "Backend.OpcSecurity.Access");
        Assert.Equal("Backend.OpcSecurity.AclSummary", access.ValueText?.Key);
        Assert.DoesNotContain("HKLM", access.Detail);
        Assert.Contains("CoGetSystemSecurityPermissions", access.Detail);
        Assert.Contains("DefaultAccessPermission", access.Detail);
    }

    [Fact]
    public async Task Cancellation_prevents_registry_reads()
    {
        var section = new OpcEnumSecurityInspectionSection((_, _) => throw new Exception("Unexpected read"), _ => new(null, false), () => null);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => section.InspectAsync(null, new CancellationToken(true)));
    }
}
