using System.Runtime.InteropServices;

namespace DComEasy.Windows.Interop;

internal static class Netapi32Native
{
    internal const int Success = 0;
    internal const int UserNotFound = 2221;
    internal const int UserExists = 2224;
    internal const int PasswordTooShort = 2245;
    internal const int PasswordTooLong = 2703;
    internal const int PasswordNotComplexEnough = 2704;
    internal const int PasswordFilterError = 2705;

    [DllImport("netapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    internal static extern int NetUserAdd(
        string? serverName,
        int level,
        ref UserInfo1 buffer,
        out int parameterError);

    [DllImport("netapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    internal static extern int NetUserGetInfo(
        string? serverName,
        string userName,
        int level,
        out IntPtr buffer);

    [DllImport("netapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    internal static extern int NetUserDel(string? serverName, string userName);

    [DllImport("netapi32.dll")]
    internal static extern int NetApiBufferFree(IntPtr buffer);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    internal struct UserInfo1
    {
        internal string Name;
        internal string Password;
        internal uint PasswordAge;
        internal uint Privilege;
        internal string? HomeDirectory;
        internal string? Comment;
        internal uint Flags;
        internal string? ScriptPath;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    internal struct UserInfo4
    {
        internal IntPtr Name;
        internal IntPtr Password;
        internal uint PasswordAge;
        internal uint Privilege;
        internal IntPtr HomeDirectory;
        internal IntPtr Comment;
        internal uint Flags;
        internal IntPtr ScriptPath;
        internal uint AuthFlags;
        internal IntPtr FullName;
        internal IntPtr UserComment;
        internal IntPtr Parameters;
        internal IntPtr Workstations;
        internal uint LastLogon;
        internal uint LastLogoff;
        internal uint AccountExpires;
        internal uint MaxStorage;
        internal uint UnitsPerWeek;
        internal IntPtr LogonHours;
        internal uint BadPasswordCount;
        internal uint NumberOfLogons;
        internal IntPtr LogonServer;
        internal uint CountryCode;
        internal uint CodePage;
        internal IntPtr UserSid;
        internal uint PrimaryGroupId;
        internal IntPtr Profile;
        internal IntPtr HomeDirectoryDrive;
        internal uint PasswordExpired;
    }
}
