using System.Diagnostics;
using System.Text.Json;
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
/// <param name="DeletionSynced">this device sent the deletion to Lexbox, so FieldWorks may have it too</param>
public record DeletedEntry(Entry Entry, bool DeletionSynced);

/// <summary>What was deleted from an entry that still exists, the last one first.</summary>
/// <param name="Senses">without their examples, which come back with them</param>
/// <param name="ExampleSentences">those of senses that still exist</param>
public record DeletedParts(Sense[] Senses, ExampleSentence[] ExampleSentences);

/// <summary>
/// Brings back a deleted entry, sense or example sentence and everything that was deleted with it.
/// The state before the delete says which parts belong to an entry or a sense. Their content isn't touched: a deleted object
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

    /// <summary>Does nothing when the entry isn't deleted.</summary>
    public async Task<RestoredEntry> RestoreEntry(Guid entryId)
    {
        if (await api.GetEntry(entryId) is { } liveEntry) return new RestoredEntry(liveEntry, []);
        if (await dataModel.GetLatest<IObjectWithId>(entryId) is not Entry entry) throw NotFoundException.ForType<Entry>(entryId);

        await using var db = await dbContextFactory.CreateDbContextAsync();
        await using var history = await PartsHistory.Load(dataModel, db, entryId);
        var senses = await history.GetLostChildren<Sense>([entryId], s => s.EntryId, id => db.Entries.AnyAsync(e => e.Id == id));
        var senseIds = senses.Select(s => s.Child.Id).ToHashSet();
        var examples = await history.GetLostChildren<ExampleSentence>(senseIds, e => e.SenseId, id => db.Senses.AnyAsync(s => s.Id == id));

        var references = new References(dataModel, await api.GetWritingSystems());
        var entryBefore = await history.GetBefore<Entry>(entryId);
        var lostPublications = await references.FindMissing(LeftOutPartKind.Publication, db.Publications, entry.PublishIn, entryBefore?.PublishIn);
        var lostTypes = await references.FindMissing(LeftOutPartKind.ComplexFormType, db.ComplexFormTypes, entry.ComplexFormTypes, entryBefore?.ComplexFormTypes);
        foreach (var (sense, _, _) in senses) await FindMissingReferences(sense, history, references, db);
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
            ..links.Select(l => new AddEntryComponentChange(l)),
        ], metadata => metadata[CommitHelpers.RestoredEntryProp] = entryId.ToString());

        return new RestoredEntry(await api.GetEntry(entryId) ?? throw NotFoundException.ForType<Entry>(entryId), [.. references.LeftOut]);
    }

    /// <summary>
    /// Restores a sense or an example sentence that was deleted from an entry. Does nothing when it isn't deleted.
    /// It comes back at its old place, or where somebody moved it meanwhile. When what it belongs to was deleted too, that is restored first.
    /// </summary>
    /// <returns>the entry that it is in now</returns>
    public async Task<RestoredEntry> RestorePart(Guid partId)
    {
        await using var db = await dbContextFactory.CreateDbContextAsync();
        switch (await dataModel.GetLatest<IObjectWithId>(partId))
        {
            case Sense { DeletedAt: null } sense: return await Restored(sense.EntryId, []);
            case ExampleSentence { DeletedAt: null } example: return await Restored((await dataModel.GetLatest<Sense>(example.SenseId))!.EntryId, []);
            case Sense sense:
            {
                await using var history = await PartsHistory.Load(dataModel, db, partId);
                var before = await history.GetBefore<Sense>(partId);
                if (await FindExisting(db.Entries, sense.EntryId, before?.EntryId) is not { } entryId)
                    return await RestoreAfter(await RestoreEntry(sense.EntryId), partId);
                return await RestoreSense(db, history, sense, entryId);
            }
            case ExampleSentence example:
            {
                await using var history = await PartsHistory.Load(dataModel, db, partId);
                var before = await history.GetBefore<ExampleSentence>(partId);
                if (await FindExisting(db.Senses, example.SenseId, before?.SenseId) is not { } senseId)
                    return await RestoreAfter(await RestorePart(example.SenseId), partId);
                await changeWriter.AddCommit(
                [
                    Undelete.Example(partId, senseId),
                    // deletes it again if a delete of its sense arrives later
                    new MoveExampleSentenceToSenseChange(partId, senseId, await OldPlace(db.ExampleSentences.Where(e => e.SenseId == senseId), example.Order)),
                ], metadata => metadata[CommitHelpers.RestoredEntryProp] = partId.ToString());
                return await Restored((await dataModel.GetLatest<Sense>(senseId))!.EntryId, []);
            }
            default: throw NotFoundException.ForType<Sense>(partId);
        }
    }

    private async Task<RestoredEntry> RestoreSense(LcmCrdtDbContext db, PartsHistory history, Sense sense, Guid entryId)
    {
        var examples = await history.GetLostChildren<ExampleSentence>([sense.Id], e => e.SenseId, id => db.Senses.AnyAsync(s => s.Id == id));
        var references = new References(dataModel, await api.GetWritingSystems());
        await FindMissingReferences(sense, history, references, db);
        var links = await GetLostLinks(dataModel, history, references, db, entryId, new() { [sense.Id] = entryId });
        await changeWriter.AddCommit(
        [
            Undelete.Sense(sense.Id, entryId),
            ..examples.Select(e => Undelete.Example(e.Child.Id, e.ParentId)),
            // deletes it again, with its examples, if a delete of its entry arrives later
            new MoveSenseToEntryChange(sense.Id, entryId, await OldPlace(db.Senses.Where(s => s.EntryId == entryId), sense.Order)),
            ..examples.Where(e => e.MovedTo is not null).Select(e => new MoveExampleSentenceToSenseChange(e.Child.Id, e.MovedTo!.Value, e.Child.Order)),
            ..links.Select(l => new AddEntryComponentChange(l)),
        ], metadata => metadata[CommitHelpers.RestoredEntryProp] = sense.Id.ToString());
        return await Restored(entryId, references.LeftOut);
    }

    private async Task<RestoredEntry> RestoreAfter(RestoredEntry parent, Guid partId)
    {
        var restored = await RestorePart(partId);
        return restored with { LeftOut = [.. parent.LeftOut, .. restored.LeftOut] };
    }

    private async Task<RestoredEntry> Restored(Guid entryId, IEnumerable<LeftOutPart> leftOut) =>
        new(await api.GetEntry(entryId) ?? throw NotFoundException.ForType<Entry>(entryId), [.. leftOut]);

    /// <summary>One that was added last meanwhile has the order that the deleted one had. That one goes after it, or their ids would decide.</summary>
    private static async Task<double> OldPlace<T>(IQueryable<T> siblings, double order) where T : class, IOrderableNoId
    {
        var taken = await siblings.Select(s => s.Order).ToArrayAsync();
        return taken.Contains(order) ? (taken.Where(o => o < order).DefaultIfEmpty(order - 1).Max() + order) / 2 : order;
    }

    private static async Task<Guid?> FindExisting<T>(IQueryable<T> existing, params Guid?[] ids) where T : class, IObjectWithId
    {
        foreach (var id in ids)
        {
            if (id is not null && await existing.AnyAsync(o => o.Id == id)) return id;
        }
        return null;
    }

    private static async Task FindMissingReferences(Sense sense, PartsHistory history, References references, LcmCrdtDbContext db)
    {
        // Harmony already took these out of the deleted sense
        var before = await history.GetBefore<Sense>(sense.Id);
        await references.FindMissing(LeftOutPartKind.SemanticDomain, db.SemanticDomains, sense.SemanticDomains, before?.SemanticDomains);
        await references.FindMissing(LeftOutPartKind.PartOfSpeech, db.PartsOfSpeech, [], PartOfSpeechOf(before));
    }

    /// <returns>what <see cref="RestorePart"/> can bring back; nothing for an entry that is deleted itself</returns>
    public async Task<DeletedParts> GetDeletedParts(Guid entryId)
    {
        await using var db = await dbContextFactory.CreateDbContextAsync();
        if (!await db.Entries.AnyAsync(e => e.Id == entryId)) return new([], []);
        var senseIds = await db.Senses.Where(s => s.EntryId == entryId).Select(s => s.Id).ToArrayAsync();
        return new(
            await GetDeleted<Sense>([entryId], s => s.EntryId),
            await GetDeleted<ExampleSentence>(senseIds, e => e.SenseId));

        async Task<T[]> GetDeleted<T>(Guid[] parentIds, Func<T, Guid> getParentId) where T : class, IObjectWithId
        {
            var typeName = typeof(T).Name;
            // The latest state of every object is stored
            var ids = await db.Set<ObjectSnapshot>().Where(s => s.EntityIsDeleted && s.TypeName == typeName && s.References.Any(r => parentIds.Contains(r)))
                .Select(s => s.EntityId).Distinct().ToArrayAsync();
            var deleted = new List<T>();
            foreach (var id in ids)
            {
                if (await dataModel.GetLatest<T>(id) is { DeletedAt: not null } part && parentIds.Contains(getParentId(part))) deleted.Add(part);
            }
            return [.. deleted.OrderByDescending(p => p.DeletedAt).ThenBy(p => p.Id)];
        }
    }

    /// <summary>
    /// Brings back what others added to a restored entry or sense, or moved into it, when it and the restore met only in a sync:
    /// the restore couldn't name it, so it stayed deleted. Call it after a sync, and sync again when it returns any entries.
    /// Only the author of the restore or of such a part does it, so that not every device writes the same commit.
    /// </summary>
    /// <param name="syncedCommits">what the sync sent and received; null for every commit without a sync date, which includes
    /// those of a sync that was interrupted before this could run</param>
    /// <returns>the entries that got something back</returns>
    public async Task<Guid[]> RestoreLateParts(IReadOnlyCollection<Commit>? syncedCommits = null)
    {
        if (changeWriter.ProjectData.IsReadonly) return [];
        await using var db = await dbContextFactory.CreateDbContextAsync();
        var restoredIds = await GetRestoredIds(db);
        var clientId = changeWriter.ProjectData.ClientId;
        if (restoredIds.Count == 0 || !await db.Set<Commit>().AnyAsync(c => c.ClientId == clientId)) return [];
        if (syncedCommits is null)
        {
            var unsyncedIds = db.Database.SqlQuery<Guid>($"SELECT Id AS Value FROM Commits WHERE json_extract(Metadata, '$.ExtraMetadata.SyncDate') IS NULL");
            syncedCommits = await db.Set<Commit>().AsNoTracking().Include(c => c.ChangeEntities).Where(c => unsyncedIds.Contains(c.Id)).ToArrayAsync();
        }

        var ids = syncedCommits.Select(c => c.RestoredEntryId()).OfType<Guid>().ToHashSet();
        var additions = syncedCommits.SelectMany(c => c.ChangeEntities, (_, c) => c.Change)
            .Where(c => c is CreateSenseChange or MoveSenseToEntryChange or CreateExampleSentenceChange or MoveExampleSentenceToSenseChange or AddEntryComponentChange)
            .ToArray();
        var addedIds = additions.Select(c => c.EntityId).Distinct().ToArray();
        // As one parameter: SQLite allows no more than 32,766, and a sync can bring a whole dictionary
        var existingIds = await db.Senses.Where(s => EF.Parameter(addedIds).Contains(s.Id)).Select(s => s.Id)
            .Concat(db.ExampleSentences.Where(e => EF.Parameter(addedIds).Contains(e.Id)).Select(e => e.Id))
            .Concat(db.ComplexFormComponents.Where(c => EF.Parameter(addedIds).Contains(c.Id)).Select(c => c.Id))
            .ToHashSetAsync();
        foreach (var change in additions.Where(c => !existingIds.Contains(c.EntityId)))
        {
            ids.UnionWith(await GetNewParentIds(change).Where(restoredIds.Contains).ToArrayAsync());
        }

        return await RestoreLateParts(db, ids);
    }

    /// <summary>
    /// The same whoever restored the entries or changed the parts, and whenever they arrived. For the sync with FieldWorks, which would delete the parts there
    /// before a device of their authors does this. If one does it as well, the result is the same.
    /// </summary>
    public async Task<Guid[]> RestoreEverybodysLateParts()
    {
        await using var db = await dbContextFactory.CreateDbContextAsync();
        return await RestoreLateParts(db, await GetRestoredIds(db), ofEverybody: true);
    }

    private async Task<Guid[]> RestoreLateParts(LcmCrdtDbContext db, HashSet<Guid> restoredIds, bool ofEverybody = false)
    {
        if (restoredIds.Count > 0) restoredIds.IntersectWith(await GetIdsWithLostParts(db));
        var changedEntryIds = new HashSet<Guid>();
        foreach (var id in restoredIds.Order())
        {
            var sense = await db.Senses.AsNoTracking().FirstOrDefaultAsync(s => s.Id == id);
            if (sense is null && !await db.Entries.AnyAsync(e => e.Id == id)) continue;
            if (await RestoreLateParts(db, id, sense, ofEverybody)) changedEntryIds.Add(sense?.EntryId ?? id);
        }
        return [.. changedEntryIds];
    }

    /// <param name="restoredSense">null when an entry was restored</param>
    private async Task<bool> RestoreLateParts(LcmCrdtDbContext db, Guid restoredId, Sense? restoredSense, bool ofEverybody)
    {
        await using var history = await PartsHistory.Load(dataModel, db, restoredId);
        var clientId = changeWriter.ProjectData.ClientId;

        var entryId = restoredSense?.EntryId ?? restoredId;
        var senses = new List<Sense>();
        foreach (var sense in restoredSense is null ? await history.GetDeleted<Sense>() : [])
        {
            if (await db.Entries.AnyAsync(e => e.Id == sense.EntryId)) senses.Add(sense);
        }
        var examples = new List<ExampleSentence>();
        foreach (var example in await history.GetDeleted<ExampleSentence>())
        {
            if (senses.Any(s => s.Id == example.SenseId) || await db.Senses.AnyAsync(s => s.Id == example.SenseId)) examples.Add(example);
        }
        var links = new List<ComplexFormComponent>();
        var references = new References(dataModel, new WritingSystems());
        var restoredSenses = senses.ToDictionary(s => s.Id, s => s.EntryId);
        if (restoredSense is not null) restoredSenses[restoredId] = entryId;
        foreach (var link in await GetLostLinks(dataModel, history, references, db, entryId, restoredSenses))
        {
            // One that a restore already added again was dropped for another reason: a loop, or the same link twice
            if (!history.WasRestored(link.Id) && !await db.ComplexFormComponents.AnyAsync(l => l.ComplexFormEntryId == link.ComplexFormEntryId
                && l.ComponentEntryId == link.ComponentEntryId && l.ComponentSenseId == link.ComponentSenseId)) links.Add(link);
        }

        Guid[] partIds = [.. senses.Select(s => s.Id), .. examples.Select(e => e.Id), .. links.Select(l => l.Id)];
        if (partIds.Length == 0 || !(ofEverybody || history.IsRestoredBy(clientId) || partIds.Any(id => history.IsChangedBy(id, clientId)))) return false;
        await changeWriter.AddCommit(
        [
            ..senses.Select(s => Undelete.Sense(s.Id, s.EntryId)),
            ..examples.Select(e => Undelete.Example(e.Id, e.SenseId)),
            // a move deletes the part again if a second delete of the entry arrives later
            ..senses.Select(s => new MoveSenseToEntryChange(s.Id, s.EntryId, s.Order)),
            ..examples.Select(e => new MoveExampleSentenceToSenseChange(e.Id, e.SenseId, e.Order)),
            ..links.Select(l => new AddEntryComponentChange(l)),
        ], metadata => metadata[CommitHelpers.RestoredEntryProp] = restoredId.ToString());
        return true;
    }

    /// <summary>
    /// The entries and senses that ever had one of the parts that are deleted now although nobody deleted the part itself, and that could come back.
    /// Usually none of them was restored, and it takes a second to look into a single entry of a large project.
    /// </summary>
    internal static async Task<HashSet<Guid>> GetIdsWithLostParts(LcmCrdtDbContext db)
    {
        // The latest state of every object is stored, and only those that exist have a row in the other tables
        var deletedIds = await db.Set<ObjectSnapshot>()
            .Where(s => s.EntityIsDeleted && (s.TypeName == nameof(Sense) || s.TypeName == nameof(ExampleSentence) || s.TypeName == nameof(ComplexFormComponent)))
            .Select(s => s.EntityId)
            .Except(db.Senses.Select(s => s.Id)).Except(db.ExampleSentences.Select(e => e.Id)).Except(db.ComplexFormComponents.Select(c => c.Id))
            .ToHashSetAsync();
        var changes = await PartsHistory.GetChanges(db, deletedIds);
        var lostIds = changes.Where(part => PartsHistory.DeletedBy(part) is null).Select(part => part.Key).ToHashSet();
        await RemoveThoseThatStayDeleted(db, lostIds, deletedIds, changes);
        var lost = lostIds.SelectMany(id => changes[id]).Select(c => c.Change).ToArray();
        var senseIds = lost.Select(change => change switch
        {
            CreateExampleSentenceChange create => create.SenseId,
            MoveExampleSentenceToSenseChange move => move.SenseId,
            AddEntryComponentChange add => add.ComponentSenseId,
            _ => null,
        }).OfType<Guid>().ToHashSet();
        var ofSenses = (await PartsHistory.GetChanges(db, senseIds)).SelectMany(sense => sense).Select(c => c.Change);
        return lost.Concat(ofSenses).SelectMany(EntryIdsOf).Concat(senseIds).ToHashSet();
    }

    /// <summary>
    /// What is in a sense or an entry that is still deleted can't come back, and some links can't either. Otherwise every sync would look again
    /// into each restored entry in which somebody later deleted a sense with examples, or that has a link which two people added.
    /// </summary>
    private static async Task RemoveThoseThatStayDeleted(LcmCrdtDbContext db, HashSet<Guid> lostIds, HashSet<Guid> deletedIds, ILookup<Guid, (Commit Commit, IChange Change)> changes)
    {
        var entryIds = await db.Set<ObjectSnapshot>().Where(s => s.EntityIsDeleted && s.TypeName == nameof(Entry)).Select(s => s.EntityId)
            .Except(db.Entries.Select(e => e.Id)).ToHashSetAsync();
        HashSet<Guid> goneIds = [.. entryIds, .. deletedIds.Except(lostIds)];
        var ids = lostIds.ToArray();
        var parents = (await db.Set<ObjectSnapshot>().AsNoTracking()
            .Where(s => s.EntityIsDeleted && s.TypeName != nameof(ComplexFormComponent) && EF.Parameter(ids).Contains(s.EntityId))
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
            .Where(s => s.EntityIsDeleted && s.TypeName == nameof(ComplexFormComponent)).ToArrayAsync();
        var links = linkStates.Where(s => deletedIds.Contains(s.EntityId)).GroupBy(s => s.EntityId)
            .Select(states => (ComplexFormComponent)states.MaxBy(s => s.Commit.CompareKey)!.Entity.DbObject).ToArray();
        // A link to a sense follows it to another entry, and doesn't need the one that it names
        var candidates = links.Where(l => lostIds.Contains(l.Id) && !goneIds.Contains(l.ComplexFormEntryId) && !goneIds.Contains(l.ComponentSenseId ?? l.ComponentEntryId)
            && !PartsHistory.WasRestored(changes[l.Id])).ToArray();
        lostIds.ExceptWith(links.Select(l => l.Id).Except(candidates.Select(l => l.Id)));
        if (candidates.Length == 0) return;

        var senseChanges = await PartsHistory.GetChanges(db, [.. candidates.Select(l => l.ComponentSenseId).OfType<Guid>()]);
        var ends = candidates.ToDictionary(l => l.Id, l => (Guid[])[l.ComplexFormEntryId, l.ComponentEntryId, l.ComponentSenseId ?? l.ComponentEntryId, .. senseChanges[l.ComponentSenseId ?? default].SelectMany(c => EntryIdsOf(c.Change))]);
        var endChanges = await PartsHistory.GetChanges(db, [.. ends.Values.SelectMany(id => id)]);
        var complexFormIds = candidates.Select(l => l.ComplexFormEntryId).ToArray();
        var existing = (await db.ComplexFormComponents.Where(l => EF.Parameter(complexFormIds).Contains(l.ComplexFormEntryId)).AsNoTracking().ToArrayAsync()).Select(PartsHistory.EndsOf).ToHashSet();
        var removedLinks = links.Where(l => changes[l.Id].Any(c => PartsHistory.IsDelete(c.Change))).ToLookup(PartsHistory.EndsOf);
        lostIds.ExceptWith(candidates.Where(link =>
            existing.Contains(PartsHistory.EndsOf(link))
            // It was the second of two equal links, or closed a loop: none of its ends had been deleted by then
            || !ends[link.Id].SelectMany(id => endChanges[id]).Any(c => PartsHistory.IsDelete(c.Change) && c.Commit.DateTime <= link.DeletedAt)
            || removedLinks[PartsHistory.EndsOf(link)].Any(l => PartsHistory.WasRemovedSince(changes[l.Id], changes[link.Id]))).Select(l => l.Id));
    }

    private static Guid[] EntryIdsOf(IChange change) => change switch
    {
        CreateSenseChange create => [create.EntryId],
        MoveSenseToEntryChange move => [move.EntryId],
        AddEntryComponentChange add => [add.ComplexFormEntryId, add.ComponentEntryId],
        _ => [],
    };

    private static async Task<HashSet<Guid>> GetRestoredIds(LcmCrdtDbContext db)
    {
        Debug.Assert(CommitHelpers.RestoredEntryProp == "RestoredEntry");
        var ids = await db.Database.SqlQuery<string>(
            $"SELECT DISTINCT json_extract(Metadata, '$.ExtraMetadata.RestoredEntry') AS Value FROM Commits WHERE instr(Metadata, 'RestoredEntry') > 0 AND json_extract(Metadata, '$.ExtraMetadata.RestoredEntry') IS NOT NULL").ToArrayAsync();
        return [.. ids.Select(Guid.Parse)];
    }

    /// <summary>The entries and senses that a change adds something to.</summary>
    private async IAsyncEnumerable<Guid> GetNewParentIds(IChange change)
    {
        switch (change)
        {
            case CreateSenseChange create: yield return create.EntryId; break;
            case MoveSenseToEntryChange move: yield return move.EntryId; break;
            case CreateExampleSentenceChange create:
                yield return create.SenseId;
                if (await EntryOf(create.SenseId) is { } id) yield return id;
                break;
            case MoveExampleSentenceToSenseChange move:
                yield return move.SenseId;
                if (await EntryOf(move.SenseId) is { } id2) yield return id2;
                break;
            case AddEntryComponentChange add:
                yield return add.ComplexFormEntryId;
                yield return add.ComponentEntryId;
                if (add.ComponentSenseId is { } linkedSenseId) yield return linkedSenseId;
                break;
        }

        async Task<Guid?> EntryOf(Guid senseId) => (await dataModel.GetLatest<Sense>(senseId))?.EntryId;
    }

    private static PartOfSpeech[] PartOfSpeechOf(Sense? sense) =>
        sense?.PartOfSpeechId is { } id ? [new PartOfSpeech { Id = id }] : [];

    private static async Task<List<ComplexFormComponent>> GetLostLinks(DataModel dataModel,
        PartsHistory history,
        References references,
        LcmCrdtDbContext db,
        Guid entryId,
        Dictionary<Guid, Guid> restoredSenseEntryIds)
    {
        List<ComplexFormComponent> links = [], addedLater = [];
        foreach (var link in await history.GetDeleted<ComplexFormComponent>())
        {
            var isComplexForm = link.ComplexFormEntryId == entryId;
            // The link still names the entry that the sense was in before it was moved
            var componentEntryId = await GetComponentEntryId(dataModel, link);
            var isToRestoredSense = link.ComponentSenseId is { } linkedSenseId && restoredSenseEntryIds.ContainsKey(linkedSenseId);
            if (!isComplexForm && !isToRestoredSense && link.ComponentEntryId != entryId && componentEntryId != entryId) continue;
            // the entry first: it is named when the link is left out
            Guid[] otherIds = isComplexForm ? [componentEntryId, link.ComponentEntryId, link.ComponentSenseId ?? link.ComponentEntryId] : [link.ComplexFormEntryId];
            var hadLink = await history.GetBefore<ComplexFormComponent>(link.Id) is { DeletedAt: null };
            // If the other end was deleted first, it took the link along; nobody removed the link itself.
            if (!hadLink && !history.IsAfterDelete(link) && !history.WentWithAnEarlierDelete(link) && !otherIds.Any(history.WasEverDeleted)) continue;
            if (await history.WasSameLinkRemovedSince(link)) continue;

            // The linked sense may have been moved meanwhile. FieldWorks can't store a link to a sense under another entry than its own.
            if (link.ComponentSenseId is { } senseId)
            {
                link.ComponentEntryId = restoredSenseEntryIds.TryGetValue(senseId, out var restoredTo) ? restoredTo
                    : await db.Senses.Where(s => s.Id == senseId).Select(s => s.EntryId).FirstOrDefaultAsync();
            }
            var linkedEntryIds = new[] { link.ComplexFormEntryId, link.ComponentEntryId }.Where(id => id != entryId).ToHashSet();
            var bothEndsExist = await db.Entries.CountAsync(e => linkedEntryIds.Contains(e.Id)) == linkedEntryIds.Count;
            if (bothEndsExist) (hadLink ? links : addedLater).Add(link);
            else if (hadLink) await references.LeaveOut<Entry>(isComplexForm ? LeftOutPartKind.Component : LeftOutPartKind.ComplexForm, otherIds[0]);
        }
        // AddEntryComponentChange drops the second of two equal links and the one that closes a loop, so the old ones go first
        return [.. links, .. addedLater];
    }

    private static async Task<Guid> GetComponentEntryId(DataModel dataModel, ComplexFormComponent link) =>
        link.ComponentSenseId is { } senseId && await dataModel.GetLatest<Sense>(senseId) is { } sense ? sense.EntryId : link.ComponentEntryId;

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

    /// <summary>
    /// What became of the parts of a deleted entry or sense: every object that ever pointed at it, or at one of the entry's senses.
    /// An example sentence has none, so only its state before the delete is of use.
    /// </summary>
    private class PartsHistory(DataModel dataModel, Guid deletedId, ModelAtCommit? beforeDelete, Commit deletion, Commit? restore,
        ILookup<Type, Guid> partIds, ILookup<Guid, (Commit Commit, IChange Change)> changes) : IAsyncDisposable
    {
        public static async Task<PartsHistory> Load(DataModel dataModel, LcmCrdtDbContext db, Guid id)
        {
            var (deletion, restore) = LastDelete((await GetChanges(db, [id]))[id]);
            // it can be deleted without a delete of its own, together with what it belonged to
            var latest = await dataModel.GetLatest<IObjectWithId>(id);
            deletion ??= await FindDeletion(db, latest);
            if (deletion is null) throw new InvalidOperationException($"No change deleted {id}");
            var beforeDelete = await dataModel.OpenBeforeCommit(deletion);
            // or it was already gone for that reason when somebody else deleted it
            while (await GetBefore(beforeDelete) is { DeletedAt: not null } deleted
                && await FindDeletion(db, deleted) is { } earlier && earlier.CompareKey.CompareTo(deletion.CompareKey) < 0)
            {
                await beforeDelete!.DisposeAsync();
                deletion = earlier;
                beforeDelete = await dataModel.OpenBeforeCommit(deletion);
            }
            var parts = await GetParts(dataModel, db, beforeDelete, [id]);
            var senseIds = parts.Where(p => p.TypeName == nameof(Sense)).Select(p => p.EntityId).ToArray();
            if (senseIds.Length > 0) parts.UnionWith(await GetParts(dataModel, db, beforeDelete, senseIds));

            var linkEnds = new List<Guid>();
            foreach (var part in parts.Where(p => p.TypeName == nameof(ComplexFormComponent)))
            {
                var link = await dataModel.GetLatest<ComplexFormComponent>(part.EntityId);
                if (link is not null) linkEnds.AddRange(link.ComplexFormEntryId, link.ComponentEntryId, link.ComponentSenseId ?? link.ComponentEntryId, await GetComponentEntryId(dataModel, link));
            }

            var changes = await GetChanges(db, [id, .. parts.Select(p => p.EntityId), .. linkEnds]);
            var partTypes = parts.ToLookup(p => p.TypeName switch
            {
                nameof(Sense) => typeof(Sense),
                nameof(ExampleSentence) => typeof(ExampleSentence),
                nameof(ComplexFormComponent) => typeof(ComplexFormComponent),
                _ => typeof(object),
            }, p => p.EntityId);
            return new PartsHistory(dataModel, id, beforeDelete, deletion, restore, partTypes, changes);

            async Task<IObjectWithId?> GetBefore(ModelAtCommit? before) => before is null ? null : latest switch
            {
                Sense => await before.Get<Sense>(id),
                ExampleSentence => await before.Get<ExampleSentence>(id),
                _ => null,
            };
        }

        /// <summary>The commit that a deleted object got its <see cref="IObjectWithId.DeletedAt"/> from.</summary>
        private static async Task<Commit?> FindDeletion(ICrdtDbContext db, IObjectWithId? deleted) => deleted?.DeletedAt is not { } deletedAt ? null
            : (await db.Commits.AsNoTracking().Where(c => c.HybridDateTime.DateTime == deletedAt).ToArrayAsync()).MinBy(c => c.CompareKey);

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
            change.GetType() is { IsGenericType: true } type && type.GetGenericTypeDefinition() == typeof(DeleteChange<>);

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
        public async Task<bool> WasSameLinkRemovedSince(ComplexFormComponent link)
        {
            foreach (var id in partIds[typeof(ComplexFormComponent)])
            {
                if (WasRemovedSince(changes[id], changes[link.Id]) && await dataModel.GetLatest<ComplexFormComponent>(id) is { } removed && EndsOf(removed) == EndsOf(link)) return true;
            }
            return false;
        }

        public static bool WasRemovedSince(IEnumerable<(Commit Commit, IChange Change)> sameLink, IEnumerable<(Commit Commit, IChange Change)> link) =>
            sameLink.LastOrDefault(c => IsDelete(c.Change)).Commit is { } removal && removal.CompareKey.CompareTo(link.Last(c => c.Change is AddEntryComponentChange).Commit.CompareKey) > 0;

        public static (Guid ComplexForm, Guid Component, Guid? Sense) EndsOf(ComplexFormComponent link) => (link.ComplexFormEntryId, link.ComponentEntryId, link.ComponentSenseId);

        public bool IsAfterDelete(IObjectWithId obj) => obj.DeletedAt > deletion.DateTime;

        /// <summary>It went with the entry or sense, or arrived while that was gone, and whoever restored that then didn't know it.</summary>
        public bool WentWithAnEarlierDelete(IObjectWithId obj)
        {
            DateTimeOffset? deletedAt = null;
            foreach (var (commit, change) in changes[deletedId])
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
