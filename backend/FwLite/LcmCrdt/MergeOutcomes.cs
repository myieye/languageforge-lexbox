using System.Text.Json;
using LcmCrdt.Changes.Entries;
using LcmCrdt.Changes.Merging;
using SIL.Harmony;
using SIL.Harmony.Changes;
using SIL.Harmony.Core;

namespace LcmCrdt;

/// <summary>
/// What became of merges, their undos, new links and deletes, for Activity and the history. That isn't in the change: when somebody else
/// changed the same objects meanwhile, a merge or a link can do nothing, and a delete can bring back what was merged into the deleted object.
/// </summary>
internal static class MergeOutcomes
{
    /// <summary>Whether this is a merge, undo or new link that left everything as it was, although its author saw it work</summary>
    public static async Task<bool> HadNoEffect(DataModel dataModel, ChangeEntity<IChange> change) => change.Change switch
    {
        MergeChange<Entry> merge => await WasNotMerged<Entry>(dataModel, change, merge.IntoId),
        MergeChange<Sense> merge => await WasNotMerged<Sense>(dataModel, change, merge.IntoId),
        UndoMergeChange<Entry> => await IsStillGone<Entry>(dataModel, change),
        UndoMergeChange<Sense> => await IsStillGone<Sense>(dataModel, change),
        // A word that it links was gone, or it would have closed a circle. Not when the same link was there already, or a merge took it away
        AddVariantChange => await dataModel.GetLatest<Variant>(change.EntityId) is { DeletedAt: not null }
            && await dataModel.GetAtCommit<Variant>(change.CommitId, change.EntityId) is { DeletedAt: not null, DroppedByMerge: false },
        AddEntryComponentChange => await dataModel.GetLatest<ComplexFormComponent>(change.EntityId) is { DeletedAt: not null }
            && await dataModel.GetAtCommit<ComplexFormComponent>(change.CommitId, change.EntityId) is { DeletedAt: not null, DroppedByMerge: false },
        _ => false
    };

    private static async Task<bool> WasNotMerged<T>(DataModel dataModel, ChangeEntity<IChange> change, Guid intoId) where T : class, IMergeable
    {
        // Nearly always, and it doesn't replay anything
        if (await dataModel.GetLatest<T>(change.EntityId) is not { } latest || latest.Merged?.CommitId == change.CommitId) return false;
        await using var model = await dataModel.OpenAtCommit(change.CommitId);
        // The same when somebody else merged the two before, either way round
        return await WentTo(change.EntityId) != await WentTo(intoId);

        ValueTask<Guid> WentTo(Guid id) => Merges.Follow(id, async current => (await model.Get<T>(current))?.Merged?.IntoId);
    }

    private static async Task<bool> IsStillGone<T>(DataModel dataModel, ChangeEntity<IChange> change) where T : class, IMergeable
    {
        // Not what it is now: a later undo can have brought it back. An app that never had it can't tell
        if (await dataModel.GetLatest<T>(change.EntityId) is null) return false;
        return (await dataModel.GetAtCommit<T>(change.CommitId, change.EntityId)).DeletedAt is not null;
    }

    /// <summary>
    /// What else the change did that a person should see with it: the object that stays of a merge, which got the chosen texts,
    /// those that other senses became part of, and the entries that a delete brought back.
    /// </summary>
    public static async Task<Guid[]> GetOthers(DataModel dataModel, ChangeEntity<IChange> change) => change.Change switch
    {
        MergeChange<Entry> merge => [.. new[] { merge.IntoId }.Concat(merge.CombinedSenses?.Select(c => c.IntoId) ?? []).Concat(merge.Edits?.Select(e => e.EntityId) ?? []).Distinct()],
        MergeChange<Sense> merge => [merge.IntoId],
        UndoMergeChange<Entry> { IntoId: { } intoId } => [intoId],
        UndoMergeChange<Sense> { IntoId: { } intoId } => [intoId],
        DeleteChange<Entry> => await BroughtBack(dataModel, change),
        _ => []
    };

    /// <summary>Apart from what it remembers about merges, which nobody sees</summary>
    public static bool HasSameContent(Sense before, Sense after)
    {
        return Content(before) == Content(after);

        static string Content(Sense sense)
        {
            var copy = (Sense)sense.Copy();
            (copy.Merged, copy.MergedHere, copy.FromMerged) = (null, null, null);
            return JsonSerializer.Serialize(copy);
        }
    }

    private static async Task<Guid[]> BroughtBack(DataModel dataModel, ChangeEntity<IChange> change)
    {
        if (await dataModel.GetBeforeCommit<Entry>(change.CommitId, change.EntityId) is not { DeletedAt: null, MergedHere: { } merged }) return [];
        await using var model = await dataModel.OpenAtCommit(change.CommitId);
        List<Guid> back = [];
        HashSet<Guid> visited = [];
        for (var next = new Queue<Guid>(merged); next.TryDequeue(out var id);)
        {
            if (!visited.Add(id)) continue;
            if (await model.Get<Entry>(id) is { DeletedAt: null }) back.Add(id);
            // Somebody deleted this one too, but what was merged into it before can be back
            else foreach (var inner in (await dataModel.GetBeforeCommit<Entry>(change.CommitId, id))?.MergedHere ?? []) next.Enqueue(inner);
        }
        return [.. back];
    }
}
