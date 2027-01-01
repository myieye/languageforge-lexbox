using System.Text.Json.Serialization;
using LcmCrdt.Changes;
using LcmCrdt.Changes.Merging;
using LcmCrdt.Data;
using LcmCrdt.Harmony;
using LcmCrdt.MiniLcmImp;
using LcmCrdt.Utils;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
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
public class LateEditsOfMerged(DataModel dataModel, IDbContextFactory<LcmCrdtDbContext> dbContextFactory, HarmonyChangeWriter changeWriter, CrdtMergeApi mergeApi, ILogger<LateEditsOfMerged> logger)
{
    /// <summary>Call it after a sync, and sync again when it changed anything.</summary>
    /// <param name="withUndated">
    /// After a sync with Lexbox, those without a sync date count too: one may have been interrupted before this could run.
    /// Other syncs don't set the date, so there this would do everything again each time
    /// </param>
    public async Task<LateEditsTaken> TakeAlong(IReadOnlyCollection<Commit> received, IReadOnlyCollection<Commit> sent, bool withUndated = false)
    {
        if (changeWriter.ProjectData.IsReadonly) return new([], []);
        var left = await dataModel.GetLocalState<LeftForNextTime>(LeftForNextTime.Key);
        var again = left ?? new(await FindOwnEditsOfOldApp(), []);
        received = await With(received, again.Received);
        sent = await With(sent, again.Sent);
        HashSet<Guid> failedIds = [];
        LateEditsTaken taken;
        try
        {
            taken = await TakeAlong(received, sent, withUndated, failedIds);
        }
        catch
        {
            // The sync itself worked, so nothing else would bring these here again
            await dataModel.SetLocalState(LeftForNextTime.Key, new LeftForNextTime(Ids(sent), Ids(received)));
            throw;
        }
        if (left is not { Sent: [], Received: [] } || failedIds.Count > 0)
            await dataModel.SetLocalState(LeftForNextTime.Key, new LeftForNextTime([.. Ids(sent).Where(failedIds.Contains)], [.. Ids(received).Where(failedIds.Contains)]));
        return taken;

        static Guid[] Ids(IEnumerable<Commit> commits) => [.. commits.Select(c => c.Id)];

        async Task<IReadOnlyCollection<Commit>> With(IReadOnlyCollection<Commit> commits, Guid[] ids)
        {
            if (ids.Length == 0) return commits;
            await using var db = await dbContextFactory.CreateDbContextAsync();
            return [.. commits.UnionBy(await db.Set<Commit>().AsNoTracking().Include(c => c.ChangeEntities).Where(c => EF.Parameter(ids).Contains(c.Id)).ToArrayAsync(), c => c.Id)];
        }
    }

    /// <summary>What a sync sent and received of words that this couldn't be done for. Missing until the first sync of an app that does this</summary>
    private record LeftForNextTime(Guid[] Sent, Guid[] Received)
    {
        public const string Key = "lateEditsOfMerged";
    }

    /// <summary>
    /// What was written here in merged entries and senses before this app was updated. Otherwise only the device that merged them takes that along,
    /// and it may not sync any more, or be the server
    /// </summary>
    private async Task<Guid[]> FindOwnEditsOfOldApp()
    {
        await using var db = await dbContextFactory.CreateDbContextAsync();
        var clientId = changeWriter.ProjectData.ClientId;
        var mergedIds = await db.Database.SqlQuery<Guid>($"SELECT DISTINCT EntityId AS Value FROM Snapshots WHERE EntityIsDeleted AND json_type(Entity, '$.Obj.Merged') = 'object'").ToArrayAsync();
        return await db.Set<Commit>().Where(c => c.ClientId == clientId && c.ChangeEntities.Any(e => e.AuthoredModelVersion < LcmCrdtKernel.LateEditsModelVersion && EF.Parameter(mergedIds).Contains(e.EntityId)))
            .Select(c => c.Id).ToArrayAsync();
    }

    /// <param name="failedIds">gets what one word failed with: the others go on, and the next sync tries that one again</param>
    private async Task<LateEditsTaken> TakeAlong(IReadOnlyCollection<Commit> received, IReadOnlyCollection<Commit> sent, bool withUndated, HashSet<Guid> failedIds)
    {
        await using var db = await dbContextFactory.CreateDbContextAsync();
        var clientId = changeWriter.ProjectData.ClientId;
        var sentNowIds = sent.Select(c => c.Id).ToHashSet();
        // Also what this sync has sent for somebody nearby
        ILookup<Guid, Commit> receivedBefore = ByEditedId([]);
        if (withUndated)
        {
            var undatedIds = (await db.Database.SqlQuery<Guid>($"SELECT Id AS Value FROM Commits WHERE json_extract(Metadata, '$.ExtraMetadata.SyncDate') IS NULL").ToArrayAsync()).ToHashSet();
            // After a first download or upload this sync has had the whole history: reading it again took 20 seconds with 42,000 commits
            Commit[] synced = [.. sent.Concat(received).DistinctBy(c => c.Id).Where(c => undatedIds.Contains(c.Id))];
            Guid[] unreadIds = [.. undatedIds.Except(synced.Select(c => c.Id))];
            Commit[] unread = unreadIds.Length == 0 ? [] : await db.Set<Commit>().AsNoTracking().Include(c => c.ChangeEntities).Where(c => EF.Parameter(unreadIds).Contains(c.Id)).ToArrayAsync();
            var undated = synced.Concat(unread).ToLookup(c => c.ClientId == clientId);
            sent = [.. sent.UnionBy(undated[true], c => c.Id)];
            receivedBefore = ByEditedId(undated[false].ExceptBy(received.Select(c => c.Id), c => c.Id));
        }

        var (sentById, receivedNow, sentIds) = (ByEditedId(sent), ByEditedId(received), sent.Select(c => c.Id).ToHashSet());
        var editedIds = sentById.Concat(receivedNow).Concat(receivedBefore).Select(c => c.Key).Distinct().ToArray();
        // One parameter: SQLite allows no more than 32,766, and a sync can bring a whole dictionary
        var goneIds = await db.Set<ObjectSnapshot>().Where(s => EF.Parameter(editedIds).Contains(s.EntityId) && s.EntityIsDeleted).Select(s => s.EntityId).Distinct().ToArrayAsync();
        List<(IMergeable Merged, Commit Merge)> merges = [];
        foreach (var id in goneIds.Order())
        {
            if (await dataModel.GetLatest<IObjectWithId>(id) is not IMergeable { Merged: { IsDeletedToo: false } merged } obj) continue;
            merges.Add((obj, await db.Set<Commit>().AsNoTracking().Include(c => c.ChangeEntities).SingleAsync(c => c.Id == merged.CommitId)));
        }
        // Whoever sends the merge does it for all that is here: that can have come with a sync that was interrupted
        var idsOfSent = merges.Where(m => sentIds.Contains(m.Merge.Id)).Select(m => m.Merged.Id).ToArray();
        var stored = ByEditedId(idsOfSent.Length == 0 ? [] : await db.Set<Commit>().AsNoTracking().Include(c => c.ChangeEntities).Where(c => c.ChangeEntities.Any(e => EF.Parameter(idsOfSent).Contains(e.EntityId))).ToArrayAsync());
        List<LateEdits> late = [];
        foreach (var (obj, merge) in merges)
        {
            var id = obj.Id;
            var isMergeSent = sentIds.Contains(merge.Id);
            Commit[] exchanged = [.. sentById[id], .. receivedNow[id], .. receivedBefore[id]];
            // Not by another merge of it, which did nothing: then the texts that one chose aren't there either
            var seen = SeenBy(merge);
            // Otherwise whoever sends the edit does it. An older app leaves this to whoever merged the two
            Commit[] commits = [.. exchanged.Concat(stored[id]).Where(c => c.Id != merge.Id && !seen.Contains(c.Id) && (isMergeSent || sentIds.Contains(c.Id) || (merge.ClientId == clientId && IsFromOldApp(c))))
                .DistinctBy(c => c.Id).OrderBy(c => c.CompareKey)];
            if (commits.Length == 0) continue;
            await TryFor(id, exchanged, async () =>
            {
                var edits = obj switch
                {
                    Entry entry => await TakeAlong(entry, merge, commits, exchanged),
                    Sense sense => await TakeAlong(sense, merge, commits, exchanged),
                    _ => null
                };
                if (edits is not null) late.Add(edits);
            });
        }

        // What the last own edit of the one that stays was made without. Only a merge says what its author had seen
        Dictionary<Guid, int> arrival = [];
        if (receivedBefore.Any(r => sentById.Contains(r.Key))) arrival = (await db.Database.SqlQuery<Guid>($"SELECT Id AS Value FROM Commits ORDER BY rowid").ToArrayAsync()).Index().ToDictionary(c => c.Item, c => c.Index);
        var receivedById = receivedNow.Concat(receivedBefore).Select(g => g.Key).Distinct().SelectMany(id => receivedNow[id].Concat(ArrivedAfterOwn(id)), (id, commit) => (id, commit)).ToLookup(c => c.id, c => c.commit);
        var changedIds = late.Where(l => l.TakenAlong).Select(l => l.EntryId).ToHashSet();
        if (receivedById.Count == 0) return new([.. late], [.. changedIds]);
        // What both have edited, which is hardly ever anything
        var takenAlongIds = db.Database.SqlQuery<Guid>($"SELECT Id AS Value FROM Commits WHERE json_extract(Metadata, '$.ExtraMetadata.TakenAlong') IS NOT NULL");
        var ownTakenAlong = ByEditedId(await db.Set<Commit>().AsNoTracking().Include(c => c.ChangeEntities).Where(c => c.ClientId == clientId && takenAlongIds.Contains(c.Id)).ToArrayAsync());
        // A team that synced nearby first has edited thousands of words together, and looking at each took 12 seconds
        var mergedInto = receivedBefore.Count == 0 ? null : (await db.Database.SqlQuery<Guid>($"SELECT DISTINCT EntityId AS Value FROM Snapshots WHERE json_type(Entity, '$.Obj.MergedHere') = 'array'").ToArrayAsync()).ToHashSet();
        foreach (var id in receivedById.Select(c => c.Key).Where(id => ownTakenAlong.Contains(id) || (sentById[id].Except(receivedById[id]).Any() && (mergedInto?.Contains(id) is not false || receivedById[id].Any(CommitHelpers.IsTakenAlong)))).Order())
        {
            if (await dataModel.GetLatest<IObjectWithId>(id) is not IMergeable into || into is not ({ DeletedAt: null } or { Merged.IsDeletedToo: false })) continue;
            var (own, others) = (sentById[id].OrderBy(c => c.CompareKey).ToArray(), receivedById[id].ToArray());
            var seen = others.Where(IsMerge).Select(SeenBy).ToArray();
            // The author of a later edit can have got an own one nearby
            Commit[] unseen = [.. own.Where(c => (seen.Length == 0 || seen.Any(s => !s.Contains(c.Id))) && (sentNowIds.Contains(c.Id) || others.All(o => IsMerge(o) || c.CompareKey.CompareTo(o.CompareKey) > 0)))];
            await TryFor(id, [.. own, .. others], async () =>
            {
                var changedId = into switch
                {
                    Entry entry => await KeepBesideTakenAlong(entry, own, others, [.. ownTakenAlong[id]]) ?? await KeepBesideMerged(entry, unseen, others),
                    Sense sense => await KeepBesideTakenAlong(sense, own, others, [.. ownTakenAlong[id]]) ?? await KeepBesideMerged(sense, unseen, others),
                    _ => null
                };
                if (changedId is { } entryId) changedIds.Add(entryId);
            });
        }
        return new([.. late], [.. changedIds]);

        async Task TryFor(Guid id, Commit[] exchanged, Func<Task> action)
        {
            try
            {
                await action();
            }
            catch (Exception e)
            {
                logger.LogError(e, "Failed to take late edits of {Id} along, the next sync tries again", id);
                failedIds.UnionWith(exchanged.Select(c => c.Id));
            }
        }

        IEnumerable<Commit> ArrivedAfterOwn(Guid id) =>
            sentById[id].MaxBy(c => c.CompareKey) is { } own ? receivedBefore[id].Where(c => arrival[c.Id] > arrival[own.Id]) : [];
    }

    /// <summary>What the author of a merge had seen of the words and senses that it brings together</summary>
    private static HashSet<Guid> SeenBy(Commit merge) => [.. merge.ChangeEntities.SelectMany(e => e.Change switch
    {
        MergeChange<Entry> merge => merge.SeenCommits,
        MergeChange<Sense> merge => merge.SeenCommits,
        _ => null
    } ?? [])];

    private static bool IsMerge(Commit commit) => commit.ChangeEntities.Any(e => e.Change is MergeChange<Entry> or MergeChange<Sense>);

    private static bool IsFromOldApp(Commit commit) => commit.ChangeEntities.Any(e => e.AuthoredModelVersion < LcmCrdtKernel.LateEditsModelVersion);

    /// <summary>Also by what a merge or undo gave a chosen text, and by the senses that a merge combined</summary>
    private static ILookup<Guid, Commit> ByEditedId(IEnumerable<Commit> commits) => Edited(commits).ToLookup(c => c.Id, c => c.Commit);

    private static IEnumerable<(Commit Commit, Guid Id)> Edited(IEnumerable<Commit> commits) => commits
        .SelectMany(c => c.ChangeEntities.Where(e => e.Change.EntityType == typeof(Entry) || e.Change.EntityType == typeof(Sense))
            .SelectMany(e => MiniLcmRepository.EditsOf(e.Change).Select(edit => edit.EntityId).Prepend(e.EntityId)
                .Concat((e.Change as MergeChange<Entry>)?.CombinedSenses?.Select(combined => combined.SenseId) ?? [])).Distinct(), (Commit, Id) => (Commit, Id));

    private async Task<LateEdits?> TakeAlong<T>(T merged, Commit merge, Commit[] commits, Commit[] exchanged) where T : class, IMergeable
    {
        // Only what these commits changed: whoever merged the two has decided about the rest
        var (old, edited) = (New<T>(), New<T>());
        var partOfSpeech = (IsChanged: false, Old: (Guid?)null);
        var now = Texts(merged);
        HashSet<TextKey> changed = [];
        Dictionary<TextKey, object> late = [];
        foreach (var commit in commits)
        {
            if (await dataModel.GetBeforeCommit<T>(commit.Id, merged.Id) is not { } stateBefore) continue;
            var stateAfter = await dataModel.GetAtCommit<T>(commit.Id, merged.Id);
            var (before, after) = (Texts(stateBefore), Texts(stateAfter));
            foreach (var key in before.Keys.Union(after.Keys).Where(key => !Equals(before.GetValueOrDefault(key), after.GetValueOrDefault(key)) && changed.Add(key)))
            {
                if (await LastSeen<T>(merged.Id, commit, key, before.GetValueOrDefault(key), exchanged) is { } text) Set(old, key, text);
                if (now.TryGetValue(key, out var textNow)) late[key] = textNow;
            }
            if (!partOfSpeech.IsChanged && (stateBefore, stateAfter) is (Sense senseBefore, Sense senseAfter) && senseBefore.PartOfSpeechId != senseAfter.PartOfSpeechId)
                partOfSpeech = (true, senseBefore.PartOfSpeechId);
        }

        var intoId = (await mergeApi.GetMergedInto([merged.Id])).GetValueOrDefault(merged.Id);
        foreach (var key in await FindTakenOut(merged, intoId, merge, late)) late.Remove(key);
        foreach (var (key, text) in late) Set(edited, key, text);
        var intoBefore = await dataModel.GetBeforeCommit<T>(merge.Id, intoId) ?? New<T>();
        List<LeftOutEdit> leftOut = [];
        await using var db = await dbContextFactory.CreateDbContextAsync();
        var writingSystems = await db.WritingSystemsOrdered.ToArrayAsync();
        var entryId = await Write<T>(intoId, merged.Id, (into, result, singleTexts) =>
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
                else leftOut.Add(new(LeftOutEditKind.PartOfSpeech, FirstText(WritingSystemType.Analysis, sense.PartOfSpeech?.Name)));
            }
        });
        if (entryId.InEntry is not { } inEntry || (!entryId.IsChanged && leftOut.Count == 0)) return null;
        var mergedEntryId = merged is Sense s ? s.EntryId : merged.Id;
        return new(mergedEntryId, inEntry, HeadwordOf(await dataModel.GetLatest<Entry>(mergedEntryId)), entryId.IsChanged, [.. leftOut]);

        // In the writing system that the project shows first, or the user doesn't recognize the word
        string HeadwordOf(Entry? entry) => FirstText(WritingSystemType.Vernacular, entry?.CitationForm, entry?.LexemeForm) ?? entry?.Headword() ?? Entry.UnknownHeadword;

        string? FirstText(WritingSystemType type, params MultiString?[] texts) => writingSystems.Where(ws => ws.Type == type && !ws.WsId.IsAudio)
            .SelectMany(ws => texts.Select(text => text?[ws.WsId])).Concat(texts.SelectMany(text => text?.Values.Where(t => !t.Key.IsAudio).Select(t => t.Value) ?? []))
            .FirstOrDefault(text => !string.IsNullOrEmpty(text));
    }

    /// <summary>
    /// The text that the author of a commit saw when they replaced it. What somebody else wrote at the same time isn't that: where they both wrote only one is left,
    /// but where the merge has put the other one, it must not go
    /// </summary>
    /// <param name="exchanged">what both sides did about it since the last sync</param>
    private async Task<object?> LastSeen<T>(Guid id, Commit commit, TextKey key, object? text, Commit[] exchanged) where T : class, IMergeable
    {
        foreach (var other in exchanged.Where(c => c.ClientId != commit.ClientId && c.CompareKey.CompareTo(commit.CompareKey) < 0).OrderByDescending(c => c.CompareKey))
        {
            if (text is null) break;
            var (before, after) = (await dataModel.GetBeforeCommit<T>(other.Id, id) ?? New<T>(), await dataModel.GetAtCommit<T>(other.Id, id));
            var textBefore = Texts(before).GetValueOrDefault(key);
            if (Equals(Texts(after).GetValueOrDefault(key), text) && !Equals(textBefore, text)) text = textBefore;
        }
        return text;
    }

    /// <summary>
    /// What was in it since the merge and isn't anymore: nobody needs that again. It can be a text that was taken along before.
    /// Also what was in between, when that was merged as well and its author left the text out
    /// </summary>
    private async Task<TextKey[]> FindTakenOut<T>(T merged, Guid intoId, Commit merge, Dictionary<TextKey, object> late) where T : class, IMergeable
    {
        if (late.Count == 0) return [];
        await using var db = await dbContextFactory.CreateDbContextAsync();
        HashSet<TextKey> found = [];
        HashSet<Guid> visited = [];
        for (var next = merged.Merged; next is not null && visited.Add(next.IntoId); next = (await dataModel.GetLatest<T>(next.IntoId))?.Merged)
        {
            var id = next.IntoId;
            var commits = await db.Set<Commit>().AsNoTracking().Where(c => c.ChangeEntities.Any(e => e.EntityId == id)).ToArrayAsync();
            foreach (var commit in commits.Where(c => c.CompareKey.CompareTo(merge.CompareKey) > 0))
            {
                if (await dataModel.GetAtCommit<T>(commit.Id, id) is not { } state) continue;
                var texts = Texts(state);
                found.UnionWith(late.Where(e => MergedTexts.HasPart(Plain(texts.GetValueOrDefault(e.Key)), Plain(e.Value))).Select(e => e.Key));
            }
        }
        if (found.Count == 0 || await dataModel.GetLatest<T>(intoId) is not { } into) return [];
        var now = Texts(into);
        return [.. found.Where(key => !MergedTexts.HasPart(Plain(now.GetValueOrDefault(key)), Plain(late[key])))];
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
        if (own.Length == 0 || into is not { DeletedAt: null, MergedHere: { } mergedHere } || await dataModel.GetBeforeCommit<T>(own[0].Id, into.Id) is not { } stateBefore) return null;
        var (before, written, now) = (Texts(stateBefore), Texts(await dataModel.GetAtCommit<T>(own[^1].Id, into.Id)), Texts(into));
        List<(Dictionary<TextKey, object> Before, Dictionary<TextKey, object> After)> replaced = [];
        foreach (var commit in others.Where(c => c.CompareKey.CompareTo(own[0].CompareKey) < 0))
        {
            if (await dataModel.GetBeforeCommit<T>(commit.Id, into.Id) is { } state) replaced.Add((Texts(state), Texts(await dataModel.GetAtCommit<T>(commit.Id, into.Id))));
        }
        List<Dictionary<TextKey, object>> merged = [];
        foreach (var id in mergedHere)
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
                    if (await LastSeen<T>(into.Id, own[0], key, textBefore, others) is { } seen) Set(old, key, seen);
                    Set(edited, key, text);
                }
                break;
            }

            bool HasPart(Dictionary<TextKey, object> texts, object part) => MergedTexts.HasPart(Plain(texts.GetValueOrDefault(key)), Plain(part));
        }
        if (Texts(edited).Count == 0) return null;
        var entry = await Write<T>(into.Id, into.Id, (current, result, singleTexts) => CarryOver(old, edited, New<T>(), current, result, singleTexts));
        return entry.IsChanged ? entry.InEntry : null;
    }

    /// <summary>
    /// What was taken along is dated later than what somebody had written offline in the same text of the one that stays, and replaced it without knowing.
    /// Whoever sends that puts it beside, or, for an older app, whoever took the other one along
    /// </summary>
    private async Task<Guid?> KeepBesideTakenAlong<T>(T into, Commit[] own, Commit[] others, Commit[] ownTakenAlong) where T : class, IMergeable
    {
        if (ownTakenAlong.Length == 0 && !others.Any(CommitHelpers.IsTakenAlong)) return null;
        // It can have been merged into another one since
        var intoId = (await mergeApi.GetMergedInto([into.Id])).GetValueOrDefault(into.Id, into.Id);
        if (await dataModel.GetLatest<T>(intoId) is not { } target) return null;
        var (old, edited, now) = (New<T>(), New<T>(), Texts(target));
        foreach (var (edits, takenAlong) in new[] { (own, others.Where(CommitHelpers.IsTakenAlong).ToArray()), (others.Where(IsFromOldApp).ToArray(), ownTakenAlong) })
        {
            if (takenAlong.Length == 0) continue;
            // Another device may have seen what this one took along, and it is still in the merged one
            foreach (var edit in edits.Where(c => !c.IsTakenAlong()).OrderBy(c => c.CompareKey))
            {
                var before = Texts(await dataModel.GetBeforeCommit<T>(edit.Id, into.Id) ?? New<T>());
                var written = Texts(await dataModel.GetAtCommit<T>(edit.Id, into.Id)).Where(t => !Equals(t.Value, before.GetValueOrDefault(t.Key)) && !HasPart(now, t)).ToArray();
                if (written.Length == 0) continue;
                foreach (var commit in takenAlong.Where(c => c.CompareKey.CompareTo(edit.CompareKey) > 0))
                {
                    var (replaced, by) = (Texts(await dataModel.GetBeforeCommit<T>(commit.Id, into.Id) ?? New<T>()), Texts(await dataModel.GetAtCommit<T>(commit.Id, into.Id)));
                    foreach (var (key, text) in written.Where(t => HasPart(replaced, t) && !HasPart(by, t)))
                    {
                        // What the edit added is in what the other device wrote, so that one had seen it and nothing was replaced unseen
                        var (textBefore, textBy) = (Plain(before.GetValueOrDefault(key)), Plain(by.GetValueOrDefault(key)));
                        if (MergedTexts.PartsOf(Plain(text)).Any(part => !MergedTexts.HasPart(textBefore, part) && MergedTexts.HasPart(textBy, part))) continue;
                        if (await LastSeen<T>(into.Id, edit, key, before.GetValueOrDefault(key), [.. own, .. others]) is { } seen) Set(old, key, seen);
                        Set(edited, key, text);
                    }
                }
            }
        }
        if (Texts(edited).Count == 0) return null;
        var entry = await Write<T>(intoId, into.Id, (current, result, singleTexts) => CarryOver(old, edited, New<T>(), current, result, singleTexts));
        return entry.IsChanged ? entry.InEntry : null;

        static bool HasPart(Dictionary<TextKey, object> texts, KeyValuePair<TextKey, object> text) => MergedTexts.HasPart(Plain(texts.GetValueOrDefault(text.Key)), Plain(text.Value));
    }

    /// <param name="fromId">see <see cref="CommitHelpers.TakenAlongFrom"/></param>
    /// <param name="change">gets it as it is, a copy to change, and the custom fields with room for one text</param>
    /// <returns>the entry it is in, or null when it is gone</returns>
    private async Task<(Guid? InEntry, bool IsChanged)> Write<T>(Guid id, Guid fromId, Action<T, T, IReadOnlySet<Guid>> change) where T : class, IMergeable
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
            if (edits.Length > 0) await mergeApi.AddEdits(edits, fromId);
            return (now is Sense { EntryId: var entryId } ? entryId : id, edits.Length > 0);
        });

        static IEnumerable<IChange> CustomTexts<TOwner>(TOwner before, TOwner after) where TOwner : class, IObjectWithId, IHasCustomFields =>
            CustomFieldValues.Diff(before.CustomFields, after.CustomFields).Select(t => new SetCustomFieldTextChange<TOwner>(before.Id, t.FieldId, t.Ws, t.Text));
    }

    private static void CarryOver<T>(T old, T edited, T intoBefore, T into, T result, IReadOnlySet<Guid> singleTexts)
    {
        switch (old, edited, intoBefore, into, result)
        {
            case (Entry o, Entry e, Entry b, Entry i, Entry r): MergedTexts.CarryOver(new MergedTexts.Edit<Entry>(o, e, IsOnlyInLite: true), new(WithCustomFields(b), i, r, b), singleTexts); break;
            case (Sense o, Sense e, Sense b, Sense i, Sense r): MergedTexts.CarryOver(new MergedTexts.Edit<Sense>(o, e, IsOnlyInLite: true), new(WithCustomFields(b), i, r, b), singleTexts); break;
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
