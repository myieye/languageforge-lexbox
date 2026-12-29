using LcmCrdt.Changes.Merging;
using LcmCrdt.Utils;
using SIL.Harmony;
using SIL.Harmony.Changes;
using SIL.Harmony.Config;
using SIL.Harmony.Core;

namespace LcmCrdt.Changes.Dynamic;

/// <summary>
/// What is stored inside a merged entry or sense goes to the one it was merged into, when it is merged and whenever it changes later:
/// whoever changed it didn't know about the merge. When it comes back, however that happens, what it has goes from there again:
/// FieldWorks refuses a picture that is in two senses.
/// </summary>
public static class MergeReactions
{
    public static void Register(ReactionBuilder reactions)
    {
        reactions
            .On<Entry>("merged-entry-lists", order: 20, Changed)
            .On<Sense>("merged-sense-lists", order: 20, Changed)
            .On<Entry>("undo-unknown-entry-merges", order: 30, Deleted)
            .On<Sense>("undo-unknown-sense-merges", order: 30, Deleted);
    }

    /// <summary>
    /// Somebody who deletes an entry or sense without knowing what was merged into it only means what they saw. So those merges are undone:
    /// it ends as when the delete comes before the merge.
    /// </summary>
    private static async ValueTask Deleted<T>(T? before, T after, IChangeContext context) where T : class, IMergeable
    {
        if (before is not { DeletedAt: null } || after is not { DeletedAt: not null, Merged: null }) return;
        // Not when something else took it along, such as a sense that goes with its entry
        if (((Commit)context.Commit).ChangeEntities.Select(c => c.Change).OfType<DeleteChange<T>>().FirstOrDefault(c => c.EntityId == after.Id) is not { } delete) return;
        var known = (delete as DeleteWithMergedChange<T>)?.Included ?? [];
        HashSet<Guid> goesBack = [];
        await UndoUnknown(after);
        // Before these are deleted. The entries that something in them came from are back by then
        if (after is not Entry) return;
        await foreach (var sense in context.GetObjectsReferencing(after.Id).OfType<Sense>())
        {
            if (!goesBack.Contains(sense.Id)) await UndoUnknown(sense);
        }

        async ValueTask UndoUnknown<TInto>(TInto into) where TInto : class, IMergeable
        {
            foreach (var id in (into.MergedHere ?? []).Except(known))
            {
                if (await context.GetCurrent<TInto>(id) is not { Merged: { } merged } other) continue;
                // Somebody deleted that one as well, but not what was merged into it before
                if (merged.IsDeletedToo) await UndoUnknown(other);
                else
                {
                    context.Emit(new UndoMergeChange<TInto>(id));
                    goesBack.UnionWith(merged.Moved.Select(m => m.Id));
                }
            }
        }
    }

    private static ValueTask Changed<T>(T? before, T after, IChangeContext context) where T : class, IMergeable
    {
        if (after.Merged is not { } merged)
        {
            if (before?.Merged is { } ended) context.Emit(new PassOnMergedChange<T>(ended.IntoId, after, null));
            return ValueTask.CompletedTask;
        }
        if (before?.Merged is null) before = null;
        if (before is null || !CopiedDataReactions.SameData(Lists(before), Lists(after)))
            context.Emit(new PassOnMergedChange<T>(merged.IntoId, before, after));
        return ValueTask.CompletedTask;
    }

    private static object Lists(IMergeable merged) => merged switch
    {
        Entry entry => new { Ids = entry.PublishIn.Select(p => p.Id).Concat(entry.ComplexFormTypes.Select(t => t.Id)), entry.FromMerged },
        Sense sense => new { Ids = sense.SemanticDomains.Select(d => d.Id), sense.Pictures, sense.FromMerged },
        _ => throw new NotSupportedException($"{merged.GetType().Name} can't be merged")
    };
}
