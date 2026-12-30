using LcmCrdt.Utils;
using Microsoft.EntityFrameworkCore;
using SIL.Harmony;
using SIL.Harmony.Changes;
using SIL.Harmony.Core;
using SIL.Harmony.Db;

namespace LcmCrdt.Data;

/// <summary>
/// Somebody who moves a sense or example into something that was deleted in FieldWorks, and hasn't heard of that yet, loses it: it is deleted along with that.
/// FieldWorks still has it where it was, so nobody wanted to delete it.
/// </summary>
internal static class MovedIntoDeleted
{
    /// <param name="parts">senses and examples, each with the entry or sense it was in at the last sync</param>
    /// <returns>those that are gone only because of that. Not if anybody deleted one of them, or what it was moved into, in FW Lite.</returns>
    public static async Task<HashSet<Guid>> Find(LcmCrdtDbContext dbContext, IEnumerable<(Guid Id, Guid ParentId)> parts)
    {
        var existing = await dbContext.Senses.Select(s => s.Id).ToHashSetAsync();
        existing.UnionWith(await dbContext.ExampleSentences.Select(e => e.Id).ToArrayAsync());
        var found = new HashSet<Guid>();
        foreach (var (id, parentBefore) in parts.Where(part => !existing.Contains(part.Id)))
        {
            if (await ParentOf(id) is not { } parentId || parentId == parentBefore) continue;
            Guid[] parents = await ParentOf(parentId) is { } entryId ? [parentId, entryId] : [parentId];
            var deletes = await DeletesOf([id, .. parents]);
            if (deletes.Length > 0 && deletes.All(delete => delete.EntityId != id && delete.AuthorName == CommitHelpers.FieldWorksAuthorName)) found.Add(id);
        }
        return found;

        async Task<Guid?> ParentOf(Guid id)
        {
            var latest = await ((ICrdtDbContext)dbContext).Snapshots.Where(s => s.EntityId == id)
                .OrderByDescending(s => s.Commit.HybridDateTime.DateTime).ThenByDescending(s => s.Commit.HybridDateTime.Counter).ThenByDescending(s => s.Commit.Id)
                .FirstOrDefaultAsync();
            return latest?.Entity.DbObject switch
            {
                Sense sense => sense.EntryId,
                ExampleSentence example => example.SenseId,
                _ => null,
            };
        }

        async Task<(Guid EntityId, string? AuthorName)[]> DeletesOf(Guid[] ids)
        {
            var changes = await dbContext.Set<ChangeEntity<IChange>>().Where(c => ids.Contains(c.EntityId))
                .Join(((ICrdtDbContext)dbContext).Commits, change => change.CommitId, commit => commit.Id, (change, commit) => new { change.EntityId, change.Change, commit.Metadata })
                .ToArrayAsync();
            return [.. changes.Where(c => c.Change is DeleteChange<Entry> or DeleteChange<Sense> or DeleteChange<ExampleSentence>).Select(c => (c.EntityId, c.Metadata.AuthorName))];
        }
    }
}
