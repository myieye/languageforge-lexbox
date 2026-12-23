using System.Text.Json.Serialization;
using LcmCrdt.Changes;
using LcmCrdt.Changes.Entries;
using LcmCrdt.Data;
using LcmCrdt.Harmony;
using LcmCrdt.Utils;
using Microsoft.EntityFrameworkCore;
using MiniLcm.Exceptions;
using SIL.Harmony;
using SIL.Harmony.Changes;
using SIL.Harmony.Core;
using SIL.Harmony.Db;

namespace LcmCrdt;

/// <param name="Entry">the entry as it is now</param>
/// <param name="LeftOut">what the entry had when it was deleted, but refers to things that no longer exist</param>
public record RestoredEntry(Entry Entry, LeftOutPart[] LeftOut);

public record LeftOutPart(LeftOutPartKind Kind, string? Name);

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum LeftOutPartKind
{
    PartOfSpeech,
    SemanticDomain,
    Publication,
    ComplexFormType,
    Component,
    ComplexForm,
}

/// <param name="Entry">its own fields only, without senses and links</param>
/// <param name="DeletionSynced">the deletion has left this device, so FieldWorks may have it too</param>
public record DeletedEntry(Entry Entry, bool DeletionSynced);

/// <summary>
/// Brings back a deleted entry by creating it again with its old ids, and everything that was deleted with it.
/// The state before the delete says which parts belong to it. Their content is the latest, because a deleted object
/// still receives edits from people (or FieldWorks) who didn't know about the delete.
/// Only uses existing change types, so older app versions understand a restore.
/// </summary>
public class EntryRestoreService(
    DataModel dataModel,
    IDbContextFactory<LcmCrdtDbContext> dbContextFactory,
    MiniLcmRepositoryFactory repoFactory,
    IMiniLcmApi api,
    HarmonyChangeWriter changeWriter)
{
    public async Task<DeletedEntry?> GetDeletedEntry(Guid entryId)
    {
        if (await dataModel.GetLatest<IObjectWithId>(entryId) is not Entry { DeletedAt: { } deletedAt } entry) return null;
        await using ICrdtDbContext db = await dbContextFactory.CreateDbContextAsync();
        var deletion = await db.Commits.AsNoTracking().FirstOrDefaultAsync(c => c.HybridDateTime.DateTime == deletedAt);
        return new DeletedEntry(entry, deletion?.SyncDate() is not null);
    }

    /// <summary>Does nothing when the entry isn't deleted.</summary>
    public async Task<RestoredEntry> RestoreEntry(Guid entryId)
    {
        if (await api.GetEntry(entryId) is { } liveEntry) return new RestoredEntry(liveEntry, []);
        if (await dataModel.GetLatest<IObjectWithId>(entryId) is not Entry entry) throw NotFoundException.ForType<Entry>(entryId);

        await using var db = await dbContextFactory.CreateDbContextAsync();
        await using var history = await PartsHistory.Load(dataModel, db, entryId);
        var senses = (await history.GetLostChildren<Sense>([entryId], s => s.EntryId)).ConvertAll(s => s.Child);
        var senseIds = senses.Select(s => s.Id).ToHashSet();
        var examples = await history.GetLostChildren<ExampleSentence>(senseIds, e => e.SenseId);

        var references = new References(dataModel, await api.GetWritingSystems());
        var entryBefore = await history.GetBefore<Entry>(entryId);
        entry.PublishIn = await references.KeepExisting(LeftOutPartKind.Publication, db.Publications, entry.PublishIn, entryBefore?.PublishIn);
        entry.ComplexFormTypes = await references.KeepExisting(LeftOutPartKind.ComplexFormType, db.ComplexFormTypes, entry.ComplexFormTypes, entryBefore?.ComplexFormTypes);
        foreach (var sense in senses)
        {
            var before = await history.GetBefore<Sense>(sense.Id);
            sense.SemanticDomains = await references.KeepExisting(LeftOutPartKind.SemanticDomain, db.SemanticDomains, sense.SemanticDomains, before?.SemanticDomains);
            // a deleted part of speech is also cleared from deleted senses
            await references.KeepExisting(LeftOutPartKind.PartOfSpeech, db.PartsOfSpeech, [], PartOfSpeechOf(before));
        }
        var links = await GetLostLinks(history, references, db, entryId, senseIds);

        await using var repo = await repoFactory.CreateRepoAsync();
        var homographPromotion = await HomographResolver.AssignNumber(entry, repo);
        await changeWriter.AddCommit(
        [
            new CreateEntryChange(entry),
            ..homographPromotion,
            ..entry.PublishIn.Select(p => new AddPublicationChange(entryId, p)),
            ..entry.ComplexFormTypes.Select(t => new AddComplexFormTypeChange(entryId, t)),
            ..senses.Select(s => new CreateSenseChange(s, entryId)),
            ..examples.Select(e => new CreateExampleSentenceChange(e.Child, e.ParentId)),
            ..links.Select(l => new AddEntryComponentChange(l)),
        ], metadata => metadata[CommitHelpers.RestoredEntryProp] = entryId.ToString());

        return new RestoredEntry(await api.GetEntry(entryId) ?? throw NotFoundException.ForType<Entry>(entryId), [.. references.LeftOut]);
    }

    private static PartOfSpeech[] PartOfSpeechOf(Sense? sense) =>
        sense?.PartOfSpeechId is { } id ? [new PartOfSpeech { Id = id }] : [];

    private static async Task<List<ComplexFormComponent>> GetLostLinks(PartsHistory history,
        References references,
        LcmCrdtDbContext db,
        Guid entryId,
        HashSet<Guid> restoredSenseIds)
    {
        List<ComplexFormComponent> links = [], addedLater = [];
        foreach (var link in await history.GetDeleted<ComplexFormComponent>())
        {
            var isComplexForm = link.ComplexFormEntryId == entryId;
            if (!isComplexForm && link.ComponentEntryId != entryId) continue;
            var otherEntryId = isComplexForm ? link.ComponentEntryId : link.ComplexFormEntryId;
            var hadLink = await history.GetBefore<ComplexFormComponent>(link.Id) is { DeletedAt: null };
            // If the other entry was deleted first, it took the link along; nobody removed the link itself.
            if (!hadLink && !history.IsAfterDelete(link) && !history.WasEverDeleted(otherEntryId)) continue;

            var bothEndsExist = await db.Entries.AnyAsync(e => e.Id == otherEntryId)
                && (link.ComponentSenseId is not { } senseId || restoredSenseIds.Contains(senseId) || await db.Senses.AnyAsync(s => s.Id == senseId));
            if (bothEndsExist) (hadLink ? links : addedLater).Add(link);
            else if (hadLink) await references.LeaveOut<Entry>(isComplexForm ? LeftOutPartKind.Component : LeftOutPartKind.ComplexForm, otherEntryId);
        }
        // AddEntryComponentChange drops the second of two equal links and the one that closes a loop, so the old ones go first
        return [.. links, .. addedLater];
    }

    private class References(DataModel dataModel, WritingSystems writingSystems)
    {
        private readonly HashSet<Guid> _leftOutIds = [];
        public List<LeftOutPart> LeftOut { get; } = [];

        /// <returns>the current version of the items that still exist</returns>
        public async Task<List<T>> KeepExisting<T>(LeftOutPartKind kind, IQueryable<T> existing, IList<T> latest, IList<T>? before)
            where T : class, IObjectWithId
        {
            var ids = latest.Concat(before ?? []).Select(o => o.Id).ToHashSet();
            if (ids.Count == 0) return [];
            var found = await existing.Where(o => ids.Contains(o.Id)).ToDictionaryAsync(o => o.Id);
            foreach (var id in ids.Except(found.Keys)) await LeaveOut<T>(kind, id);
            return [.. latest.Select(o => found.GetValueOrDefault(o.Id)).OfType<T>()];
        }

        public async Task LeaveOut<T>(LeftOutPartKind kind, Guid id) where T : class
        {
            if (!_leftOutIds.Add(id)) return;
            LeftOut.Add(new LeftOutPart(kind, ActivityChangeInfoResolver.PlainName(await dataModel.GetLatest<T>(id), writingSystems)));
        }
    }

    /// <summary>What became of the entry's parts: every object that ever pointed at the entry or at one of its senses.</summary>
    private class PartsHistory(DataModel dataModel, ModelAtCommit? beforeDelete, Commit deletion,
        ILookup<Type, Guid> partIds, ILookup<Guid, (Commit Commit, IChange Change)> changes) : IAsyncDisposable
    {
        public static async Task<PartsHistory> Load(DataModel dataModel, ICrdtDbContext db, Guid entryId)
        {
            var parts = await GetReferencing(db, [entryId]);
            var senseIds = parts.Where(p => p.TypeName == nameof(Sense)).Select(p => p.EntityId).ToArray();
            if (senseIds.Length > 0) parts.UnionWith(await GetReferencing(db, senseIds));

            var linkEnds = new List<Guid>();
            foreach (var part in parts.Where(p => p.TypeName == nameof(ComplexFormComponent)))
            {
                var link = await dataModel.GetLatest<ComplexFormComponent>(part.EntityId);
                if (link is not null) linkEnds.AddRange(link.ComplexFormEntryId, link.ComponentEntryId);
            }

            var changes = await GetChanges(db, [entryId, .. parts.Select(p => p.EntityId), .. linkEnds]);
            var deletion = DeletedBy(changes[entryId]) ?? throw new InvalidOperationException($"Entry {entryId} is deleted, but no change deleted it");
            var partTypes = parts.ToLookup(p => p.TypeName switch
            {
                nameof(Sense) => typeof(Sense),
                nameof(ExampleSentence) => typeof(ExampleSentence),
                nameof(ComplexFormComponent) => typeof(ComplexFormComponent),
                _ => typeof(object),
            }, p => p.EntityId);
            return new PartsHistory(dataModel, await dataModel.OpenBeforeCommit(deletion), deletion, partTypes, changes);
        }

        private static async Task<HashSet<(string TypeName, Guid EntityId)>> GetReferencing(ICrdtDbContext db, Guid[] ids)
        {
            var parts = await db.Snapshots.Where(s => s.References.Any(r => ids.Contains(r)))
                .Select(s => new { s.TypeName, s.EntityId }).Distinct().ToArrayAsync();
            return [.. parts.Select(p => (p.TypeName, p.EntityId))];
        }

        private static async Task<ILookup<Guid, (Commit Commit, IChange Change)>> GetChanges(ICrdtDbContext db, HashSet<Guid> ids)
        {
            var changes = await db.Set<ChangeEntity<IChange>>().AsNoTracking().Where(c => ids.Contains(c.EntityId)).ToArrayAsync();
            var commitIds = changes.Select(c => c.CommitId).ToHashSet();
            var commits = await db.Commits.AsNoTracking().Where(c => commitIds.Contains(c.Id)).ToDictionaryAsync(c => c.Id);
            return changes.OrderBy(c => commits[c.CommitId].CompareKey).ThenBy(c => c.Index)
                .ToLookup(c => c.EntityId, c => (commits[c.CommitId], c.Change));
        }

        private static bool IsDelete(IChange change) =>
            change.GetType() is { IsGenericType: true } type && type.GetGenericTypeDefinition() == typeof(DeleteChange<>);

        /// <returns>the first delete since the object was last created; null when nobody deleted the object itself</returns>
        private static Commit? DeletedBy(IEnumerable<(Commit Commit, IChange Change)> changes)
        {
            Commit? deletion = null;
            foreach (var (commit, change) in changes)
            {
                if (IsDelete(change)) deletion ??= commit;
                else if (change.SupportsNewEntity()) deletion = null;
            }
            return deletion;
        }

        public bool WasEverDeleted(Guid id) => changes[id].Any(c => IsDelete(c.Change));

        public bool IsAfterDelete(IObjectWithId obj) => obj.DeletedAt > deletion.DateTime;

        public async Task<T?> GetBefore<T>(Guid id) where T : class => beforeDelete is null ? null : await beforeDelete.Get<T>(id);

        /// <summary>Parts that are deleted now, unless somebody deleted the part itself.</summary>
        public async Task<List<T>> GetDeleted<T>() where T : class, IObjectWithId
        {
            var deleted = new List<T>();
            foreach (var id in partIds[typeof(T)].Order())
            {
                if (DeletedBy(changes[id]) is null && await dataModel.GetLatest<T>(id) is { DeletedAt: not null } part) deleted.Add(part);
            }
            return deleted;
        }

        /// <summary>Children that <paramref name="parentIds"/> had before the delete, or got later from someone who didn't know about it.</summary>
        public async Task<List<(T Child, Guid ParentId)>> GetLostChildren<T>(ICollection<Guid> parentIds, Func<T, Guid> getParentId) where T : class, IObjectWithId
        {
            var children = new List<(T, Guid)>();
            foreach (var child in await GetDeleted<T>())
            {
                var before = await GetBefore<T>(child.Id);
                var isUnderParent = parentIds.Contains(getParentId(child));
                if (before is { DeletedAt: null } && parentIds.Contains(getParentId(before)))
                    children.Add((child, getParentId(isUnderParent ? child : before)));
                else if (isUnderParent && IsAfterDelete(child))
                    children.Add((child, getParentId(child)));
            }
            return children;
        }

        public ValueTask DisposeAsync() => beforeDelete?.DisposeAsync() ?? ValueTask.CompletedTask;
    }
}
