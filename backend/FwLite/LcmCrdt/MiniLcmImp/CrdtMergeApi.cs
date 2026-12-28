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
        var contents = await repo.GetContents(source.Id, target.Id);
        foreach (var id in new[] { source.Id, target.Id })
        {
            if (contents.Entries.All(e => e.Id != id)) throw NotFoundException.ForType<Entry>(id);
        }
        // Someone may have deleted or moved one since the user saw it
        foreach (var id in combinedSenses?.SelectMany(c => new[] { c.Key, c.Value }) ?? [])
        {
            if (contents.Senses.All(s => s.Id != id)) throw NotFoundException.ForType<Sense>(id);
        }
        // What becomes part of another sense keeps its own values, for an undo
        var remaining = result.Senses.Where(s => combinedSenses?.ContainsKey(s.Id) is not true);

        await harmonyChangeWriter.AddCommit([
            .. EntryMerge.MergeEntries(contents, source.Id, target.Id, combinedSenses),
            .. ChosenValues(source, target, result with { Senses = [.. remaining] })
        ]);
        return await repo.GetEntry(target.Id) ?? throw NotFoundException.ForType<Entry>(target.Id);
    }

    /// <summary>Only what differs from what the user saw, so that somebody else's edit since then stays</summary>
    private static IEnumerable<IChange> ChosenValues(Entry source, Entry target, Entry result)
    {
        // The merge doesn't change the number
        foreach (var change in EntryMerge.Edits(target, result with { HomographNumber = target.HomographNumber })) yield return change;
        foreach (var sense in result.Senses)
        {
            if (target.Senses.Concat(source.Senses).FirstOrDefault(s => s.Id == sense.Id) is not { } before) continue;
            foreach (var change in EntryMerge.Edits(before, sense)) yield return change;
        }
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
        if (entry.MergedInCommitId is not { } commitId) throw NotFoundException.ForType<Entry>(mergedEntryId);
        await using var repo = await repoFactory.CreateRepoAsync();
        await using var before = await dataModel.OpenBeforeCommit(commitId) ?? throw new InvalidOperationException("Nothing comes before the merge");
        await using var after = await dataModel.OpenAtCommit(commitId);
        await using var undo = new EntryMergeUndo(dataModel, repo, before, after, entry);
        return await undo.Plan();
    }
}
