using System.Runtime.InteropServices;

namespace DComEasy.Windows.Interop;

internal static class ComBaseNative
{
    [DllImport("combase.dll")]
    internal static extern int CoGetSystemSecurityPermissions(
        int comSdType,
        out IntPtr securityDescriptor);
}
