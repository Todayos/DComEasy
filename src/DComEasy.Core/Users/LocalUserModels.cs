using DComEasy.Core.Common;

namespace DComEasy.Core.Users;

public enum LocalUserState
{
    Missing,
    Enabled,
    Disabled,
    Locked,
    Expired,
    MustChangePassword
}

public enum LocalUserAction
{
    Create,
    Reuse,
    RejectPassword,
    RejectState
}

public sealed class LocalCredential
{
    public LocalCredential(string userName, string password)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(userName);
        ArgumentNullException.ThrowIfNull(password);
        UserName = userName;
        Password = password;
    }

    public string UserName { get; }

    public string Password { get; }

    public override string ToString() => UserName;
}

public sealed record LocalUserCheck(
    string UserName,
    SidValue? Sid,
    LocalUserState State,
    bool PasswordValid);

public sealed record LocalUserDecision(
    LocalUserAction Action,
    string? ErrorStage);

public static class LocalUserPolicy
{
    public static LocalUserDecision Decide(
        LocalUserState state,
        bool passwordValid) => state switch
        {
            LocalUserState.Missing => new(LocalUserAction.Create, null),
            LocalUserState.Enabled when passwordValid =>
                new(LocalUserAction.Reuse, null),
            LocalUserState.Enabled =>
                new(LocalUserAction.RejectPassword, "user.password"),
            LocalUserState.Disabled =>
                new(LocalUserAction.RejectState, "user.disabled"),
            LocalUserState.Locked =>
                new(LocalUserAction.RejectState, "user.locked"),
            LocalUserState.Expired =>
                new(LocalUserAction.RejectState, "user.expired"),
            LocalUserState.MustChangePassword =>
                new(LocalUserAction.RejectState, "user.must-change-password"),
            _ => throw new ArgumentOutOfRangeException(nameof(state))
        };
}

public interface ILocalUserService
{
    // Implementations with audit side effects must override this for configuration previews.
    Task<OperationResult<LocalUserCheck>> CheckReadOnlyAsync(
        LocalCredential credential, CancellationToken cancellationToken) => CheckAsync(credential, cancellationToken);

    Task<OperationResult<LocalUserCheck>> CheckAsync(
        LocalCredential credential,
        CancellationToken cancellationToken);

    Task<OperationResult<LocalUserCheck>> CreateAsync(
        LocalCredential credential,
        CancellationToken cancellationToken);
}

public interface ILocalUserLookup
{
    Task<OperationResult<LocalUserCheck>> LookupAsync(
        string userName,
        CancellationToken cancellationToken);
}

public sealed record LocalUserDeletionTarget(string UserName, SidValue Sid);

public interface ILocalUserDeletion
{
    Task<OperationResult<LocalUserDeletionTarget>> InspectDeletionAsync(
        string userName, CancellationToken cancellationToken);

    Task<OperationResult<bool>> DeleteAsync(
        LocalUserDeletionTarget target, CancellationToken cancellationToken);
}
