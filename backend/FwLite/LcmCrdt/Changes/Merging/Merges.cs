using LcmCrdt.Changes.Dynamic;
using LcmCrdt.Utils;
using SIL.Harmony;
using SIL.Harmony.Changes;
using SIL.Harmony.Core;
using SIL.Harmony.Entities;

namespace LcmCrdt.Changes.Merging;

internal static class Merges
{
    /// <summary>Goes from one to the next until there is none, or only one where it has been</summary>
    /// <returns>the last one</returns>
    public static async ValueTask<Guid> Follow(Guid id, Func<Guid, ValueTask<Guid?>> getNext)
    {
        HashSet<Guid> visited = [id];
        while (await getNext(id) is { } next && visited.Add(next)) id = next;
        return id;
    }

    /// <summary>
    /// A sync that repeats a merge in FieldWorks creates what FieldWorks added to <paramref name="addedTo"/> in the one that stays.
    /// The change has to name the first one, or undoing the merge doesn't bring it back.
    /// </summary>
    /// <returns><paramref name="addedTo"/> if that was merged into <paramref name="parentId"/>, which is where it goes then. Otherwise <paramref name="parentId"/></returns>
    public static async Task<Guid> ParentToName(DataModel dataModel, Guid parentId, Guid addedTo)
    {
        if (addedTo == parentId || addedTo == default) return parentId;
        var goesTo = await Follow(addedTo, async id => await dataModel.GetLatest<IObjectWithId>(id) is IMergeable { DeletedAt: not null, Merged.IntoId: var intoId } ? intoId : null);
        return goesTo == parentId ? addedTo : parentId;
    }

    /// <summary>
    /// An app that can't read one of the edits can't read the merge or undo they belong to either.
    /// So it leaves all of it until it is updated, instead of applying half
    /// </summary>
    public static IChange[]? Readable(IChange[]? edits) =>
        edits?.OfType<OpaqueChange>().FirstOrDefault() is { } unknown ? throw new NotSupportedException($"{unknown.TypeName} is from a newer app")
            : edits is { Length: > 0 } ? edits : null;

    /// <summary>Whether something was merged into it that the author of a merge or undo didn't know. The texts that were chosen for it then have what the author's lack</summary>
    /// <param name="mergedId">what the author merged or brings back</param>
    /// <param name="onlyDirect">not what had been merged into those before. An undo says only what was merged directly</param>
    public static ValueTask<bool> HasOtherMergesThan(this IChangeContext context, IMergeable o, Guid[]? included, Guid mergedId, bool onlyDirect = false) =>
        context.HasOtherMergesThan(o, included, mergedId, onlyDirect, [o.Id]);

    private static async ValueTask<bool> HasOtherMergesThan(this IChangeContext context, IMergeable o, Guid[]? included, Guid mergedId, bool onlyDirect, HashSet<Guid> visited)
    {
        foreach (var id in o.MergedHere ?? [])
        {
            if (id != mergedId && included?.Contains(id) is not true) return true;
            if (!onlyDirect && visited.Add(id) && (await context.GetSnapshot(id))?.Entity.DbObject is IMergeable merged && await context.HasOtherMergesThan(merged, included, mergedId, false, visited)) return true;
        }
        return false;
    }

    /// <summary>Only what the author knew all merges into: its text has those of the others too</summary>
    /// <param name="mergedId"><inheritdoc cref="HasOtherMergesThan"/></param>
    /// <param name="onlyDirect"><inheritdoc cref="HasOtherMergesThan"/></param>
    public static async ValueTask EmitEdits(this IChangeContext context, IEnumerable<IChange>? edits, Guid[]? included, Guid mergedId, bool onlyDirect = false)
    {
        foreach (var edit in edits ?? [])
        {
            if ((await context.GetSnapshot(edit.EntityId))?.Entity.DbObject is not IMergeable edited || !await context.HasOtherMergesThan(edited, included, mergedId, onlyDirect)) context.Emit(edit);
        }
    }

    /// <summary>Brings back what was merged into it, directly or through others, for a delete by somebody who didn't know that</summary>
    /// <param name="known">what that person did know</param>
    /// <returns>what goes along with those</returns>
    public static ValueTask<HashSet<Guid>> UndoMergesInto<T>(this IChangeContext context, T into, Guid[] known) where T : class, IMergeable =>
        context.UndoMergesInto(into, known, [into.Id]);

    private static async ValueTask<HashSet<Guid>> UndoMergesInto<T>(this IChangeContext context, T into, Guid[] known, HashSet<Guid> visited) where T : class, IMergeable
    {
        HashSet<Guid> goesBack = [];
        foreach (var id in into.MergedHere ?? [])
        {
            if (!visited.Add(id)) continue;
            if (await context.GetCurrent<T>(id) is not { Merged: { } merged } other) continue;
            // Somebody deleted that one as well, but not what was merged into it before
            if (merged.IsDeletedToo || known.Contains(id)) goesBack.UnionWith(await context.UndoMergesInto(other, known, visited));
            else
            {
                context.Emit(new UndoMergeChange<T>(id));
                goesBack.UnionWith(merged.Moved.Select(m => m.Id));
            }
        }
        return goesBack;
    }

    /// <summary>The object itself, or where it was merged</summary>
    public static ValueTask<Guid> FollowMerges(this IChangeContext context, Guid id) => Follow(id, async current =>
        (await context.GetSnapshot(current))?.Entity.DbObject is IMergeable { DeletedAt: not null, Merged: { } merged } ? merged.IntoId : null);

    /// <summary>For something that names an entry or sense and goes where that was merged. Undoing the merge brings it back.</summary>
    public static ValueTask<Guid> FollowMerges(this IChangeContext context, Guid id, MovedByMerge moved) => Follow(id, async current =>
    {
        if ((await context.GetSnapshot(current))?.Entity.DbObject is not IMergeable { DeletedAt: not null, Merged: { } merged } o) return null;
        if (!merged.Moved.Any(m => m.IsSameAs(moved))) context.Emit(o is Entry ? new RememberMovedChange<Entry>(current, moved) : new RememberMovedChange<Sense>(current, moved));
        return merged.IntoId;
    });
}
