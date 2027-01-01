using LcmCrdt.Changes;
using LcmCrdt.Data;
using LcmCrdt.Utils;
using Microsoft.EntityFrameworkCore;
using SIL.Harmony;
using SIL.Harmony.Changes;
using SIL.Harmony.Core;
using SIL.Harmony.Db;

namespace LcmCrdt.Merging;

/// <summary>An entry or sense that FieldWorks merged and that is deleted here, without anything that says where it went</summary>
/// <param name="Now">As it was when this was last looked at, without its contents. What differs since is from somebody who didn't know of the merge</param>
/// <param name="IntoBefore">what it was merged into, as it was before</param>
public record FieldWorksMerge<T>(Guid IntoId, T Now, T IntoBefore);

/// <param name="Known">What was in or linked to them when they were merged. FieldWorks has decided where that goes</param>
public record FieldWorksMerges(Dictionary<Guid, FieldWorksMerge<Entry>> Entries, Dictionary<Guid, FieldWorksMerge<Sense>> Senses, HashSet<Guid> Known)
{
    public bool IsEmpty => Entries.Count == 0 && Senses.Count == 0;
}

/// <summary>
/// Remembers the merges of FieldWorks that were synced as moves and a delete, on the server only: nothing of it is in the history that the apps get.
/// A server that loses its copy of the project forgets them, and then what arrives late stays deleted. About 1 KB each; 2,000 of them cost a sync 2 seconds.
/// </summary>
public class FieldWorksMergeStore(DataModel dataModel, IDbContextFactory<LcmCrdtDbContext> dbContextFactory)
{
    private const string Key = "fieldWorksMerges";

    public async Task<FieldWorksMerges> Load() => await dataModel.GetLocalState<FieldWorksMerges>(Key) ?? new([], [], []);

    public Task Save(FieldWorksMerges merges) => dataModel.SetLocalState(Key, merges);

    public async Task<T?> GetEvenIfDeleted<T>(Guid id) where T : class => await dataModel.GetLatest<T>(id);

    /// <summary>
    /// Of these, the ones that somebody in FW Lite restored since, and the ones that somebody there deleted, or the entry that they are in.
    /// Whoever adds something to them knows where, and it is deleted with them like anything else.
    /// </summary>
    public async Task<HashSet<Guid>> FindRestoredOrDeletedInLite(Guid[] ids)
    {
        if (ids.Length == 0) return [];
        await using var db = await dbContextFactory.CreateDbContextAsync();
        var found = await db.Entries.Where(e => EF.Parameter(ids).Contains(e.Id)).Select(e => e.Id).ToHashSetAsync();
        found.UnionWith(await db.Senses.Where(s => EF.Parameter(ids).Contains(s.Id)).Select(s => s.Id).ToArrayAsync());
        Dictionary<Guid, Guid> entryOf = [];
        foreach (var id in ids.Except(found).ToArray())
        {
            if (await dataModel.GetLatest<IObjectWithId>(id) is Sense sense) entryOf[id] = sense.EntryId;
        }
        Guid[] all = [.. ids, .. entryOf.Values];
        var changes = await db.Set<ChangeEntity<IChange>>().AsNoTracking().Where(c => EF.Parameter(all).Contains(c.EntityId))
            .Join(((ICrdtDbContext)db).Commits, c => c.CommitId, commit => commit.Id,
                (c, commit) => new { c.EntityId, c.Change, c.Index, commit.HybridDateTime.DateTime, commit.HybridDateTime.Counter, commit.Id, commit.Metadata })
            .ToArrayAsync();
        var deletedInLite = changes.GroupBy(c => c.EntityId).Where(steps => steps.OrderBy(s => (s.DateTime, s.Counter, s.Id, s.Index)).Reverse()
                .TakeWhile(step => !step.Change.SupportsNewEntity())
                .Any(step => step.Change is DeleteChange<Entry> or DeleteChange<Sense> && step.Metadata.AuthorName != CommitHelpers.FieldWorksAuthorName))
            .Select(steps => steps.Key).ToHashSet();
        found.UnionWith(ids.Where(id => deletedInLite.Contains(id) || (entryOf.TryGetValue(id, out var entryId) && deletedInLite.Contains(entryId))));
        return found;
    }

    /// <summary>
    /// Senses, examples and links that are gone only because what they are in or link to was merged in FieldWorks: nobody deleted them, and FieldWorks has never had them.
    /// </summary>
    public async Task<IObjectWithId[]> FindLost(Guid[] mergedIds, HashSet<Guid> known)
    {
        await using var db = await dbContextFactory.CreateDbContextAsync();
        List<IObjectWithId> lost = [];
        var parentIds = mergedIds;
        while (parentIds.Length > 0)
        {
            var found = await FindIn(parentIds);
            lost.AddRange(found);
            parentIds = [.. found.OfType<Sense>().Select(s => s.Id)];
        }
        return [.. lost];

        async Task<IObjectWithId[]> FindIn(Guid[] parentIds)
        {
            HashSet<Guid> ids = [];
            // In chunks, because each id becomes a parameter, and SQLite allows no more than 32,766
            foreach (var chunk in parentIds.Chunk(500))
            {
                ids.UnionWith(await db.Set<ObjectSnapshot>()
                    .Where(s => s.EntityIsDeleted && (s.TypeName == nameof(Sense) || s.TypeName == nameof(ExampleSentence) || s.TypeName == nameof(ComplexFormComponent) || s.TypeName == nameof(Variant)))
                    .Where(s => s.References.Any(r => chunk.Contains(r))).Select(s => s.EntityId).Distinct().ToArrayAsync());
            }
            ids.ExceptWith(known);
            ids.ExceptWith(lost.Select(part => part.Id));
            var candidates = ids.ToArray();
            var changes = await db.Set<ChangeEntity<IChange>>().AsNoTracking().Where(c => EF.Parameter(candidates).Contains(c.EntityId)).ToArrayAsync();
            ids.ExceptWith(changes.Where(c => c.Change is DeleteChange<Sense> or DeleteChange<ExampleSentence> or DeleteChange<ComplexFormComponent> or DeleteChange<Variant>).Select(c => c.EntityId));
            List<IObjectWithId> parts = [];
            foreach (var id in ids.Order())
            {
                if (await dataModel.GetLatest<IObjectWithId>(id) is { DeletedAt: not null } part and not IMergeable { Merged: not null }
                    && ParentsOf(part).Any(parentIds.Contains)) parts.Add(part);
            }
            // They are added one after the other, so this is the order that they get in the other word
            return [.. parts.OrderBy(part => ParentsOf(part).First()).ThenBy(part => (part as IOrderable)?.Order)];
        }

        static Guid[] ParentsOf(IObjectWithId part) => part switch
        {
            Sense sense => [sense.EntryId],
            ExampleSentence example => [example.SenseId],
            _ => part.GetReferences(),
        };
    }
}
