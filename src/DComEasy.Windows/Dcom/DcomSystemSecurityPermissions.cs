using static DComEasy.Core.Common.BackendText;
using System.Runtime.InteropServices;
using DComEasy.Core.Dcom;
using DComEasy.Windows.Interop;

namespace DComEasy.Windows.Dcom;

internal static class DcomSystemSecurityPermissions
{
    internal static int TypeFor(DcomAclKind kind) => kind switch
    {
        DcomAclKind.DefaultLaunchPermission => 0,
        DcomAclKind.DefaultAccessPermission => 1,
        DcomAclKind.MachineLaunchRestriction => 2,
        DcomAclKind.MachineAccessRestriction => 3,
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, null)
    };

    internal static byte[] Read(DcomAclKind kind)
    {
        if (!OperatingSystem.IsWindows())
        {
            throw TextException<PlatformNotSupportedException>(B("Platform.DcomSecurity"));
        }

        var result = ComBaseNative.CoGetSystemSecurityPermissions(
            TypeFor(kind),
            out var pointer);
        Marshal.ThrowExceptionForHR(result);
        if (pointer == IntPtr.Zero)
        {
            throw TextException<InvalidDataException>(B("Dcom.SystemDescriptorMissing", kind));
        }

        try
        {
            var length = Advapi32Native.GetSecurityDescriptorLength(pointer);
            if (length == 0 || length > int.MaxValue)
            {
                throw TextException<InvalidDataException>(B("Dcom.SystemDescriptorLength", kind));
            }

            var descriptor = new byte[(int)length];
            Marshal.Copy(pointer, descriptor, 0, descriptor.Length);
            return descriptor;
        }
        finally
        {
            _ = Kernel32Native.LocalFree(pointer);
        }
    }
}
