using LcmCrdt.Data;
using LcmCrdt.Harmony;
using LcmCrdt.Merging;
using MiniLcm.Exceptions;
using SIL.Harmony;
using SIL.Harmony.Changes;

namespace LcmCrdt.MiniLcmImp;

public class CrdtMergeApi(MiniLcmRepositoryFactory repoFactory, HarmonyChangeWriter harmonyChangeWriter, DataModel dataModel)
{
    public async Task<Entry> MergeEntries(Entry source, Entry target, Entry result, IReadOnlyDictionary<Guid, Guid>? combinedSenses = null)
    {
        await using var repo = await repoFactory.CreateRepoAsync();
        // Someone may have deleted or moved something since the user saw it
        var current = await repo.GetEntriesByIds([source.Id, target.Id]);
        foreach (var id in new[] { source.Id, target.Id })
        {
            if (current.All(e => e.Id != id)) throw NotFoundException.ForType<Entry>(id);
        }
        var senses = current.SelectMany(e => e.Senses).OrderBy(s => s.EntryId == source.Id).ThenBy(s => s.Order).ThenBy(s => s.Id).ToArray();
        foreach (var id in combinedSenses?.SelectMany(c => new[] { c.Key, c.Value }) ?? [])
        {
            if (senses.All(s => s.Id != id)) throw NotFoundException.ForType<Sense>(id);
        }

        await harmonyChangeWriter.AddCommit([
            .. EntryMerge.MergeEntries(source.Id, target.Id, combinedSenses?.OrderBy(c => Array.FindIndex(senses, s => s.Id == c.Key))),
            .. EntryMerge.ChosenValues(source, target, result, combinedSenses)
        ]);
        return await repo.GetEntry(target.Id) ?? throw NotFoundException.ForType<Entry>(target.Id);
    }

    public async Task<Entry[]> UndoMergeEntries(Guid mergedEntryId)
    {
        var undo = await PlanUndo(mergedEntryId);
        if (undo.Changes.Length > 0) await harmonyChangeWriter.AddCommit(undo.Changes);
        await using var repo = await repoFactory.CreateRepoAsync();
        var entry = await repo.GetEntry(mergedEntryId) ?? throw NotFoundException.ForType<Entry>(mergedEntryId);
        return [entry, .. await repo.GetEntriesByIds([.. undo.OtherEntryIds])];
    }

    /// <returns>no changes if the entry isn't merged any more</returns>
    /// <exception cref="NotFoundException">it was deleted, not merged</exception>
    internal async Task<(IChange[] Changes, IReadOnlySet<Guid> OtherEntryIds)> PlanUndo(Guid mergedEntryId)
    {
        var entry = await dataModel.GetLatest<Entry>(mergedEntryId) ?? throw NotFoundException.ForType<Entry>(mergedEntryId);
        if (entry.DeletedAt is null) return ([], new HashSet<Guid>());
        if (entry.Merged is not { } merged) throw NotFoundException.ForType<Entry>(mergedEntryId);
        await using var repo = await repoFactory.CreateRepoAsync();
        await using var before = await dataModel.OpenBeforeCommit(merged.CommitId) ?? throw new InvalidOperationException("Nothing comes before the merge");
        await using var after = await dataModel.OpenAtCommit(merged.CommitId);
        var undo = new EntryMergeUndo(dataModel, repo, before, after, entry);
        return (await undo.Plan(), await undo.GetOtherEntries());
    }
}
