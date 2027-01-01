namespace DComEasy.Windows.Dlls;

internal sealed record OpcDllPathSet(
    string TargetDirectory,
    string Regsvr32Path);

internal static class OpcDllPaths
{
    internal static OpcDllPathSet Resolve(
        string windowsDirectory,
        bool is64BitOperatingSystem)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(windowsDirectory);
        var root = windowsDirectory.TrimEnd('\\', '/');
        var systemDirectory = root + (is64BitOperatingSystem
            ? "\\SysWOW64"
            : "\\System32");
        return new OpcDllPathSet(
            systemDirectory,
            systemDirectory + "\\regsvr32.exe");
    }
}
