using LcmCrdt.Changes.Dynamic;
using LcmCrdt.Utils;
using SIL.Harmony.Changes;
using SIL.Harmony.Core;
using SIL.Harmony.Entities;

namespace LcmCrdt.Changes.Merging;

internal static class Merges
{
    /// <summary>
    /// An app that can't read one of the edits can't read the merge or undo they belong to either.
    /// So it leaves all of it until it is updated, instead of applying half
    /// </summary>
    public static IChange[]? Readable(IChange[]? edits) =>
        edits?.OfType<OpaqueChange>().FirstOrDefault() is { } unknown ? throw new NotSupportedException($"{unknown.TypeName} is from a newer app")
            : edits is { Length: > 0 } ? edits : null;

    /// <summary>Whether something was merged into it that the author of a merge or undo didn't know. The texts that were chosen for it then have what the author's lack</summary>
    /// <param name="mergedId">what the author merged or brings back</param>
    public static bool HasOtherMergesThan(this IMergeable o, Guid[]? included, Guid mergedId) =>
        o.MergedHere?.Except(included ?? []).Any(id => id != mergedId) is true;

    /// <summary>Only what the author knew all merges into: its text has those of the others too</summary>
    /// <param name="mergedId"><inheritdoc cref="HasOtherMergesThan"/></param>
    public static async ValueTask EmitEdits(this IChangeContext context, IEnumerable<IChange>? edits, Guid[]? included, Guid mergedId)
    {
        foreach (var edit in edits ?? [])
        {
            if ((await context.GetSnapshot(edit.EntityId))?.Entity.DbObject is not IMergeable edited || !edited.HasOtherMergesThan(included, mergedId)) context.Emit(edit);
        }
    }

    /// <summary>
    /// The object itself, or where it was merged. Always ends: a merge points from an object it deletes to one that exists,
    /// and an object that comes back points nowhere.
    /// </summary>
    public static async ValueTask<Guid> FollowMerges(this IChangeContext context, Guid id)
    {
        while ((await context.GetSnapshot(id))?.Entity.DbObject is IMergeable { DeletedAt: not null, Merged: { } merged }) id = merged.IntoId;
        return id;
    }

    /// <summary>For something that names an entry or sense and goes where that was merged. Undoing the merge brings it back.</summary>
    public static async ValueTask<Guid> FollowMerges(this IChangeContext context, Guid id, MovedByMerge moved)
    {
        while ((await context.GetSnapshot(id))?.Entity.DbObject is IMergeable { DeletedAt: not null, Merged: { } merged } o)
        {
            if (merged.Moved.All(m => m.Id != moved.Id)) context.Emit(o is Entry ? new RememberMovedChange<Entry>(id, moved) : new RememberMovedChange<Sense>(id, moved));
            id = merged.IntoId;
        }
        return id;
    }
}
