using DComEasy.Windows.Dlls;

namespace DComEasy.Windows.Tests.Dlls;

public sealed class OpcDllPathsTests
{
    [Fact]
    public void X64_windows_uses_syswow64_for_32_bit_dlls()
    {
        var paths = OpcDllPaths.Resolve(@"C:\Windows", is64BitOperatingSystem: true);

        Assert.Equal(@"C:\Windows\SysWOW64", paths.TargetDirectory);
        Assert.Equal(@"C:\Windows\SysWOW64\regsvr32.exe", paths.Regsvr32Path);
    }

    [Fact]
    public void X86_windows_uses_system32()
    {
        var paths = OpcDllPaths.Resolve(@"C:\Windows", is64BitOperatingSystem: false);

        Assert.Equal(@"C:\Windows\System32", paths.TargetDirectory);
        Assert.Equal(@"C:\Windows\System32\regsvr32.exe", paths.Regsvr32Path);
    }
}
