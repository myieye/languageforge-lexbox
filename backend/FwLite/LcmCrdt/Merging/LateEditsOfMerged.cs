using System.Text.Json.Serialization;
using LcmCrdt.Changes;
using LcmCrdt.Changes.Merging;
using LcmCrdt.Data;
using LcmCrdt.Harmony;
using LcmCrdt.MiniLcmImp;
using LcmCrdt.Utils;
using Microsoft.EntityFrameworkCore;
using SIL.Harmony;
using SIL.Harmony.Changes;
using SIL.Harmony.Core;
using SIL.Harmony.Db;

namespace LcmCrdt.Merging;

/// <param name="Edits">what to tell the user</param>
/// <param name="ChangedEntryIds">what was written to</param>
public record LateEditsTaken(LateEdits[] Edits, Guid[] ChangedEntryIds);

/// <summary>What somebody wrote in an entry, or in a sense of it, without knowing that it had been merged</summary>
/// <param name="EntryId">what it is in now</param>
/// <param name="Headword">of the merged entry</param>
/// <param name="TakenAlong">whether something of it is in that now</param>
/// <param name="LeftOut">what has no place there</param>
public record LateEdits(Guid MergedEntryId, Guid EntryId, string Headword, bool TakenAlong, LeftOutEdit[] LeftOut);

/// <param name="Text">null for a recording</param>
public record LeftOutEdit(LeftOutEditKind Kind, string? Text);

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum LeftOutEditKind
{
    LexemeForm,
    PartOfSpeech,
    Recording,
}

/// <summary>
/// Senses, examples, comments, links and lists that arrive at a merged entry or sense follow the merge by themselves. Its own texts stay with it, where nobody sees them.
/// This writes them into what it was merged into, with ordinary edits that every app version reads.
/// </summary>
/// <remarks>Only the device that sends its half later does something: the author of the other half can't have known it.</remarks>
public class LateEditsOfMerged(DataModel dataModel, IDbContextFactory<LcmCrdtDbContext> dbContextFactory, HarmonyChangeWriter changeWriter, CrdtMergeApi mergeApi)
{
    /// <summary>Call it after a sync, and sync again when it changed anything.</summary>
    /// <param name="sent">In a project on Lexbox, commits without a sync date count as sent too: a sync may have been interrupted before this could run</param>
    public async Task<LateEditsTaken> TakeAlong(IReadOnlyCollection<Commit> received, IReadOnlyCollection<Commit> sent)
    {
        if (changeWriter.ProjectData.IsReadonly) return new([], []);
        await using var db = await dbContextFactory.CreateDbContextAsync();
        if (changeWriter.ProjectData.OriginDomain is not null)
        {
            var unsyncedIds = db.Database.SqlQuery<Guid>($"SELECT Id AS Value FROM Commits WHERE json_extract(Metadata, '$.ExtraMetadata.SyncDate') IS NULL");
            sent = [.. sent.UnionBy(await db.Set<Commit>().AsNoTracking().Include(c => c.ChangeEntities).Where(c => unsyncedIds.Contains(c.Id)).ToArrayAsync(), c => c.Id)];
        }

        var (sentById, receivedById, sentIds) = (ByEditedId(sent), ByEditedId(received), sent.Select(c => c.Id).ToHashSet());
        var editedIds = sentById.Select(c => c.Key).Union(receivedById.Select(c => c.Key)).ToArray();
        // One parameter: SQLite allows no more than 32,766, and a sync can bring a whole dictionary
        var goneIds = await db.Set<ObjectSnapshot>().Where(s => EF.Parameter(editedIds).Contains(s.EntityId) && s.EntityIsDeleted).Select(s => s.EntityId).Distinct().ToArrayAsync();
        List<LateEdits> late = [];
        foreach (var id in goneIds.Order())
        {
            if (await dataModel.GetLatest<IObjectWithId>(id) is not IMergeable { Merged: { IsDeletedToo: false } merged } obj) continue;
            var merge = await db.Set<Commit>().AsNoTracking().SingleAsync(c => c.Id == merged.CommitId);
            var isMergeSent = sentIds.Contains(merge.Id);
            Commit[] commits =
            [
                .. sentById[id].Where(c => !isMergeSent || c.CompareKey.CompareTo(merge.CompareKey) > 0),
                // An older app leaves this to whoever merged the two
                .. receivedById[id].Where(c => isMergeSent || (merge.ClientId == changeWriter.ProjectData.ClientId && c.ChangeEntities.Any(e => e.AuthoredModelVersion < LcmCrdtKernel.LinksModelVersion))),
            ];
            // Came with an earlier sync that couldn't send the merge
            if (isMergeSent) commits = [.. commits, .. (await db.Set<Commit>().AsNoTracking().Where(c => c.ChangeEntities.Any(e => e.EntityId == id)).ToArrayAsync()).Where(c => !sentIds.Contains(c.Id) && c.SyncDate() > merge.DateTime)];
            commits = [.. commits.Where(c => c.Id != merge.Id).DistinctBy(c => c.Id).OrderBy(c => c.CompareKey)];
            if (commits.Length == 0) continue;
            var edits = obj switch
            {
                Entry entry => await TakeAlong(entry, merge, commits),
                Sense sense => await TakeAlong(sense, merge, commits),
                _ => null
            };
            if (edits is not null) late.Add(edits);
        }

        var changedIds = late.Where(l => l.TakenAlong).Select(l => l.EntryId).ToHashSet();
        // First what both have edited, which is hardly ever anything
        foreach (var id in sentById.Select(c => c.Key).Where(receivedById.Contains).Except(goneIds).Order())
        {
            if (await dataModel.GetLatest<IObjectWithId>(id) is not IMergeable { DeletedAt: null, MergedHere: not null } into) continue;
            var (own, others) = (sentById[id].OrderBy(c => c.CompareKey).ToArray(), receivedById[id].ToArray());
            var changedId = into switch
            {
                Entry entry => await KeepBesideMerged(entry, own, others),
                Sense sense => await KeepBesideMerged(sense, own, others),
                _ => null
            };
            if (changedId is { } entryId) changedIds.Add(entryId);
        }
        return new([.. late], [.. changedIds]);
    }

    /// <summary>Also by what a merge or undo gave a chosen text, and by the senses that a merge combined</summary>
    private static ILookup<Guid, Commit> ByEditedId(IEnumerable<Commit> commits) => commits
        .SelectMany(c => c.ChangeEntities.Where(e => e.Change.EntityType == typeof(Entry) || e.Change.EntityType == typeof(Sense))
            .SelectMany(e => MiniLcmRepository.EditsOf(e.Change).Select(edit => edit.EntityId).Prepend(e.EntityId)
                .Concat((e.Change as MergeChange<Entry>)?.CombinedSenses?.Select(combined => combined.SenseId) ?? [])).Distinct(), (Commit, Id) => (Commit, Id))
        .ToLookup(c => c.Id, c => c.Commit);

    private async Task<LateEdits?> TakeAlong<T>(T merged, Commit merge, Commit[] commits) where T : class, IMergeable
    {
        // Only what these commits changed: whoever merged the two has decided about the rest
        var (old, edited) = (New<T>(), New<T>());
        var partOfSpeech = (IsChanged: false, Old: (Guid?)null);
        var now = Texts(merged);
        HashSet<TextKey> changed = [];
        foreach (var commit in commits)
        {
            if (await dataModel.GetBeforeCommit<T>(commit.Id, merged.Id) is not { } stateBefore) continue;
            var stateAfter = await dataModel.GetAtCommit<T>(commit.Id, merged.Id);
            var (before, after) = (Texts(stateBefore), Texts(stateAfter));
            foreach (var key in before.Keys.Union(after.Keys).Where(key => !Equals(before.GetValueOrDefault(key), after.GetValueOrDefault(key)) && changed.Add(key)))
            {
                if (before.TryGetValue(key, out var text)) Set(old, key, text);
                if (now.TryGetValue(key, out var textNow)) Set(edited, key, textNow);
            }
            if (!partOfSpeech.IsChanged && (stateBefore, stateAfter) is (Sense senseBefore, Sense senseAfter) && senseBefore.PartOfSpeechId != senseAfter.PartOfSpeechId)
                partOfSpeech = (true, senseBefore.PartOfSpeechId);
        }

        var intoId = (await mergeApi.GetMergedInto([merged.Id])).GetValueOrDefault(merged.Id);
        var intoBefore = await dataModel.GetBeforeCommit<T>(merge.Id, intoId) ?? New<T>();
        List<LeftOutEdit> leftOut = [];
        var entryId = await Write<T>(intoId, (into, result, singleTexts) =>
        {
            CarryOver(old, edited, intoBefore, into, result, singleTexts);
            var (own, texts) = (Texts(into), Texts(result));
            foreach (var (key, text) in Texts(edited))
            {
                if (key.Ws.IsAudio && key.CustomField is null && !Equals(texts.GetValueOrDefault(key), text)) leftOut.Add(new(LeftOutEditKind.Recording, null));
                if (key.Field == nameof(Entry.LexemeForm) && !key.Ws.IsAudio && !MergedTexts.HasPart(Plain(own.GetValueOrDefault(key)), Plain(text))) leftOut.Add(new(LeftOutEditKind.LexemeForm, Plain(text)));
            }
            if (partOfSpeech.IsChanged && (merged, intoBefore, result) is (Sense { PartOfSpeechId: { } newId } sense, Sense senseBefore, Sense intoSense) && newId != intoSense.PartOfSpeechId)
            {
                // The same rule as for a text: in place of the one that came with the merge
                if (intoSense.PartOfSpeechId is null || (intoSense.PartOfSpeechId == partOfSpeech.Old && senseBefore.PartOfSpeechId is null)) intoSense.PartOfSpeechId = newId;
                else leftOut.Add(new(LeftOutEditKind.PartOfSpeech, sense.PartOfSpeech?.Name.Values.Values.FirstOrDefault(name => !string.IsNullOrEmpty(name))));
            }
        });
        if (entryId.InEntry is not { } inEntry || (!entryId.IsChanged && leftOut.Count == 0)) return null;
        var mergedEntryId = merged is Sense s ? s.EntryId : merged.Id;
        return new(mergedEntryId, inEntry, (await dataModel.GetLatest<Entry>(mergedEntryId))?.Headword() ?? Entry.UnknownHeadword, entryId.IsChanged, [.. leftOut]);
    }

    /// <summary>
    /// This device sent a text of the one that stays, and received one that has a text of what was merged into it, written by somebody who didn't know the first.
    /// Of two edits the later one wins, and this puts the other one beside it.
    /// </summary>
    /// <param name="own">what this device sent about it</param>
    /// <param name="others">what it received about it</param>
    /// <returns>the entry, if anything had to change</returns>
    private async Task<Guid?> KeepBesideMerged<T>(T into, Commit[] own, Commit[] others) where T : class, IMergeable
    {
        if (await dataModel.GetBeforeCommit<T>(own[0].Id, into.Id) is not { } stateBefore) return null;
        var (before, written, now) = (Texts(stateBefore), Texts(await dataModel.GetAtCommit<T>(own[^1].Id, into.Id)), Texts(into));
        List<(Dictionary<TextKey, object> Before, Dictionary<TextKey, object> After)> replaced = [];
        foreach (var commit in others.Where(c => c.CompareKey.CompareTo(own[0].CompareKey) < 0))
        {
            if (await dataModel.GetBeforeCommit<T>(commit.Id, into.Id) is { } state) replaced.Add((Texts(state), Texts(await dataModel.GetAtCommit<T>(commit.Id, into.Id))));
        }
        List<Dictionary<TextKey, object>> merged = [];
        foreach (var id in into.MergedHere!)
        {
            if (await dataModel.GetLatest<T>(id) is { } other) merged.Add(Texts(other));
        }

        var (old, edited) = (New<T>(), New<T>());
        foreach (var (key, text) in written)
        {
            var (textBefore, textNow) = (before.GetValueOrDefault(key), now.GetValueOrDefault(key));
            if (Equals(text, textBefore)) continue;
            foreach (var part in merged.Select(texts => texts.GetValueOrDefault(key)).OfType<object>())
            {
                if (Equals(text, textNow))
                {
                    // The own edit replaced one that brought the part
                    if (!HasPart(before, part) || !replaced.Any(r => !HasPart(r.Before, part) && HasPart(r.After, part)) || HasPart(now, part)) continue;
                    Set(edited, key, part);
                }
                else
                {
                    // Or the other way round. When that changed more than adding the part, somebody chose the text
                    if (!MergedTexts.HasInstead(Plain(textNow), Plain(part), Plain(textBefore)) || HasPart(now, text)) continue;
                    if (textBefore is not null) Set(old, key, textBefore);
                    Set(edited, key, text);
                }
                break;
            }

            bool HasPart(Dictionary<TextKey, object> texts, object part) => MergedTexts.HasPart(Plain(texts.GetValueOrDefault(key)), Plain(part));
        }
        if (Texts(edited).Count == 0) return null;
        var entry = await Write<T>(into.Id, (current, result, singleTexts) => CarryOver(old, edited, New<T>(), current, result, singleTexts));
        return entry.IsChanged ? entry.InEntry : null;
    }

    /// <param name="change">gets it as it is, a copy to change, and the custom fields with room for one text</param>
    /// <returns>the entry it is in, or null when it is gone</returns>
    private async Task<(Guid? InEntry, bool IsChanged)> Write<T>(Guid id, Action<T, T, IReadOnlySet<Guid>> change) where T : class, IMergeable
    {
        await using var db = await dbContextFactory.CreateDbContextAsync();
        var singleTexts = await db.Set<CustomFieldDefinition>().Where(f => f.Type == CustomFieldType.SingleText).Select(f => f.Id).ToHashSetAsync();
        return await changeWriter.SaveTogether<(Guid?, bool)>(async () =>
        {
            if (await dataModel.GetLatest<T>(id) is not { DeletedAt: null } now) return (null, false);
            var result = (T)(object)(now switch { Entry entry => entry.Copy(), Sense sense => sense.Copy(), _ => throw new NotSupportedException($"{typeof(T).Name} can't be merged") });
            foreach (var o in new[] { now, result }) ((IHasCustomFields)o).CustomFields ??= new();
            change(now, result, singleTexts);
            IChange[] edits = (now, result) switch
            {
                (Entry before, Entry after) => [.. EntryMerge.Edits(before, after), .. CustomTexts(before, after)],
                (Sense before, Sense after) => [.. EntryMerge.Edits(before, after), .. CustomTexts(before, after)],
                _ => []
            };
            if (edits.Length > 0) await mergeApi.AddEdits(edits);
            return (now is Sense { EntryId: var entryId } ? entryId : id, edits.Length > 0);
        });

        static IEnumerable<IChange> CustomTexts<TOwner>(TOwner before, TOwner after) where TOwner : class, IObjectWithId, IHasCustomFields =>
            CustomFieldValues.Diff(before.CustomFields, after.CustomFields).Select(t => new SetCustomFieldTextChange<TOwner>(before.Id, t.FieldId, t.Ws, t.Text));
    }

    private static void CarryOver<T>(T old, T edited, T intoBefore, T into, T result, IReadOnlySet<Guid> singleTexts)
    {
        switch (old, edited, intoBefore, into, result)
        {
            case (Entry o, Entry e, Entry b, Entry i, Entry r): MergedTexts.CarryOver(new(o, e), new(WithCustomFields(b), i, r, b), singleTexts, withCitationForms: true); break;
            case (Sense o, Sense e, Sense b, Sense i, Sense r): MergedTexts.CarryOver(new(o, e), new(WithCustomFields(b), i, r, b), singleTexts); break;
        }

        static TOwner WithCustomFields<TOwner>(TOwner o) where TOwner : IHasCustomFields
        {
            o.CustomFields ??= new();
            return o;
        }
    }

    private static T New<T>() => (T)(object)(typeof(T) == typeof(Entry) ? new Entry { CustomFields = new() } : new Sense { CustomFields = new() });

    private record struct TextKey(string Field, Guid? CustomField, WritingSystemId Ws);

    /// <summary>All its own texts, as string or <see cref="RichString"/></summary>
    private static Dictionary<TextKey, object> Texts<T>(T o)
    {
        Dictionary<TextKey, object> texts = [];
        switch (o)
        {
            case Entry entry:
                Add(nameof(Entry.LexemeForm), entry.LexemeForm.Values);
                Add(nameof(Entry.CitationForm), entry.CitationForm.Values);
                Add(nameof(Entry.Note), entry.Note);
                Add(nameof(Entry.LiteralMeaning), entry.LiteralMeaning);
                break;
            case Sense sense:
                Add(nameof(Sense.Gloss), sense.Gloss.Values);
                Add(nameof(Sense.Definition), sense.Definition);
                break;
        }
        foreach (var (fieldId, values) in (o as IHasCustomFields)?.CustomFields?.Texts ?? []) Add(nameof(IHasCustomFields.CustomFields), values, fieldId);
        return texts;

        void Add<TText>(string field, IDictionary<WritingSystemId, TText> values, Guid? customField = null) where TText : class
        {
            foreach (var (ws, text) in values)
            {
                if (Plain(text) != "") texts[new(field, customField, ws)] = text;
            }
        }
    }

    private static void Set<T>(T o, TextKey key, object text)
    {
        switch (key.Field, o)
        {
            case (nameof(Entry.LexemeForm), Entry entry): entry.LexemeForm[key.Ws] = (string)text; break;
            case (nameof(Entry.CitationForm), Entry entry): entry.CitationForm[key.Ws] = (string)text; break;
            case (nameof(Entry.Note), Entry entry): entry.Note[key.Ws] = (RichString)text; break;
            case (nameof(Entry.LiteralMeaning), Entry entry): entry.LiteralMeaning[key.Ws] = (RichString)text; break;
            case (nameof(Sense.Gloss), Sense sense): sense.Gloss[key.Ws] = (string)text; break;
            case (nameof(Sense.Definition), Sense sense): sense.Definition[key.Ws] = (RichString)text; break;
            case (nameof(IHasCustomFields.CustomFields), IHasCustomFields owner):
                var texts = owner.CustomFields!.Texts;
                if (!texts.TryGetValue(key.CustomField!.Value, out var values)) texts[key.CustomField.Value] = values = new();
                values[key.Ws] = (RichString)text;
                break;
        }
    }

    private static string Plain(object? text) => text switch { RichString rich => rich.GetPlainText(), string plain => plain, _ => "" };
}
