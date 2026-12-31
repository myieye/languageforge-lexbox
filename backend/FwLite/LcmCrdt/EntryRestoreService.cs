using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Serialization;
using LcmCrdt.Changes;
using LcmCrdt.Changes.Entries;
using LcmCrdt.Changes.Merging;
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
    CustomField,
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
        if (entry.Merged is null) restored = await RestoreDeletedEntry(entry);
        else
        {
            others = await api.UndoMergeEntries(entryId);
            restored = new RestoredEntry(await api.GetEntry(entryId) ?? throw NotFoundException.ForType<Entry>(entryId), []);
        }
        if (changedEntryIds is null) return restored;
        var renumbered = await api.GetEntriesChangedWith(entryId);
        foreach (var id in others.Select(e => e.Id).Append(entryId).Concat(LinkedEntryIds(restored.Entry)).Concat(renumbered).Distinct()) changedEntryIds.Add(id);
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

        await changeWriter.AddCommit(
        [
            // Its homograph number follows, see HomographReactions
            Undelete.Entry(entryId),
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

    /// <summary>
    /// Brings back what others added to a restored entry, or moved into it, when it and the restore met only in a sync:
    /// the restore couldn't name it, so it stayed deleted. Call it after a sync, and sync again when it returns any entries.
    /// Only the author of the restore or of such a part does it, so that not every device writes the same commit.
    /// </summary>
    /// <param name="syncedCommits">what the sync sent and received. In a project on Lexbox, commits without a sync date are looked at too:
    /// a sync may have been interrupted before this could run</param>
    /// <returns>the entries that got something back</returns>
    public async Task<Guid[]> RestoreLateParts(IReadOnlyCollection<Commit>? syncedCommits = null)
    {
        if (changeWriter.ProjectData.IsReadonly) return [];
        await using var db = await dbContextFactory.CreateDbContextAsync();
        var restoredIds = await GetRestoredEntryIds(db);
        var clientId = changeWriter.ProjectData.ClientId;
        if (restoredIds.Count == 0 || !await db.Set<Commit>().AnyAsync(c => c.ClientId == clientId)) return [];
        if (syncedCommits is null || changeWriter.ProjectData.OriginDomain is not null)
        {
            var unsyncedIds = db.Database.SqlQuery<Guid>($"SELECT Id AS Value FROM Commits WHERE json_extract(Metadata, '$.ExtraMetadata.SyncDate') IS NULL");
            var unsynced = await db.Set<Commit>().AsNoTracking().Include(c => c.ChangeEntities).Where(c => unsyncedIds.Contains(c.Id)).ToArrayAsync();
            syncedCommits = [.. (syncedCommits ?? []).UnionBy(unsynced, c => c.Id)];
        }

        var entryIds = syncedCommits.Select(c => c.RestoredEntryId()).OfType<Guid>().ToHashSet();
        var additions = syncedCommits.SelectMany(c => c.ChangeEntities, (_, c) => c.Change)
            .Where(c => c is CreateSenseChange or MoveSenseToEntryChange or CreateExampleSentenceChange or MoveExampleSentenceToSenseChange or AddEntryComponentChange or AddVariantChange)
            .ToArray();
        var addedIds = additions.Select(c => c.EntityId).Distinct().ToArray();
        // As one parameter: SQLite allows no more than 32,766, and a sync can bring a whole dictionary
        var existingIds = await db.Senses.Where(s => EF.Parameter(addedIds).Contains(s.Id)).Select(s => s.Id)
            .Concat(db.ExampleSentences.Where(e => EF.Parameter(addedIds).Contains(e.Id)).Select(e => e.Id))
            .Concat(db.ComplexFormComponents.Where(c => EF.Parameter(addedIds).Contains(c.Id)).Select(c => c.Id))
            .Concat(db.Variants.Where(v => EF.Parameter(addedIds).Contains(v.Id)).Select(v => v.Id))
            .ToHashSetAsync();
        foreach (var change in additions.Where(c => !existingIds.Contains(c.EntityId)))
        {
            entryIds.UnionWith(await GetNewParentEntryIds(change).Where(restoredIds.Contains).ToArrayAsync());
        }

        if (entryIds.Count > 0) entryIds.IntersectWith(await GetEntryIdsWithLostParts(db));
        var changed = new List<Guid>();
        foreach (var entryId in entryIds.Order())
        {
            if (await db.Entries.AnyAsync(e => e.Id == entryId) && await RestoreLateParts(db, entryId)) changed.Add(entryId);
        }
        return [.. changed];
    }

    /// <summary>
    /// The same whoever restored the entries or changed the parts, and whenever they arrived. For the sync with FieldWorks, which would delete the parts there
    /// before a device of their authors does this. If one does it as well, the result is the same.
    /// </summary>
    public async Task<Guid[]> RestoreEverybodysLateParts()
    {
        await using var db = await dbContextFactory.CreateDbContextAsync();
        var entryIds = await GetRestoredEntryIds(db);
        if (entryIds.Count > 0) entryIds.IntersectWith(await GetEntryIdsWithLostParts(db));
        var changed = new List<Guid>();
        foreach (var entryId in entryIds.Order())
        {
            if (await db.Entries.AnyAsync(e => e.Id == entryId) && await RestoreLateParts(db, entryId, ofEverybody: true)) changed.Add(entryId);
        }
        return [.. changed];
    }

    private async Task<bool> RestoreLateParts(LcmCrdtDbContext db, Guid entryId, bool ofEverybody = false)
    {
        await using var history = await PartsHistory.Load(dataModel, db, entryId);
        var clientId = changeWriter.ProjectData.ClientId;

        var senses = new List<Sense>();
        foreach (var sense in await history.GetDeleted<Sense>())
        {
            if (await db.Entries.AnyAsync(e => e.Id == sense.EntryId)) senses.Add(sense);
        }
        var examples = new List<ExampleSentence>();
        foreach (var example in await history.GetDeleted<ExampleSentence>())
        {
            if (senses.Any(s => s.Id == example.SenseId) || await db.Senses.AnyAsync(s => s.Id == example.SenseId)) examples.Add(example);
        }
        var links = new List<IChange>();
        var references = new References(dataModel, new WritingSystems());
        foreach (var link in await GetLostLinks(dataModel, history, references, db, entryId, senses.ToDictionary(s => s.Id, s => s.EntryId)))
        {
            // One that a restore already added again was dropped for another reason: a loop, or the same link twice
            if (!history.WasRestored(link.EntityId) && !await Exists(link)) links.Add(link);
        }

        Guid[] partIds = [.. senses.Select(s => s.Id), .. examples.Select(e => e.Id), .. links.Select(l => l.EntityId)];
        if (partIds.Length == 0 || !(ofEverybody || history.IsRestoredBy(clientId) || partIds.Any(id => history.IsChangedBy(id, clientId)))) return false;
        await changeWriter.AddCommit(
        [
            ..senses.Select(s => Undelete.Sense(s.Id, s.EntryId)),
            ..examples.Select(e => Undelete.Example(e.Id, e.SenseId)),
            // a move deletes the part again if a second delete of the entry arrives later
            ..senses.Select(s => new MoveSenseToEntryChange(s.Id, s.EntryId, s.Order)),
            ..examples.Select(e => new MoveExampleSentenceToSenseChange(e.Id, e.SenseId, e.Order)),
            ..links,
        ], metadata => metadata[CommitHelpers.RestoredEntryProp] = entryId.ToString());
        return true;

        Task<bool> Exists(IChange link) => link switch
        {
            AddEntryComponentChange c => db.ComplexFormComponents.AnyAsync(l => l.ComplexFormEntryId == c.ComplexFormEntryId
                && l.ComponentEntryId == c.ComponentEntryId && l.ComponentSenseId == c.ComponentSenseId),
            AddVariantChange v => db.Variants.AnyAsync(l => l.VariantEntryId == v.VariantEntryId
                && l.MainEntryId == v.MainEntryId && l.MainSenseId == v.MainSenseId),
            _ => Task.FromResult(false),
        };
    }

    /// <summary>
    /// The entries that ever had one of the parts that are deleted now although nobody deleted the part itself, and that could come back.
    /// Usually none of them was restored, and it takes a second to look into a single entry of a large project.
    /// </summary>
    internal static async Task<HashSet<Guid>> GetEntryIdsWithLostParts(LcmCrdtDbContext db)
    {
        // The latest state of every object is stored, and only those that exist have a row in the other tables
        var deletedIds = await db.Set<ObjectSnapshot>()
            .Where(s => s.EntityIsDeleted && (s.TypeName == nameof(Sense) || s.TypeName == nameof(ExampleSentence) || s.TypeName == nameof(ComplexFormComponent) || s.TypeName == nameof(Variant)))
            .Select(s => s.EntityId)
            .Except(db.Senses.Select(s => s.Id)).Except(db.ExampleSentences.Select(e => e.Id)).Except(db.ComplexFormComponents.Select(c => c.Id)).Except(db.Variants.Select(v => v.Id))
            .ToHashSetAsync();
        var deletedChanges = await PartsHistory.GetChanges(db, deletedIds);
        var lostIds = deletedChanges.Where(part => PartsHistory.DeletedBy(part) is null).Select(part => part.Key).ToHashSet();
        await RemoveThoseThatStayDeleted(db, lostIds, deletedIds, deletedChanges);
        var parentIds = await GetParentIds(lostIds);
        parentIds.UnionWith(await GetParentIds(parentIds)); // the entries of the senses
        return parentIds;

        // A state that a sync skipped is only named by the changes, and a parent that a merge gave it only by the states. Other ids do no harm
        async Task<HashSet<Guid>> GetParentIds(HashSet<Guid> ids)
        {
            var partIds = ids.ToArray();
            var references = await db.Set<ObjectSnapshot>().AsNoTracking().Where(s => EF.Parameter(partIds).Contains(s.EntityId)).Select(s => s.References).ToArrayAsync();
            var changes = (await PartsHistory.GetChanges(db, ids)).SelectMany(part => part).SelectMany(c => ParentIdsOf(c.Change));
            return [.. references.SelectMany(r => r), .. changes];
        }
    }

    /// <summary>
    /// What is in a sense or an entry that is still deleted can't come back. Only a link can, if that was merged: it follows a merge. Some links can't either.
    /// Otherwise every sync would look again into each restored entry in which somebody later deleted a sense with examples, or that has a link which two people added.
    /// </summary>
    private static async Task RemoveThoseThatStayDeleted(LcmCrdtDbContext db, HashSet<Guid> lostIds, HashSet<Guid> deletedIds, ILookup<Guid, (Commit Commit, IChange Change)> changes)
    {
        var entryIds = await db.Set<ObjectSnapshot>().Where(s => s.EntityIsDeleted && s.TypeName == nameof(Entry)).Select(s => s.EntityId)
            .Except(db.Entries.Select(e => e.Id)).ToHashSetAsync();
        HashSet<Guid> goneIds = [.. entryIds, .. deletedIds.Except(lostIds)];
        var mergedInto = await GetMerges(db, [.. entryIds, .. deletedIds]);
        lostIds.ExceptWith(mergedInto.Keys);
        goneIds.UnionWith(mergedInto.Keys);
        var ids = lostIds.ToArray();
        var parents = (await db.Set<ObjectSnapshot>().AsNoTracking()
            .Where(s => s.EntityIsDeleted && s.TypeName != nameof(ComplexFormComponent) && s.TypeName != nameof(Variant) && EF.Parameter(ids).Contains(s.EntityId))
            .Select(s => new { s.EntityId, s.References, s.CommitId, s.Commit.HybridDateTime.DateTime, s.Commit.HybridDateTime.Counter }).ToArrayAsync())
            .GroupBy(s => s.EntityId).ToDictionary(s => s.Key, s => s.MaxBy(state => (state.DateTime, state.Counter, state.CommitId))!.References);
        Guid[] removed;
        do
        {
            removed = [.. lostIds.Where(id => parents.TryGetValue(id, out var parentIds) && parentIds.Any(goneIds.Contains))];
            lostIds.ExceptWith(removed);
            goneIds.UnionWith(removed);
        } while (removed.Length > 0);

        if (lostIds.All(parents.ContainsKey)) return;
        var linkStates = await db.Set<ObjectSnapshot>().AsNoTracking().Include(s => s.Commit)
            .Where(s => s.EntityIsDeleted && (s.TypeName == nameof(ComplexFormComponent) || s.TypeName == nameof(Variant))).ToArrayAsync();
        var links = linkStates.Where(s => deletedIds.Contains(s.EntityId)).GroupBy(s => s.EntityId)
            .Select(states => (IObjectWithId)states.MaxBy(s => s.Commit.CompareKey)!.Entity.DbObject).ToArray();
        // A link to a sense follows it to another entry, and doesn't need the one that it names
        var candidates = links.Where(l => lostIds.Contains(l.Id) && !goneIds.Contains(FollowMerges(PartsHistory.EndsOf(l).Owner)) && !goneIds.Contains(FollowMerges(PartsHistory.EndsOf(l).Target))
            && !PartsHistory.WasRestored(changes[l.Id])).ToArray();
        lostIds.ExceptWith(links.Select(l => l.Id).Except(candidates.Select(l => l.Id)));
        if (candidates.Length == 0) return;

        // Everything that one of its ends ever was in or was merged into: a merge gives a sense or a link another entry without a change that names it
        var ends = candidates.ToDictionary(l => l.Id, l => (HashSet<Guid>)[.. l.GetReferences(), .. changes[l.Id].SelectMany(c => ParentIdsOf(c.Change))]);
        var above = new Dictionary<Guid, Guid[]>();
        for (Guid[] next = [.. ends.Values.SelectMany(id => id).Distinct()]; next.Length > 0; next = [.. above.Values.SelectMany(id => id).Distinct().Except(above.Keys)])
        {
            var states = (await db.Set<ObjectSnapshot>().AsNoTracking().Where(s => s.TypeName == nameof(Sense) && EF.Parameter(next).Contains(s.EntityId))
                .Select(s => new { s.EntityId, s.References }).ToArrayAsync()).ToLookup(s => s.EntityId, s => s.References);
            var nextChanges = await PartsHistory.GetChanges(db, [.. next]);
            foreach (var id in next)
            {
                above[id] = [.. states[id].SelectMany(r => r), .. nextChanges[id].SelectMany(c => ParentIdsOf(c.Change)), .. mergedInto.TryGetValue(id, out var intoId) ? [intoId] : Array.Empty<Guid>()];
            }
        }
        foreach (var own in ends.Values)
        {
            for (Guid[] next = [.. own]; next.Length > 0;) next = [.. next.SelectMany(id => above[id]).Where(own.Add)];
        }
        var endChanges = await PartsHistory.GetChanges(db, [.. above.Keys]);
        var ownerIds = candidates.Select(l => PartsHistory.EndsOf(l).Owner).ToArray();
        HashSet<(Type, (Guid, Guid))> existing =
        [
            .. (await db.ComplexFormComponents.Where(l => EF.Parameter(ownerIds).Contains(l.ComplexFormEntryId)).AsNoTracking().ToArrayAsync()).Select(l => (l.GetType(), PartsHistory.EndsOf(l))),
            .. (await db.Variants.Where(l => EF.Parameter(ownerIds).Contains(l.VariantEntryId)).AsNoTracking().ToArrayAsync()).Select(l => (l.GetType(), PartsHistory.EndsOf(l))),
        ];
        var removedLinks = links.Where(l => changes[l.Id].Any(c => PartsHistory.IsDelete(c.Change))).ToLookup(l => (l.GetType(), PartsHistory.EndsOf(l)));
        lostIds.ExceptWith(candidates.Where(link =>
            existing.Contains((link.GetType(), PartsHistory.EndsOf(link)))
            // It was the second of two equal links, or closed a loop: none of its ends had been deleted by then
            || changes[link.Id].Last(c => c.Change is AddEntryComponentChange or AddVariantChange).Commit.DateTime == link.DeletedAt
                && !ends[link.Id].SelectMany(id => endChanges[id]).Any(c => PartsHistory.IsDelete(c.Change) && c.Commit.DateTime <= link.DeletedAt)
            || removedLinks[(link.GetType(), PartsHistory.EndsOf(link))].Any(l => PartsHistory.WasRemovedSince(changes[l.Id], changes[link.Id]))).Select(l => l.Id));

        Guid FollowMerges(Guid id)
        {
            while (mergedInto.TryGetValue(id, out var intoId)) id = intoId;
            return id;
        }
    }

    /// <summary>What each of these went into, if it is merged now. No change says so for a sense that was combined when its entry was merged.</summary>
    private static async Task<Dictionary<Guid, Guid>> GetMerges(LcmCrdtDbContext db, HashSet<Guid> ids)
    {
        var everMerged = await db.Database.SqlQuery<Guid>($"SELECT DISTINCT EntityId AS Value FROM Snapshots WHERE EntityIsDeleted AND json_extract(Entity, '$.Obj.Merged.IntoId') IS NOT NULL").ToArrayAsync();
        Guid[] mergedIds = [.. everMerged.Where(ids.Contains)];
        var states = await db.Set<ObjectSnapshot>().AsNoTracking().Include(s => s.Commit).Where(s => EF.Parameter(mergedIds).Contains(s.EntityId)).ToArrayAsync();
        return states.GroupBy(s => s.EntityId).Select(s => (s.Key, State: s.MaxBy(state => state.Commit.CompareKey)!.Entity.DbObject))
            .Where(s => s.State is IMergeable { DeletedAt: not null, Merged: not null }).ToDictionary(s => s.Key, s => ((IMergeable)s.State).Merged!.IntoId);
    }

    private static Guid[] ParentIdsOf(IChange change) => change switch
    {
        CreateSenseChange create => [create.EntryId],
        MoveSenseToEntryChange move => [move.EntryId],
        CreateExampleSentenceChange create => [create.SenseId],
        MoveExampleSentenceToSenseChange move => [move.SenseId],
        AddEntryComponentChange add => [add.ComplexFormEntryId, add.ComponentEntryId, add.ComponentSenseId ?? add.ComponentEntryId],
        AddVariantChange add => [add.VariantEntryId, add.MainEntryId, add.MainSenseId ?? add.MainEntryId],
        MergeChange<Entry> merge => [merge.IntoId],
        MergeChange<Sense> merge => [merge.IntoId],
        _ => [],
    };

    private static async Task<HashSet<Guid>> GetRestoredEntryIds(LcmCrdtDbContext db)
    {
        Debug.Assert(CommitHelpers.RestoredEntryProp == "RestoredEntry");
        var ids = await db.Database.SqlQuery<string>(
            $"SELECT DISTINCT json_extract(Metadata, '$.ExtraMetadata.RestoredEntry') AS Value FROM Commits WHERE instr(Metadata, 'RestoredEntry') > 0 AND json_extract(Metadata, '$.ExtraMetadata.RestoredEntry') IS NOT NULL").ToArrayAsync();
        return [.. ids.Select(Guid.Parse)];
    }

    /// <summary>The entries that a change adds something to.</summary>
    private async IAsyncEnumerable<Guid> GetNewParentEntryIds(IChange change)
    {
        switch (change)
        {
            case CreateSenseChange create: yield return create.EntryId; break;
            case MoveSenseToEntryChange move: yield return move.EntryId; break;
            case CreateExampleSentenceChange create: if (await EntryOf(create.SenseId) is { } id) yield return id; break;
            case MoveExampleSentenceToSenseChange move: if (await EntryOf(move.SenseId) is { } id2) yield return id2; break;
            case AddEntryComponentChange add:
                yield return add.ComplexFormEntryId;
                yield return add.ComponentEntryId;
                break;
            case AddVariantChange add:
                yield return add.VariantEntryId;
                yield return add.MainEntryId;
                break;
        }

        async Task<Guid?> EntryOf(Guid senseId) => (await dataModel.GetLatest<Sense>(senseId))?.EntryId;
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
            var isToRestoredSense = link.ComponentSenseId is { } senseId && restoredSenseEntryIds.ContainsKey(senseId);
            // A link that is deleted doesn't follow its sense, so it can still name the entry that the sense was in before
            var formerEntryId = link.ComponentEntryId;
            link.ComponentEntryId = await EntryOf(link.ComponentSenseId) ?? formerEntryId;
            if (!isOwner && !isToRestoredSense && link.ComponentEntryId != entryId && formerEntryId != entryId) continue;
            if (await FindTarget(link, link.ComplexFormEntryId, link.ComponentEntryId, formerEntryId, link.ComponentSenseId, isOwner ? LeftOutPartKind.Component : LeftOutPartKind.ComplexForm)
                is not { } found) continue;
            link.ComponentEntryId = found.TargetEntryId;
            found.List.Add(new AddEntryComponentChange(link));
        }
        foreach (var link in await history.GetDeleted<Variant>())
        {
            var isOwner = link.VariantEntryId == entryId;
            // also when the sense was moved to another entry meanwhile
            var isToRestoredSense = link.MainSenseId is { } senseId && restoredSenseEntryIds.ContainsKey(senseId);
            var formerEntryId = link.MainEntryId;
            link.MainEntryId = await EntryOf(link.MainSenseId) ?? formerEntryId;
            if (!isOwner && !isToRestoredSense && link.MainEntryId != entryId && formerEntryId != entryId) continue;
            if (await FindTarget(link, link.VariantEntryId, link.MainEntryId, formerEntryId, link.MainSenseId, isOwner ? LeftOutPartKind.VariantOf : LeftOutPartKind.Variant)
                is not { } found) continue;
            link.MainEntryId = found.TargetEntryId;
            found.List.Add(new AddVariantChange(link));
        }
        // The changes drop the second of two equal links and the one that closes a loop, so the old ones go first
        return [.. links, .. addedLater];

        async Task<Guid?> EntryOf(Guid? senseId) => senseId is null ? null : (await dataModel.GetLatest<Sense>(senseId.Value))?.EntryId;

        async Task<(Guid TargetEntryId, List<IChange> List)?> FindTarget<T>(T link, Guid ownerId, Guid targetId, Guid formerTargetId, Guid? targetSenseId, LeftOutPartKind kind)
            where T : class, IObjectWithId
        {
            Guid[] otherEntryIds = ownerId == entryId ? [targetId, formerTargetId] : [ownerId];
            var hadLink = await history.GetBefore<T>(link.Id) is { DeletedAt: null };
            // If the other entry was deleted first, it took the link along; nobody removed the link itself.
            if (!hadLink && !history.IsAfterDelete(link) && !history.WentWithAnEarlierDelete(link) && !otherEntryIds.Any(history.WasEverDeleted)) return null;
            if (await history.WasSameLinkRemovedSince(link)) return null;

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
            if (hadLink) await references.LeaveOut<Entry>(kind, otherEntryIds[0]);
            return null;
        }

        async Task<Guid> FollowMerges(Guid id)
        {
            while (await dataModel.GetLatest<IObjectWithId>(id) is IMergeable { DeletedAt: not null, Merged: { } merged }) id = merged.IntoId;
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
    private class PartsHistory(DataModel dataModel, Guid entryId, ModelAtCommit? beforeDelete, Commit deletion, Commit? restore,
        ILookup<Type, Guid> partIds, ILookup<Guid, (Commit Commit, IChange Change)> changes) : IAsyncDisposable
    {
        public static async Task<PartsHistory> Load(DataModel dataModel, LcmCrdtDbContext db, Guid entryId)
        {
            var (deletion, restore) = LastDelete((await GetChanges(db, [entryId]))[entryId]);
            if (deletion is null) throw new InvalidOperationException($"No change deleted entry {entryId}");
            var beforeDelete = await dataModel.OpenBeforeCommit(deletion);
            var parts = await GetParts(dataModel, db, beforeDelete, [entryId]);
            var senseIds = parts.Where(p => p.TypeName == nameof(Sense)).Select(p => p.EntityId).ToArray();
            if (senseIds.Length > 0) parts.UnionWith(await GetParts(dataModel, db, beforeDelete, senseIds));

            var linkEnds = new List<Guid>();
            foreach (var part in parts.Where(p => p.TypeName is nameof(ComplexFormComponent) or nameof(Variant)))
            {
                if (await dataModel.GetLatest<IObjectWithId>(part.EntityId) is not { } link) continue;
                linkEnds.AddRange(await dataModel.GetEntryIds(link).ToArrayAsync());
                // A deleted link still names the entry that its sense was in before a move
                var linkedSenseId = link is ComplexFormComponent component ? component.ComponentSenseId : (link as Variant)?.MainSenseId;
                if (linkedSenseId is not null && await dataModel.GetLatest<Sense>(linkedSenseId.Value) is { } linkedSense) linkEnds.Add(linkedSense.EntryId);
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
            return new PartsHistory(dataModel, entryId, beforeDelete, deletion, restore, partTypes, changes);
        }

        private static async Task<HashSet<(string TypeName, Guid EntityId)>> GetParts(DataModel dataModel, LcmCrdtDbContext db, ModelAtCommit? beforeDelete, Guid[] ids)
        {
            var parts = await GetReferencing(db, beforeDelete, ids);
            // No stored state shows a part that was moved in and away again within one sync, but its changes name the parent
            var json = JsonSerializer.Serialize(ids);
            var named = await db.Database.SqlQuery<Guid>(
                $"SELECT DISTINCT EntityId AS Value FROM ChangeEntities WHERE EXISTS (SELECT 1 FROM json_each({json}) WHERE instr(ChangeEntities.Change, json_each.value) > 0)").ToArrayAsync();
            foreach (var id in named.Except(parts.Select(p => p.EntityId)).Except(ids).ToArray())
            {
                if (await dataModel.GetLatest<IObjectWithId>(id) is { } part) parts.Add((part.GetType().Name, id));
            }
            return parts;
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

        public static async Task<ILookup<Guid, (Commit Commit, IChange Change)>> GetChanges(ICrdtDbContext db, HashSet<Guid> ids)
        {
            var entityIds = ids.ToArray();
            var changes = await db.Set<ChangeEntity<IChange>>().AsNoTracking().Where(c => EF.Parameter(entityIds).Contains(c.EntityId)).ToArrayAsync();
            var commitIds = changes.Select(c => c.CommitId).Distinct().ToArray();
            var commits = await db.Commits.AsNoTracking().Where(c => EF.Parameter(commitIds).Contains(c.Id)).ToDictionaryAsync(c => c.Id);
            return changes.OrderBy(c => commits[c.CommitId].CompareKey).ThenBy(c => c.Index)
                .ToLookup(c => c.EntityId, c => (commits[c.CommitId], c.Change));
        }

        public static bool IsDelete(IChange change) =>
            change.GetType() is { IsGenericType: true } type && type.GetGenericTypeDefinition() is var definition
            && (definition == typeof(DeleteChange<>) || definition == typeof(DeleteWithMergedChange<>));

        /// <returns>the first delete since the object was last created; null when nobody deleted the object itself</returns>
        public static Commit? DeletedBy(IEnumerable<(Commit Commit, IChange Change)> changes) =>
            LastDelete(changes) is (var deletion, null) ? deletion : null;

        /// <returns>the first delete since the object last existed, and the change that brought it back since</returns>
        private static (Commit? Deletion, Commit? Restore) LastDelete(IEnumerable<(Commit Commit, IChange Change)> changes)
        {
            Commit? deletion = null, restore = null;
            foreach (var (commit, change) in changes)
            {
                if (IsDelete(change))
                {
                    if (deletion is null || restore is not null) (deletion, restore) = (commit, null);
                }
                else if (deletion is not null && change.Undeletes()) restore = commit;
            }
            return (deletion, restore);
        }

        public bool IsRestoredBy(Guid clientId) => restore?.ClientId == clientId;

        public bool IsChangedBy(Guid id, Guid clientId) => changes[id].Any(c => c.Commit.ClientId == clientId);

        public bool WasRestored(Guid id) => WasRestored(changes[id]);

        public static bool WasRestored(IEnumerable<(Commit Commit, IChange Change)> changes) => changes.Any(c => c.Commit.IsRestore() && c.Change.Undeletes());

        public bool WasEverDeleted(Guid id) => changes[id].Any(c => IsDelete(c.Change));

        /// <summary>Two people may have added the same link. Only one of them is shown, so whoever removes that one means both.</summary>
        public async Task<bool> WasSameLinkRemovedSince<T>(T link) where T : class, IObjectWithId
        {
            foreach (var id in partIds[typeof(T)])
            {
                if (WasRemovedSince(changes[id], changes[link.Id]) && await dataModel.GetLatest<T>(id) is { } removed && EndsOf(removed) == EndsOf(link)) return true;
            }
            return false;
        }

        public static bool WasRemovedSince(IEnumerable<(Commit Commit, IChange Change)> sameLink, IEnumerable<(Commit Commit, IChange Change)> link) =>
            sameLink.LastOrDefault(c => IsDelete(c.Change)).Commit is { } removal
            && removal.CompareKey.CompareTo(link.Last(c => c.Change is AddEntryComponentChange or AddVariantChange).Commit.CompareKey) > 0;

        public static (Guid Owner, Guid Target) EndsOf(IObjectWithId link) => link switch
        {
            ComplexFormComponent c => (c.ComplexFormEntryId, c.ComponentSenseId ?? c.ComponentEntryId),
            Variant v => (v.VariantEntryId, v.MainSenseId ?? v.MainEntryId),
            _ => throw new ArgumentException($"{link.GetType().Name} isn't a link"),
        };

        public bool IsAfterDelete(IObjectWithId obj) => obj.DeletedAt > deletion.DateTime;

        /// <summary>It went with the entry, or arrived while the entry was gone, and whoever restored the entry then didn't know it.</summary>
        public bool WentWithAnEarlierDelete(IObjectWithId obj)
        {
            DateTimeOffset? deletedAt = null;
            foreach (var (commit, change) in changes[entryId])
            {
                if (IsDelete(change)) deletedAt ??= commit.DateTime;
                else if (deletedAt is not null && change.Undeletes())
                {
                    if (obj.DeletedAt >= deletedAt && obj.DeletedAt < commit.DateTime) return true;
                    deletedAt = null;
                }
            }
            return false;
        }

        public async Task<T?> GetBefore<T>(Guid id) where T : class => beforeDelete is null ? null : await beforeDelete.Get<T>(id);

        /// <summary>Parts that are deleted now, unless somebody deleted the part itself or merged it.</summary>
        public async Task<List<T>> GetDeleted<T>() where T : class, IObjectWithId
        {
            var deleted = new List<T>();
            foreach (var id in partIds[typeof(T)].Order())
            {
                if (DeletedBy(changes[id]) is null && await dataModel.GetLatest<T>(id) is { DeletedAt: not null } part and not IMergeable { Merged: not null }) deleted.Add(part);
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
