using System.Text.Json.Serialization;
using LcmCrdt.Changes;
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
public class LateEditsOfMerged(DataModel dataModel, IDbContextFactory<LcmCrdtDbContext> dbContextFactory, HarmonyChangeWriter changeWriter, CrdtMergeApi mergeApi)
{
    /// <summary>
    /// Call it after a sync, and sync again when it returns anything. Only the device that sends its half later does something: the one that made the edit
    /// if the merge was there already, or the one that made the merge if the edit was. The other half's author can't have known it.
    /// </summary>
    /// <param name="sent">In a project on Lexbox, commits without a sync date count as sent too: a sync may have been interrupted before this could run</param>
    public async Task<LateEdits[]> TakeAlong(IReadOnlyCollection<Commit> received, IReadOnlyCollection<Commit> sent)
    {
        if (changeWriter.ProjectData.IsReadonly) return [];
        await using var db = await dbContextFactory.CreateDbContextAsync();
        if (changeWriter.ProjectData.OriginDomain is not null)
        {
            var unsyncedIds = db.Database.SqlQuery<Guid>($"SELECT Id AS Value FROM Commits WHERE json_extract(Metadata, '$.ExtraMetadata.SyncDate') IS NULL");
            sent = [.. sent.UnionBy(await db.Set<Commit>().AsNoTracking().Include(c => c.ChangeEntities).Where(c => unsyncedIds.Contains(c.Id)).ToArrayAsync(), c => c.Id)];
        }

        var editedIds = received.Concat(sent).SelectMany(c => c.ChangeEntities).Where(c => c.Change.EntityType == typeof(Entry) || c.Change.EntityType == typeof(Sense))
            .Select(c => c.EntityId).Distinct().ToArray();
        // One parameter: SQLite allows no more than 32,766, and a sync can bring a whole dictionary
        var goneIds = await db.Set<ObjectSnapshot>().Where(s => EF.Parameter(editedIds).Contains(s.EntityId) && s.EntityIsDeleted).Select(s => s.EntityId).Distinct().ToArrayAsync();
        List<LateEdits> late = [];
        foreach (var id in goneIds.Order())
        {
            if (await dataModel.GetLatest<IObjectWithId>(id) is not IMergeable { Merged: { IsDeletedToo: false } merged } obj) continue;
            var merge = await db.Set<Commit>().AsNoTracking().SingleAsync(c => c.Id == merged.CommitId);
            var isMergeSent = sent.Any(c => c.Id == merge.Id);
            Commit[] commits =
            [
                .. sent.Where(c => !isMergeSent || c.CompareKey.CompareTo(merge.CompareKey) > 0),
                // An older app leaves this to whoever merged the two
                .. received.Where(c => isMergeSent || (merge.ClientId == changeWriter.ProjectData.ClientId && c.ChangeEntities.Any(e => e.AuthoredModelVersion < LcmCrdtKernel.LinksModelVersion))),
            ];
            commits = [.. commits.Where(c => c.Id != merge.Id && c.ChangeEntities.Any(e => e.EntityId == id)).DistinctBy(c => c.Id).OrderBy(c => c.CompareKey)];
            if (commits.Length == 0) continue;
            var edits = obj switch
            {
                Entry entry => await TakeAlong(entry, merge, commits),
                Sense sense => await TakeAlong(sense, merge, commits),
                _ => null
            };
            if (edits is not null) late.Add(edits);
        }
        return [.. late];
    }

    private async Task<LateEdits?> TakeAlong<T>(T merged, Commit merge, Commit[] commits) where T : class, IMergeable
    {
        List<(T Before, T After)> steps = [];
        foreach (var commit in commits)
        {
            if (await dataModel.GetBeforeCommit<T>(commit.Id, merged.Id) is { } before) steps.Add((before, await dataModel.GetAtCommit<T>(commit.Id, merged.Id)));
        }
        var intoId = (await mergeApi.GetMergedInto([merged.Id])).GetValueOrDefault(merged.Id);
        var intoBefore = await dataModel.GetBeforeCommit<T>(merge.Id, intoId);
        await using var db = await dbContextFactory.CreateDbContextAsync();
        var customFields = await db.Set<CustomFieldDefinition>().AsNoTracking().ToArrayAsync();
        var plan = await changeWriter.SaveTogether(async () =>
        {
            Plan? plan = (await dataModel.GetLatest<T>(intoId), merged, intoBefore) switch
            {
                (Entry { DeletedAt: null } into, Entry now, var before) => PlanEntry([.. steps.Select(s => ((s.Before as Entry)!, (s.After as Entry)!))], now, before as Entry ?? new(), into, customFields),
                (Sense { DeletedAt: null } into, Sense now, var before) => await PlanSense([.. steps.Select(s => ((s.Before as Sense)!, (s.After as Sense)!))], now, before as Sense ?? new(), into, customFields),
                _ => null
            };
            if (plan is { Edits.Length: > 0 }) await mergeApi.AddEdits(plan.Edits);
            return plan;
        });
        if (plan is not { Edits.Length: > 0 } and not { LeftOut.Length: > 0 }) return null;
        var mergedEntryId = merged is Sense sense ? sense.EntryId : merged.Id;
        // A combined sense stayed in its entry only if that is the one that was merged
        var headword = (await dataModel.GetLatest<Entry>(mergedEntryId))?.Headword() ?? Entry.UnknownHeadword;
        return new(mergedEntryId, plan.EntryId, headword, plan.Edits.Length > 0, plan.LeftOut);
    }

    private record Plan(Guid EntryId, IChange[] Edits, LeftOutEdit[] LeftOut);

    private static Plan PlanEntry((Entry Before, Entry After)[] steps, Entry now, Entry intoBefore, Entry into, CustomFieldDefinition[] customFields)
    {
        // Only what these commits changed: whoever merged the two has decided about the rest
        Entry old = new() { CustomFields = new() }, edited = new() { CustomFields = new() };
        AddChanged(steps, now, old, edited, e => e.LexemeForm.Values);
        AddChanged(steps, now, old, edited, e => e.CitationForm.Values);
        AddChanged(steps, now, old, edited, e => e.Note);
        AddChanged(steps, now, old, edited, e => e.LiteralMeaning);
        AddChangedCustomTexts(steps, now, old, edited);
        var result = into.Copy();
        MergedTexts.CarryOver(new(old, edited), Target(intoBefore, into, result), SingleTexts(customFields), withCitationForms: true);
        return new(into.Id, [.. EntryMerge.Edits(into, result), .. CustomTexts(into, result)],
        [
            .. edited.LexemeForm.Values.Where(t => !t.Key.IsAudio && !JoinedTexts.HasWords(into.LexemeForm[t.Key], t.Value)).Select(t => new LeftOutEdit(LeftOutEditKind.LexemeForm, t.Value)),
            .. edited.LexemeForm.Values.Where(t => t.Key.IsAudio && result.LexemeForm[t.Key] != t.Value)
                .Concat(edited.CitationForm.Values.Where(t => t.Key.IsAudio && result.CitationForm[t.Key] != t.Value)).Select(_ => new LeftOutEdit(LeftOutEditKind.Recording, null)),
        ]);
    }

    private async Task<Plan> PlanSense((Sense Before, Sense After)[] steps, Sense now, Sense intoBefore, Sense into, CustomFieldDefinition[] customFields)
    {
        Sense old = new() { CustomFields = new() }, edited = new() { CustomFields = new() };
        AddChanged(steps, now, old, edited, s => s.Gloss.Values);
        AddChanged(steps, now, old, edited, s => s.Definition);
        AddChangedCustomTexts(steps, now, old, edited);
        var result = into.Copy();
        MergedTexts.CarryOver(new(old, edited), Target(intoBefore, into, result), SingleTexts(customFields));
        List<LeftOutEdit> leftOut = [];
        if (now.PartOfSpeechId is { } partOfSpeechId && partOfSpeechId != into.PartOfSpeechId && steps.FirstOrDefault(s => s.Before.PartOfSpeechId != s.After.PartOfSpeechId) is { Before: { } first })
        {
            // The same rule as for a text: in place of the one that came with the merge
            if (into.PartOfSpeechId is null || (into.PartOfSpeechId == first.PartOfSpeechId && intoBefore.PartOfSpeechId is null)) result.PartOfSpeechId = partOfSpeechId;
            else leftOut.Add(new(LeftOutEditKind.PartOfSpeech, now.PartOfSpeech?.Name.Values.Values.FirstOrDefault(name => !string.IsNullOrEmpty(name))));
        }
        return new((await mergeApi.GetMergedInto([into.EntryId])).GetValueOrDefault(into.EntryId, into.EntryId), [.. EntryMerge.Edits(into, result), .. CustomTexts(into, result)], [.. leftOut]);
    }

    private static MergedTexts.Target<T> Target<T>(T before, T into, T result) where T : class, IHasCustomFields
    {
        foreach (var o in new[] { before, into, result }) o.CustomFields ??= new();
        return new(before, into, result, before);
    }

    private static IEnumerable<IChange> CustomTexts<T>(T into, T result) where T : class, IObjectWithId, IHasCustomFields =>
        CustomFieldValues.Diff(into.CustomFields, result.CustomFields).Select(t => new SetCustomFieldTextChange<T>(into.Id, t.FieldId, t.Ws, t.Text));

    private static HashSet<Guid> SingleTexts(CustomFieldDefinition[] fields) => [.. fields.Where(f => f.Type == CustomFieldType.SingleText).Select(f => f.Id)];

    private static void AddChangedCustomTexts<T>((T Before, T After)[] steps, T now, T old, T edited) where T : class, IHasCustomFields
    {
        foreach (var fieldId in steps.SelectMany(s => CustomFieldValues.Diff(s.Before.CustomFields ?? new(), s.After.CustomFields ?? new())).Select(t => t.FieldId).Distinct())
        {
            old.CustomFields!.Texts[fieldId] = [];
            edited.CustomFields!.Texts[fieldId] = [];
            AddChanged(steps, now, old, edited, o => o.CustomFields?.Texts.GetValueOrDefault(fieldId) ?? []);
        }
    }

    /// <param name="old">gets the texts before the first of these steps that changed them</param>
    /// <param name="edited">gets the same texts as they are now</param>
    private static void AddChanged<T, TText>((T Before, T After)[] steps, T now, T old, T edited, Func<T, IDictionary<WritingSystemId, TText>> texts) where TText : class
    {
        foreach (var (before, after) in steps)
        {
            foreach (var ws in texts(before).Keys.Union(texts(after).Keys))
            {
                var (textBefore, textNow) = (Text(before), Text(now));
                if (Equals(textBefore, Text(after)) || texts(edited).ContainsKey(ws) || textNow is null) continue;
                if (textBefore is not null) texts(old)[ws] = textBefore;
                texts(edited)[ws] = textNow;

                TText? Text(T o) => texts(o).TryGetValue(ws, out var text) ? text : null;
            }
        }
    }
}
