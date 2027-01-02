using LcmCrdt.Changes;
using LcmCrdt.Changes.Merging;
using LcmCrdt.Data;
using LcmCrdt.Harmony;
using LcmCrdt.Merging;
using LcmCrdt.Utils;
using LinqToDB.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using MiniLcm.Exceptions;
using MiniLcm.SyncHelpers;
using SIL.Harmony;
using SIL.Harmony.Changes;
using SIL.Harmony.Config;
using SIL.Harmony.Core;

namespace LcmCrdt.MiniLcmImp;

public class CrdtMergeApi(MiniLcmRepositoryFactory repoFactory, HarmonyChangeWriter harmonyChangeWriter, DataModel dataModel, IOptions<HarmonyConfig> harmonyConfig)
{
    public async Task<Entry> MergeEntries(Entry source, Entry target, Entry result, IReadOnlyDictionary<Guid, Guid>? combinedSenses = null, bool customTextsChosen = false)
    {
        await using var repo = await repoFactory.CreateRepoAsync();
        // Someone may have deleted or moved something since the user saw it
        var current = await repo.GetEntriesByIds([source.Id, target.Id]);
        foreach (var id in new[] { source.Id, target.Id })
        {
            if (current.All(e => e.Id != id)) throw NotFoundException.ForType<Entry>(id);
        }
        var senses = current.SelectMany(e => e.Senses).OrderBy(s => s.EntryId == source.Id).ThenBy(s => s.Order).ThenBy(s => s.Id).ToArray();
        foreach (var id in combinedSenses?.SelectMany(c => new[] { c.Key, c.Value }) ?? [])
        {
            if (senses.All(s => s.Id != id)) throw NotFoundException.ForType<Sense>(id);
        }

        var customTexts = (await CustomTexts(repo)).MergeEntries(current, senses, source, target, result, combinedSenses, customTextsChosen);
        IChange[] edits = [.. EntryMerge.ChosenValues(source, target, result, combinedSenses), .. customTexts];
        Guid[] ids = [source.Id, target.Id, .. combinedSenses?.Keys ?? [], .. combinedSenses?.Values ?? [], .. edits.Select(e => e.EntityId)];
        await AddUsersCommit(repo, [EntryMerge.MergeEntries(source.Id, target.Id, combinedSenses?.OrderBy(c => Array.FindIndex(senses, s => s.Id == c.Key)), await EntryMerge.AllMergedInto(dataModel, ids), edits, await GetSeenCommits(repo, ids, [source, target], current))], edits, target);
        return await repo.GetEntry(target.Id) ?? throw NotFoundException.ForType<Entry>(target.Id);
    }

    /// <summary>Ordinary edits in one commit, for <see cref="LateEditsOfMerged"/></summary>
    internal async Task AddEdits(IChange[] edits, Guid takenAlongFrom)
    {
        await using var repo = await repoFactory.CreateRepoAsync();
        await AddUsersCommit(repo, edits, edits, stamp: metadata => CommitHelpers.StampAsTakenAlong(metadata, takenAlongFrom));
    }

    /// <summary>With a <see cref="LexemeFormEdit"/> if it changes one. The sync writes its merges without it</summary>
    /// <param name="edits">those inside the changes</param>
    /// <param name="shown">an entry as the user saw it; the others are read now</param>
    private async Task AddUsersCommit(MiniLcmRepository repo, IChange[] changes, IEnumerable<IChange> edits, Entry? shown = null, Action<CommitMetadata>? stamp = null)
    {
        var editedIds = edits.OfType<JsonPatchChange<Entry>>().Where(c => LexemeFormEdit.IsIn(c.PatchDocument)).Select(c => c.EntityId).Distinct().ToArray();
        if (editedIds.Length == 0)
        {
            await harmonyChangeWriter.AddCommit(changes, stamp);
            return;
        }
        Dictionary<Guid, LexemeFormEdit.Form> forms = [];
        foreach (var id in editedIds)
        {
            // It can be merged itself by now
            var entry = shown?.Id == id ? shown : await dataModel.GetLatest<Entry>(id) ?? throw NotFoundException.ForType<Entry>(id);
            forms[id] = new(entry.LexemeForm, entry.MorphType);
        }
        var formEdit = new LexemeFormEdit(await repo.GetNewestFieldWorksCommitId(), forms);
        await harmonyChangeWriter.AddCommit(changes, metadata =>
        {
            formEdit.AddTo(metadata);
            stamp?.Invoke(metadata);
        });
    }

    private static async Task<CustomTextMerge> CustomTexts(MiniLcmRepository repo) => new(await repo.CustomFieldDefinitions.ToArrayAsyncEF());

    /// <summary>
    /// The same merge as somebody made it in FieldWorks: without checks or chosen values, because the sync brings those.
    /// Only when both entries exist here, and with those combined senses that do.
    /// </summary>
    /// <returns>whether there was anything to merge</returns>
    public async Task<bool> SubmitMergeEntries(Guid sourceId, Guid targetId, IReadOnlyDictionary<Guid, Guid> combinedSenses)
    {
        await using var repo = await repoFactory.CreateRepoAsync();
        var entries = await repo.GetEntriesByIds([sourceId, targetId]);
        if (entries.Length != 2) return false;
        var senseIds = entries.OrderBy(e => e.Id == sourceId).SelectMany(e => e.Senses).Select(s => s.Id).ToArray();
        var combined = combinedSenses.Where(c => senseIds.Contains(c.Key) && senseIds.Contains(c.Value)).OrderBy(c => Array.IndexOf(senseIds, c.Key)).ToArray();
        Guid[] ids = [sourceId, targetId, .. combined.Select(c => c.Key), .. combined.Select(c => c.Value)];
        var merge = EntryMerge.MergeEntries(sourceId, targetId, combined, await EntryMerge.AllMergedInto(dataModel, ids), seenCommits: await GetReadCommits(repo, ids));
        await harmonyChangeWriter.AddChange(merge);
        if (await repo.GetEntry(sourceId) is null) return true;
        // A link of it would close a loop. FieldWorks merges them all the same, without that link
        await harmonyChangeWriter.AddCommit([
            .. (await repo.GetLinksThatCloseALoop(sourceId, targetId)).Select(IChange (link) => link is Variant ? new DeleteChange<Variant>(link.Id) : new DeleteChange<ComplexFormComponent>(link.Id)),
            merge
        ]);
        return true;
    }

    /// <inheritdoc cref="SubmitMergeEntries"/>
    public async Task<bool> SubmitCombineSenses(Guid senseId, Guid intoId)
    {
        await using var repo = await repoFactory.CreateRepoAsync();
        if (senseId == intoId || await repo.GetSense(senseId) is null || await repo.GetSense(intoId) is null) return false;
        await harmonyChangeWriter.AddChange(new MergeChange<Sense>(senseId, intoId, included: await EntryMerge.AllMergedInto(dataModel, [senseId, intoId]), seenCommits: await GetReadCommits(repo, [senseId, intoId])));
        return true;
    }

    /// <summary>
    /// For <see cref="MergeChange{T}.SeenCommits"/>. An edit can arrive after the user looked at the two. Whatever changed a field that isn't as it
    /// was then isn't named: otherwise nobody would ever know that the user didn't leave that text out on purpose
    /// </summary>
    /// <param name="shown">as the user saw them</param>
    private async Task<Guid[]> GetSeenCommits(MiniLcmRepository repo, Guid[] ids, Entry[] shown, Entry[] current)
    {
        var commitIds = await GetReadCommits(repo, ids);
        HashSet<Guid> unseen = [];
        foreach (var entry in shown) await FindUnseen(entry, current.First(e => e.Id == entry.Id), EntryMerge.Edits);
        foreach (var sense in shown.SelectMany(e => e.Senses).Where(s => ids.Contains(s.Id)))
        {
            if (current.SelectMany(e => e.Senses).FirstOrDefault(s => s.Id == sense.Id) is { } now) await FindUnseen(sense, now, EntryMerge.Edits);
        }
        return [.. commitIds.Except(unseen)];

        async Task FindUnseen<T>(T seen, T now, Func<T, T, IEnumerable<IChange>> diff) where T : class, IMergeable, IHasCustomFields
        {
            var changed = Fields(seen, now).ToHashSet();
            if (changed.Count == 0) return;
            foreach (var commitId in commitIds)
            {
                if (await dataModel.GetBeforeCommit<T>(commitId, seen.Id) is not { } before) continue;
                var after = await dataModel.GetAtCommit<T>(commitId, seen.Id);
                if (changed.Overlaps(Fields(before, after))) unseen.Add(commitId);
            }

            // Not every caller has read the custom texts
            IEnumerable<string> Fields(T before, T after) => EntryMerge.FieldsOf(diff(before, after))
                .Concat(seen.CustomFields is null ? [] : CustomFieldValues.Diff(before.CustomFields ?? new(), after.CustomFields ?? new()).Select(t => $"{t.FieldId}/{t.Ws}"));
        }
    }

    /// <summary>The commits that edited them, without those of a newer app that this one leaves out in part until it is updated: nobody here has seen what that part says</summary>
    private async Task<Guid[]> GetReadCommits(MiniLcmRepository repo, Guid[] ids)
    {
        var commits = await repo.GetCommitsThatEdited(ids);
        HashSet<Guid> unread = [];
        var modelVersion = harmonyConfig.Value.CurrentModelVersion;
        // Each of these looks through all changes, and there are hardly ever newer ones
        foreach (var change in commits.Any(c => c.ModelVersion > modelVersion) ? await repo.GetEditsByNewerApps(ids, modelVersion) : [])
        {
            if (!await CanRead(change)) unread.Add(change.CommitId);
        }
        return [.. commits.Select(c => c.CommitId).Distinct().Except(unread)];

        async Task<bool> CanRead(ChangeEntity<IChange> change)
        {
            if (change.Change is OpaqueChange) return false;
            foreach (var edit in MiniLcmRepository.EditsOf(change.Change).Prepend(change.Change))
            {
                try
                {
                    // Harmony leaves out a whole patch when one of its paths is unknown here
                    if (edit is JsonPatchChange<Entry> entryPatch) entryPatch.ApplyTo((await dataModel.GetBeforeCommit<Entry>(change.CommitId, edit.EntityId))?.Copy() ?? new());
                    if (edit is JsonPatchChange<Sense> sensePatch) sensePatch.ApplyTo((await dataModel.GetBeforeCommit<Sense>(change.CommitId, edit.EntityId))?.Copy() ?? new());
                }
                catch (Exception) // as Harmony does
                {
                    return false;
                }
            }
            return true;
        }
    }

    /// <summary>Where each of these entries and senses that was merged is now. That can be deleted too.</summary>
    public async Task<Dictionary<Guid, Guid>> GetMergedInto(IEnumerable<Guid> ids)
    {
        await using var repo = await repoFactory.CreateRepoAsync();
        var existing = (await repo.GetEntryAndSenseIds()).ToHashSet();
        Dictionary<Guid, Guid> merged = [];
        foreach (var id in ids)
        {
            if (existing.Contains(id)) continue;
            var intoId = await Changes.Merging.Merges.Follow(id, async current => (await dataModel.GetLatest<IObjectWithId>(current) as IMergeable)?.Merged?.IntoId);
            if (intoId != id) merged[id] = intoId;
        }
        return merged;
    }

    /// <summary>The merged senses that reversal entries still link, and where each is now</summary>
    public async Task<Dictionary<Guid, Guid>> GetMergedWithReversalLinks()
    {
        await using var repo = await repoFactory.CreateRepoAsync();
        var gone = await repo.ReversalEntrySenses.Where(link => !repo.Senses.Any(s => s.Id == link.SenseId)).Select(link => link.SenseId).Distinct().ToArrayAsyncEF();
        return gone.Length == 0 ? [] : await GetMergedInto(gone);
    }

    /// <returns>null if it doesn't exist, or was deleted without being merged</returns>
    public async Task<T?> GetEvenIfMerged<T>(Guid id) where T : class, IMergeable =>
        await dataModel.GetLatest<T>(id) is { } latest && (latest.DeletedAt is null || latest.Merged is not null) ? latest : null;

    /// <summary>
    /// The custom texts of a merged entry or sense that its merge didn't take along, because its author's app didn't know the field or the text yet.
    /// Whoever knew them has written them, or something else, in the merge.
    /// </summary>
    /// <returns>what to set on the one it is in now</returns>
    public async Task<CustomFieldText[]> FindCustomTextsLeftBehind<T>(Guid mergedId, T into) where T : class, IMergeable, IHasCustomFields
    {
        if (await dataModel.GetLatest<T>(mergedId) is not { Merged: { IntoId: var intoId, CommitId: var commitId }, CustomFields.Texts.Count: > 0 } merged) return [];
        await using var repo = await repoFactory.CreateRepoAsync();
        var customTexts = await CustomTexts(repo);
        var missing = customTexts.Missing(merged, into);
        if (missing.Length == 0) return [];
        await using var after = await dataModel.OpenAtCommit(commitId);
        if (await after.Get<T>(intoId) is not { } intoThen) return [];
        var missingThen = customTexts.Missing(merged, intoThen).Select(t => t.FieldId).ToHashSet();
        missingThen.ExceptWith((await repo.GetEditsOfMerges(commitId)).Where(e => e.EntityId == intoId).OfType<ISetCustomFieldTextChange>().Select(e => e.FieldId));
        return [.. missing.Where(t => missingThen.Contains(t.FieldId) && !WasJoinedSince(t))];

        bool WasJoinedSince(CustomFieldText text) => CustomTextMerge.HasWords(into, merged, text) && !CustomTextMerge.HasWords(intoThen, merged, text);
    }

    /// <summary>
    /// The merges of others into these entries, and the undos of those. Leaves out those whose edits of the entry did nothing, together with their merge
    /// or because of another one, or that were replaced in the same commit. When somebody had merged the two before, only the edits: an undo is of the first merge
    /// </summary>
    public async Task<ChangeEntity<IChange>[]> GetAppliedMergesInto(IReadOnlyCollection<Guid> entryIds)
    {
        await using var repo = await repoFactory.CreateRepoAsync();
        List<ChangeEntity<IChange>> applied = [];
        foreach (var change in await repo.GetMergesInto(entryIds.ToHashSet()))
        {
            await using var model = await dataModel.OpenAtCommit(change.CommitId);
            // An undo without edits can still have undone it, and one with edits can come after another one
            if (change.Change is UndoMergeChange<Entry> undo && !await HasUndone(undo)) continue;
            var edits = MiniLcmRepository.EditsOf(change.Change).Where(e => e.EntityId == change.EntityId).OfType<JsonPatchChange<Entry>>().ToArray();
            if (edits.Length > 0)
            {
                if (await model.Get<Entry>(change.EntityId) is not { } then) continue;
                var edited = then.Copy();
                foreach (var edit in edits) edit.ApplyTo(edited);
                if (EntrySync.EntryDiffToUpdate(then, edited) is not null) continue;
            }
            var isRepeated = change.Change is MergeChange<Entry> merge && await model.Get<Entry>(merge.EntityId) is { Merged.CommitId: var first } && first != change.CommitId;
            if (isRepeated) applied.AddRange(edits.Select(e => new ChangeEntity<IChange> { CommitId = change.CommitId, Index = change.Index, EntityId = change.EntityId, Change = e }));
            else applied.Add(change);

            async Task<bool> HasUndone(UndoMergeChange<Entry> undo)
            {
                if (await model.Get<Entry>(undo.EntityId) is not { DeletedAt: null }) return false;
                await using var before = await dataModel.OpenBeforeCommit(change.CommitId);
                return before is not null && await before.Get<Entry>(undo.EntityId) is { Merged: { } merged } && merged.IntoId == undo.IntoId;
            }
        }
        return [.. applied];
    }

    /// <summary>Whether an entry or sense was merged into this one, and is still merged</summary>
    public async Task<bool> HasMerged(Guid id) => await dataModel.GetLatest<IObjectWithId>(id) is IMergeable { MergedHere.Length: > 0 };

    /// <summary>With all that this device knows was merged into it</summary>
    public async Task Delete<T>(Guid id) where T : class, IMergeable => await harmonyChangeWriter.AddChange(await EntryMerge.Delete<T>(dataModel, id));

    public async Task DeleteEntry(Guid id, Entry? onlyIfStill)
    {
        await harmonyChangeWriter.SaveTogether(async () =>
        {
            await using var repo = await repoFactory.CreateRepoAsync();
            if (onlyIfStill is not null) ReplacedValues.ThrowIfNotStill(onlyIfStill, await repo.GetEntry(id));
            await Delete<Entry>(id);
            return id;
        });
    }

    /// <summary>Whether Lexbox has the merge of this entry, so that FieldWorks can have it too. False if it isn't merged</summary>
    public async Task<bool> IsMergeSynced(Guid mergedEntryId)
    {
        if (await GetEvenIfMerged<Entry>(mergedEntryId) is not { Merged.CommitId: var commitId }) return false;
        await using var repo = await repoFactory.CreateRepoAsync();
        return await repo.IsCommitSynced(commitId);
    }

    public async Task<Entry[]> UndoMergeEntries(Guid mergedEntryId)
    {
        var undo = await PlanUndo(mergedEntryId);
        await using var repo = await repoFactory.CreateRepoAsync();
        if (undo.Changes.Length > 0) await AddUsersCommit(repo, undo.Changes, undo.Changes.OfType<UndoMergeChange<Entry>>().SelectMany(c => c.Edits ?? []));
        var entry = await repo.GetEntry(mergedEntryId) ?? throw NotFoundException.ForType<Entry>(mergedEntryId);
        return [entry, .. await repo.GetEntriesByIds([.. undo.OtherEntryIds])];
    }

    /// <returns>no changes if the entry isn't merged any more</returns>
    /// <exception cref="NotFoundException">it was deleted, not merged</exception>
    internal async Task<(IChange[] Changes, IReadOnlySet<Guid> OtherEntryIds)> PlanUndo(Guid mergedEntryId)
    {
        var entry = await dataModel.GetLatest<Entry>(mergedEntryId) ?? throw NotFoundException.ForType<Entry>(mergedEntryId);
        if (entry.DeletedAt is null) return ([], new HashSet<Guid>());
        if (entry.Merged is not { } merged) throw NotFoundException.ForType<Entry>(mergedEntryId);
        await using var repo = await repoFactory.CreateRepoAsync();
        await using var before = await dataModel.OpenBeforeCommit(merged.CommitId) ?? throw new InvalidOperationException("Nothing comes before the merge");
        await using var after = await dataModel.OpenAtCommit(merged.CommitId);
        var undo = new EntryMergeUndo(dataModel, repo, before, after, entry, await CustomTexts(repo));
        return (await undo.Plan(), await undo.GetOtherEntries());
    }
}
