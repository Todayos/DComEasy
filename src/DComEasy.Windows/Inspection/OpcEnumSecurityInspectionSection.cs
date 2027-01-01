using System.Security.AccessControl;
using Microsoft.Win32;
using DComEasy.Core.Environment;
using DComEasy.Core.Localization;
using static DComEasy.Core.Common.BackendText;

namespace DComEasy.Windows.Inspection;

internal sealed record OpcEnumPermissionDefault(byte[]? Descriptor, bool WindowsDefault);

// Registry evidence only: effective permissions also depend on the caller token,
// machine restrictions and any process-wide COM security established at runtime.
internal sealed class OpcEnumSecurityInspectionSection : IInspectionSection
{
    internal const string Clsid = "{13486D51-4821-11D2-A494-3CB306C10000}";
    private readonly Func<string, string, object?> _read;
    private readonly Func<string, OpcEnumPermissionDefault> _defaults;
    private readonly Func<int?> _authentication;

    internal OpcEnumSecurityInspectionSection()
    {
        var dcom = new WindowsDcomDocumentConfigurationReader();
        _read = ReadClasses;
        _defaults = name =>
        {
            var configured = dcom.ReadConfiguredAcl(name);
            return new(configured ?? dcom.ReadSystemDefaultAcl(name), configured is null);
        };
        _authentication = dcom.ReadAuthenticationLevel;
    }

    internal OpcEnumSecurityInspectionSection(Func<string, string, object?> read,
        Func<string, OpcEnumPermissionDefault> defaults, Func<int?> authentication)
    {
        _read = read;
        _defaults = defaults;
        _authentication = authentication;
    }

    public string Name => Legacy(NameText);
    public LocalizedText NameText => B("OpcSecurity.Category");

    public Task<IReadOnlyList<InspectionItem>> InspectAsync(string? opcUserName, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var items = new List<InspectionItem>();
        string? appId = null;
        try
        {
            if (_read($@"CLSID\{Clsid}", "AppID") is string value && Guid.TryParse(value, out var guid))
            {
                appId = guid.ToString("B");
                items.Add(Item("Mapping", appId, InspectionStatus.Read, B("OpcSecurity.MappingDetail", Clsid)));
            }
            else items.Add(Item("Mapping", B("OpcSecurity.MappingUnavailable"), InspectionStatus.Warning, B("OpcSecurity.MappingMissing")));
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            items.Add(ReadFailure("Mapping", exception));
        }

        foreach (var (name, value) in new[] { ("Access", "AccessPermission"), ("Launch", "LaunchPermission"), ("Authentication", "AuthenticationLevel") })
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (appId is null) continue;
            try
            {
                var path = $@"AppID\{appId}";
                var raw = _read(path, value);
                object origin = $@"HKCR (32-bit)\{path}\{value}";
                if (name == "Authentication")
                {
                    if (raw is null)
                    {
                        raw = _authentication();
                        origin = @"HKLM\SOFTWARE\Microsoft\Ole\LegacyAuthenticationLevel";
                    }
                    if (raw is null)
                        items.Add(Item(name, B("OpcSecurity.SystemDefault"), InspectionStatus.Unverified, B("OpcSecurity.AuthUnknown")));
                    else if (raw is int level && level is >= 0 and <= 6)
                        items.Add(Item(name, B("Authentication." + new[] { "Default", "None", "Connect", "Call", "Packet", "PacketIntegrity", "PacketPrivacy" }[level]),
                            InspectionStatus.Read, JoinText("\r\n", new[]
                            {
                                B("OpcSecurity.Source", $"{origin} = {level}"),
                                B("OpcSecurity.AuthDetail", B("Authentication." + new[] { "Default", "None", "Connect", "Call", "Packet", "PacketIntegrity", "PacketPrivacy" }[level]))
                            })));
                    else throw new InvalidDataException(Legacy(B("OpcSecurity.InvalidAuthentication")));
                    continue;
                }

                if (raw is null)
                {
                    var fallback = "Default" + value;
                    var defaults = _defaults(fallback);
                    raw = defaults.Descriptor;
                    origin = defaults.WindowsDefault ? B("OpcSecurity.WindowsDefault", fallback)
                        : $@"HKLM\SOFTWARE\Microsoft\Ole\{fallback}";
                }
                if (raw is null)
                {
                    items.Add(Item(name, B("State.ReadFailed"), InspectionStatus.ReadFailed,
                        JoinText("\r\n", new[] { B("OpcSecurity.Source", origin), B("OpcSecurity.DefaultUnreadable") })));
                    continue;
                }
                if (raw is not byte[] bytes) throw new InvalidDataException(Legacy(B("OpcSecurity.InvalidAcl")));
                var descriptor = new RawSecurityDescriptor(bytes, 0);
                var acl = descriptor.DiscretionaryAcl;
                var details = new List<LocalizedText> { B("OpcSecurity.Source", origin), B("OpcSecurity.AclScope") };
                object summary = B("OpcSecurity.AclSummary",
                    acl?.OfType<QualifiedAce>().Count(entry => entry.AceQualifier == AceQualifier.AccessAllowed) ?? 0,
                    acl?.OfType<QualifiedAce>().Count(entry => entry.AceQualifier == AceQualifier.AccessDenied) ?? 0);
                var status = InspectionStatus.Read;
                if (acl is null || (descriptor.ControlFlags & ControlFlags.DiscretionaryAclPresent) == 0)
                {
                    status = InspectionStatus.Warning;
                    summary = B("OpcSecurity.NullAclSummary");
                    details.Add(B("OpcSecurity.NullAcl"));
                }
                else if (acl.Count == 0)
                {
                    status = InspectionStatus.Warning;
                    summary = B("OpcSecurity.EmptyAclSummary");
                    details.Add(B("OpcSecurity.EmptyAcl"));
                }
                else
                {
                    foreach (GenericAce ace in acl)
                    {
                        if (ace is QualifiedAce entry)
                            details.Add(B("OpcSecurity.Ace",
                                entry.AceQualifier == AceQualifier.AccessAllowed ? B("OpcSecurity.Allow")
                                : entry.AceQualifier == AceQualifier.AccessDenied ? B("OpcSecurity.Deny") : LocalizedText.Raw(entry.AceType.ToString()),
                                entry.SecurityIdentifier.Value, entry.AccessMask.ToString("X"),
                                DcomRightsText.FormatMessage(entry.AccessMask), entry.AceFlags.ToString()));
                        else details.Add(LocalizedText.Raw(ace.AceType.ToString()));
                    }
                }
                details.Add(LocalizedText.Raw("SDDL: " + descriptor.GetSddlForm(AccessControlSections.All)));
                items.Add(Item(name, summary, status, JoinText("\r\n", details)));
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                items.Add(ReadFailure(name, exception));
            }
        }

        return Task.FromResult<IReadOnlyList<InspectionItem>>(items);
    }


    private InspectionItem Item(string name, object value, InspectionStatus status, object detail) =>
        new(NameText, B("OpcSecurity." + name), value, status, detail) { RequiredValueText = B("OpcSecurity.Requirement") };

    private InspectionItem ReadFailure(string name, Exception exception) =>
        Item(name, B("State.ReadFailed"), InspectionStatus.ReadFailed,
            B("OpcSecurity.ReadAdvice", $"{unchecked((uint)exception.HResult):X8}"));

    private static object? ReadClasses(string path, string name)
    {
        using var root = RegistryKey.OpenBaseKey(RegistryHive.ClassesRoot, RegistryView.Registry32);
        using var key = root.OpenSubKey(path);
        return key?.GetValue(name, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
    }
}
