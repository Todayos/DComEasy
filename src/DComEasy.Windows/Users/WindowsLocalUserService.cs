using static DComEasy.Core.Common.BackendText;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Security.Principal;
using DComEasy.Core.Common;
using DComEasy.Core.Environment;
using DComEasy.Core.Users;
using DComEasy.Windows.Interop;

namespace DComEasy.Windows.Users;

internal static class NativeUserFlags
{
    internal const uint Script = 0x0001;
    internal const uint AccountDisabled = 0x0002;
    internal const uint Lockout = 0x0010;
    internal const uint NormalAccount = 0x0200;
    internal const uint DontExpirePassword = 0x10000;
    internal const uint PasswordExpired = 0x800000;
}

internal sealed record NativeLocalUser(
    string UserName,
    string Sid,
    uint Flags,
    uint AccountExpires,
    string? Comment = null);

internal interface ILocalUserNative
{
    OperationResult<NativeLocalUser?> Get(string userName);

    OperationResult<NativeLocalUser> Add(string userName, string password);

    OperationResult<bool> Delete(string userName);

    OperationResult<bool> ValidatePassword(string userName, string password);
}

public sealed class WindowsLocalUserService : ILocalUserService, ILocalUserLookup, ILocalUserDeletion
{
    private readonly ILocalUserNative _native;
    private readonly IAuditLogger? _logger;

    public WindowsLocalUserService(IAuditLogger? logger = null)
        : this(new LocalUserNative(), logger)
    {
    }

    internal WindowsLocalUserService(
        ILocalUserNative native,
        IAuditLogger? logger = null)
    {
        _native = native;
        _logger = logger;
    }

    public Task<OperationResult<LocalUserCheck>> LookupAsync(
        string userName,
        CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(userName);
        cancellationToken.ThrowIfCancellationRequested();
        var nativeResult = _native.Get(userName);
        if (!nativeResult.IsSuccess)
        {
            return Task.FromResult(OperationResult<LocalUserCheck>.Failure(nativeResult.Error!));
        }

        var check = nativeResult.Value is null
            ? new LocalUserCheck(userName, null, LocalUserState.Missing, PasswordValid: false)
            : ToCheck(nativeResult.Value, PasswordValid: false);
        return Task.FromResult(OperationResult<LocalUserCheck>.Success(check));
    }

    public Task<OperationResult<LocalUserCheck>> CheckReadOnlyAsync(
        LocalCredential credential, CancellationToken cancellationToken) => CheckCoreAsync(credential, cancellationToken, false);

    public Task<OperationResult<LocalUserCheck>> CheckAsync(
        LocalCredential credential, CancellationToken cancellationToken) => CheckCoreAsync(credential, cancellationToken, true);

    private async Task<OperationResult<LocalUserCheck>> CheckCoreAsync(
        LocalCredential credential,
        CancellationToken cancellationToken, bool writeAudit)
    {
        ArgumentNullException.ThrowIfNull(credential);
        cancellationToken.ThrowIfCancellationRequested();

        var nativeResult = _native.Get(credential.UserName);
        if (!nativeResult.IsSuccess)
        {
            return OperationResult<LocalUserCheck>.Failure(nativeResult.Error!);
        }

        if (nativeResult.Value is null)
        {
            var missing = new LocalUserCheck(
                credential.UserName,
                null,
                LocalUserState.Missing,
                PasswordValid: false);
            if (writeAudit) await LogAsync("user.check", credential.UserName, missing.State, cancellationToken)
                .ConfigureAwait(false);
            return OperationResult<LocalUserCheck>.Success(missing);
        }

        var nativeUser = nativeResult.Value;
        var state = GetState(nativeUser);
        if (state != LocalUserState.Enabled)
        {
            var decision = LocalUserPolicy.Decide(state, passwordValid: false);
            if (writeAudit) await LogAsync("user.reject-state", credential.UserName, state, cancellationToken)
                .ConfigureAwait(false);
            return OperationResult<LocalUserCheck>.Failure(new OperationError(
                decision.ErrorStage!,
                "account-state",
                StateMessage(state),
                ErrorConfidence.Confirmed,
                B("User.RestoreState")));
        }

        var passwordResult = _native.ValidatePassword(
            credential.UserName,
            credential.Password);
        if (!passwordResult.IsSuccess)
        {
            return OperationResult<LocalUserCheck>.Failure(passwordResult.Error!);
        }

        if (!passwordResult.Value)
        {
            if (writeAudit) await LogAsync("user.reject-password", credential.UserName, state, cancellationToken)
                .ConfigureAwait(false);
            return OperationResult<LocalUserCheck>.Failure(new OperationError(
                "user.password",
                "1326",
                B("User.PasswordRejected"),
                ErrorConfidence.Confirmed,
                B("User.CheckPassword")));
        }

        var check = ToCheck(nativeUser, PasswordValid: true);
        if (writeAudit) await LogAsync("user.reuse", credential.UserName, state, cancellationToken)
            .ConfigureAwait(false);
        return OperationResult<LocalUserCheck>.Success(check);
    }

    public async Task<OperationResult<LocalUserCheck>> CreateAsync(
        LocalCredential credential,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(credential);
        cancellationToken.ThrowIfCancellationRequested();

        var existing = _native.Get(credential.UserName);
        if (!existing.IsSuccess)
        {
            return OperationResult<LocalUserCheck>.Failure(existing.Error!);
        }

        if (existing.Value is not null)
        {
            return await CheckAsync(credential, cancellationToken).ConfigureAwait(false);
        }

        var addResult = _native.Add(credential.UserName, credential.Password);
        if (!addResult.IsSuccess)
        {
            return OperationResult<LocalUserCheck>.Failure(addResult.Error!);
        }

        var validation = _native.ValidatePassword(
            credential.UserName,
            credential.Password);
        if (!validation.IsSuccess)
        {
            return OperationResult<LocalUserCheck>.Failure(validation.Error!);
        }

        if (!validation.Value)
        {
            return OperationResult<LocalUserCheck>.Failure(new OperationError(
                "user.create-validation",
                "1326",
                B("User.CreatedValidationFailed"),
                ErrorConfidence.Confirmed,
                B("User.CheckPolicy")));
        }

        var check = ToCheck(addResult.Value!, PasswordValid: true);
        await LogAsync("user.created", credential.UserName, check.State, cancellationToken)
            .ConfigureAwait(false);
        return OperationResult<LocalUserCheck>.Success(check);
    }

    public Task<OperationResult<LocalUserDeletionTarget>> InspectDeletionAsync(
        string userName, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(userName);
        cancellationToken.ThrowIfCancellationRequested();
        var result = _native.Get(userName);
        if (!result.IsSuccess)
            return Task.FromResult(OperationResult<LocalUserDeletionTarget>.Failure(result.Error!));
        if (result.Value is null)
            return Task.FromResult(DeleteFailure("user.delete-missing", "not-found", B("User.DeleteMissing")));
        if (!IsManaged(result.Value))
            return Task.FromResult(DeleteFailure("user.delete-unmanaged", "not-managed", B("User.DeleteUnmanaged")));
        return Task.FromResult(OperationResult<LocalUserDeletionTarget>.Success(
            new LocalUserDeletionTarget(result.Value.UserName, SidValue.Parse(result.Value.Sid))));
    }

    public async Task<OperationResult<bool>> DeleteAsync(
        LocalUserDeletionTarget target, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(target);
        cancellationToken.ThrowIfCancellationRequested();
        var inspected = await InspectDeletionAsync(target.UserName, cancellationToken).ConfigureAwait(false);
        if (!inspected.IsSuccess)
            return OperationResult<bool>.Failure(inspected.Error!);
        if (inspected.Value!.Sid != target.Sid)
            return OperationResult<bool>.Failure(new OperationError(
                "user.delete-changed", "sid-changed", B("User.DeleteChanged"), ErrorConfidence.Confirmed));

        var deleted = _native.Delete(target.UserName);
        if (!deleted.IsSuccess)
            return deleted;
        var after = _native.Get(target.UserName);
        if (!after.IsSuccess)
            return OperationResult<bool>.Failure(after.Error!);
        if (after.Value is not null)
            return OperationResult<bool>.Failure(new OperationError(
                "user.delete-verify", "still-exists", B("User.DeleteVerifyFailed"), ErrorConfidence.Confirmed));
        await LogAsync("user.deleted", target.UserName, LocalUserState.Missing, cancellationToken).ConfigureAwait(false);
        return OperationResult<bool>.Success(true);
    }

    private static bool IsManaged(NativeLocalUser user) =>
        user.Comment is "DComEasy 创建的 OPC DCOM 本地用户" or "OPC DCOM local user created by DComEasy";

    private static OperationResult<LocalUserDeletionTarget> DeleteFailure(string stage, string code, object message) =>
        OperationResult<LocalUserDeletionTarget>.Failure(new OperationError(stage, code, message, ErrorConfidence.Confirmed));

    private static LocalUserCheck ToCheck(
        NativeLocalUser user,
        bool PasswordValid) => new(
            user.UserName,
            SidValue.Parse(user.Sid),
            GetState(user),
            PasswordValid);

    private static LocalUserState GetState(NativeLocalUser user)
    {
        if ((user.Flags & NativeUserFlags.AccountDisabled) != 0)
        {
            return LocalUserState.Disabled;
        }

        if ((user.Flags & NativeUserFlags.Lockout) != 0)
        {
            return LocalUserState.Locked;
        }

        if ((user.Flags & NativeUserFlags.PasswordExpired) != 0)
        {
            return LocalUserState.MustChangePassword;
        }

        var now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        if (user.AccountExpires != uint.MaxValue
            && user.AccountExpires <= now)
        {
            return LocalUserState.Expired;
        }

        return LocalUserState.Enabled;
    }

    private static object StateMessage(LocalUserState state) => state switch
    {
        LocalUserState.Disabled => B("User.StateDisabled"),
        LocalUserState.Locked => B("User.StateLocked"),
        LocalUserState.Expired => B("User.StateExpired"),
        LocalUserState.MustChangePassword => B("User.StateMustChange"),
        _ => B("User.StateUnavailable")
    };

    private Task LogAsync(
        string eventName,
        string userName,
        LocalUserState state,
        CancellationToken cancellationToken) => _logger?.WriteAsync(
            eventName,
            new Dictionary<string, object?>
            {
                ["userName"] = userName,
                ["state"] = state.ToString()
            },
            cancellationToken) ?? Task.CompletedTask;
}

internal sealed class LocalUserNative : ILocalUserNative
{
    private const uint UserPrivilege = 1;

    public OperationResult<NativeLocalUser?> Get(string userName)
    {
        if (!OperatingSystem.IsWindows())
        {
            return Failure<NativeLocalUser?>(
                "user.lookup",
                "unsupported",
                B("User.Platform"));
        }

        var status = Netapi32Native.NetUserGetInfo(
            null,
            userName,
            4,
            out var buffer);
        if (status == Netapi32Native.UserNotFound)
        {
            return OperationResult<NativeLocalUser?>.Success(null);
        }

        if (status != Netapi32Native.Success)
        {
            return Failure<NativeLocalUser?>(
                "user.lookup",
                status.ToString(),
                B("User.ReadFailed", new Win32Exception(status).Message));
        }

        try
        {
            var info = Marshal.PtrToStructure<Netapi32Native.UserInfo4>(buffer);
            var name = Marshal.PtrToStringUni(info.Name) ?? userName;
            var sid = new SecurityIdentifier(info.UserSid).Value;
            return OperationResult<NativeLocalUser?>.Success(new NativeLocalUser(
                name,
                sid,
                info.Flags | (info.PasswordExpired != 0 ? NativeUserFlags.PasswordExpired : 0),
                info.AccountExpires,
                Marshal.PtrToStringUni(info.Comment)));
        }
        finally
        {
            _ = Netapi32Native.NetApiBufferFree(buffer);
        }
    }

    public OperationResult<NativeLocalUser> Add(string userName, string password)
    {
        if (!OperatingSystem.IsWindows())
        {
            return Failure<NativeLocalUser>(
                "user.create",
                "unsupported",
                B("User.Platform"));
        }

        var info = new Netapi32Native.UserInfo1
        {
            Name = userName,
            Password = password,
            Privilege = UserPrivilege,
            Flags = NativeUserFlags.Script | NativeUserFlags.NormalAccount | NativeUserFlags.DontExpirePassword,
            Comment = DComEasy.Core.Localization.UiText.Render(B("User.Comment"), null)
        };
        var status = Netapi32Native.NetUserAdd(null, 1, ref info, out _);
        if (status != Netapi32Native.Success)
        {
            return Failure<NativeLocalUser>(
                "user.create",
                status.ToString(),
                PasswordPolicyMessage(status));
        }

        var getResult = Get(userName);
        return getResult.IsSuccess && getResult.Value is not null
            ? OperationResult<NativeLocalUser>.Success(getResult.Value)
            : Failure<NativeLocalUser>(
                "user.create-sid",
                getResult.Error?.Code ?? "not-found",
                getResult.Error is null ? B("User.CreatedSidFailed") : AsText(getResult.Error));
    }

    public OperationResult<bool> Delete(string userName)
    {
        if (!OperatingSystem.IsWindows())
            return Failure<bool>("user.delete", "unsupported", B("User.Platform"));
        var status = Netapi32Native.NetUserDel(null, userName);
        return status == Netapi32Native.Success
            ? OperationResult<bool>.Success(true)
            : Failure<bool>("user.delete", status.ToString(), B("User.DeleteFailed", new Win32Exception(status).Message));
    }

    public OperationResult<bool> ValidatePassword(string userName, string password)
    {
        if (!OperatingSystem.IsWindows())
        {
            return Failure<bool>(
                "user.password",
                "unsupported",
                B("User.PasswordPlatform"));
        }

        var success = Advapi32Native.LogonUser(
            userName,
            ".",
            password,
            Advapi32Native.Logon32LogonNetwork,
            Advapi32Native.Logon32ProviderDefault,
            out var token);
        using (token)
        {
            if (success)
            {
                return OperationResult<bool>.Success(true);
            }
        }

        var error = Marshal.GetLastWin32Error();
        if (error == 1326)
        {
            return OperationResult<bool>.Success(false);
        }

        return Failure<bool>(
            "user.password",
            error.ToString(),
            B("User.ValidateFailed", new Win32Exception(error).Message));
    }

    private static object PasswordPolicyMessage(int status) => status switch
    {
        Netapi32Native.PasswordTooShort => B("User.PasswordPolicy"),
        Netapi32Native.PasswordTooLong => B("User.PasswordLong"),
        Netapi32Native.PasswordNotComplexEnough => B("User.PasswordComplexity"),
        Netapi32Native.PasswordFilterError => B("User.PasswordFilter"),
        Netapi32Native.UserExists => B("User.AlreadyExists"),
        _ => B("User.CreateFailed", new Win32Exception(status).Message)
    };

    private static OperationResult<T> Failure<T>(
        string stage,
        string code,
        object message) => OperationResult<T>.Failure(new OperationError(
            stage,
            code,
            message,
            ErrorConfidence.Confirmed));
}
