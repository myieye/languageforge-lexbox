using LcmCrdt.Changes;
using LcmCrdt.Changes.CustomJsonPatches;
using LcmCrdt.Changes.Entries;
using LcmCrdt.Changes.ExampleSentences;
using LcmCrdt.Data;
using LcmCrdt.Harmony;
using LcmCrdt.Objects;
using LcmCrdt.Utils;
using Microsoft.EntityFrameworkCore;
using MiniLcm.Normalization;
using MiniLcm.SyncHelpers;
using SIL.Harmony;
using SIL.Harmony.Changes;

namespace LcmCrdt;

/// <summary>What a restore would do, so the user can check it first.</summary>
/// <param name="Current">the object as it is now, without its parts</param>
/// <param name="Restored">the same after the restore</param>
/// <param name="CurrentSnapshotId">goes back to <see cref="VersionRestoreService.RestoreVersion"/>, which then only writes what was shown</param>
/// <param name="BeforeChange">the version is the one before the selected change, not the one after it</param>
/// <param name="LeftOut">what the version had, but no longer exists or is elsewhere now</param>
public record VersionRestore(IObjectWithId Current, IObjectWithId Restored, Guid CurrentSnapshotId, bool BeforeChange, LeftOutPart[] LeftOut);

/// <summary>
/// Goes back to an older version of an entry, a sense or an example sentence, by writing the old values of its own fields
/// as an ordinary edit. Its place, its homograph number and other objects (senses, examples, links, comments) stay as they are.
/// Pictures and translations that were removed since come back; ones added since stay.
/// Only uses existing change types, so older app versions understand it.
/// </summary>
public class VersionRestoreService(
    DataModel dataModel,
    MiniLcmRepositoryFactory repoFactory,
    IMiniLcmApi api,
    HarmonyChangeWriter changeWriter)
{
    /// <returns>null when there is nothing to restore: that version is the same as now, or the object is deleted now or was then</returns>
    public async Task<VersionRestore?> GetVersionRestore(Guid commitId, Guid objectId) => (await Plan(commitId, objectId))?.Restore;

    /// <param name="currentSnapshotId">from <see cref="GetVersionRestore"/></param>
    /// <returns>false when nothing was written, because the object has changed since <see cref="GetVersionRestore"/></returns>
    public async Task<bool> RestoreVersion(Guid commitId, Guid objectId, Guid currentSnapshotId)
    {
        if (await Plan(commitId, objectId) is not { } plan || plan.Restore.CurrentSnapshotId != currentSnapshotId) return false;
        LexemeFormEdit? note = null;
        if (plan.Restore.Current is Entry shown && plan.Changes.OfType<JsonPatchChange<Entry>>().Any(c => LexemeFormEdit.IsIn(c.PatchDocument)))
        {
            await using var repo = await repoFactory.CreateRepoAsync();
            note = new LexemeFormEdit(await repo.GetNewestFieldWorksCommitId(), new() { [objectId] = new(shown.LexemeForm, shown.MorphType) });
        }
        await changeWriter.AddCommit(plan.Changes, metadata =>
        {
            metadata[CommitHelpers.RestoredVersionProp] = commitId.ToString();
            note?.AddTo(metadata);
        });
        return true;
    }

    private async Task<(VersionRestore Restore, List<IChange> Changes)?> Plan(Guid commitId, Guid objectId)
    {
        if (await dataModel.GetLatest<object>(objectId) is not (Entry or Sense or ExampleSentence)) return null;
        var snapshot = await dataModel.GetLatestSnapshotByObjectId(objectId);
        if (snapshot.EntityIsDeleted) return null;
        var current = (IObjectWithId)snapshot.Entity.DbObject;
        var after = await dataModel.GetAtCommit<IObjectWithId>(commitId, objectId);
        var before = await dataModel.GetBeforeCommit<IObjectWithId>(commitId, objectId);

        if (after.DeletedAt is not null) return null;
        if (before is { DeletedAt: null } && IsUndoneBetterThanRepeated(before, after, current)
            && await PlanVersion(snapshot.Id, current, before, beforeChange: true) is { } plan) return plan;
        return await PlanVersion(snapshot.Id, current, after, beforeChange: false);
    }

    private async Task<(VersionRestore Restore, List<IChange> Changes)?> PlanVersion(Guid snapshotId, IObjectWithId current, IObjectWithId version, bool beforeChange)
    {
        await using var repo = await repoFactory.CreateRepoAsync();
        var missing = new List<(LeftOutPartKind, IObjectWithId)>();
        var (restored, changes) = (current, version) switch
        {
            (Entry c, Entry v) => await RestoreEntry(c, v, repo, missing),
            (Sense c, Sense v) => await RestoreSense(c, v, repo, missing),
            (ExampleSentence c, ExampleSentence v) => RestoreExample(c, v),
            _ => throw new NotSupportedException(version.GetType().Name),
        };
        if (changes.Count == 0) return null;
        var writingSystems = await api.GetWritingSystems();
        LeftOutPart[] leftOut = [.. missing.Select(m => new LeftOutPart(m.Item1, ActivityChangeInfoResolver.PlainName(m.Item2, writingSystems)))];
        return (new VersionRestore(current, restored, snapshotId, beforeChange, leftOut), changes);
    }

    /// <summary>
    /// People also choose the change that took their text away. The version after it is of no use to them: all that change did
    /// is still there, or it only emptied something.
    /// </summary>
    private static bool IsUndoneBetterThanRepeated(IObjectWithId before, IObjectWithId after, IObjectWithId current)
    {
        var (valuesBefore, valuesAfter, valuesNow) = (Values(before), Values(after), Values(current));
        var changed = valuesBefore.Keys.Union(valuesAfter.Keys).Where(k => valuesBefore.GetValueOrDefault(k) != valuesAfter.GetValueOrDefault(k)).ToArray();
        return changed.Length > 0 && changed.All(k => !valuesAfter.TryGetValue(k, out var value) || value == valuesNow.GetValueOrDefault(k));
    }

    /// <summary>The object's own values that aren't empty, by name.</summary>
    private static Dictionary<string, string> Values(IObjectWithId obj)
    {
        IEnumerable<(string Name, string? Value)> Texts(string name, MultiString texts) => texts.Values.Select(t => ($"{name}/{t.Key.Code}", (string?)t.Value));
        IEnumerable<(string Name, string? Value)> RichTexts(string name, RichMultiString texts) => texts.Select(t => ($"{name}/{t.Key.Code}", (string?)t.Value.GetPlainText()));
        IEnumerable<(string Name, string? Value)> Items(IEnumerable<IObjectWithId> items) => items.Select(i => (i.Id.ToString(), (string?)i.Id.ToString()));
        IEnumerable<(string Name, string? Value)> values = obj switch
        {
            Entry e =>
            [
                ..Texts(nameof(e.LexemeForm), e.LexemeForm),
                ..Texts(nameof(e.CitationForm), e.CitationForm),
                ..RichTexts(nameof(e.LiteralMeaning), e.LiteralMeaning),
                ..RichTexts(nameof(e.Note), e.Note),
                (nameof(e.MorphType), e.MorphType.ToString()),
                ..Items(e.ComplexFormTypes),
                ..Items(e.PublishIn),
            ],
            Sense s =>
            [
                ..Texts(nameof(s.Gloss), s.Gloss),
                ..RichTexts(nameof(s.Definition), s.Definition),
                (nameof(s.PartOfSpeechId), s.PartOfSpeechId?.ToString()),
                ..Items(s.SemanticDomains),
                ..s.Pictures.SelectMany(p => RichTexts($"{p.Id}/{nameof(p.Caption)}", p.Caption).Append(($"{p.Id}", p.MediaUri.ToString()))),
            ],
            ExampleSentence e =>
            [
                ..RichTexts(nameof(e.Sentence), e.Sentence),
                (nameof(e.Reference), e.Reference?.GetPlainText()),
                ..e.Translations.SelectMany((t, i) => RichTexts($"{nameof(e.Translations)}/{i}", t.Text)),
            ],
            _ => throw new NotSupportedException(obj.GetType().Name),
        };
        return values.Where(v => !string.IsNullOrEmpty(v.Value)).DistinctBy(v => v.Name).ToDictionary(v => v.Name, v => StringNormalizer.Normalize(v.Value!));
    }

    private static async Task<(IObjectWithId, List<IChange>)> RestoreEntry(Entry current, Entry version, MiniLcmRepository repo, List<(LeftOutPartKind, IObjectWithId)> missing)
    {
        var restored = current with
        {
            LexemeForm = OldTexts(current.LexemeForm, version.LexemeForm),
            CitationForm = OldTexts(current.CitationForm, version.CitationForm),
            LiteralMeaning = OldTexts(current.LiteralMeaning, version.LiteralMeaning),
            Note = OldTexts(current.Note, version.Note),
            MorphType = version.MorphType,
            ComplexFormTypes = await StillExisting(LeftOutPartKind.ComplexFormType, version.ComplexFormTypes, repo.ComplexFormTypes, missing),
            PublishIn = await StillExisting(LeftOutPartKind.Publication, version.PublishIn, repo.Publications, missing),
        };
        return (restored,
        [
            ..EntrySync.EntryDiffToUpdate(current, restored)?.Patch.ToChanges(current.Id) ?? [],
            ..Added(current.ComplexFormTypes, restored.ComplexFormTypes).Select(t => new AddComplexFormTypeChange(current.Id, t)),
            ..Added(restored.ComplexFormTypes, current.ComplexFormTypes).Select(t => new RemoveComplexFormTypeChange(current.Id, t.Id)),
            ..Added(current.PublishIn, restored.PublishIn).Select(p => new AddPublicationChange(current.Id, p)),
            ..Added(restored.PublishIn, current.PublishIn).Select(p => new RemovePublicationChange(current.Id, p.Id)),
        ]);
    }

    private static async Task<(IObjectWithId, List<IChange>)> RestoreSense(Sense current, Sense version, MiniLcmRepository repo, List<(LeftOutPartKind, IObjectWithId)> missing)
    {
        var restored = current.Copy();
        restored.Gloss = OldTexts(current.Gloss, version.Gloss);
        restored.Definition = OldTexts(current.Definition, version.Definition);
        restored.SemanticDomains = await StillExisting(LeftOutPartKind.SemanticDomain, version.SemanticDomains, repo.SemanticDomains, missing);
        if (version.PartOfSpeechId is not { } partOfSpeechId)
        {
            (restored.PartOfSpeechId, restored.PartOfSpeech) = (null, null);
        }
        else if (partOfSpeechId != current.PartOfSpeechId)
        {
            // when it is gone, the current one is better than none
            var old = version.PartOfSpeech ?? new PartOfSpeech { Id = partOfSpeechId };
            if (await StillExisting(LeftOutPartKind.PartOfSpeech, [old], repo.PartsOfSpeech, missing) is [var partOfSpeech])
                (restored.PartOfSpeechId, restored.PartOfSpeech) = (partOfSpeech.Id, partOfSpeech);
        }

        var pictureChanges = new List<IChange>();
        foreach (var (old, index) in version.Pictures.Select((p, i) => (p, i)))
        {
            if (restored.Pictures.Find(p => p.Id == old.Id) is { } picture)
            {
                var before = picture.Copy();
                picture.Caption = OldTexts(picture.Caption, old.Caption);
                picture.MediaUri = old.MediaUri;
                if (PictureSync.DiffToUpdate(before, picture) is { } update) pictureChanges.Add(new UpdateSensePictureChange(old.Id, current.Id, update.Patch));
            }
            // one that was moved to another sense stays there
            else if (await repo.GetPictureOwner(old.Id) is null)
            {
                bool IsThere(Picture p) => restored.Pictures.Exists(r => r.Id == p.Id);
                var between = new BetweenPosition(version.Pictures.Take(index).LastOrDefault(IsThere)?.Id, version.Pictures.Skip(index).FirstOrDefault(IsThere)?.Id);
                picture = old.Copy();
                picture.Caption = StringNormalizer.Normalize(old.Caption);
                picture.Order = OrderPicker.PickOrder(restored.Pictures, between);
                restored.Pictures.Add(picture);
                restored.Pictures.Sort(Picture.ComparePictures);
                pictureChanges.Add(new CreateSensePictureChange(picture, current.Id, between));
            }
        }

        return (restored,
        [
            ..SenseSync.SenseDiffToUpdate(current, restored)?.Patch.ToChanges(current.Id) ?? [],
            ..restored.PartOfSpeechId == current.PartOfSpeechId ? [] : new[] { new SetPartOfSpeechChange(current.Id, restored.PartOfSpeechId) },
            ..Added(current.SemanticDomains, restored.SemanticDomains).Select(d => new AddSemanticDomainChange(d, current.Id)),
            ..Added(restored.SemanticDomains, current.SemanticDomains).Select(d => new RemoveSemanticDomainChange(d.Id, current.Id)),
            ..pictureChanges,
        ]);
    }

    private static (IObjectWithId, List<IChange>) RestoreExample(ExampleSentence current, ExampleSentence version)
    {
        var restored = current.Copy();
        restored.Sentence = OldTexts(current.Sentence, version.Sentence);
        restored.Reference = OldText(current.Reference, version.Reference);

        var translationChanges = new List<IChange>();
        foreach (var old in version.Translations)
        {
            var translation = restored.Translations.FirstOrDefault(t => t.Id == old.Id);
            // An example had one translation without an id of its own. The sync has given it one since: SetFirstTranslationIdChange
            if (translation is null && (Translation.IsMissingTranslationId(old.Id) || old.Id == current.DefaultFirstTranslationId))
                translation = restored.Translations.FirstOrDefault();
            if (translation is not null)
            {
                var before = translation.Copy();
                translation.Text = OldTexts(translation.Text, old.Text);
                if (ExampleSentenceSync.DiffToUpdate(before, translation) is { } update) translationChanges.Add(new UpdateTranslationChange(current.Id, translation.Id, update.Patch));
            }
            else if (OldTexts(new(), old.Text) is { Count: > 0 } text)
            {
                translation = new Translation { Id = Translation.IsMissingTranslationId(old.Id) ? current.DefaultFirstTranslationId : old.Id, Text = text };
                restored.Translations.Add(translation);
                translationChanges.Add(new AddTranslationChange(current.Id, translation.Copy()));
            }
        }

        var patch = ExampleSentenceSync.DiffToUpdate(current, restored)?.Patch;
        return (restored, [..patch is null ? [] : new[] { new JsonPatchExampleSentenceChange(current.Id, patch) }, ..translationChanges]);
    }

    /// <summary>A text that looks the same as now stays untouched, and an empty one is the same as none.</summary>
    private static MultiString OldTexts(MultiString current, MultiString version)
    {
        var texts = current.Copy();
        foreach (var ws in current.Values.Keys.Union(version.Values.Keys))
        {
            var old = StringNormalizer.Normalize(version.Values.TryGetValue(ws, out var value) ? value : null) ?? "";
            if (old == (StringNormalizer.Normalize(current.Values.TryGetValue(ws, out var now) ? now : null) ?? "")) continue;
            if (old == "") texts.Values.Remove(ws);
            else texts[ws] = old;
        }
        return texts;
    }

    private static RichMultiString OldTexts(RichMultiString current, RichMultiString version)
    {
        var texts = current.Copy();
        foreach (var ws in current.Keys.Union(version.Keys))
        {
            current.TryGetValue(ws, out var now);
            version.TryGetValue(ws, out var old);
            var text = OldText(now, old);
            if (text is not null) texts[ws] = text;
            else texts.Remove(ws);
        }
        return texts;
    }

    private static RichString? OldText(RichString? current, RichString? version)
    {
        var old = StringNormalizer.Normalize(version);
        if ((old?.GetPlainText() ?? "") == (StringNormalizer.Normalize(current)?.GetPlainText() ?? "")) return current;
        return old is { IsEmpty: false } ? old : null;
    }

    private static async Task<List<T>> StillExisting<T>(LeftOutPartKind kind, IEnumerable<T> items, IQueryable<T> existing, List<(LeftOutPartKind, IObjectWithId)> missing)
        where T : class, IObjectWithId
    {
        var ids = items.Select(i => i.Id).ToArray();
        if (ids.Length == 0) return [];
        var found = await existing.Where(o => ids.Contains(o.Id)).ToDictionaryAsync(o => o.Id);
        missing.AddRange(items.Where(i => !found.ContainsKey(i.Id)).Select(i => (kind, (IObjectWithId)i)));
        return [.. ids.Where(found.ContainsKey).Select(id => found[id])];
    }

    private static IEnumerable<T> Added<T>(IEnumerable<T> before, IEnumerable<T> after) where T : IObjectWithId =>
        after.ExceptBy(before.Select(i => i.Id), i => i.Id);
}
