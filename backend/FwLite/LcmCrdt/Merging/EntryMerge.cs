using LcmCrdt.Changes;
using LcmCrdt.Changes.Dynamic;
using LcmCrdt.Changes.Entries;
using LcmCrdt.Changes.Merging;
using LcmCrdt.Objects;
using MiniLcm.SyncHelpers;
using SIL.Harmony;
using SIL.Harmony.Changes;

namespace LcmCrdt.Merging;

/// <summary>What someone who merges two entries writes, in one commit. The changes move everything themselves, see <see cref="MergeChange{T}"/>.</summary>
public static class EntryMerge
{
    /// <param name="combinedSenses">senses of the two entries, and the sense each becomes part of</param>
    /// <param name="included">what is merged into the two entries and into the senses that are combined, see <see cref="MergeChange{T}"/></param>
    /// <param name="edits">see <see cref="ChosenValues"/></param>
    public static MergeChange<Entry> MergeEntries(Guid sourceId, Guid targetId, IEnumerable<KeyValuePair<Guid, Guid>>? combinedSenses = null, Guid[]? included = null, IEnumerable<IChange>? edits = null) =>
        new(sourceId, targetId, combinedSenses?.Select(c => new CombinedSense(c.Key, c.Value)).ToArray(), included, edits?.ToArray());

    /// <summary>Only what differs from what the user saw, so that somebody else's edit since then stays</summary>
    public static IEnumerable<IChange> ChosenValues(Entry source, Entry target, Entry result, IReadOnlyDictionary<Guid, Guid>? combinedSenses)
    {
        // The merge doesn't change the number
        foreach (var change in Edits(target, result with { HomographNumber = target.HomographNumber })) yield return change;
        // What becomes part of another sense keeps its own values, for an undo
        foreach (var sense in result.Senses.Where(s => combinedSenses?.ContainsKey(s.Id) is not true))
        {
            if (target.Senses.Concat(source.Senses).FirstOrDefault(s => s.Id == sense.Id) is not { } before) continue;
            foreach (var change in Edits(before, sense)) yield return change;
        }
    }

    public static IEnumerable<IChange> Edits(Entry before, Entry after) =>
        EntrySync.EntryDiffToUpdate(before, after)?.Patch.ToChanges(before.Id) ?? [];

    public static IEnumerable<IChange> Edits(Sense before, Sense after)
    {
        foreach (var change in SenseSync.SenseDiffToUpdate(before, after)?.Patch.ToChanges(before.Id) ?? []) yield return change;
        if (before.PartOfSpeechId != after.PartOfSpeechId) yield return new SetPartOfSpeechChange(before.Id, after.PartOfSpeechId);
    }

    /// <summary>
    /// Deletes an entry or sense with everything that was merged into it, as far as this device knows, by deleting that too: it is deleted already,
    /// but this says that the author knew. What comes to light later isn't named, and survives, see <see cref="MergeReactions"/>.
    /// </summary>
    public static async Task<IChange[]> Delete<T>(DataModel dataModel, Guid id) where T : class, IMergeable
    {
        IMergeable[] deleted = await dataModel.GetLatest<T>(id) is not { DeletedAt: null } latest ? []
            : [latest, .. latest is Entry ? await dataModel.QueryLatest<Sense>(q => q.Where(s => s.EntryId == id)).SelectAwait(async s => (await dataModel.GetLatest<Sense>(s.Id))!).ToArrayAsync() : []];
        return
        [
            new DeleteChange<T>(id),
            .. deleted.SelectMany(d => (d.MergedHere ?? []).Select(IChange (mergedId) => d is Entry ? new DeleteChange<Entry>(mergedId) : new DeleteChange<Sense>(mergedId)))
        ];
    }
}
