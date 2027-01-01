using static DComEasy.Core.Common.BackendText;
using System.Security.AccessControl;
using System.Security.Principal;
using DComEasy.Core.Dcom;

namespace DComEasy.Windows.Dcom;

public static class DcomAclEditor
{
    private const string EveryoneSid = "S-1-1-0";
    private const int ComRightsMask = 0x1f;
    private const DcomRights ActivationRights =
        DcomRights.ActivateLocal | DcomRights.ActivateRemote;

    public static DcomAclEditResult Merge(
        byte[] original,
        IReadOnlyCollection<DcomPermissionSelection> selections)
    {
        ArgumentNullException.ThrowIfNull(original);
        ArgumentNullException.ThrowIfNull(selections);
        if (selections.Count == 0)
        {
            return new DcomAclEditResult(
                original,
                original,
                Changed: false,
                HasConflictingDeny: false,
                RemovesRights: false);
        }

        ValidateSelections(selections);
        var descriptor = new RawSecurityDescriptor(original, 0);
        var dacl = descriptor.DiscretionaryAcl
            ?? new RawAcl(GenericAcl.AclRevision, selections.Count);
        var aces = dacl.Cast<GenericAce>().ToList();
        NormalizeLegacyAces(aces, selections.First().Kind);
        var hasConflictingDeny = false;
        var removesRights = false;

        foreach (var selection in selections)
        {
            var sid = new SecurityIdentifier(selection.Sid.Value);
            var normalizedMask = selection.Rights == DcomRights.None
                ? 0
                : (int)(selection.Rights | DcomRights.Execute);

            if (normalizedMask != 0)
            {
                hasConflictingDeny |= aces
                    .OfType<CommonAce>()
                    .Any(ace => IsConflictingDeny(ace, sid, normalizedMask));
            }

            if (selection.ReplaceExisting)
            {
                removesRights |= ReconcileAllowAces(aces, sid, normalizedMask);
                continue;
            }

            var existingIndex = aces.FindIndex(ace =>
                ace is CommonAce common
                && !common.IsInherited
                && common.AceQualifier == AceQualifier.AccessAllowed
                && common.SecurityIdentifier == sid);

            if (existingIndex >= 0)
            {
                var existing = (CommonAce)aces[existingIndex];
                var combinedMask = existing.AccessMask | normalizedMask;
                if (combinedMask != existing.AccessMask)
                {
                    aces[existingIndex] = new CommonAce(
                        existing.AceFlags,
                        existing.AceQualifier,
                        combinedMask,
                        existing.SecurityIdentifier,
                        existing.IsCallback,
                        existing.GetOpaque());
                }
            }
            else
            {
                var insertionIndex = aces.FindIndex(ace => ace.IsInherited);
                if (insertionIndex < 0)
                {
                    insertionIndex = aces.Count;
                }

                aces.Insert(insertionIndex, new CommonAce(
                    AceFlags.None,
                    AceQualifier.AccessAllowed,
                    normalizedMask,
                    sid,
                    isCallback: false,
                    opaque: null));
            }
        }

        var updatedAcl = new RawAcl(dacl.Revision, aces.Count);
        for (var index = 0; index < aces.Count; index++)
        {
            updatedAcl.InsertAce(index, aces[index]);
        }

        var updatedDescriptor = new RawSecurityDescriptor(
            descriptor.ControlFlags,
            descriptor.Owner,
            descriptor.Group,
            descriptor.SystemAcl,
            updatedAcl);
        var updated = new byte[updatedDescriptor.BinaryLength];
        updatedDescriptor.GetBinaryForm(updated, 0);
        var changed = !original.AsSpan().SequenceEqual(updated);

        return new DcomAclEditResult(
            original,
            changed ? updated : original,
            changed,
            hasConflictingDeny,
            removesRights);
    }

    private static void ValidateSelections(
        IReadOnlyCollection<DcomPermissionSelection> selections)
    {
        var kinds = selections.Select(selection => selection.Kind).Distinct().ToArray();
        if (kinds.Length != 1)
        {
            throw TextException<ArgumentException>(B("Dcom.OneKind"),
                nameof(selections));
        }

        foreach (var selection in selections)
        {
            if (selection.Rights == DcomRights.None && !selection.ReplaceExisting)
            {
                throw TextException<ArgumentException>(B("Dcom.NoRights"), nameof(selections));
            }

            if ((selection.Kind is DcomAclKind.MachineAccessRestriction
                    or DcomAclKind.DefaultAccessPermission)
                && (selection.Rights & ActivationRights) != 0)
            {
                throw TextException<ArgumentException>(B("Dcom.NoActivationInAccess"),
                    nameof(selections));
            }
        }
    }

    private static bool IsConflictingDeny(
        CommonAce ace,
        SecurityIdentifier requestedSid,
        int requestedMask) =>
        ace.AceQualifier == AceQualifier.AccessDenied
        && (ace.SecurityIdentifier == requestedSid
            || ace.SecurityIdentifier.Value == EveryoneSid)
        && (ace.AccessMask & requestedMask) != 0;

    private static void NormalizeLegacyAces(
        IList<GenericAce> aces,
        DcomAclKind kind)
    {
        var expandedRights = kind is DcomAclKind.MachineAccessRestriction
            or DcomAclKind.DefaultAccessPermission
            ? DcomRights.ExecuteLocal | DcomRights.ExecuteRemote
            : DcomRights.ExecuteLocal | DcomRights.ExecuteRemote |
              DcomRights.ActivateLocal | DcomRights.ActivateRemote;
        var specificRights = DcomRights.ExecuteLocal | DcomRights.ExecuteRemote |
                             DcomRights.ActivateLocal | DcomRights.ActivateRemote;

        for (var index = 0; index < aces.Count; index++)
        {
            if (aces[index] is not CommonAce common)
            {
                continue;
            }

            var rights = (DcomRights)common.AccessMask;
            if (!rights.HasFlag(DcomRights.Execute)
                || (rights & specificRights) != DcomRights.None)
            {
                continue;
            }

            aces[index] = new CommonAce(
                common.AceFlags,
                common.AceQualifier,
                common.AccessMask | (int)expandedRights,
                common.SecurityIdentifier,
                common.IsCallback,
                common.GetOpaque());
        }
    }

    private static bool ReconcileAllowAces(
        IList<GenericAce> aces,
        SecurityIdentifier sid,
        int desiredMask)
    {
        var matchingIndexes = Enumerable.Range(0, aces.Count)
            .Where(index => aces[index] is CommonAce
            {
                IsInherited: false,
                AceQualifier: AceQualifier.AccessAllowed
            } common && common.SecurityIdentifier == sid)
            .ToArray();
        var existingMask = matchingIndexes
            .Select(index => ((CommonAce)aces[index]).AccessMask & ComRightsMask)
            .Aggregate(0, (combined, mask) => combined | mask);
        var removesRights = (existingMask & ~desiredMask) != 0;

        if (matchingIndexes.Length == 0)
        {
            if (desiredMask != 0)
            {
                InsertAllowAce(aces, sid, desiredMask);
            }

            return removesRights;
        }

        var primaryIndex = matchingIndexes[0];
        for (var position = matchingIndexes.Length - 1; position >= 0; position--)
        {
            var index = matchingIndexes[position];
            var existing = (CommonAce)aces[index];
            var updatedMask = (existing.AccessMask & ~ComRightsMask)
                              | (index == primaryIndex ? desiredMask : 0);
            if (updatedMask == 0)
            {
                aces.RemoveAt(index);
                continue;
            }

            aces[index] = CopyWithMask(existing, updatedMask);
        }

        return removesRights;
    }

    private static void InsertAllowAce(
        IList<GenericAce> aces,
        SecurityIdentifier sid,
        int mask)
    {
        var insertionIndex = aces.ToList().FindIndex(ace => ace.IsInherited);
        if (insertionIndex < 0)
        {
            insertionIndex = aces.Count;
        }

        aces.Insert(insertionIndex, new CommonAce(
            AceFlags.None,
            AceQualifier.AccessAllowed,
            mask,
            sid,
            isCallback: false,
            opaque: null));
    }

    private static CommonAce CopyWithMask(CommonAce existing, int mask) =>
        new(
            existing.AceFlags,
            existing.AceQualifier,
            mask,
            existing.SecurityIdentifier,
            existing.IsCallback,
            existing.GetOpaque());
}
