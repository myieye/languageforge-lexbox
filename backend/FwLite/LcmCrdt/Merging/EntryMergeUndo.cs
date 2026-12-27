using LcmCrdt.Changes;
using LcmCrdt.Changes.CustomJsonPatches;
using LcmCrdt.Changes.Entries;
using LcmCrdt.Data;
using MiniLcm.SyncHelpers;
using SIL.Harmony;
using SIL.Harmony.Changes;
using SystemTextJsonPatch;

namespace LcmCrdt.Merging;

/// <summary>
/// Puts back what the commit of a merge changed, wherever it is still as that commit left it, or went along when something was merged again.
/// Later edits stay, and so does what someone moved elsewhere since.
/// </summary>
internal class EntryMergeUndo(DataModel dataModel, MiniLcmRepository repo, ModelAtCommit before, ModelAtCommit after, Entry merged, CustomTextMerge customTexts) : IAsyncDisposable
{
    private readonly List<IChange> _changes = [];
    private readonly HashSet<Guid> _otherEntryIds = [];
    /// <summary>The merged entry and the senses that come back</summary>
    private readonly HashSet<Guid> _restoredIds = [merged.Id];
    /// <summary>The senses that another one was combined into which can't come back. Its texts must stay there</summary>
    private readonly HashSet<Guid> _keepsTexts = [];
    /// <summary>The senses that were deleted with the remaining entry, and come back</summary>
    private readonly List<Guid> _deletedWithEntry = [];
    /// <summary>The model before each of these was deleted</summary>
    private readonly Dictionary<Guid, ModelAtCommit?> _beforeDelete = [];

    public async Task<(IChange[] Changes, IReadOnlySet<Guid> OtherEntryIds)> Plan()
    {
        var old = await ReadBefore();
        _changes.Add(new JsonPatchChange<Entry>(merged.Id, new JsonPatchDocument<Entry>().Replace(e => e.DeletedAt, null)));
        foreach (var sense in old.OfType<Sense>())
        {
            if (await IsRestored(sense)) _restoredIds.Add(sense.Id);
            else if (await Now<Sense>(sense.Id) is null && await MergedByTheCommit(sense.Id) is { MergedIntoId: { } intoId }) _keepsTexts.Add(intoId);
        }
        // Each needs what it is in or points at, so that comes first
        foreach (var entry in old.OfType<Entry>()) await PutBack(entry);
        await TakeBackLists();
        foreach (var sense in old.OfType<Sense>().OrderBy(s => s.Order)) await PutBack(sense);
        foreach (var example in old.OfType<ExampleSentence>()) await PutBack(example);
        foreach (var component in old.OfType<ComplexFormComponent>()) await PutBack(component);
        foreach (var variant in old.OfType<Variant>()) await PutBack(variant);
        // Those that were linked to a sense after the merge go along with it
        var senseIds = _changes.OfType<RepointChange<Sense>>().Select(c => c.EntityId).ToArray();
        _changes.AddRange((await repo.GetComponentIdsOfSenses(senseIds)).Except(old.Select(o => o.Id)).Select(id => new MoveComponentWithSenseChange(id)));
        foreach (var thread in old.OfType<CommentThread>()) await PutBack(thread);
        foreach (var senseId in _deletedWithEntry) await RestoreLaterContents(senseId);
        return ([.. _changes], _otherEntryIds);
    }

    /// <summary>What the merge changed, and all that its senses had: that may have gone to another sense since</summary>
    private async Task<IObjectWithId[]> ReadBefore()
    {
        var ids = (await repo.GetChangedIds(merged.MergedInCommitId!.Value)).ToHashSet();
        var senseIds = await before.WhereReferences(merged.Id).Where(s => s.Entity.DbObject is Sense).Select(s => s.EntityId).ToArrayAsync();
        List<Guid> movedTo = [];
        foreach (var id in senseIds)
        {
            await foreach (var snapshot in before.WhereReferences(id)) ids.Add(snapshot.EntityId);
            movedTo.Add(await Follow(id));
        }
        ids.UnionWith(senseIds);
        ids.UnionWith(await repo.GetThreadIds(movedTo));
        ids.Remove(merged.Id);

        List<IObjectWithId> old = [];
        foreach (var id in ids)
        {
            if (await before.GetSnapshot(id) is { EntityIsDeleted: false } snapshot) old.Add((IObjectWithId)snapshot.Entity.DbObject);
        }
        return [.. old];
    }

    private async Task PutBack(Entry old)
    {
        if (await Now<Entry>(old.Id) is not { } now || await after.Get<Entry>(old.Id) is not { } left) return;
        var reverted = now.Copy();
        Revert(reverted.LexemeForm.Values, old.LexemeForm.Values, left.LexemeForm.Values);
        Revert(reverted.CitationForm.Values, old.CitationForm.Values, left.CitationForm.Values);
        Revert(reverted.LiteralMeaning, old.LiteralMeaning, left.LiteralMeaning);
        Revert(reverted.Note, old.Note, left.Note);
        if (now.MorphType == left.MorphType) reverted.MorphType = old.MorphType;
        _changes.AddRange(EntryMerge.Edits(now, reverted));
        _changes.AddRange(customTexts.Revert(now, old, left));
        _otherEntryIds.Add(old.Id);
    }

    private async Task TakeBackLists()
    {
        if (await Now<Entry>(await Follow(merged.Id)) is not { } into) return;
        _changes.AddRange((await OnlyFrom(merged, into, e => e.PublishIn)).Select(id => new RemovePublicationChange(into.Id, id)));
        _changes.AddRange((await OnlyFrom(merged, into, e => e.ComplexFormTypes)).Select(id => new RemoveComplexFormTypeChange(into.Id, id)));
        _otherEntryIds.Add(into.Id);
    }

    /// <summary>What <paramref name="into"/> has because of <paramref name="source"/>, and that nobody gave it itself, as far as this device knows, nor another one that was merged into it had</summary>
    private async Task<Guid[]> OnlyFrom<T>(T source, T into, Func<T, IEnumerable<IObjectWithId>> items) where T : class, IMergeable
    {
        HashSet<Guid> fromSource = [], fromOthers = [];
        // It can have come through others, each of which was merged on
        for (var next = source; next is { DeletedAt: not null, MergedIntoId: { } id, MergedInCommitId: { } commitId }; next = await dataModel.GetLatest<T>(id))
        {
            await using var opened = commitId == merged.MergedInCommitId ? null : await dataModel.OpenBeforeCommit(commitId);
            var beforeMerge = opened ?? before;
            var itemsBefore = Ids(await beforeMerge.Get<T>(next.Id));
            if (next == source) fromSource.UnionWith(itemsBefore);
            else fromSource.IntersectWith(itemsBefore);
            if (!_restoredIds.Contains(id) && await dataModel.GetLatest<T>(id) is { } current) fromOthers.UnionWith(Ids(current).Intersect(await repo.GetGivenIds(id)));
            foreach (var otherId in await repo.GetMergedInto(id))
            {
                if (otherId != next.Id && !_restoredIds.Contains(otherId) && await dataModel.GetLatest<T>(otherId) is { DeletedAt: not null } other && other.MergedIntoId == id) fromOthers.UnionWith(Ids(other));
            }
        }
        return [.. Ids(into).Intersect(fromSource).Except(fromOthers)];

        IEnumerable<Guid> Ids(T? obj) => obj is null ? [] : items(obj).Select(i => i.Id);
    }

    /// <summary>Those of the merged entry, also when they were merged later, and those that the same commit merged, if the entry they were in still exists</summary>
    private async Task<bool> IsRestored(Sense old)
    {
        if (await dataModel.GetLatest<Sense>(old.Id) is not { DeletedAt: not null } now) return false;
        var byThisMerge = now.MergedInCommitId == merged.MergedInCommitId || (now.MergedIntoId is null && await MergedByTheCommit(old.Id) is not null);
        return old.EntryId == merged.Id
            ? byThisMerge || now.MergedIntoId is not null || await WasDeletedWith(now, old.EntryId)
            : byThisMerge && await Now<Entry>(await Follow(old.EntryId)) is not null;
    }

    private async Task PutBack(Sense old)
    {
        if (await dataModel.GetLatest<Sense>(old.Id) is not { } now) return;
        var into = await dataModel.GetLatest<Sense>(await Follow(old.Id));
        var merge = await MergedByTheCommit(old.Id);
        // It was only moved, and deleted there with the other entry
        var isDeletedWithEntry = now is { DeletedAt: not null, MergedIntoId: null } && merge is null && _restoredIds.Contains(old.Id);
        if (now.DeletedAt is null || isDeletedWithEntry)
        {
            if (isDeletedWithEntry)
            {
                // The move deletes it again if its own entry can't come back
                _changes.Add(new JsonPatchChange<Sense>(old.Id, new JsonPatchDocument<Sense>().Replace(s => s.DeletedAt, null)));
                _changes.Add(new MoveSenseToEntryChange(old.Id, old.EntryId, old.Order));
                _deletedWithEntry.Add(old.Id);
            }
            else if (await IsWhereItWent(now.EntryId, old.EntryId))
            {
                _changes.Add(new RepointChange<Sense>(old.Id, now.EntryId, old.EntryId, old.Order));
                _otherEntryIds.Add(now.EntryId);
            }
            if (await after.Get<Sense>(old.Id) is not { } left) return;
            var reverted = now.Copy();
            var keepsTexts = _keepsTexts.Contains(old.Id);
            Revert(reverted.Gloss.Values, old.Gloss.Values, left.Gloss.Values, keepsTexts);
            Revert(reverted.Definition, old.Definition, left.Definition, keepsTexts);
            if (now.PartOfSpeechId == left.PartOfSpeechId) reverted.PartOfSpeechId = old.PartOfSpeechId;
            _changes.AddRange(EntryMerge.Edits(now, reverted));
            _changes.AddRange(customTexts.Revert(now, old, left, keepsTexts));
            _otherEntryIds.Add(now.EntryId);
        }
        else if (!_restoredIds.Contains(old.Id)) return;

        if (into?.Id == old.Id || (now.DeletedAt is null && merge is null)) return;
        // One that came back meanwhile has only the pictures that were added since
        var had = merge is null || now.MergedInCommitId == merge.MergedInCommitId ? now.Pictures : now.Pictures.Concat(merge.Pictures);
        Guid[] pictures = into is null ? [] : [.. had.Select(p => p.Id).Intersect(into.Pictures.Select(p => p.Id))];
        if (now.DeletedAt is not null || pictures.Length > 0)
            _changes.Add(new UndoSenseMergeChange(old.Id, old.EntryId, into?.Id ?? now.MergedIntoId ?? merge!.MergedIntoId!.Value, pictures));
        if (now.DeletedAt is not null && now.Order != old.Order) _changes.Add(new Changes.SetOrderChange<Sense>(old.Id, old.Order));
        if (into is null) return;
        // Also when that one is deleted: somebody may restore it, and FieldWorks refuses a picture that is there twice
        var domains = into.DeletedAt is null ? await OnlyFrom(now.MergedIntoId is null ? merge! : now, into, s => s.SemanticDomains) : [];
        if (pictures.Length > 0 || domains.Length > 0) _changes.Add(new GiveBackMergedChange(into.Id, old.Id, pictures, domains));
        if (into.DeletedAt is not null)
        {
            // Then this one comes back with its pictures as they were, but some may have been removed or moved over there
            if (now.MergedInCommitId is not { } mergeId) return;
            await using var atMerge = await dataModel.OpenAtCommit(mergeId);
            var gone = (await atMerge.Get<Sense>(old.Id))!.Pictures.Select(p => p.Id).Except(pictures);
            _changes.AddRange(gone.Select(id => new RemoveSensePictureChange(id, old.Id)));
            return;
        }
        // Somebody's picture that comes later can still bring it back over there first
        if (now.DeletedAt is not null && into.EntryId != old.EntryId) _changes.Add(new RepointChange<Sense>(old.Id, into.EntryId, old.EntryId, old.Order));
        _otherEntryIds.Add(into.EntryId);
    }

    /// <summary>What somebody added to the sense, moved there or linked to it after the merge. All else is where it belongs by now</summary>
    private async Task RestoreLaterContents(Guid senseId)
    {
        if (await BeforeDelete(senseId) is not { } beforeDelete) return;
        var restored = _changes.Select(c => c.EntityId).ToHashSet();
        await foreach (var snapshot in beforeDelete.WhereReferences(senseId))
        {
            // Another undo can have brought it back elsewhere
            if (restored.Contains(snapshot.EntityId) || await Now<IObjectWithId>(snapshot.EntityId) is not null) continue;
            switch (snapshot.Entity.DbObject)
            {
                case ExampleSentence example: Restore(example.Id, senseId, example.Order); break;
                case ComplexFormComponent component: _changes.Add(new AddEntryComponentChange(component)); break;
                case Variant variant: _changes.Add(new AddVariantChange(variant)); break;
            }
        }
    }

    /// <summary>The move deletes it again if the sense can't come back</summary>
    private void Restore(Guid exampleId, Guid senseId, double order)
    {
        _changes.Add(new JsonPatchExampleSentenceChange(exampleId, new JsonPatchDocument<ExampleSentence>().Replace(e => e.DeletedAt, null)));
        _changes.Add(new MoveExampleSentenceToSenseChange(exampleId, senseId, order));
    }

    private async Task PutBack(ExampleSentence old)
    {
        if (await dataModel.GetLatest<ExampleSentence>(old.Id) is not { } now) return;
        if (await WasDeletedWith(now, old.SenseId)) Restore(old.Id, old.SenseId, old.Order);
        else if (now.DeletedAt is null && await IsWhereItWent(now.SenseId, old.SenseId))
            _changes.Add(new RepointChange<ExampleSentence>(old.Id, now.SenseId, old.SenseId, old.Order));
    }

    private async Task PutBack(CommentThread old)
    {
        if (await Now<CommentThread>(old.Id) is { } now && await IsWhereItWent(now.SubjectId, old.SubjectId))
            _changes.Add(new RepointChange<CommentThread>(old.Id, now.SubjectId, old.SubjectId));
    }

    private async Task PutBack(ComplexFormComponent old)
    {
        if (await dataModel.GetLatest<ComplexFormComponent>(old.Id) is not { } now) return;
        if (now.DeletedAt is not null)
        {
            var isRepeat = now.ComplexFormEntryId == now.ComponentEntryId || await repo.FindComplexFormComponent(now) is not null;
            if (isRepeat || await WasDroppedByTheMerge(old.Id) || await WasDeletedWith(now, old.ComplexFormEntryId, old.ComponentSenseId ?? old.ComponentEntryId))
                _changes.Add(new AddEntryComponentChange(old));
            return;
        }
        if (await IsWhereItWent(now.ComplexFormEntryId, old.ComplexFormEntryId))
            _changes.Add(new RepointChange<ComplexFormComponent>(old.Id, now.ComplexFormEntryId, old.ComplexFormEntryId, old.Order));
        if (old.ComponentSenseId is { } senseId && now.ComponentSenseId is { } nowSenseId && await IsWhereItWent(nowSenseId, senseId))
            _changes.Add(new RepointChange<ComplexFormComponent>(old.Id, nowSenseId, senseId));
        else if (await IsWhereItWent(now.ComponentEntryId, old.ComponentEntryId))
            _changes.Add(new RepointChange<ComplexFormComponent>(old.Id, now.ComponentEntryId, old.ComponentEntryId));
    }

    private async Task PutBack(Variant old)
    {
        if (await dataModel.GetLatest<Variant>(old.Id) is not { } now) return;
        if (await WasDeletedWith(now, old.VariantEntryId, old.Ends().TargetId))
        {
            _changes.Add(new AddVariantChange(old with { Types = now.Types, Comment = now.Comment, HideMinorEntry = now.HideMinorEntry }));
        }
        else if (now.DeletedAt is not null)
        {
            // A link to a sense doesn't store the entry
            var mainEntryId = now.MainSenseId is { } senseId ? (await dataModel.GetLatest<Sense>(senseId))?.EntryId : now.MainEntryId;
            var isRepeat = now.VariantEntryId == mainEntryId || await repo.FindVariant(now) is not null;
            if (isRepeat || await WasDroppedByTheMerge(old.Id)) _changes.Add(new AddVariantChange(old));
            return;
        }
        else
        {
            if (await IsWhereItWent(now.VariantEntryId, old.VariantEntryId))
                _changes.Add(new RepointChange<Variant>(old.Id, now.VariantEntryId, old.VariantEntryId));
            if (await IsWhereItWent(now.Ends().TargetId, old.Ends().TargetId))
                _changes.Add(new RepointChange<Variant>(old.Id, now.Ends().TargetId, old.Ends().TargetId));
        }

        // It may have got the types and comment of one that would have repeated it
        if (await after.Get<Variant>(old.Id) is not { DeletedAt: null } left) return;
        _changes.AddRange(now.Types.Select(t => t.Id).Intersect(left.Types.Select(t => t.Id)).Except(old.Types.Select(t => t.Id))
            .Select(id => new RemoveVariantTypeChange(old.Id, id)));
        var reverted = now.Copy();
        Revert(reverted.Comment, old.Comment, left.Comment);
        if (VariantSync.VariantDiffToUpdate(now, reverted) is { } update) _changes.Add(new JsonPatchChange<Variant>(old.Id, update.Patch));
    }

    private async Task<bool> WasDroppedByTheMerge(Guid linkId) => (await after.GetSnapshot(linkId))?.EntityIsDeleted is true;

    /// <summary>
    /// Whether it was in, or linked, something that comes back, and went only because the remaining one was deleted.
    /// The time doesn't tell: what somebody had deleted before gets the same one then.
    /// </summary>
    private async Task<bool> WasDeletedWith(IObjectWithId now, params Guid[] oldEnds)
    {
        if (now.DeletedAt is null) return false;
        foreach (var end in oldEnds.Where(_restoredIds.Contains))
        {
            var wentTo = await Follow(end);
            if (await BeforeDelete(wentTo) is { } beforeDelete
                && await beforeDelete.GetSnapshot(now.Id) is { EntityIsDeleted: false } last && last.References.Contains(wentTo)) return true;
        }
        return false;
    }

    private async Task<ModelAtCommit?> BeforeDelete(Guid id) =>
        _beforeDelete.TryGetValue(id, out var opened) ? opened : _beforeDelete[id] = await OpenBeforeDelete(id);

    private async Task<ModelAtCommit?> OpenBeforeDelete(Guid id)
    {
        var deleted = await dataModel.GetLatestSnapshotByObjectId(id);
        // Somebody can have edited it after that
        while (deleted.EntityIsDeleted && await dataModel.OpenBeforeCommit(deleted.CommitId) is { } earlier)
        {
            if (await earlier.GetSnapshot(id) is not { EntityIsDeleted: true } stillDeleted) return earlier;
            await earlier.DisposeAsync();
            deleted = stillDeleted;
        }
        return null;
    }

    /// <summary>Whether it is no longer where it was, but where that was merged</summary>
    private async Task<bool> IsWhereItWent(Guid now, Guid old) => now != old && now == await Follow(old);

    /// <summary>
    /// What was in a merged object is there also when the object itself has come back. Only an undo should do that, but a sense also comes back
    /// when somebody adds a picture to it offline (<see cref="CreateSensePictureChange"/>), and it can be deleted then.
    /// </summary>
    private async Task<Guid> Follow(Guid id)
    {
        if (await dataModel.GetLatest<IObjectWithId>(id) is Sense { MergedIntoId: null } && await MergedByTheCommit(id) is { MergedIntoId: { } wentTo }) id = wentTo;
        while (await dataModel.GetLatest<IObjectWithId>(id) is IMergeable { DeletedAt: not null, MergedIntoId: { } intoId }) id = intoId;
        return id;
    }

    /// <summary>The sense as the merge left it, if that merged it into another one</summary>
    private async Task<Sense?> MergedByTheCommit(Guid senseId) =>
        await after.Get<Sense>(senseId) is { DeletedAt: not null } left && left.MergedInCommitId == merged.MergedInCommitId ? left : null;

    private async Task<T?> Now<T>(Guid id) where T : class, IObjectWithId =>
        await dataModel.GetLatest<T>(id) is { DeletedAt: null } now ? now : null;

    /// <summary>Each text that the merge changed, and nobody since</summary>
    /// <param name="onlyMissing">only those that the merge took out</param>
    internal static void Revert<T>(IDictionary<WritingSystemId, T> now, IDictionary<WritingSystemId, T> old, IDictionary<WritingSystemId, T> left, bool onlyMissing = false) where T : class
    {
        foreach (var ws in old.Keys.Union(left.Keys).ToArray())
        {
            var (oldText, leftText) = (old.TryGetValue(ws, out var o) ? o : null, left.TryGetValue(ws, out var l) ? l : null);
            if (onlyMissing && leftText is not null) continue;
            if (Equals(oldText, leftText) || !Equals(now.TryGetValue(ws, out var n) ? n : null, leftText)) continue;
            if (oldText is null) now.Remove(ws);
            else now[ws] = oldText;
        }
    }

    public async ValueTask DisposeAsync()
    {
        foreach (var model in _beforeDelete.Values)
        {
            if (model is not null) await model.DisposeAsync();
        }
    }
}
