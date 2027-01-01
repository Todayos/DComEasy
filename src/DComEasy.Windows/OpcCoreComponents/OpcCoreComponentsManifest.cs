using static DComEasy.Core.Common.BackendText;
using System.Runtime.InteropServices;
using DComEasy.Core.OpcCoreComponents;

namespace DComEasy.Windows.OpcCoreComponents;

internal sealed record OpcCoreComponentsPayload(
    string FileName,
    string Sha256);

internal static class OpcCoreComponentsManifest
{
    internal static readonly Version Version = new(3, 1, 4, 132);

    private static readonly OpcCoreComponentsPayload X64 = new(
        "DComEasy.OpcRuntime.x64.msi",
        "830C581E4680E825AF096F11F1C75DED4651A9D2E5C2A01B1A04C6177AD6707F");

    private static readonly OpcCoreComponentsPayload X86 = new(
        "DComEasy.OpcRuntime.x86.msi",
        "B8095F68C09EF4AB55BC912E5CFF1ADB8E5C0981D5084568F2E0594E98C193B4");

    internal static OpcCoreComponentsPayload ForArchitecture(Architecture architecture) => architecture switch
    {
        Architecture.X64 => X64,
        Architecture.X86 => X86,
        _ => throw TextException<PlatformNotSupportedException>(B("Opc.Architecture", architecture))
    };
}

internal static class OpcCoreComponentsDecision
{
    internal static OpcCoreComponentsAction Decide(
        Version? installedVersion,
        bool classRegistered,
        bool proxyRegistered,
        bool serviceReady)
    {
        if (installedVersion is null) return OpcCoreComponentsAction.Install;
        if (installedVersion < OpcCoreComponentsManifest.Version) return OpcCoreComponentsAction.Upgrade;
        return classRegistered && proxyRegistered && serviceReady
            ? OpcCoreComponentsAction.None
            : OpcCoreComponentsAction.Repair;
    }
}
