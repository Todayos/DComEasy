using static DComEasy.Core.Common.BackendText;
using DComEasy.Core.Environment;
using Microsoft.Win32;

namespace DComEasy.Windows.Environment;

/// <summary>Keep the installer restart requirement across app launches, until the HKLM hive is unloaded on reboot.</summary>
public sealed class WindowsRestartRequirementStore : IRestartRequirementStore
{
    private const string Path = @"SOFTWARE\DComEasy\PendingInstallerRestart";

    public bool IsRestartRequired()
    {
        using var machine = OpenMachine();
        using var key = machine.OpenSubKey(Path);
        return key?.GetValue("Required") is int value && value == 1;
    }

    public void MarkRequired()
    {
        using var machine = OpenMachine();
        using var key = machine.CreateSubKey(Path, true, RegistryOptions.Volatile)
            ?? throw TextException<IOException>(B("Restart.SaveFailed"));
        key.SetValue("Required", 1, RegistryValueKind.DWord);
    }

    private static RegistryKey OpenMachine() => RegistryKey.OpenBaseKey(RegistryHive.LocalMachine,
        global::System.Environment.Is64BitOperatingSystem ? RegistryView.Registry64 : RegistryView.Registry32);
}
