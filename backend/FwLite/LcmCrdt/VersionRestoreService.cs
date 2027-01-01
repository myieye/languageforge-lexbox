using LcmCrdt.Changes;
using LcmCrdt.Changes.CustomJsonPatches;
using LcmCrdt.Changes.Entries;
using LcmCrdt.Changes.ExampleSentences;
using LcmCrdt.Data;
using LcmCrdt.Harmony;
using LcmCrdt.Merging;
using LcmCrdt.MiniLcmImp;
using LcmCrdt.Objects;
using LcmCrdt.Utils;
using Microsoft.EntityFrameworkCore;
using MiniLcm.Normalization;
using MiniLcm.SyncHelpers;
using MiniLcm.Wrappers;
using SIL.Harmony;
using SIL.Harmony.Changes;
using SIL.Harmony.Core;
using SIL.Harmony.Db;

namespace LcmCrdt;

/// <summary>What a restore would do, so the user can check it first.</summary>
/// <param name="Current">the object as it is now, without its parts</param>
/// <param name="Restored">the same after the restore</param>
/// <param name="CurrentSnapshotId">goes back to <see cref="VersionRestoreService.RestoreVersion"/>, which then only writes what was shown</param>
/// <param name="Undo">only takes back what the selected change did, instead of going back to the version after it</param>
/// <param name="LeftOut">what the version had, but no longer exists or is elsewhere now</param>
public record VersionRestore(IObjectWithId Current, IObjectWithId Restored, Guid CurrentSnapshotId, bool Undo, LeftOutPart[] LeftOut);

/// <summary>The two ways back from one change in the history. Null when it would change nothing.</summary>
public record VersionRestores(VersionRestore? Undo, VersionRestore? Restore);

/// <summary>
/// Goes back in the history of an entry, a sense or an example sentence, by writing the old values of its own fields as an
/// ordinary edit, custom fields included. Its place, its homograph number and other objects (senses, examples, links, comments) stay as they are.
/// Either everything goes back to the version after a change, or only what the change did is taken back and the rest stays.
/// Pictures and translations that were removed come back, but none is ever deleted: a picture may come from another sense.
/// Only uses existing change types, so older app versions understand it.
/// </summary>
public class VersionRestoreService(
    DataModel dataModel,
    IDbContextFactory<LcmCrdtDbContext> dbContextFactory,
    MiniLcmRepositoryFactory repoFactory,
    IMiniLcmApi api,
    HarmonyChangeWriter changeWriter)
{
    /// <returns>nothing when the object is deleted now or was then</returns>
    public async Task<VersionRestores> GetVersionRestores(Guid commitId, Guid objectId)
    {
        if (await Load(commitId, objectId) is not { } versions) return new(null, null);
        return new((await Plan(versions, undo: true))?.Restore, (await Plan(versions, undo: false))?.Restore);
    }

    /// <param name="currentSnapshotId">from <see cref="GetVersionRestores"/></param>
    /// <param name="changedEntryIds">gets the other entries that got another homograph number</param>
    /// <returns>false when nothing was written, because the object has changed since <see cref="GetVersionRestores"/></returns>
    public async Task<bool> RestoreVersion(Guid commitId, Guid objectId, bool undo, Guid currentSnapshotId, ICollection<Guid>? changedEntryIds = null)
    {
        if (await Load(commitId, objectId) is not { } versions || versions.SnapshotId != currentSnapshotId) return false;
        if (await Plan(versions, undo) is not { } plan) return false;
        LexemeFormEdit? note = null;
        if (versions.Current is Entry shown && plan.Changes.OfType<JsonPatchChange<Entry>>().Any(c => LexemeFormEdit.IsIn(c.PatchDocument)))
        {
            await using var repo = await repoFactory.CreateRepoAsync();
            note = new LexemeFormEdit(await repo.GetNewestFieldWorksCommitId(), new() { [objectId] = new(shown.LexemeForm, shown.MorphType) });
        }
        await changeWriter.AddCommit(plan.Changes, metadata =>
        {
            metadata[undo ? CommitHelpers.UndoneChangeProp : CommitHelpers.RestoredVersionProp] = commitId.ToString();
            note?.AddTo(metadata);
        });
        if (changedEntryIds is not null && versions.Current is Entry)
        {
            await using var repo = await repoFactory.CreateRepoAsync();
            foreach (var id in await repo.GetEntriesChangedWith(objectId)) changedEntryIds.Add(id);
        }
        return true;
    }

    private record Versions(Guid CommitId, Guid SnapshotId, IObjectWithId Current, IObjectWithId? Before, IObjectWithId After, Dictionary<Guid, CustomFieldDefinition> CustomFields);

    private async Task<Versions?> Load(Guid commitId, Guid objectId)
    {
        if (await dataModel.GetLatest<object>(objectId) is not (Entry or Sense or ExampleSentence)) return null;
        var snapshot = await dataModel.GetLatestSnapshotByObjectId(objectId);
        if (snapshot.EntityIsDeleted) return null;
        if (await dataModel.FindAtCommit(commitId, objectId) is not IObjectWithId { DeletedAt: null } after) return null;
        // null when the change created the object
        var before = await dataModel.GetBeforeCommit<IObjectWithId>(commitId, objectId);
        if (before?.DeletedAt is not null) before = null;
        var current = (IObjectWithId)snapshot.Entity.DbObject;
        var versions = new Versions(commitId, snapshot.Id, current, before, after, await FindCustomFields(current, before, after));
        return versions is { Current: ExampleSentence c, After: ExampleSentence a } ? await WithTranslationIds(versions, c, versions.Before as ExampleSentence, a) : versions;
    }

    /// <summary>The definitions of all custom fields that one of the versions has a text in, also those that were deleted since.</summary>
    private async Task<Dictionary<Guid, CustomFieldDefinition>> FindCustomFields(params IObjectWithId?[] versions)
    {
        var fields = new Dictionary<Guid, CustomFieldDefinition>();
        foreach (var id in versions.SelectMany(v => CustomTexts(v).Keys).Distinct())
        {
            if (await dataModel.GetLatest<CustomFieldDefinition>(id) is { } field) fields[id] = field;
        }
        return fields;
    }

    /// <summary>An example had one translation without an id of its own. The sync has given it one since. Here it has that one in all versions.</summary>
    private async Task<Versions> WithTranslationIds(Versions versions, ExampleSentence current, ExampleSentence? before, ExampleSentence after)
    {
        await using ICrdtDbContext dbContext = await dbContextFactory.CreateDbContextAsync();
        var changes = await dbContext.Set<ChangeEntity<IChange>>().Where(c => c.EntityId == current.Id).ToArrayAsync();
        var id = changes.Select(c => c.Change).OfType<SetFirstTranslationIdChange>().LastOrDefault()?.TranslationId ?? current.DefaultFirstTranslationId;
        return versions with { Current = WithId(current), Before = before is null ? null : WithId(before), After = WithId(after) };

        ExampleSentence WithId(ExampleSentence example)
        {
            example = example.Copy();
            foreach (var t in example.Translations.Where(t => Translation.IsMissingTranslationId(t.Id) || t.Id == example.DefaultFirstTranslationId)) t.Id = id;
            return example;
        }
    }

    private async Task<(VersionRestore Restore, List<IChange> Changes)?> Plan(Versions versions, bool undo)
    {
        if (undo && versions.Before is null) return null;
        var current = versions.Current;
        var version = (current, versions.Before, versions.After) switch
        {
            _ when !undo => versions.After,
            (Entry c, Entry b, Entry a) => WithoutChange(c, b, a),
            (Sense c, Sense b, Sense a) => WithoutChange(c, b, a),
            (ExampleSentence c, ExampleSentence b, ExampleSentence a) => WithoutChange(c, b, a),
            _ => throw new NotSupportedException(current.GetType().Name),
        };
        if (undo)
        {
            ((IHasCustomFields)version).CustomFields = WithoutChange(versions);
            await KeepTextsOfMerged(current as IMergeable, versions.After, version, versions.CustomFields);
        }

        await using var repo = await repoFactory.CreateRepoAsync();
        var missing = new List<(LeftOutPartKind, IObjectWithId)>();
        var (restored, changes) = (current, version) switch
        {
            (Entry c, Entry v) => await RestoreEntry(c, v, repo, missing),
            (Sense c, Sense v) => await RestoreSense(c, v, repo, missing),
            (ExampleSentence c, ExampleSentence v) => RestoreExample(c, v),
            _ => throw new NotSupportedException(version.GetType().Name),
        };
        changes.AddRange(await RestoreCustomFields(versions, version, restored, undo, missing));
        if (changes.Count == 0) return null;
        var writingSystems = await api.GetWritingSystems();
        LeftOutPart[] leftOut = [.. missing.Select(m => new LeftOutPart(m.Item1, ActivityChangeInfoResolver.PlainName(m.Item2, writingSystems)))];
        return (new VersionRestore(current, restored, versions.SnapshotId, undo, leftOut), changes);
    }

    private static Entry WithoutChange(Entry current, Entry before, Entry after) => current with
    {
        LexemeForm = TakeBack(current.LexemeForm, before.LexemeForm, after.LexemeForm),
        CitationForm = TakeBack(current.CitationForm, before.CitationForm, after.CitationForm),
        LiteralMeaning = TakeBack(current.LiteralMeaning, before.LiteralMeaning, after.LiteralMeaning),
        Note = TakeBack(current.Note, before.Note, after.Note),
        MorphType = before.MorphType == after.MorphType ? current.MorphType : before.MorphType,
        ComplexFormTypes = TakeBack(current.ComplexFormTypes, before.ComplexFormTypes, after.ComplexFormTypes),
        PublishIn = TakeBack(current.PublishIn, before.PublishIn, after.PublishIn),
    };

    private static Sense WithoutChange(Sense current, Sense before, Sense after)
    {
        var version = current.Copy();
        version.Gloss = TakeBack(current.Gloss, before.Gloss, after.Gloss);
        version.Definition = TakeBack(current.Definition, before.Definition, after.Definition);
        version.SemanticDomains = TakeBack(current.SemanticDomains, before.SemanticDomains, after.SemanticDomains);
        if (before.PartOfSpeechId != after.PartOfSpeechId) (version.PartOfSpeechId, version.PartOfSpeech) = (before.PartOfSpeechId, before.PartOfSpeech);
        version.Pictures = [.. TakeBack(before.Pictures,
            old => after.Pictures.Find(p => p.Id == old.Id),
            old => current.Pictures.Find(p => p.Id == old.Id),
            (now, old, then) => new Picture
            {
                Id = now.Id,
                Caption = TakeBack(now.Caption, old.Caption, then.Caption),
                MediaUri = old.MediaUri == then.MediaUri ? now.MediaUri : old.MediaUri,
            })];
        return version;
    }

    private static ExampleSentence WithoutChange(ExampleSentence current, ExampleSentence before, ExampleSentence after)
    {
        var version = current.Copy();
        version.Sentence = TakeBack(current.Sentence, before.Sentence, after.Sentence);
        if (!IsSame(before.Reference, after.Reference)) version.Reference = before.Reference;
        version.Translations = [.. TakeBack(before.Translations,
            old => after.Translations.FirstOrDefault(t => t.Id == old.Id),
            old => current.Translations.FirstOrDefault(t => t.Id == old.Id),
            (now, old, then) => new Translation { Id = now.Id, Text = TakeBack(now.Text, old.Text, then.Text) })];
        return version;
    }

    /// <summary>
    /// What was merged into it since brought its texts along, often beside the one that the change wrote. The change didn't do that, and the merged one is gone.
    /// Not headwords: they are chosen, not joined
    /// </summary>
    private async Task KeepTextsOfMerged(IMergeable? into, IObjectWithId after, IObjectWithId version, Dictionary<Guid, CustomFieldDefinition> customFields)
    {
        foreach (var id in into?.MergedHere ?? [])
        {
            var merged = await dataModel.GetLatest<IMergeable>(id);
            switch (into, merged, after, version)
            {
                case (Entry c, Entry m, Entry a, Entry v):
                    Keep(c.LiteralMeaning, m.LiteralMeaning, a.LiteralMeaning, v.LiteralMeaning);
                    Keep(c.Note, m.Note, a.Note, v.Note);
                    break;
                case (Sense c, Sense m, Sense a, Sense v):
                    Keep(c.Definition, m.Definition, a.Definition, v.Definition);
                    foreach (var (ws, text) in m.Gloss.Values)
                    {
                        if (IsFromMerged(c.Gloss[ws], text, a.Gloss[ws], v.Gloss[ws])) v.Gloss[ws] = v.Gloss[ws] == "" ? text : $"{v.Gloss[ws]}; {text}";
                    }
                    break;
            }
            foreach (var (fieldId, texts) in CustomTexts(merged as IObjectWithId))
            {
                if (customFields.TryGetValue(fieldId, out var field)) KeepCustom(field, texts, into as IObjectWithId, after, version);
            }
            await KeepTextsOfMerged(merged, after, version, customFields);
        }

        static void Keep(RichMultiString now, RichMultiString merged, RichMultiString then, RichMultiString version)
        {
            foreach (var (ws, text) in merged)
            {
                if (!IsFromMerged(Plain(now), text.GetPlainText(), Plain(then), Plain(version))) continue;
                version[ws] = JoinedTexts.Join(version, new() { [ws] = text })[ws];

                string Plain(RichMultiString texts) => texts.TryGetValue(ws, out var t) ? t.GetPlainText() : "";
            }
        }

        static void KeepCustom(CustomFieldDefinition field, RichMultiString merged, IObjectWithId? now, IObjectWithId then, IObjectWithId version)
        {
            foreach (var (ws, text) in merged)
            {
                if (IsFromMerged(Plain(now), text.GetPlainText(), Plain(then), Plain(version)))
                    CustomTextMerge.Join(((IHasCustomFields)version).CustomFields!, field, new() { [ws] = text });

                // A single text can have moved to another language with the merge
                string Plain(IObjectWithId? obj) => CustomTexts(obj).GetValueOrDefault(field.Id, [])
                    .FirstOrDefault(t => t.Key == ws || field.Type == CustomFieldType.SingleText).Value?.GetPlainText() ?? "";
            }
        }

        static bool IsFromMerged(string now, string merged, string then, string version) =>
            merged != "" && JoinedTexts.HasWords(now, merged) && !JoinedTexts.HasWords(then, merged) && !JoinedTexts.HasWords(version, merged);
    }

    private static CustomFieldValues WithoutChange(Versions versions)
    {
        var (current, before, after) = (CustomTexts(versions.Current), CustomTexts(versions.Before), CustomTexts(versions.After));
        var texts = current.ToDictionary();
        foreach (var fieldId in before.Keys.Union(after.Keys))
        {
            var (now, old, then) = (current.GetValueOrDefault(fieldId, []), before.GetValueOrDefault(fieldId, []), after.GetValueOrDefault(fieldId, []));
            // It has one text, in whatever language
            var isSingle = versions.CustomFields.GetValueOrDefault(fieldId)?.Type == CustomFieldType.SingleText;
            if (!isSingle) texts[fieldId] = TakeBack(now, old, then);
            else if (!old.Keys.Union(then.Keys).All(ws => IsSame(Get(old, ws), Get(then, ws)))) texts[fieldId] = old;
        }
        return new CustomFieldValues { Texts = texts }.Copy();

        static RichString? Get(RichMultiString texts, WritingSystemId ws) => texts.TryGetValue(ws, out var text) ? text : null;
    }

    private static Dictionary<Guid, RichMultiString> CustomTexts(IObjectWithId? obj) => (obj as IHasCustomFields)?.CustomFields?.Texts ?? [];

    /// <summary>The current texts, but the old ones where the change wrote or emptied one.</summary>
    private static MultiString TakeBack(MultiString current, MultiString before, MultiString after)
    {
        var texts = current.Copy();
        foreach (var ws in before.Values.Keys.Union(after.Values.Keys))
        {
            if (Text(before, ws) == Text(after, ws)) continue;
            if (Text(before, ws) == "") texts.Values.Remove(ws);
            else texts[ws] = before[ws];
        }
        return texts;
    }

    private static RichMultiString TakeBack(RichMultiString current, RichMultiString before, RichMultiString after)
    {
        var texts = current.Copy();
        foreach (var ws in before.Keys.Union(after.Keys))
        {
            before.TryGetValue(ws, out var old);
            after.TryGetValue(ws, out var then);
            if (IsSame(old, then)) continue;
            if (old is null) texts.Remove(ws);
            else texts[ws] = old;
        }
        return texts;
    }

    private static List<T> TakeBack<T>(IEnumerable<T> current, IEnumerable<T> before, IEnumerable<T> after) where T : IObjectWithId =>
        [.. current.ExceptBy(Added(before, after).Select(i => i.Id), i => i.Id), .. Added(current, Added(after, before))];

    /// <summary>The parts from before the change. One that was removed by another change stays removed.</summary>
    private static IEnumerable<T> TakeBack<T>(IEnumerable<T> before, Func<T, T?> findAfter, Func<T, T?> findCurrent, Func<T, T, T, T> takeBack) where T : class
    {
        foreach (var old in before)
        {
            var (then, now) = (findAfter(old), findCurrent(old));
            if (then is null) yield return now ?? old;
            else if (now is not null) yield return takeBack(now, old, then);
        }
    }

    private async Task<IChange[]> RestoreCustomFields(Versions versions, IObjectWithId version, IObjectWithId restored, bool undo, List<(LeftOutPartKind, IObjectWithId)> missing)
    {
        if (versions.CustomFields.Count == 0) return [];
        ((IHasCustomFields)versions.Current).CustomFields ??= new();
        var (current, old) = (CustomTexts(versions.Current), CustomTexts(version));
        var texts = new CustomFieldValues { Texts = current }.Copy();
        foreach (var (fieldId, field) in versions.CustomFields)
        {
            var oldTexts = OldTexts(current.GetValueOrDefault(fieldId, []), old.GetValueOrDefault(fieldId, []));
            if (field.DeletedAt is not null)
            {
                if (oldTexts.Count > 0) missing.Add((LeftOutPartKind.CustomField, field));
            }
            // FieldWorks can have had a text that FW Lite didn't know yet
            else if (undo || old.ContainsKey(fieldId) || await KnewCustomField(versions.CommitId, fieldId))
            {
                if (oldTexts.Count > 0) texts.Texts[fieldId] = oldTexts;
                else texts.RemoveReference(fieldId);
            }
        }
        ((IHasCustomFields)restored).CustomFields = texts;
        return
        [
            ..CustomFieldValues.Diff(new() { Texts = current }, texts).Select(t => (IChange)(restored switch
            {
                Entry => new SetCustomFieldTextChange<Entry>(restored.Id, t.FieldId, t.Ws, t.Text),
                Sense => new SetCustomFieldTextChange<Sense>(restored.Id, t.FieldId, t.Ws, t.Text),
                ExampleSentence => new SetCustomFieldTextChange<ExampleSentence>(restored.Id, t.FieldId, t.Ws, t.Text),
                _ => throw new NotSupportedException(restored.GetType().Name),
            }))
        ];
    }

    private async Task<bool> KnewCustomField(Guid commitId, Guid fieldId) =>
        await dataModel.GetBeforeCommit<CustomFieldDefinition>(commitId, fieldId) is { DeletedAt: null, ValuesAreSynced: true };

    private static async Task<(IObjectWithId, List<IChange>)> RestoreEntry(Entry current, Entry version, MiniLcmRepository repo, List<(LeftOutPartKind, IObjectWithId)> missing)
    {
        // They stay, so what the older version was without them may not fit any more
        var hasComponents = await repo.ComplexFormComponents.AnyAsync(c => c.ComplexFormEntryId == current.Id);
        var types = await StillExisting(LeftOutPartKind.ComplexFormType, version.ComplexFormTypes, current.ComplexFormTypes, repo.ComplexFormTypes, missing);
        if (hasComponents && types.Count == 0 && current.ComplexFormTypes.Count > 0)
            types = await repo.ComplexFormTypes.Where(t => t.Id == MiniLcmApiComplexFormDefaultsWrapper.UnspecifiedComplexFormTypeId).ToListAsync();
        var restored = current with
        {
            LexemeForm = OldTexts(current.LexemeForm, version.LexemeForm),
            CitationForm = OldTexts(current.CitationForm, version.CitationForm),
            LiteralMeaning = OldTexts(current.LiteralMeaning, version.LiteralMeaning),
            Note = OldTexts(current.Note, version.Note),
            MorphType = OldMorphType(current.MorphType, version.MorphType, hasComponents),
            ComplexFormTypes = types,
            PublishIn = await StillExisting(LeftOutPartKind.Publication, version.PublishIn, current.PublishIn, repo.Publications, missing),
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

    /// <summary>The same rules as for any other edit: FieldWorks wouldn't take over the rest, and the next sync would take it back</summary>
    private static MorphTypeKind OldMorphType(MorphTypeKind current, MorphTypeKind version, bool hasComponents)
    {
        if (version != current && hasComponents) version = version.WithoutRoot();
        return current.CanChangeTo(version) ? version : current;
    }

    private static async Task<(IObjectWithId, List<IChange>)> RestoreSense(Sense current, Sense version, MiniLcmRepository repo, List<(LeftOutPartKind, IObjectWithId)> missing)
    {
        var restored = current.Copy();
        restored.Gloss = OldTexts(current.Gloss, version.Gloss);
        restored.Definition = OldTexts(current.Definition, version.Definition);
        restored.SemanticDomains = await StillExisting(LeftOutPartKind.SemanticDomain, version.SemanticDomains, current.SemanticDomains, repo.SemanticDomains, missing);
        if (version.PartOfSpeechId is not { } partOfSpeechId)
        {
            (restored.PartOfSpeechId, restored.PartOfSpeech) = (null, null);
        }
        else if (partOfSpeechId != current.PartOfSpeechId)
        {
            // when it is gone, the current one is better than none
            var old = version.PartOfSpeech ?? new PartOfSpeech { Id = partOfSpeechId };
            if (await StillExisting(LeftOutPartKind.PartOfSpeech, [old], [], repo.PartsOfSpeech, missing) is [var partOfSpeech])
                (restored.PartOfSpeechId, restored.PartOfSpeech) = (partOfSpeech.Id, partOfSpeech);
        }

        var pictureChanges = new List<IChange>();
        var newIds = new Dictionary<Guid, Guid>();
        foreach (var old in version.Pictures)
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
                Guid[] there = [.. version.Pictures.Select(p => newIds.GetValueOrDefault(p.Id, p.Id)).Where(id => id == old.Id || restored.Pictures.Exists(r => r.Id == id))];
                var place = Array.IndexOf(there, old.Id);
                var between = new BetweenPosition(place > 0 ? there[place - 1] : null, place + 1 < there.Length ? there[place + 1] : null);
                picture = old.Copy();
                picture.Caption = StringNormalizer.Normalize(old.Caption);
                // That can come back too, and FieldWorks refuses a picture that is there twice
                if (await repo.IsPictureInDeletedSense(old.Id)) picture.Id = newIds[old.Id] = Guid.NewGuid();
                pictureChanges.AddRange(CrdtPictureApi.CreateChanges(picture, restored, current.Id, between));
                picture.Order = OrderPicker.PickFreeOrder(restored.Pictures, between);
                restored.Pictures.Add(picture);
                restored.Pictures.Sort(Picture.ComparePictures);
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
            if (translation is not null)
            {
                var before = translation.Copy();
                translation.Text = OldTexts(translation.Text, old.Text);
                if (ExampleSentenceSync.DiffToUpdate(before, translation) is { } update) translationChanges.Add(new UpdateTranslationChange(current.Id, translation.Id, update.Patch));
            }
            else if (OldTexts(new(), old.Text) is { Count: > 0 } text)
            {
                translation = new Translation { Id = old.Id, Text = text };
                restored.Translations.Add(translation);
                translationChanges.Add(new AddTranslationChange(current.Id, translation.Copy()));
            }
        }

        var patch = ExampleSentenceSync.DiffToUpdate(current, restored)?.Patch;
        return (restored, [..patch is null ? [] : new[] { new JsonPatchExampleSentenceChange(current.Id, patch) }, ..translationChanges]);
    }

    private static string Text(MultiString texts, WritingSystemId ws) =>
        StringNormalizer.Normalize(texts.Values.TryGetValue(ws, out var text) && !StringNormalizer.IsOnlySpace(text) ? text : null) ?? "";

    private static bool IsSame(RichString? a, RichString? b) =>
        (StringNormalizer.Normalize(a)?.GetPlainText() ?? "") == (StringNormalizer.Normalize(b)?.GetPlainText() ?? "");

    /// <summary>A text that looks the same as now stays untouched, and an empty one is the same as none.</summary>
    private static MultiString OldTexts(MultiString current, MultiString version)
    {
        var texts = current.Copy();
        foreach (var ws in current.Values.Keys.Union(version.Values.Keys))
        {
            var old = Text(version, ws);
            if (old == Text(current, ws)) continue;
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
        if (IsSame(current, version)) return current;
        return StringNormalizer.Normalize(version) is { IsEmpty: false } old ? old : null;
    }

    /// <summary>One that is there now stays, even if it was deleted: an entry keeps its deleted publications.</summary>
    private static async Task<List<T>> StillExisting<T>(LeftOutPartKind kind, IEnumerable<T> items, IEnumerable<T> current, IQueryable<T> existing, List<(LeftOutPartKind, IObjectWithId)> missing)
        where T : class, IObjectWithId
    {
        var known = current.DistinctBy(i => i.Id).ToDictionary(i => i.Id);
        var ids = items.Select(i => i.Id).Where(id => !known.ContainsKey(id)).ToArray();
        if (ids.Length > 0)
        {
            foreach (var found in await existing.Where(o => ids.Contains(o.Id)).ToArrayAsync()) known[found.Id] = found;
        }
        missing.AddRange(items.Where(i => !known.ContainsKey(i.Id)).Select(i => (kind, (IObjectWithId)i)));
        return [.. items.Where(i => known.ContainsKey(i.Id)).Select(i => known[i.Id])];
    }

    private static IEnumerable<T> Added<T>(IEnumerable<T> before, IEnumerable<T> after) where T : IObjectWithId =>
        after.ExceptBy(before.Select(i => i.Id), i => i.Id);
}
