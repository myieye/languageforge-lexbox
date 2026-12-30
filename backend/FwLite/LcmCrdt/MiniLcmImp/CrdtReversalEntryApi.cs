using LcmCrdt.Changes;
using LcmCrdt.Data;
using LcmCrdt.Harmony;
using LinqToDB;
using LinqToDB.Async;
using LinqToDB.EntityFrameworkCore;
using MiniLcm.SyncHelpers;
using SIL.Harmony.Changes;
using SystemTextJsonPatch;

namespace LcmCrdt.MiniLcmImp;

public class CrdtReversalEntryApi(MiniLcmRepositoryFactory repoFactory, HarmonyChangeWriter harmonyChangeWriter)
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
