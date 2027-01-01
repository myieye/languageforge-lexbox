using LcmCrdt.Changes;
using LcmCrdt.Changes.Merging;
using LcmCrdt.Data;
using LcmCrdt.Harmony;
using LinqToDB;
using LinqToDB.Async;
using LinqToDB.EntityFrameworkCore;
using MiniLcm.Culture;
using MiniLcm.SyncHelpers;
using SIL.Harmony;
using SIL.Harmony.Changes;
using SystemTextJsonPatch;

namespace LcmCrdt.MiniLcmImp;

public class CrdtReversalEntryApi(MiniLcmRepositoryFactory repoFactory, HarmonyChangeWriter harmonyChangeWriter, DataModel dataModel)
{
    private const int BatchSize = 1000;

    public async IAsyncEnumerable<ReversalEntry> GetReversalEntries(WritingSystemId? writingSystem = null, IReadOnlySet<Guid>? shownDeletedSenses = null)
    {
        await using var repo = await repoFactory.CreateRepoAsync();
        var stored = await repo.ReversalEntries
            .Where(e => writingSystem == null || e.WritingSystem == writingSystem.Value)
            .ToArrayAsyncLinqToDB();
        var senseIds = await repo.Senses.Select(s => s.Id).ToAsyncEnumerable().ToHashSetAsync();
        if (shownDeletedSenses is not null) senseIds.UnionWith(shownDeletedSenses);
        var entries = ToVisible(stored, stored.ToDictionary(e => e.Id, e => e.WritingSystem), senseIds);

        var subentries = entries.ToLookup(e => e.ParentId);
        var waiting = new Stack<ReversalEntry>(InOrder(null));
        while (waiting.TryPop(out var entry))
        {
            yield return entry;
            foreach (var subentry in InOrder(entry.Id)) waiting.Push(subentry);
        }

        // reversed, for the stack
        IEnumerable<ReversalEntry> InOrder(Guid? parentId) => subentries[parentId].OrderByDescending(e => e.Order).ThenByDescending(e => e.Id);
    }

    public async Task<ReversalEntry?> GetReversalEntry(Guid id)
    {
        await using var repo = await repoFactory.CreateRepoAsync();
        return (await GetVisible(repo, repo.ReversalEntries.Where(e => e.Id == id))).SingleOrDefault();
    }

    public async IAsyncEnumerable<ReversalEntry> GetReversalEntriesForSense(Guid senseId)
    {
        await using var repo = await repoFactory.CreateRepoAsync();
        if (!await repo.Senses.AnyAsyncLinqToDB(s => s.Id == senseId)) yield break;
        var entries =
            from link in repo.ReversalEntrySenses
            where link.SenseId == senseId
            join entry in repo.ReversalEntries on link.ReversalEntryId equals entry.Id
            select entry;
        foreach (var entry in await GetVisible(repo, entries)) yield return entry;
    }

    public async Task<ReversalIndex[]> GetReversalIndexes()
    {
        await using var repo = await repoFactory.CreateRepoAsync();
        var counts = await repo.ReversalEntries
            .GroupBy(e => e.WritingSystem)
            .Select(g => new { WritingSystem = g.Key, Count = g.Count() })
            .ToArrayAsyncLinqToDB();
        // again in memory, because the codes can differ in case
        return [.. counts.GroupBy(c => c.WritingSystem)
            .Select(g => new ReversalIndex(g.Key, g.Sum(c => c.Count)))
            .OrderBy(i => i.WritingSystem.Code, StringComparer.Ordinal)];
    }

    public async Task<Guid[]> FindReversalEntries(WritingSystemId writingSystem, string? query, bool matchDiacritics)
    {
        await using var repo = await repoFactory.CreateRepoAsync();
        var nodes = await repo.ReversalEntries
            .Where(e => e.WritingSystem == writingSystem)
            .Select(e => new ReversalIndexReader.Node(e.Id, e.ParentId, e.Form))
            .ToArrayAsyncLinqToDB();
        var comparer = repo.TextComparer(await repo.FindWritingSystem(writingSystem));
        return ReversalIndexReader.Find(nodes, writingSystem, comparer, query, matchDiacritics);
    }

    public async Task<ReversalIndexRow[]> GetReversalIndexRows(WritingSystemId writingSystem, IReadOnlyCollection<Guid> ids)
    {
        await using var repo = await repoFactory.CreateRepoAsync();
        var entries = new Dictionary<Guid, ReversalEntry>();
        var level = await repo.ReversalEntries
            .Where(e => ids.Contains(e.Id) && e.WritingSystem == writingSystem)
            .ToArrayAsyncLinqToDB();
        while (true)
        {
            var parentIds = level.Where(e => entries.TryAdd(e.Id, e)).Select(e => (Guid?)e.Id).ToArray();
            if (parentIds.Length == 0) break;
            level = await repo.ReversalEntries
                .Where(e => parentIds.Contains(e.ParentId) && e.WritingSystem == writingSystem)
                .ToArrayAsyncLinqToDB();
        }

        var senseIds = entries.Values.SelectMany(e => e.SenseIds).ToHashSet();
        var liveIds = await repo.Senses.Where(s => senseIds.Contains(s.Id)).Select(s => s.Id).ToAsyncEnumerable().ToHashSetAsync();
        // The link of a merged sense stays as it is until FieldWorks has made the same merge
        var remaining = new Dictionary<Guid, Guid>();
        foreach (var id in senseIds.Except(liveIds)) remaining[id] = await FollowMerges(id);
        foreach (var entry in entries.Values) entry.SenseIds = [.. entry.SenseIds.Select(id => remaining.GetValueOrDefault(id, id)).Distinct()];
        senseIds = [.. liveIds, .. remaining.Values];

        var words = await (
            from sense in repo.Senses
            join entry in repo.Entries on sense.EntryId equals entry.Id
            where senseIds.Contains(sense.Id)
            select new ReversalWord
            {
                EntryId = entry.Id,
                SenseId = sense.Id,
                LexemeForm = entry.LexemeForm,
                CitationForm = entry.CitationForm,
                MorphType = entry.MorphType,
                HomographNumber = entry.HomographNumber,
                Gloss = sense.Gloss,
                Definition = sense.Definition,
            }).ToArrayAsyncLinqToDB();
        return ReversalIndexReader.ToRows(ids, entries.Values, words.ToDictionary(w => w.SenseId), writingSystem);
    }

    private ValueTask<Guid> FollowMerges(Guid senseId) => Merges.Follow(senseId, async id =>
        await dataModel.GetLatest<Sense>(id) is { DeletedAt: not null, Merged: { } merged } ? merged.IntoId : null);

    private static async Task<ReversalEntry[]> GetVisible(MiniLcmRepository repo, IQueryable<ReversalEntry> query)
    {
        var stored = await query.ToArrayAsyncLinqToDB();
        var parentIds = stored.Select(e => e.ParentId).OfType<Guid>().ToHashSet();
        var parents = parentIds.Count == 0 ? [] : await repo.ReversalEntries.Where(e => parentIds.Contains(e.Id))
            .Select(e => new { e.Id, e.WritingSystem })
            .ToAsyncEnumerable().ToDictionaryAsync(e => e.Id, e => e.WritingSystem);
        var senseIds = stored.SelectMany(e => e.SenseIds).ToHashSet();
        var liveSenseIds = await repo.Senses.Where(s => senseIds.Contains(s.Id)).Select(s => s.Id).ToAsyncEnumerable().ToHashSetAsync();
        return ToVisible(stored, parents, liveSenseIds);
    }

    /// <summary>Leaves out deleted senses and a parent that doesn't count, see <see cref="ReversalEntry"/></summary>
    private static ReversalEntry[] ToVisible(ReversalEntry[] stored, Dictionary<Guid, WritingSystemId> indexOfParent, HashSet<Guid> liveSenseIds)
    {
        foreach (var entry in stored)
        {
            if (entry.ParentId is { } parentId && !(indexOfParent.TryGetValue(parentId, out var index) && index == entry.WritingSystem))
                entry.ParentId = null;
            entry.SenseIds.RemoveAll(id => !liveSenseIds.Contains(id));
        }
        return stored;
    }

    public async Task CreateReversalEntries(IReadOnlyCollection<ReversalEntry> reversalEntries)
    {
        await AddInBatches(reversalEntries, e => [new CreateReversalEntryChange(e)]);
    }

    public async Task UpdateReversalEntries(IReadOnlyCollection<(ReversalEntry Before, ReversalEntry After)> updates)
    {
        await AddInBatches(updates, u => ChangesBetween(u.Before, u.After));
    }

    public async Task DeleteReversalEntries(IReadOnlyCollection<Guid> ids)
    {
        await AddInBatches(ids, id => [new DeleteChange<ReversalEntry>(id)]);
    }

    /// <summary>Each batch is saved whole or not at all, so an import or sync that stops halfway can go on from there</summary>
    private async Task AddInBatches<T>(IReadOnlyCollection<T> items, Func<T, IEnumerable<IChange>> toChanges)
    {
        foreach (var batch in items.Chunk(BatchSize))
        {
            await harmonyChangeWriter.AddChanges(batch.SelectMany(toChanges));
        }
    }

    private static IEnumerable<IChange> ChangesBetween(ReversalEntry before, ReversalEntry after)
    {
        var id = before.Id;
        var patch = new JsonPatchDocument<ReversalEntry>();
        patch.Operations.AddRange(MultiStringDiff.GetMultiStringDiff<ReversalEntry>(nameof(ReversalEntry.Form), before.Form, after.Form));
        if (before.WritingSystem != after.WritingSystem) patch.Replace(e => e.WritingSystem, after.WritingSystem);
        if (before.PartOfSpeechId != after.PartOfSpeechId) patch.Replace(e => e.PartOfSpeechId, after.PartOfSpeechId);
        if (patch.Operations.Count > 0) yield return new JsonPatchChange<ReversalEntry>(id, patch);

        if (before.ParentId != after.ParentId) yield return new SetReversalEntryParentChange(id, after.ParentId);
        if (before.Order != after.Order) yield return new Changes.SetOrderChange<ReversalEntry>(id, after.Order);

        var senseIds = before.SenseIds.ToList();
        foreach (var senseId in before.SenseIds.Except(after.SenseIds))
        {
            senseIds.Remove(senseId);
            yield return new RemoveReversalSenseChange(id, senseId);
        }
        foreach (var (i, senseId) in after.SenseIds.Index())
        {
            if (senseIds.ElementAtOrDefault(i) == senseId) continue;
            if (senseIds.Remove(senseId)) yield return new RemoveReversalSenseChange(id, senseId);
            senseIds.Insert(i, senseId);
            yield return new AddReversalSenseChange(id, senseId, i == 0 ? null : after.SenseIds[i - 1]);
        }
    }
}
