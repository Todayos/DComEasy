using static DComEasy.Core.Common.BackendText;
using Microsoft.Win32;
using DComEasy.Core.Dcom;
using DComEasy.Windows.Dcom;

namespace DComEasy.Windows.Inspection;

internal interface IDcomDocumentConfigurationReader
{
    int? ReadAuthenticationLevel();
    IReadOnlyCollection<string> ReadProtocols();
    IReadOnlyCollection<string> ReadAvailableProtocols() => ReadProtocols();
    byte[]? ReadSystemDefaultAcl(string registryValueName);
    byte[]? ReadConfiguredAcl(string registryValueName);
    bool IsAclExplicit(string registryValueName);
}

internal sealed class WindowsDcomDocumentConfigurationReader : IDcomDocumentConfigurationReader
{
    private const string OlePath = @"SOFTWARE\Microsoft\Ole";
    private static readonly IReadOnlyDictionary<string, DcomAclKind> AclKinds =
        new Dictionary<string, DcomAclKind>(StringComparer.Ordinal)
    {
        ["MachineAccessRestriction"] = DcomAclKind.MachineAccessRestriction,
        ["DefaultAccessPermission"] = DcomAclKind.DefaultAccessPermission,
        ["MachineLaunchRestriction"] = DcomAclKind.MachineLaunchRestriction,
        ["DefaultLaunchPermission"] = DcomAclKind.DefaultLaunchPermission
    };
    private readonly IDcomBasicRegistryAccessor _basicRegistry;
    private readonly Func<DcomAclKind, byte[]> _readAcl;
    private readonly Func<string, byte[]?> _readConfiguredAcl;

    public WindowsDcomDocumentConfigurationReader()
        : this(DcomSystemSecurityPermissions.Read, ReadConfiguredAclFromRegistry)
    {
    }

    internal WindowsDcomDocumentConfigurationReader(
        Func<DcomAclKind, byte[]> readAcl,
        Func<string, byte[]?>? readConfiguredAcl = null,
        IDcomBasicRegistryAccessor? basicRegistry = null)
    {
        _basicRegistry = basicRegistry ?? new WindowsDcomBasicRegistryAccessor();
        _readAcl = readAcl;
        _readConfiguredAcl = readConfiguredAcl ?? (_ => null);
    }

    public int? ReadAuthenticationLevel()
    {
        using var ole = OpenLocalMachine().OpenSubKey(OlePath)
            ?? throw TextException<InvalidOperationException>(B("Dcom.RegistryPathMissing"));
        return NormalizeAuthenticationLevel(ole.GetValue("LegacyAuthenticationLevel"));
    }

    internal static int? NormalizeAuthenticationLevel(object? value)
    {
        if (value is null) return null;
        try
        {
            return Convert.ToInt32(value);
        }
        catch (Exception exception) when (exception is FormatException or InvalidCastException or OverflowException)
        {
            return int.MinValue;
        }
    }

    public IReadOnlyCollection<string> ReadProtocols() => _basicRegistry.Read().Protocols;

    public IReadOnlyCollection<string> ReadAvailableProtocols() => _basicRegistry.Read().AvailableProtocols;

    public byte[]? ReadSystemDefaultAcl(string registryValueName)
    {
        if (!AclKinds.TryGetValue(registryValueName, out var kind))
        {
            throw TextException<ArgumentException>(B("Dcom.AclUnsupported"), nameof(registryValueName));
        }

        return _readAcl(kind);
    }

    public byte[]? ReadConfiguredAcl(string registryValueName)
    {
        ValidateAclName(registryValueName);
        return _readConfiguredAcl(registryValueName);
    }

    public bool IsAclExplicit(string registryValueName)
    {
        ValidateAclName(registryValueName);
        return ReadConfiguredAcl(registryValueName) is not null;
    }

    private static byte[]? ReadConfiguredAclFromRegistry(string registryValueName)
    {
        using var ole = OpenLocalMachine().OpenSubKey(OlePath)
            ?? throw TextException<InvalidOperationException>(B("Dcom.RegistryPathMissing"));
        return ParseConfiguredAcl(ole.GetValue(
            registryValueName,
            null,
            RegistryValueOptions.DoNotExpandEnvironmentNames), registryValueName);
    }

    internal static byte[]? ParseConfiguredAcl(object? value, string registryValueName) => value switch
    {
        null => null,
        byte[] descriptor => descriptor,
        _ => throw TextException<InvalidDataException>(B("Dcom.BinaryInvalid", registryValueName))
    };

    private static void ValidateAclName(string registryValueName)
    {
        if (!AclKinds.ContainsKey(registryValueName))
        {
            throw TextException<ArgumentException>(B("Dcom.AclUnsupported"), nameof(registryValueName));
        }
    }

    private static RegistryKey OpenLocalMachine()
    {
        if (!OperatingSystem.IsWindows())
        {
            throw TextException<PlatformNotSupportedException>(B("Platform.DcomInspection"));
        }

        return RegistryKey.OpenBaseKey(
            RegistryHive.LocalMachine,
            global::System.Environment.Is64BitOperatingSystem
                ? RegistryView.Registry64
                : RegistryView.Registry32);
    }
}
