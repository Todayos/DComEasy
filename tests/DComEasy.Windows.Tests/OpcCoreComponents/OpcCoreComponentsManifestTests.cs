using System.Runtime.InteropServices;
using DComEasy.Core.OpcCoreComponents;
using DComEasy.Windows.OpcCoreComponents;

namespace DComEasy.Windows.Tests.OpcCoreComponents;

public sealed class OpcCoreComponentsManifestTests
{
    [Theory]
    [InlineData(Architecture.X64, "DComEasy.OpcRuntime.x64.msi")]
    [InlineData(Architecture.X86, "DComEasy.OpcRuntime.x86.msi")]
    public void Selects_expected_payload(Architecture architecture, string fileName)
    {
        Assert.Equal(fileName, OpcCoreComponentsManifest.ForArchitecture(architecture).FileName);
    }

    [Fact]
    public void Rejects_unsupported_os_architecture()
    {
        Assert.Throws<PlatformNotSupportedException>(() =>
            OpcCoreComponentsManifest.ForArchitecture(Architecture.Arm64));
    }

    [Theory]
    [InlineData(null, false, false, false, OpcCoreComponentsAction.Install)]
    [InlineData("3.0.108", true, true, true, OpcCoreComponentsAction.Upgrade)]
    [InlineData("3.1.4.132", false, true, true, OpcCoreComponentsAction.Repair)]
    [InlineData("3.1.4.132", true, true, true, OpcCoreComponentsAction.None)]
    [InlineData("3.2.0", true, true, true, OpcCoreComponentsAction.None)]
    [InlineData("3.2.0", false, true, true, OpcCoreComponentsAction.Repair)]
    public void Determines_action_from_version_and_runtime_state(
        string? version,
        bool classRegistered,
        bool proxyRegistered,
        bool serviceReady,
        OpcCoreComponentsAction expected)
    {
        var action = OpcCoreComponentsDecision.Decide(
            version is null ? null : Version.Parse(version),
            classRegistered,
            proxyRegistered,
            serviceReady);

        Assert.Equal(expected, action);
    }
}
