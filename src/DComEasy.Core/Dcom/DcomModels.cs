using DComEasy.Core.Common;

namespace DComEasy.Core.Dcom;

[Flags]
public enum DcomRights
{
    None = 0,
    Execute = 1,
    ExecuteLocal = 2,
    ExecuteRemote = 4,
    ActivateLocal = 8,
    ActivateRemote = 16
}

public enum DcomAclKind
{
    MachineAccessRestriction,
    DefaultAccessPermission,
    MachineLaunchRestriction,
    DefaultLaunchPermission
}

public sealed record DcomPermissionSelection(
    SidValue Sid,
    DcomAclKind Kind,
    DcomRights Rights,
    bool ReplaceExisting = false);

public sealed record DcomAclEditResult(
    byte[] Original,
    byte[] Updated,
    bool Changed,
    bool HasConflictingDeny,
    bool RemovesRights = false);

public sealed record DcomAclSnapshot(
    DcomAclKind Kind,
    byte[]? Descriptor);

public interface IDcomPermissionStore
{
    Task<OperationResult<IReadOnlyList<DcomAclSnapshot>>> ReadAsync(
        CancellationToken cancellationToken);

    Task<OperationResult<DcomAclEditResult>> PreviewAsync(
        DcomAclKind kind,
        IReadOnlyCollection<DcomPermissionSelection> selections,
        CancellationToken cancellationToken);

    Task<OperationResult<DcomAclEditResult>> ApplyAsync(
        DcomAclKind kind,
        IReadOnlyCollection<DcomPermissionSelection> selections,
        CancellationToken cancellationToken);

    Task<OperationResult<bool>> RestoreAsync(
        DcomAclSnapshot snapshot,
        CancellationToken cancellationToken);
}
