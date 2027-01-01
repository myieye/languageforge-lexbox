using FwDataMiniLcmBridge.Api;
using LcmCrdt;
using LexCore.Sync;
using Microsoft.Extensions.Logging;
using MiniLcm;
using MiniLcm.Models;
using MiniLcm.SyncHelpers;

namespace FwLiteProjectSync;

/// <summary>
/// FieldWorks can swap the lexeme form with an allomorph. A change in FW Lite only says "set the lexeme form to X", so without this,
/// one that was typed before the swap was seen would overwrite the form that took its place.
/// For words that were swapped, <see cref="LexemeFormHistory"/> finds out which form each change was meant for. Then
/// the lexeme form in Lite becomes what it would be without the changes that were meant for other forms, and those are written to
/// their own form in FieldWorks, but only over the text that Lite last had for it.
/// All other words are left to the normal sync.
/// </summary>
/// <param name="crdtApi">Where to write to: <paramref name="crdt"/> with validation, and recording in a dry run</param>
/// <param name="dryRun">Null if this isn't a dry run. Nothing is written to FieldWorks in one.</param>
internal class LexemeFormSwaps(CrdtMiniLcmApi crdt, IMiniLcmApi crdtApi, FwDataMiniLcmApi fwdata, RecordingMiniLcmApi? dryRun, ILogger logger)
{
    private readonly Dictionary<Guid, SwappedLexemeForm> _swapped = [];

    /// <summary>For the next snapshot. Call this when everything is merged, because the sync can create lexeme forms in FieldWorks.</summary>
    public LexemeFormRecord GetRecord()
    {
        var current = fwdata.GetLexemeFormIds();
        return new(current, fwdata.GetAllomorphIds(), _swapped
            .Where(s => current.TryGetValue(s.Key, out var form) && s.Value.Periods[^1].FormId == form)
            .ToDictionary());
    }

    /// <returns>The entries of the snapshot. Those that were swapped since have the new lexeme form, which Lite has then as well.</returns>
    public async Task<(Entry[] SnapshotEntries, SyncResult Changes)> Sync(ProjectSnapshot snapshot)
    {
        var result = new SyncResult(0, 0);
        if (snapshot.LexemeForms is not { } record) return (snapshot.Entries, result);

        var current = fwdata.GetLexemeFormIds();
        var words = record.Current
            .Where(form => current.TryGetValue(form.Key, out var now) && (now != form.Value || record.Swapped.ContainsKey(form.Key)))
            .Select(form => form.Key)
            .ToArray();
        if (words is []) return (snapshot.Entries, result);

        var allomorphs = record.Allomorphs.ToHashSet();
        var changes = await crdt.GetEntryChanges(words);
        var snapshotEntries = snapshot.Entries.ToDictionary(e => e.Id);
        // Where FieldWorks still has the words that were merged in Lite, and with that their headwords
        var headwords = (await crdt.Merges.GetMergedInto(current.Keys)).ToLookup(m => m.Value, m => fwdata.GetFormText(current[m.Key]));
        foreach (var entryId in words)
        {
            // Not in Lite any more: the sync deletes it in FieldWorks
            if (!snapshotEntries.TryGetValue(entryId, out var before) || await crdt.GetEntry(entryId) is not { } lite) continue;

            var (was, now) = (record.Current[entryId], current[entryId]);
            var swapped = record.Swapped.GetValueOrDefault(entryId) ?? new([new(was, null)], [], []);
            // When a stem becomes an affix or the other way round, FieldWorks replaces the object, because the two are different kinds.
            // If its text was changed as well, that can't be told from a new allomorph that was swapped in, so then it counts as another form.
            if (was != now && fwdata.GetFormText(was) is null && !allomorphs.Contains(now)
                && LexemeFormHistory.AreEqual(fwdata.GetFormText(now)!, before.LexemeForm))
            {
                swapped = swapped with { Periods = [.. swapped.Periods.Select(p => p.FormId == was ? p with { FormId = now } : p)] };
                was = now;
            }
            if (was == now && swapped.Periods.Length == 1) continue;

            if (await LexemeFormHistory.Read(crdt, entryId, swapped, changes[entryId]) is not { } history)
            {
                logger.LogWarning("The history of entry {EntryId} lacks a commit that its lexeme form record names, its earlier forms are forgotten", entryId);
                continue;
            }

            var texts = new Dictionary<Guid, MultiString>(swapped.Texts);
            if (was != now) texts[was] = before.LexemeForm;
            foreach (var formId in texts.Keys.ToArray())
            {
                var (delivered, changesInForm) = Deliver(entryId, formId, texts[formId], history.LexemeForm(formId), [.. headwords[entryId].OfType<MultiString>()]);
                texts[formId] = delivered;
                result = result with { FwdataChanges = result.FwdataChanges + changesInForm };
            }

            if (was != now)
            {
                var fwEntry = (await fwdata.GetEntry(entryId))!;
                // Also if nothing changes, so that devices can note that they have seen the swap
                await SetLexemeForm(lite, fwEntry.LexemeForm, fwEntry.MorphType);
                var commit = (await crdt.GetNewestCommitId())!.Value;
                swapped = swapped with { Periods = [.. swapped.Periods, new(now, commit)] };
                // Swapped back
                if (texts.Remove(now) && LexemeFormHistory.AreEqual(history.LexemeForm(now), fwEntry.LexemeForm) && history.MorphType(now) == fwEntry.MorphType)
                    swapped = swapped with { Restored = [.. swapped.Restored, commit] };
                result = result with { CrdtChanges = result.CrdtChanges + 1 };
                snapshotEntries[entryId] = before with { LexemeForm = fwEntry.LexemeForm.Copy(), MorphType = fwEntry.MorphType };
            }
            else if (history.WithoutChangesOfOtherForms(lite) is var (lexemeForm, morphType))
            {
                await SetLexemeForm(lite, lexemeForm, morphType);
                swapped = swapped with { Restored = [.. swapped.Restored, (await crdt.GetNewestCommitId())!.Value] };
                result = result with { CrdtChanges = result.CrdtChanges + 1 };
            }
            _swapped[entryId] = swapped with { Texts = texts };
        }
        return ([.. snapshot.Entries.Select(e => snapshotEntries[e.Id])], result);
    }

    /// <param name="mergedHeadwords">of what was merged into the entry. FieldWorks takes these along as forms of their own, so one that was chosen for the merge mustn't replace this one</param>
    /// <returns>What Lite wanted the form to be, and the number of changes</returns>
    private (MultiString Texts, int Changes) Deliver(Guid entryId, Guid formId, MultiString before, MultiString after, MultiString[] mergedHeadwords)
    {
        var (texts, changes) = (before.Copy(), 0);
        var fwTexts = fwdata.GetFormText(formId);
        foreach (var (ws, text) in after.Values)
        {
            // Nobody can see an empty text, or that it was meant for this form, so it isn't cleared
            if (LexemeFormHistory.AreEqual(text, before[ws]) || text == "") continue;
            texts[ws] = text;
            if (mergedHeadwords.Any(headword => LexemeFormHistory.AreEqual(headword[ws], text))) continue;
            if (fwTexts is null || !LexemeFormHistory.AreEqual(fwTexts[ws], before[ws]))
            {
                logger.LogInformation("Correction of a former lexeme form of entry {EntryId} stays in the history, because FieldWorks has changed or deleted form {FormId}", entryId, formId);
                continue;
            }

            logger.LogInformation("Correction of a former lexeme form of entry {EntryId} goes to form {FormId}", entryId, formId);
            changes++;
            if (dryRun is null) fwdata.SetFormText(formId, ws, text);
            else dryRun.RunRecords.Add(new(nameof(fwdata.SetFormText), $"Set {ws} of form {formId} of entry {entryId}"));
        }
        return (texts, changes);
    }

    private async Task SetLexemeForm(Entry lite, MultiString lexemeForm, MorphTypeKind morphType)
    {
        var update = new UpdateObjectInput<Entry>();
        foreach (var ws in lite.LexemeForm.Values.Keys.Except(lexemeForm.Values.Keys))
        {
            update.Patch.Operations.Add(new("remove", $"/{nameof(Entry.LexemeForm)}/{ws}", null));
        }
        foreach (var (ws, text) in lexemeForm.Values)
        {
            update.Patch.Operations.Add(new(lite.LexemeForm.Values.ContainsKey(ws) ? "replace" : "add", $"/{nameof(Entry.LexemeForm)}/{ws}", null, text));
        }
        update.Patch.Replace(e => e.MorphType, morphType);
        await crdtApi.SubmitUpdateEntry(lite.Id, update);
    }
}
