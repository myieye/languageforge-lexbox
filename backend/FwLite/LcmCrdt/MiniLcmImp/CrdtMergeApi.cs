using LcmCrdt.Changes;
using LcmCrdt.Data;
using LcmCrdt.Harmony;
using LcmCrdt.Merging;
using LinqToDB.EntityFrameworkCore;
using MiniLcm.Exceptions;
using SIL.Harmony;
using SIL.Harmony.Changes;

namespace LcmCrdt.MiniLcmImp;

public class CrdtMergeApi(MiniLcmRepositoryFactory repoFactory, HarmonyChangeWriter harmonyChangeWriter, DataModel dataModel)
{
    public async Task<Entry> MergeEntries(Entry source, Entry target, Entry result, IReadOnlyDictionary<Guid, Guid>? combinedSenses = null, bool customTextsChosen = false)
    {
        await using var repo = await repoFactory.CreateRepoAsync();
        var contents = await repo.GetContents(source.Id, target.Id);
        foreach (var id in new[] { source.Id, target.Id })
        {
            if (contents.Entries.All(e => e.Id != id)) throw NotFoundException.ForType<Entry>(id);
        }
        // Someone may have deleted or moved one since the user saw it
        foreach (var id in combinedSenses?.SelectMany(c => new[] { c.Key, c.Value }) ?? [])
        {
            if (contents.Senses.All(s => s.Id != id)) throw NotFoundException.ForType<Sense>(id);
        }
        // What becomes part of another sense keeps its own values, for an undo
        var remaining = result.Senses.Where(s => combinedSenses?.ContainsKey(s.Id) is not true);

        await AddUsersCommit(repo, [
            .. EntryMerge.MergeEntries(contents, source.Id, target.Id, combinedSenses),
            .. ChosenValues(source, target, result with { Senses = [.. remaining] }),
            .. (await CustomTexts(repo)).MergeEntries(contents, source, target, result, combinedSenses, customTextsChosen)
        ], target);
        return await repo.GetEntry(target.Id) ?? throw NotFoundException.ForType<Entry>(target.Id);
    }

    /// <summary>With a <see cref="LexemeFormEdit"/> if it changes one. The sync writes its merges without it</summary>
    /// <param name="shown">an entry as the user saw it; the others are read now</param>
    private async Task AddUsersCommit(MiniLcmRepository repo, IChange[] changes, Entry? shown = null)
    {
        var editedIds = changes.OfType<JsonPatchChange<Entry>>().Where(c => LexemeFormEdit.IsIn(c.PatchDocument)).Select(c => c.EntityId).Distinct().ToArray();
        if (editedIds.Length == 0)
        {
            await harmonyChangeWriter.AddCommit(changes);
            return;
        }
        Dictionary<Guid, LexemeFormEdit.Form> forms = [];
        foreach (var id in editedIds)
        {
            var entry = shown?.Id == id ? shown : await repo.GetEntry(id) ?? throw NotFoundException.ForType<Entry>(id);
            forms[id] = new(entry.LexemeForm, entry.MorphType);
        }
        await harmonyChangeWriter.AddCommit(changes, new LexemeFormEdit(await repo.GetNewestFieldWorksCommitId(), forms).AddTo);
    }

    private static async Task<CustomTextMerge> CustomTexts(MiniLcmRepository repo) => new(await repo.CustomFieldDefinitions.ToArrayAsyncEF());

    /// <summary>Only what differs from what the user saw, so that somebody else's edit since then stays</summary>
    private static IEnumerable<IChange> ChosenValues(Entry source, Entry target, Entry result)
    {
        // The merge doesn't change the number
        foreach (var change in EntryMerge.Edits(target, result with { HomographNumber = target.HomographNumber })) yield return change;
        foreach (var sense in result.Senses)
        {
            if (target.Senses.Concat(source.Senses).FirstOrDefault(s => s.Id == sense.Id) is not { } before) continue;
            foreach (var change in EntryMerge.Edits(before, sense)) yield return change;
        }
    }

    /// <summary>
    /// The same merge as somebody made it in FieldWorks: without checks or chosen values, because the sync brings those.
    /// Only when both entries exist here, and with those combined senses that do.
    /// </summary>
    /// <returns>whether there was anything to merge</returns>
    public async Task<bool> SubmitMergeEntries(Guid sourceId, Guid targetId, IReadOnlyDictionary<Guid, Guid> combinedSenses)
    {
        await using var repo = await repoFactory.CreateRepoAsync();
        var contents = await repo.GetContents(sourceId, targetId);
        if (sourceId == targetId || contents.Entries.Length != 2) return false;
        var senseIds = contents.Senses.Select(s => s.Id).ToHashSet();
        var combined = combinedSenses.Where(c => senseIds.Contains(c.Key) && senseIds.Contains(c.Value)).ToDictionary();
        await harmonyChangeWriter.AddCommit(EntryMerge.MergeEntries(contents, sourceId, targetId, combined));
        // It stays when one of its links would close a loop. That link must go in any case
        if (await repo.GetEntry(sourceId) is not null) await harmonyChangeWriter.AddChange(new DeleteChange<Entry>(sourceId));
        return true;
    }

    /// <inheritdoc cref="SubmitMergeEntries"/>
    public async Task<bool> SubmitCombineSenses(Guid senseId, Guid intoId)
    {
        await using var repo = await repoFactory.CreateRepoAsync();
        if (senseId == intoId || await repo.GetSense(senseId) is not { } sense || await repo.GetSense(intoId) is not { } into) return false;
        await harmonyChangeWriter.AddCommit(EntryMerge.CombineSenses(await repo.GetContents(sense.EntryId, into.EntryId), senseId, intoId));
        return true;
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
            var intoId = id;
            while (await dataModel.GetLatest<IObjectWithId>(intoId) is IMergeable { DeletedAt: not null, MergedIntoId: { } next }) intoId = next;
            if (intoId != id) merged[id] = intoId;
        }
        return merged;
    }

    /// <returns>null if it doesn't exist, or was deleted without being merged</returns>
    public async Task<T?> GetEvenIfMerged<T>(Guid id) where T : class, IMergeable =>
        await dataModel.GetLatest<T>(id) is { } latest && (latest.DeletedAt is null || latest.MergedIntoId is not null) ? latest : null;

    /// <summary>
    /// The custom texts of a merged entry or sense that its merge didn't take along, because its author's app didn't know the field or the text yet.
    /// Whoever knew them has written them, or something else, in the merge.
    /// </summary>
    /// <returns>what to set on the one it is in now</returns>
    public async Task<CustomFieldText[]> FindCustomTextsLeftBehind<T>(Guid mergedId, T into) where T : class, IMergeable, IHasCustomFields
    {
        if (await dataModel.GetLatest<T>(mergedId) is not { MergedIntoId: { } intoId, MergedInCommitId: { } commitId, CustomFields.Texts.Count: > 0 } merged) return [];
        await using var repo = await repoFactory.CreateRepoAsync();
        var customTexts = await CustomTexts(repo);
        var missing = customTexts.Missing(merged, into);
        if (missing.Length == 0) return [];
        await using var after = await dataModel.OpenAtCommit(commitId);
        if (await after.Get<T>(intoId) is not { } intoThen) return [];
        var missingThen = customTexts.Missing(merged, intoThen).Select(t => t.FieldId).ToHashSet();
        missingThen.ExceptWith(await repo.GetCustomFieldsSetBy(commitId, intoId));
        return [.. missing.Where(t => missingThen.Contains(t.FieldId) && !WasJoinedSince(t))];

        bool WasJoinedSince(CustomFieldText text) => CustomTextMerge.HasWords(into, merged, text) && !CustomTextMerge.HasWords(intoThen, merged, text);
    }

    /// <summary>Whether an entry or sense was ever merged into this one</summary>
    public async Task<bool> HasMerged(Guid id)
    {
        await using var repo = await repoFactory.CreateRepoAsync();
        return (await repo.GetMergedInto(id)).Length > 0;
    }

    public async Task<Entry[]> UndoMergeEntries(Guid mergedEntryId)
    {
        var undo = await PlanUndo(mergedEntryId);
        await using var repo = await repoFactory.CreateRepoAsync();
        if (undo.Changes.Length > 0) await AddUsersCommit(repo, undo.Changes);
        var entry = await repo.GetEntry(mergedEntryId) ?? throw NotFoundException.ForType<Entry>(mergedEntryId);
        return [entry, .. await repo.GetEntriesByIds([.. undo.OtherEntryIds])];
    }

    /// <returns>no changes if the entry isn't merged any more</returns>
    /// <exception cref="NotFoundException">it was deleted, not merged</exception>
    internal async Task<(IChange[] Changes, IReadOnlySet<Guid> OtherEntryIds)> PlanUndo(Guid mergedEntryId)
    {
        var entry = await dataModel.GetLatest<Entry>(mergedEntryId) ?? throw NotFoundException.ForType<Entry>(mergedEntryId);
        if (entry.DeletedAt is null) return ([], new HashSet<Guid>());
        if (entry.MergedInCommitId is not { } commitId) throw NotFoundException.ForType<Entry>(mergedEntryId);
        await using var repo = await repoFactory.CreateRepoAsync();
        await using var before = await dataModel.OpenBeforeCommit(commitId) ?? throw new InvalidOperationException("Nothing comes before the merge");
        await using var after = await dataModel.OpenAtCommit(commitId);
        await using var undo = new EntryMergeUndo(dataModel, repo, before, after, entry, await CustomTexts(repo));
        return await undo.Plan();
    }
}
