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
    VariantOf,
    Variant,
}

/// <param name="Entry">its own fields only, without senses and links</param>
/// <param name="DeletionSynced">this device sent the deletion to Lexbox, so FieldWorks may have it too</param>
public record DeletedEntry(Entry Entry, bool DeletionSynced);

/// <summary>
/// Brings back a deleted entry and everything that was deleted with it.
/// The state before the delete says which parts belong to it. Their content isn't touched: a deleted object
/// still receives edits from people (or FieldWorks) who didn't know about the delete, also after the restore.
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

    /// <summary>
    /// Does nothing when the entry isn't deleted. One that was merged into another, here or in FieldWorks, gets its senses and links back from there.
    /// </summary>
    /// <param name="changedEntryIds">gets the ids of all entries that look different now</param>
    public async Task<RestoredEntry> RestoreEntry(Guid entryId, ICollection<Guid>? changedEntryIds = null)
    {
        if (await api.GetEntry(entryId) is { } liveEntry) return new RestoredEntry(liveEntry, []);
        if (await dataModel.GetLatest<IObjectWithId>(entryId) is not Entry entry) throw NotFoundException.ForType<Entry>(entryId);
        Entry[] others = [];
        RestoredEntry restored;
        if (entry.MergedIntoId is null) restored = await RestoreDeletedEntry(entry);
        else
        {
            others = await api.UndoMergeEntries(entryId);
            restored = new RestoredEntry(await api.GetEntry(entryId) ?? throw NotFoundException.ForType<Entry>(entryId), []);
        }
        foreach (var id in others.Select(e => e.Id).Append(entryId).Concat(LinkedEntryIds(restored.Entry)).Distinct()) changedEntryIds?.Add(id);
        return restored;
    }

    private static IEnumerable<Guid> LinkedEntryIds(Entry entry) =>
    [
        .. entry.Components.Select(c => c.ComponentEntryId),
        .. entry.ComplexForms.Select(c => c.ComplexFormEntryId),
        .. entry.VariantOf.Select(v => v.MainEntryId),
        .. entry.Variants.Select(v => v.VariantEntryId),
    ];

    private async Task<RestoredEntry> RestoreDeletedEntry(Entry entry)
    {
        var entryId = entry.Id;

        await using var db = await dbContextFactory.CreateDbContextAsync();
        await using var history = await PartsHistory.Load(dataModel, db, entryId);
        var senses = await history.GetLostChildren<Sense>([entryId], s => s.EntryId, id => db.Entries.AnyAsync(e => e.Id == id));
        var senseIds = senses.Select(s => s.Child.Id).ToHashSet();
        var examples = await history.GetLostChildren<ExampleSentence>(senseIds, e => e.SenseId, id => db.Senses.AnyAsync(s => s.Id == id));

        var references = new References(dataModel, await api.GetWritingSystems());
        var entryBefore = await history.GetBefore<Entry>(entryId);
        var lostPublications = await references.FindMissing(LeftOutPartKind.Publication, db.Publications, entry.PublishIn, entryBefore?.PublishIn);
        var lostTypes = await references.FindMissing(LeftOutPartKind.ComplexFormType, db.ComplexFormTypes, entry.ComplexFormTypes, entryBefore?.ComplexFormTypes);
        foreach (var (sense, _, _) in senses)
        {
            // Harmony already took these out of the deleted sense
            var before = await history.GetBefore<Sense>(sense.Id);
            await references.FindMissing(LeftOutPartKind.SemanticDomain, db.SemanticDomains, sense.SemanticDomains, before?.SemanticDomains);
            await references.FindMissing(LeftOutPartKind.PartOfSpeech, db.PartsOfSpeech, [], PartOfSpeechOf(before));
        }
        var links = await GetLostLinks(dataModel, history, references, db, entryId, senses.ToDictionary(s => s.Child.Id, s => s.MovedTo ?? s.ParentId));

        await using var repo = await repoFactory.CreateRepoAsync();
        var oldHomographNumber = entry.HomographNumber;
        var homographPromotion = await HomographResolver.AssignNumber(entry, repo);
        await changeWriter.AddCommit(
        [
            Undelete.Entry(entryId, newHomographNumber: entry.HomographNumber == oldHomographNumber ? null : entry.HomographNumber),
            ..homographPromotion,
            ..lostPublications.Select(id => new RemovePublicationChange(entryId, id)),
            ..lostTypes.Select(id => new RemoveComplexFormTypeChange(entryId, id)),
            ..senses.Select(s => Undelete.Sense(s.Child.Id, s.ParentId)),
            ..examples.Select(e => Undelete.Example(e.Child.Id, e.ParentId)),
            // after everything is back: a move deletes the part again if a delete of its new parent arrives later
            ..senses.Where(s => s.MovedTo is not null).Select(s => new MoveSenseToEntryChange(s.Child.Id, s.MovedTo!.Value, s.Child.Order)),
            ..examples.Where(e => e.MovedTo is not null).Select(e => new MoveExampleSentenceToSenseChange(e.Child.Id, e.MovedTo!.Value, e.Child.Order)),
            ..links,
        ], metadata => metadata[CommitHelpers.RestoredEntryProp] = entryId.ToString());

        return new RestoredEntry(await api.GetEntry(entryId) ?? throw NotFoundException.ForType<Entry>(entryId), [.. references.LeftOut]);
    }

    private static PartOfSpeech[] PartOfSpeechOf(Sense? sense) =>
        sense?.PartOfSpeechId is { } id ? [new PartOfSpeech { Id = id }] : [];

    /// <summary>
    /// The links from and to the entry. They are added again, because that refuses a link that is a duplicate or closes a loop by now.
    /// So an edit of a variant link that was made before the restore, but arrives after it, is lost.
    /// </summary>
    private static async Task<IChange[]> GetLostLinks(DataModel dataModel,
        PartsHistory history,
        References references,
        LcmCrdtDbContext db,
        Guid entryId,
        Dictionary<Guid, Guid> restoredSenseEntryIds)
    {
        List<IChange> links = [], addedLater = [];
        foreach (var link in await history.GetDeleted<ComplexFormComponent>())
        {
            var isOwner = link.ComplexFormEntryId == entryId;
            if (!isOwner && link.ComponentEntryId != entryId) continue;
            if (await FindTarget(link, link.ComplexFormEntryId, link.ComponentEntryId, link.ComponentSenseId, isOwner ? LeftOutPartKind.Component : LeftOutPartKind.ComplexForm)
                is not { } found) continue;
            link.ComponentEntryId = found.TargetEntryId;
            found.List.Add(new AddEntryComponentChange(link));
        }
        foreach (var link in await history.GetDeleted<Variant>())
        {
            var isOwner = link.VariantEntryId == entryId;
            var isToRestoredSense = false;
            if (link.MainSenseId is { } senseId)
            {
                link.MainEntryId = (await dataModel.GetLatest<Sense>(senseId))?.EntryId ?? default;
                // also when the sense was moved to another entry meanwhile
                isToRestoredSense = restoredSenseEntryIds.ContainsKey(senseId);
            }
            if (!isOwner && !isToRestoredSense && link.MainEntryId != entryId) continue;
            if (await FindTarget(link, link.VariantEntryId, link.MainEntryId, link.MainSenseId, isOwner ? LeftOutPartKind.VariantOf : LeftOutPartKind.Variant)
                is not { } found) continue;
            link.MainEntryId = found.TargetEntryId;
            found.List.Add(new AddVariantChange(link));
        }
        // The changes drop the second of two equal links and the one that closes a loop, so the old ones go first
        return [.. links, .. addedLater];

        async Task<(Guid TargetEntryId, List<IChange> List)?> FindTarget<T>(T link, Guid ownerId, Guid targetId, Guid? targetSenseId, LeftOutPartKind kind)
            where T : class, IObjectWithId
        {
            var otherEntryId = ownerId == entryId ? targetId : ownerId;
            var hadLink = await history.GetBefore<T>(link.Id) is { DeletedAt: null };
            // If the other entry was deleted first, it took the link along; nobody removed the link itself.
            if (!hadLink && !history.IsAfterDelete(link) && !history.WasEverDeleted(otherEntryId)) return null;

            // The other end may have been merged meanwhile. The change follows that too, but it has to be known here whether the link has both ends
            (ownerId, targetId) = (await FollowMerges(ownerId), await FollowMerges(targetId));
            if (targetSenseId is not null) targetSenseId = await FollowMerges(targetSenseId.Value);

            // The linked sense may have been moved meanwhile. FieldWorks can't store a link to a sense under another entry than its own.
            if (targetSenseId is { } senseId)
            {
                targetId = restoredSenseEntryIds.TryGetValue(senseId, out var restoredTo) ? restoredTo
                    : await db.Senses.Where(s => s.Id == senseId).Select(s => s.EntryId).FirstOrDefaultAsync();
            }
            var linkedEntryIds = new[] { ownerId, targetId }.Where(id => id != entryId).ToHashSet();
            var bothEndsExist = await db.Entries.CountAsync(e => linkedEntryIds.Contains(e.Id)) == linkedEntryIds.Count;
            if (bothEndsExist) return (targetId, hadLink ? links : addedLater);
            if (hadLink) await references.LeaveOut<Entry>(kind, otherEntryId);
            return null;
        }

        async Task<Guid> FollowMerges(Guid id)
        {
            while (await dataModel.GetLatest<IObjectWithId>(id) is IMergeable { DeletedAt: not null, MergedIntoId: { } intoId }) id = intoId;
            return id;
        }
    }

    private class References(DataModel dataModel, WritingSystems writingSystems)
    {
        private readonly HashSet<Guid> _leftOutIds = [];
        public List<LeftOutPart> LeftOut { get; } = [];

        /// <returns>the ids of the items that no longer exist</returns>
        public async Task<Guid[]> FindMissing<T>(LeftOutPartKind kind, IQueryable<T> existing, IList<T> latest, IList<T>? before)
            where T : class, IObjectWithId
        {
            var ids = latest.Concat(before ?? []).Select(o => o.Id).ToHashSet();
            if (ids.Count == 0) return [];
            var missing = ids.Except(await existing.Where(o => ids.Contains(o.Id)).Select(o => o.Id).ToArrayAsync()).ToArray();
            foreach (var id in missing) await LeaveOut<T>(kind, id);
            return missing;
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
            var deletion = DeletedBy((await GetChanges(db, [entryId]))[entryId])
                ?? throw new InvalidOperationException($"Entry {entryId} is deleted, but no change deleted it");
            var beforeDelete = await dataModel.OpenBeforeCommit(deletion);
            var parts = await GetReferencing(db, beforeDelete, [entryId]);
            var senseIds = parts.Where(p => p.TypeName == nameof(Sense)).Select(p => p.EntityId).ToArray();
            if (senseIds.Length > 0) parts.UnionWith(await GetReferencing(db, beforeDelete, senseIds));

            var linkEnds = new List<Guid>();
            foreach (var part in parts.Where(p => p.TypeName is nameof(ComplexFormComponent) or nameof(Variant)))
            {
                if (await dataModel.GetLatest<IObjectWithId>(part.EntityId) is { } link)
                    linkEnds.AddRange(await dataModel.GetEntryIds(link).ToArrayAsync());
            }

            var changes = await GetChanges(db, [entryId, .. parts.Select(p => p.EntityId), .. linkEnds]);
            var partTypes = parts.ToLookup(p => p.TypeName switch
            {
                nameof(Sense) => typeof(Sense),
                nameof(ExampleSentence) => typeof(ExampleSentence),
                nameof(ComplexFormComponent) => typeof(ComplexFormComponent),
                nameof(Variant) => typeof(Variant),
                _ => typeof(object),
            }, p => p.EntityId);
            return new PartsHistory(dataModel, beforeDelete, deletion, partTypes, changes);
        }

        private static async Task<HashSet<(string TypeName, Guid EntityId)>> GetReferencing(ICrdtDbContext db, ModelAtCommit? beforeDelete, Guid[] ids)
        {
            var parts = await db.Snapshots.Where(s => s.References.Any(r => ids.Contains(r)))
                .Select(s => new { s.TypeName, s.EntityId }).Distinct().ToArrayAsync();
            HashSet<(string, Guid)> all = [.. parts.Select(p => (p.TypeName, p.EntityId))];
            if (beforeDelete is null) return all;
            // Not every past state is stored: a part that was moved away since, and that came in by the same sync as the delete, isn't found above
            foreach (var id in ids)
            {
                await foreach (var part in beforeDelete.WhereReferences(id)) all.Add((part.TypeName, part.EntityId));
            }
            return all;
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
                else if (change.Undeletes()) deletion = null;
            }
            return deletion;
        }

        public bool WasEverDeleted(Guid id) => changes[id].Any(c => IsDelete(c.Change));

        public bool IsAfterDelete(IObjectWithId obj) => obj.DeletedAt > deletion.DateTime;

        public async Task<T?> GetBefore<T>(Guid id) where T : class => beforeDelete is null ? null : await beforeDelete.Get<T>(id);

        /// <summary>Parts that are deleted now, unless somebody deleted the part itself or merged it.</summary>
        public async Task<List<T>> GetDeleted<T>() where T : class, IObjectWithId
        {
            var deleted = new List<T>();
            foreach (var id in partIds[typeof(T)].Order())
            {
                if (DeletedBy(changes[id]) is null && await dataModel.GetLatest<T>(id) is { DeletedAt: not null } part and not IMergeable { MergedIntoId: not null }) deleted.Add(part);
            }
            return deleted;
        }

        /// <summary>
        /// Children that <paramref name="parentIds"/> had before the delete, or got later from someone who didn't know about it.
        /// One that was moved to another parent meanwhile belongs there, if that parent still exists.
        /// Its <c>ParentId</c> is still the old parent, which the restore brings back.
        /// </summary>
        public async Task<List<(T Child, Guid ParentId, Guid? MovedTo)>> GetLostChildren<T>(ICollection<Guid> parentIds, Func<T, Guid> getParentId, Func<Guid, Task<bool>> parentExists)
            where T : class, IObjectWithId
        {
            var children = new List<(T, Guid, Guid?)>();
            foreach (var child in await GetDeleted<T>())
            {
                var parentId = getParentId(child);
                if (parentIds.Contains(parentId))
                {
                    if (await GetBefore<T>(child.Id) is { DeletedAt: null } || IsAfterDelete(child)) children.Add((child, parentId, null));
                }
                else if (await GetBefore<T>(child.Id) is { DeletedAt: null } before && parentIds.Contains(getParentId(before)))
                    children.Add((child, getParentId(before), await parentExists(parentId) ? parentId : null));
            }
            return children;
        }

        public ValueTask DisposeAsync() => beforeDelete?.DisposeAsync() ?? ValueTask.CompletedTask;
    }
}
