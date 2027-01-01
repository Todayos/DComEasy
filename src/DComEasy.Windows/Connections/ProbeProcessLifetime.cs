using System.ComponentModel;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace DComEasy.Windows.Connections;

internal static class ProbeProcessLifetime
{
    internal static Task FinishAsync(SafeProcessHandle process, uint graceMilliseconds = 5000,
        CancellationToken cancellationToken = default) => Task.Run(() =>
    {
        var wait = WaitForSingleObject(process, 0);
        while (wait == 258 && graceMilliseconds > 0 && !cancellationToken.IsCancellationRequested)
        {
            var slice = Math.Min(graceMilliseconds, 100u);
            wait = WaitForSingleObject(process, slice);
            graceMilliseconds -= slice;
        }
        if (wait == 0) return;
        if (wait != 258) throw new Win32Exception(Marshal.GetLastWin32Error());
        if (!TerminateProcess(process, 1))
        {
            var error = Marshal.GetLastWin32Error();
            if (WaitForSingleObject(process, 0) == 0) return;
            throw new Win32Exception(error);
        }
        wait = WaitForSingleObject(process, 5000);
        if (wait != 0) throw new Win32Exception(wait == 258 ? 1460 : Marshal.GetLastWin32Error());
    });

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern uint WaitForSingleObject(SafeProcessHandle handle, uint milliseconds);
    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool TerminateProcess(SafeProcessHandle process, uint exitCode);
}
