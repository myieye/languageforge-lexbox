using LcmCrdt.Changes;
using LcmCrdt.Changes.Entries;
using LcmCrdt.Changes.Merging;
using LcmCrdt.Data;
using MiniLcm.SyncHelpers;
using SIL.Harmony;
using SIL.Harmony.Changes;

namespace LcmCrdt.Merging;

/// <summary>
/// <see cref="UndoMergeChange{T}"/> brings back what the merge moved. This puts back the texts that were chosen or joined for the result,
/// wherever they are still as the commit of the merge left them. Later edits stay, except what <see cref="LateEditsOfMerged"/> took along:
/// the one that comes back has that itself.
/// </summary>
internal class EntryMergeUndo(DataModel dataModel, MiniLcmRepository repo, ModelAtCommit before, ModelAtCommit after, Entry merged, CustomTextMerge customTexts)
{
    private readonly MergedInto _merge = merged.Merged!;

    public async Task<IChange[]> Plan()
    {
        List<IChange> edits = [];
        List<Guid> included = [];
        var combined = (await repo.GetMerge(merged.Id, _merge.CommitId)).CombinedSenses ?? [];
        foreach (var id in (await GetEditedIds()).Union([_merge.IntoId]).Union(combined.Select(c => c.IntoId)))
        {
            List<Sense> senses = [];
            foreach (var c in combined.Where(c => c.IntoId == id)) senses.AddRange(await dataModel.GetLatest<Sense>(c.SenseId) is { } sense ? [sense] : []);
            IChange[] putBack = [.. await PutBack(id, senses)];
            if (putBack.Length == 0) continue;
            edits.AddRange(putBack);
            if (await dataModel.GetLatest<IObjectWithId>(id) is IMergeable { MergedHere: { } mergedHere }) included.AddRange(mergedHere);
        }
        // They may have got the types and comment of one that would have repeated them
        var variants = await before.WhereReferences(_merge.IntoId).Concat(before.WhereReferences(merged.Id))
            .Select(s => s.Entity.DbObject).OfType<Variant>().DistinctBy(v => v.Id).ToArrayAsync();
        foreach (var variant in variants) edits.AddRange(await PutBack(variant));

        List<IChange> changes = [new UndoMergeChange<Entry>(merged.Id, _merge.IntoId, [.. edits], [.. included.Where(id => id != merged.Id)])];
        // Unless somebody else had merged it before
        foreach (var id in await GetCombinedSenses())
        {
            if (await dataModel.GetLatest<Sense>(id) is { Merged: { } sense } && sense.CommitId == _merge.CommitId) changes.Add(new UndoMergeChange<Sense>(id, sense.IntoId));
        }
        return [.. changes];
    }

    /// <summary>The other entries that the undo changes</summary>
    public async Task<IReadOnlySet<Guid>> GetOtherEntries()
    {
        HashSet<Guid> ids = [_merge.IntoId, await Follow(merged.Id)];
        foreach (var id in _merge.Moved.Select(m => m.Id).Concat(await GetEditedIds()))
        {
            if (await dataModel.GetLatest<IObjectWithId>(id) is Sense sense) ids.Add(await Follow(sense.EntryId));
        }
        ids.Remove(merged.Id);
        return ids;
    }

    /// <param name="senses">those that became part of it</param>
    private async Task<IEnumerable<IChange>> PutBack(Guid id, IReadOnlyCollection<Sense> senses)
    {
        if (await before.GetSnapshot(id) is not { EntityIsDeleted: false } old || await after.GetSnapshot(id) is not { EntityIsDeleted: false } left) return [];
        switch (old.Entity.DbObject, left.Entity.DbObject, await dataModel.GetLatest<IObjectWithId>(id))
        {
            case (Entry oldEntry, Entry leftEntry, Entry now):
            {
                var reverted = now.Copy();
                Revert(reverted.LexemeForm.Values, oldEntry.LexemeForm.Values, leftEntry.LexemeForm.Values, [merged.LexemeForm.Values.Where(t => t.Key.IsAudio).ToDictionary()]);
                Revert(reverted.CitationForm.Values, oldEntry.CitationForm.Values, leftEntry.CitationForm.Values, [merged.CitationForm.Values]);
                Revert(reverted.LiteralMeaning, oldEntry.LiteralMeaning, leftEntry.LiteralMeaning, [merged.LiteralMeaning]);
                Revert(reverted.Note, oldEntry.Note, leftEntry.Note, [merged.Note]);
                if (now.MorphType == leftEntry.MorphType) reverted.MorphType = oldEntry.MorphType;
                var others = await GetStillMerged(now);
                foreach (var other in others)
                {
                    Keep(reverted.LexemeForm, now.LexemeForm, other.LexemeForm, isJoined: false);
                    Keep(reverted.CitationForm, now.CitationForm, other.CitationForm, isJoined: false);
                    Keep(reverted.LiteralMeaning, now.LiteralMeaning, other.LiteralMeaning);
                    Keep(reverted.Note, now.Note, other.Note);
                }
                return [.. EntryMerge.Edits(now, reverted), .. customTexts.Revert(now, oldEntry, leftEntry, [merged], others)];
            }
            case (Sense oldSense, Sense leftSense, Sense now):
            {
                var reverted = now.Copy();
                var keepsTexts = await HasOneThatCantComeBack(id);
                if (keepsTexts) senses = [];
                Revert(reverted.Gloss.Values, oldSense.Gloss.Values, leftSense.Gloss.Values, [.. senses.Select(s => s.Gloss.Values)], keepsTexts);
                Revert(reverted.Definition, oldSense.Definition, leftSense.Definition, [.. senses.Select(s => s.Definition)], keepsTexts);
                if (now.PartOfSpeechId == leftSense.PartOfSpeechId || (oldSense.PartOfSpeechId is null && senses.Any(s => s.PartOfSpeechId == now.PartOfSpeechId))) reverted.PartOfSpeechId = oldSense.PartOfSpeechId;
                var others = await GetStillMerged(now);
                foreach (var other in others)
                {
                    Keep(reverted.Gloss, now.Gloss, other.Gloss);
                    Keep(reverted.Definition, now.Definition, other.Definition);
                    if (reverted.PartOfSpeechId is null && other.PartOfSpeechId == now.PartOfSpeechId) reverted.PartOfSpeechId = now.PartOfSpeechId;
                }
                return [.. EntryMerge.Edits(now, reverted), .. customTexts.Revert(now, oldSense, leftSense, [.. senses], others, keepsTexts)];
            }
            default: return [];
        }
    }

    private async Task<IEnumerable<IChange>> PutBack(Variant old)
    {
        if (await after.Get<Variant>(old.Id) is not { DeletedAt: null } left || await dataModel.GetLatest<Variant>(old.Id) is not { DeletedAt: null } now) return [];
        var reverted = now.Copy();
        Revert(reverted.Comment, old.Comment, left.Comment, []);
        var added = now.Types.Select(t => t.Id).Intersect(left.Types.Select(t => t.Id)).Except(old.Types.Select(t => t.Id)).ToHashSet();
        // "Unspecified" went when a real type came
        var replaced = now.Types.All(t => added.Contains(t.Id)) ? old.Types.Select(t => t.Id).Except(left.Types.Select(t => t.Id)) : [];
        IChange[] types = [.. added.Select(id => new RemoveVariantTypeChange(old.Id, id)), .. replaced.Select(id => new AddVariantTypeChange(old.Id, id))];
        return VariantSync.VariantDiffToUpdate(now, reverted) is { } update ? [.. types, new JsonPatchChange<Variant>(old.Id, update.Patch)] : types;
    }

    /// <summary>
    /// A sense that became part of this one comes back only if the entry it was in is there. The merged entry is, but the commit can also have
    /// merged two senses of the remaining entry, which is deleted by now, while this sense was moved elsewhere. Then its texts are only here.
    /// </summary>
    private async Task<bool> HasOneThatCantComeBack(Guid senseId)
    {
        foreach (var id in await GetCombinedSenses())
        {
            if (await after.GetSnapshot(id) is { Entity.DbObject: Sense { Merged.IntoId: var intoId } sense } && intoId == senseId && sense.EntryId != merged.Id
                && await dataModel.GetLatest<Entry>(await Follow(sense.EntryId)) is { DeletedAt: not null }) return true;
        }
        return false;
    }

    private async Task<IEnumerable<Guid>> GetCombinedSenses() =>
        (await repo.GetMerge(merged.Id, _merge.CommitId)).CombinedSenses?.Select(c => c.SenseId) ?? [];

    /// <summary>What got the texts that were chosen for the result</summary>
    private async Task<IEnumerable<Guid>> GetEditedIds() =>
        (await repo.GetMerge(merged.Id, _merge.CommitId)).Edits?.Select(c => c.EntityId).Distinct() ?? [];

    /// <summary>What was merged into it, directly or through others, and doesn't come back with this undo</summary>
    private async Task<T[]> GetStillMerged<T>(T into) where T : class, IMergeable
    {
        List<T> still = [];
        foreach (var id in (into.MergedHere ?? []).Except(await GetCombinedSenses()).Where(id => id != merged.Id))
        {
            foreach (var mergedId in new[] { id }.Concat(await EntryMerge.AllMergedInto(dataModel, [id])))
            {
                if (await dataModel.GetLatest<T>(mergedId) is { } other) still.Add(other);
            }
        }
        return [.. still];
    }

    /// <summary>A text that the undo takes away, but that another merged one has too, which stays</summary>
    private static void Keep(MultiString reverted, MultiString now, MultiString other, bool isJoined = true)
    {
        foreach (var (ws, text) in other.Values)
        {
            if (string.IsNullOrEmpty(text) || !MergedTexts.HasPart(now[ws], text)) continue;
            if (reverted[ws] == "") reverted[ws] = text;
            else if (isJoined && !MergedTexts.HasPart(reverted[ws], text)) reverted[ws] = $"{reverted[ws]}; {text}";
        }
    }

    /// <inheritdoc cref="Keep(MultiString, MultiString, MultiString, bool)"/>
    internal static void Keep(RichMultiString reverted, RichMultiString now, RichMultiString other)
    {
        var kept = new RichMultiString(other.Where(t => now.TryGetValue(t.Key, out var text) && !t.Value.IsEmpty && MergedTexts.HasPart(text.GetPlainText(), t.Value.GetPlainText())).ToDictionary());
        foreach (var (ws, text) in JoinedTexts.Join(reverted, kept)) reverted[ws] = text;
    }

    private ValueTask<Guid> Follow(Guid id) => Merges.Follow(id, async current => (await dataModel.GetLatest<IObjectWithId>(current) as IMergeable)?.Merged?.IntoId);

    /// <summary>Each text that the merge changed, and nobody since</summary>
    /// <param name="merged">those of what comes back: a text that differs only by one of these has it from there</param>
    /// <param name="onlyMissing">only those that the merge took out</param>
    internal static void Revert<T>(IDictionary<WritingSystemId, T> now, IDictionary<WritingSystemId, T> old, IDictionary<WritingSystemId, T> left, IReadOnlyCollection<IDictionary<WritingSystemId, T>> merged, bool onlyMissing = false) where T : class
    {
        foreach (var ws in old.Keys.Union(left.Keys).Union(merged.SelectMany(m => m.Keys)).ToArray())
        {
            var (oldText, leftText, nowText) = (Text(old), Text(left), Text(now));
            if (onlyMissing && leftText is not null) continue;
            if (Equals(oldText, nowText) || !(Equals(nowText, leftText) || merged.Any(m => MergedTexts.HasInstead(Plain(nowText), Plain(Text(m)), Plain(leftText))))) continue;
            if (oldText is null) now.Remove(ws);
            else now[ws] = oldText;

            T? Text(IDictionary<WritingSystemId, T> texts) => texts.TryGetValue(ws, out var text) ? text : null;
        }

        static string Plain(T? text) => text switch { RichString rich => rich.GetPlainText(), string plain => plain, _ => "" };
    }
}
