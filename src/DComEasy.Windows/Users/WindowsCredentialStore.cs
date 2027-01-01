using static DComEasy.Core.Common.BackendText;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using DComEasy.Core.Common;
using DComEasy.Core.Users;

namespace DComEasy.Windows.Users;

public sealed class WindowsCredentialStore : IOpcCredentialStore
{
    private const string DefaultTargetName = "DComEasy/OPCUser";
    private const uint CredentialTypeGeneric = 1;
    private const uint CredentialPersistLocalMachine = 2;
    private const int ErrorNotFound = 1168;
    private readonly string _targetName;

    public WindowsCredentialStore() : this(DefaultTargetName)
    {
    }

    internal WindowsCredentialStore(string targetName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(targetName);
        _targetName = targetName;
    }

    public OperationResult<LocalCredential?> Read()
    {
        if (!CredRead(_targetName, CredentialTypeGeneric, 0, out var credentialPointer))
        {
            var error = Marshal.GetLastWin32Error();
            return error == ErrorNotFound
                ? OperationResult<LocalCredential?>.Success(null)
                : OperationResult<LocalCredential?>.Failure(CreateError("credential.read", error, B("Credential.Read")));
        }

        try
        {
            var native = Marshal.PtrToStructure<NativeCredential>(credentialPointer);
            var password = ReadPassword(native.CredentialBlob, checked((int)native.CredentialBlobSize));
            return string.IsNullOrWhiteSpace(native.UserName)
                ? OperationResult<LocalCredential?>.Failure(new OperationError(
                    "credential.read",
                    "invalid-user-name",
                    B("Credential.NameMissing"),
                    ErrorConfidence.Confirmed,
                    B("Credential.Reenter")))
                : OperationResult<LocalCredential?>.Success(new LocalCredential(native.UserName, password));
        }
        catch (Exception exception) when (exception is ArgumentException or OverflowException)
        {
            return OperationResult<LocalCredential?>.Failure(new OperationError(
                "credential.read",
                exception.HResult.ToString("X8"),
                B("Credential.Parse"),
                ErrorConfidence.Confirmed,
                B("Credential.Reenter")));
        }
        finally
        {
            CredFree(credentialPointer);
        }
    }

    public OperationResult<bool> Save(LocalCredential credential)
    {
        ArgumentNullException.ThrowIfNull(credential);
        byte[]? passwordBytes = null;
        var passwordPointer = IntPtr.Zero;
        try
        {
            passwordBytes = Encoding.Unicode.GetBytes(credential.Password);
            if (passwordBytes.Length > 0)
            {
                passwordPointer = Marshal.AllocHGlobal(passwordBytes.Length);
                Marshal.Copy(passwordBytes, 0, passwordPointer, passwordBytes.Length);
            }

            var native = new NativeCredential
            {
                Type = CredentialTypeGeneric,
                TargetName = _targetName,
                CredentialBlobSize = checked((uint)passwordBytes.Length),
                CredentialBlob = passwordPointer,
                Persist = CredentialPersistLocalMachine,
                UserName = credential.UserName
            };
            if (CredWrite(ref native, 0))
            {
                return OperationResult<bool>.Success(true);
            }

            var error = Marshal.GetLastWin32Error();
            return OperationResult<bool>.Failure(CreateError("credential.save", error, B("Credential.Save")));
        }
        catch (Exception exception) when (exception is ArgumentException or OverflowException or OutOfMemoryException)
        {
            return OperationResult<bool>.Failure(new OperationError(
                "credential.save",
                exception.HResult.ToString("X8"),
                B("Credential.Save"),
                ErrorConfidence.Confirmed,
                exception.Message));
        }
        finally
        {
            if (passwordPointer != IntPtr.Zero && passwordBytes is not null)
            {
                for (var index = 0; index < passwordBytes.Length; index++)
                {
                    Marshal.WriteByte(passwordPointer, index, 0);
                }
                Marshal.FreeHGlobal(passwordPointer);
            }

            if (passwordBytes is not null)
            {
                CryptographicOperations.ZeroMemory(passwordBytes);
            }
        }
    }

    public OperationResult<bool> Delete()
    {
        if (CredDelete(_targetName, CredentialTypeGeneric, 0))
        {
            return OperationResult<bool>.Success(true);
        }

        var error = Marshal.GetLastWin32Error();
        return error == ErrorNotFound
            ? OperationResult<bool>.Success(true)
            : OperationResult<bool>.Failure(CreateError("credential.delete", error, B("Credential.Delete")));
    }

    private static string ReadPassword(IntPtr passwordPointer, int byteCount)
    {
        if (passwordPointer == IntPtr.Zero || byteCount == 0)
        {
            return string.Empty;
        }

        var passwordBytes = new byte[byteCount];
        try
        {
            Marshal.Copy(passwordPointer, passwordBytes, 0, byteCount);
            return Encoding.Unicode.GetString(passwordBytes);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(passwordBytes);
        }
    }

    private static OperationError CreateError(string stage, int error, object message) => new(
        stage,
        error.ToString(),
        message,
        ErrorConfidence.Confirmed,
        new Win32Exception(error).Message);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct NativeCredential
    {
        internal uint Flags;
        internal uint Type;
        [MarshalAs(UnmanagedType.LPWStr)] internal string? TargetName;
        [MarshalAs(UnmanagedType.LPWStr)] internal string? Comment;
        internal long LastWritten;
        internal uint CredentialBlobSize;
        internal IntPtr CredentialBlob;
        internal uint Persist;
        internal uint AttributeCount;
        internal IntPtr Attributes;
        [MarshalAs(UnmanagedType.LPWStr)] internal string? TargetAlias;
        [MarshalAs(UnmanagedType.LPWStr)] internal string? UserName;
    }

    [DllImport("advapi32.dll", EntryPoint = "CredReadW", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CredRead(
        string target,
        uint type,
        uint flags,
        out IntPtr credential);

    [DllImport("advapi32.dll", EntryPoint = "CredWriteW", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CredWrite([In] ref NativeCredential credential, uint flags);

    [DllImport("advapi32.dll", EntryPoint = "CredDeleteW", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CredDelete(string target, uint type, uint flags);

    [DllImport("advapi32.dll")]
    private static extern void CredFree(IntPtr buffer);
}
