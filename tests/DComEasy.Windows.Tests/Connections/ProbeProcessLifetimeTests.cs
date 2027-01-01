using System.Diagnostics;
using DComEasy.Windows.Connections;
namespace DComEasy.Windows.Tests.Connections;
public sealed class ProbeProcessLifetimeTests
{
    [WindowsFact]
    public async Task A_finished_child_is_waited_using_its_existing_handle()
    {
        using var process = Process.Start(new ProcessStartInfo("cmd.exe", "/c exit 0") { UseShellExecute = false, CreateNoWindow = true })!;
        await ProbeProcessLifetime.FinishAsync(process.SafeHandle);
        Assert.True(process.HasExited);
        Assert.Equal(0, process.ExitCode);
    }
    [WindowsFact]
    public async Task A_stuck_child_is_terminated_after_the_grace_period()
    {
        using var process = Process.Start(new ProcessStartInfo("powershell.exe", "-NoProfile -Command Start-Sleep -Seconds 30")
            { UseShellExecute = false, CreateNoWindow = true })!;
        try
        {
            await ProbeProcessLifetime.FinishAsync(process.SafeHandle, 100);
            Assert.True(process.HasExited);
        }
        finally { if (!process.HasExited) process.Kill(); }
    }
}
