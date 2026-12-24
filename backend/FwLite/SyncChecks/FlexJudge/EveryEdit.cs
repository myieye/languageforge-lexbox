using MiniLcm;
using MiniLcm.Media;
using MiniLcm.Models;
using MiniLcm.SyncHelpers;
using SyncChecks.Footprint;
using SyncChecks.GeneratedProjects;

namespace SyncChecks.FlexJudge;

/// <summary>
/// Everything that can be done to a lexicon in FwLite, on whatever the project holds. Each step is one sync.
/// <see cref="FlexJudgeTests"/> measures that nothing FwLite supports is left out.
/// </summary>
public class EveryEdit
{
    private const string NewVernacular = "sw";

    private readonly IMiniLcmApi _api;
    private readonly string _vernacular;
    private readonly string _analysis;
    private readonly HashSet<Guid> _used = [];
    private readonly string _step;
    private int _created;

    private EveryEdit(IMiniLcmApi api, WritingSystems writingSystems, string step)
    {
        _api = api;
        _step = step;
        _vernacular = writingSystems.Vernacular.First(ws => !ws.IsAudio).WsId.Code;
        _analysis = writingSystems.Analysis[0].WsId.Code;
    }

    /// <param name="canAddPublications">Whether FLEx can, in this project</param>
    public static IReadOnlyList<(string Name, Func<IMiniLcmApi, Task> Edit)> Steps(bool canAddPublications) =>
    [
        (nameof(Create), async api => await (await On(api, nameof(Create))).Create(canAddPublications)),
        (nameof(Change), async api => await (await On(api, nameof(Change))).Change()),
        (nameof(Move), async api => await (await On(api, nameof(Move))).Move()),
        (nameof(Delete), async api => await (await On(api, nameof(Delete))).Delete()),
    ];

    private static async Task<EveryEdit> On(IMiniLcmApi api, string step) => new(api, await api.GetWritingSystems(), step);

    private async Task Create(bool canAddPublications)
    {
        await _api.CreateWritingSystem(new()
        {
            Id = NewId(), WsId = NewVernacular, Name = "Swahili", Abbreviation = "Swa", Font = "Arial", Type = WritingSystemType.Vernacular,
        });
        var newPartOfSpeech = await _api.CreatePartOfSpeech(new() { Id = NewId(), Name = { [_analysis] = "new part of speech" } });
        if (canAddPublications) await _api.CreatePublication(new() { Id = NewId(), Name = { [_analysis] = "new publication" } });
        var publication = await _api.GetPublications().LastAsync();
        var newDomain = await _api.CreateSemanticDomain(new() { Id = NewId(), Code = "9.9.9", Name = { [_analysis] = "new domain" }, Abbreviation = { [_analysis] = "9.9.9" } });
        var newType = await _api.CreateComplexFormType(new() { Id = NewId(), Name = new() { [_analysis] = "new type" } });
        var oldPartOfSpeech = await _api.GetPartsOfSpeech().FirstAsync(p => p.Id != newPartOfSpeech.Id);
        var picture = await _api.GetAllEntries().SelectMany(e => e.Senses).SelectMany(s => s.Pictures).Select(p => (MediaUri?)p.MediaUri).FirstOrDefaultAsync(uri => uri != MediaUri.NotFound);

        foreach (var kind in Enum.GetValues<MorphTypeKind>().Where(k => k != MorphTypeKind.Unknown))
        {
            await _api.CreateEntry(new()
            {
                Id = NewId(),
                MorphType = kind,
                LexemeForm = { [_vernacular] = kind == MorphTypeKind.Circumfix ? "left right" : $"new {kind}" },
                PublishIn = [publication],
                Senses = [NewSense(oldPartOfSpeech), NewSense(newPartOfSpeech), NewSense(null)],
            });
        }

        // Some projects have few entries that nothing else depends on
        for (var i = 0; i < 6; i++) await _api.CreateEntry(NewEntry($"plain {i}"));

        var entries = await PlainEntries(6);
        // Two homographs of an entry that had none, one of them with the form as its citation form
        await _api.CreateEntry(NewEntry(entries[0].LexemeForm[_vernacular]));
        await _api.CreateEntry(NewEntry("other form", citationForm: entries[0].LexemeForm[_vernacular]));

        var complexForm = NewEntry("new complex form");
        complexForm.ComplexFormTypes = [newType];
        complexForm.Components = [.. entries[1..4].Select(e => Link(complexForm.Id, e.Id))];
        await _api.CreateEntry(complexForm);
        await _api.CreateComplexFormComponent(Link(entries[4].Id, entries[5].Id));
        await _api.CreateComplexFormComponent(Link(entries[4].Id, entries[3].Id, entries[3].Senses[0].Id));
        await _api.CreateSense(entries[5].Id, NewSense(oldPartOfSpeech));
        await _api.CreateSense(entries[5].Id, NewSense(null));

        var variantTypes = await _api.GetVariantTypes().Take(2).ToArrayAsync();
        for (var i = 0; i < 4; i++)
        {
            var variant = NewEntry($"variant {i}");
            await _api.CreateEntry(variant);
            await _api.CreateVariant(new()
            {
                Id = NewId(),
                VariantEntryId = variant.Id,
                MainEntryId = entries[i].Id,
                MainSenseId = i % 2 == 0 ? null : entries[i].Senses[0].Id,
                Types = [.. variantTypes.Take(i).Select((t, order) => t.ToRef(order + 1))],
                HideMinorEntry = i % 2 == 0,
                Comment = { [_analysis] = Text("new") },
            });
        }

        Entry NewEntry(string form, string? citationForm = null)
        {
            var entry = new Entry { Id = NewId(), MorphType = MorphTypeKind.Stem, LexemeForm = { [_vernacular] = form }, Senses = [NewSense(oldPartOfSpeech)] };
            if (citationForm is not null) entry.CitationForm[_vernacular] = citationForm;
            entry.LiteralMeaning[_analysis] = Text("literal meaning");
            entry.Note[_analysis] = Text("note");
            return entry;
        }

        Sense NewSense(PartOfSpeech? partOfSpeech) => new()
        {
            Id = NewId(),
            Gloss = { [_analysis] = "new" },
            Definition = { [_analysis] = Text("new") },
            PartOfSpeech = partOfSpeech,
            PartOfSpeechId = partOfSpeech?.Id,
            SemanticDomains = [newDomain],
            ExampleSentences = [NewExample(), NewExample()],
            Pictures = picture is null ? [] : [NewPicture(picture.Value), NewPicture(picture.Value)],
        };

        ExampleSentence NewExample() => new()
        {
            Id = NewId(),
            Sentence = { [_vernacular] = new RichString("new", _vernacular) },
            Reference = Text("new"),
            Translations = [new() { Id = NewId(), Text = { [_analysis] = Text("new") } }, new() { Id = NewId(), Text = { [_analysis] = Text("second") } }],
        };

        Picture NewPicture(MediaUri file) => new() { Id = NewId(), MediaUri = file, Caption = { [_vernacular] = new RichString("new", _vernacular) } };
    }

    private async Task Change()
    {
        var number = 0;
        foreach (var entry in (await Entries()).Where(e => e.Senses.Any(s => s.ExampleSentences.Count > 0 || s.Pictures.Count > 0)).Take(10))
            await _api.EditEntry(entry.Id, e => EditTexts(e, $"edited {number++}"));

        // Where FLEx has no object to put the text in yet
        foreach (var entry in (await Entries()).Where(e => e.LexemeForm.Values.Count == 0).Take(3))
            await _api.EditEntry(entry.Id, e => e.LexemeForm[_vernacular] = $"first form {number++}");

        // Into, out of and between groups of homographs
        var homographs = (await Entries()).GroupBy(e => e.LexemeForm[_vernacular]).Where(g => g.Key != "" && g.Count() > 1).ToArray();
        var plain = await PlainEntries(3);
        await _api.EditEntry(plain[0].Id, e => e.LexemeForm[_vernacular] = homographs[0].Key);
        await _api.EditEntry(plain[1].Id, e => e.CitationForm[_vernacular] = homographs[0].Key);
        await _api.EditEntry(homographs[^1].First().Id, e => e.LexemeForm[_vernacular] = "no homograph now");

        // Of senses that share their grammatical info, that have some of their own, and that have none
        var partsOfSpeech = await _api.GetPartsOfSpeech().OrderBy(p => p.Id).ToArrayAsync();
        foreach (var (i, entry) in (await Entries()).Where(e => e.Senses.Count > 1).Take(12).Index())
        {
            var current = entry.Senses[0].PartOfSpeechId;
            await _api.SetSensePartOfSpeech(entry.Senses[0].Id, i % 4 == 3 ? null : partsOfSpeech.First(p => p.Id != current).Id);
        }

        var publications = await _api.GetPublications().ToListAsync();
        await _api.EditEntry(plain[2].Id, e => e.PublishIn = [publications[^1]]);
        var domains = await _api.GetSemanticDomains().Take(5).ToListAsync();
        var withDomain = (await Entries()).First(e => e.Senses.Any(s => s.SemanticDomains.Count > 0));
        await _api.EditEntry(withDomain.Id, e => e.Senses.First(s => s.SemanticDomains.Count > 0).SemanticDomains = [domains[^1]]);

        foreach (var variant in (await Entries()).SelectMany(e => e.VariantOf).Take(3))
        {
            var edited = variant.Copy();
            edited.HideMinorEntry = !variant.HideMinorEntry;
            edited.Comment[_analysis] = Text("edited");
            await _api.UpdateVariant(variant, edited);
            var type = await _api.GetVariantTypes().FirstAsync(t => variant.Types.All(used => used.Id != t.Id));
            await _api.AddVariantType(edited, type.Id);
            if (variant.Types.Count > 0) await _api.RemoveVariantType(edited, variant.Types[0].Id);
        }

        await Rename(partsOfSpeech[0], p => p.Copy(), p => p.Name[_analysis] = "renamed", _api.UpdatePartOfSpeech);
        await Rename(publications[^1], p => p.Copy(), p => p.Name[_analysis] = "renamed", _api.UpdatePublication);
        await Rename(domains[0], p => p.Copy(), p => p.Name[_analysis] = "renamed", _api.UpdateSemanticDomain);
        await Rename(await _api.GetComplexFormTypes().FirstAsync(), p => p.Copy(), p => p.Name[_analysis] = "renamed", _api.UpdateComplexFormType);
        await Rename(await _api.GetMorphTypes().FirstAsync(), p => p.Copy(), p => (p.Name[_analysis], p.Abbreviation[_analysis]) = ("renamed", "rn"), _api.UpdateMorphType);
        await Rename((await _api.GetWritingSystems()).Analysis[0], ws => ws.Copy(), ws => ws.Abbreviation = "renamed", _api.UpdateWritingSystem);

        static async Task Rename<T>(T before, Func<T, T> copy, Action<T> edit, Func<T, T, IMiniLcmApi?, Task<T>> update)
        {
            var after = copy(before);
            edit(after);
            await update(before, after, null);
        }
    }

    private async Task Move()
    {
        var target = (await PlainEntries(1))[0];
        // Its own grammatical info, and one that stays behind for a sense that shares it
        foreach (var entry in (await Entries()).Where(e => e.Id != target.Id && e.Senses is [{ PartOfSpeechId: not null }, _, ..]).Take(3))
            await _api.MoveSense(target.Id, entry.Senses[0].Id, new BetweenPosition(null, target.Senses[0].Id), MoveKind.Reparent);

        // Where there was nothing before
        var (emptyEntry, emptySense) = (new Entry { Id = NewId(), LexemeForm = { [_vernacular] = "empty" } }, new Sense { Id = NewId(), Gloss = { [_analysis] = "empty" } });
        await _api.CreateEntry(emptyEntry);
        await _api.CreateSense(target.Id, emptySense);
        await _api.MoveSense(emptyEntry.Id, (await Entries()).First(e => e.Id != target.Id && e.Senses is [{ PartOfSpeechId: not null }, _, ..]).Senses[0].Id, new BetweenPosition(null, null), MoveKind.Reparent);
        var example = Senses(s => s.ExampleSentences.Count > 0, await Entries())[0].ExampleSentences[0];
        await _api.MoveExampleSentence(target.Id, emptySense.Id, example.Id, new BetweenPosition(null, null), MoveKind.Reparent);
        if (Senses(s => s.Pictures.Count > 0, await Entries()) is [var withPicture, ..])
            await _api.MovePicture(target.Id, emptySense.Id, withPicture.Pictures[0].Id, new BetweenPosition(null, null), MoveKind.Reparent);

        var ordered = (await Entries()).First(e => e.Senses is [_, _, ..] && e.Id != target.Id);
        await _api.MoveSense(ordered.Id, ordered.Senses[0].Id, new BetweenPosition(ordered.Senses[^1].Id, null));
        var withExamples = Senses(s => s.ExampleSentences.Count > 1, await Entries())[..2];
        await _api.MoveExampleSentence(withExamples[0].EntryId, withExamples[0].Id, withExamples[0].ExampleSentences[0].Id, new BetweenPosition(withExamples[0].ExampleSentences[^1].Id, null));
        await _api.MoveExampleSentence(withExamples[0].EntryId, withExamples[0].Id, withExamples[1].ExampleSentences[0].Id, new BetweenPosition(null, withExamples[0].ExampleSentences[1].Id), MoveKind.Reparent);
        if (Senses(s => s.Pictures.Count > 1, await Entries()) is [var first, var second, ..])
        {
            await _api.MovePicture(first.EntryId, first.Id, first.Pictures[0].Id, new BetweenPosition(first.Pictures[^1].Id, null));
            await _api.MovePicture(first.EntryId, first.Id, second.Pictures[0].Id, new BetweenPosition(null, first.Pictures[1].Id), MoveKind.Reparent);
        }

        var complexForm = (await Entries()).First(e => e.Components.Count > 2);
        await _api.MoveComplexFormComponent(complexForm.Components[0], new BetweenPosition<ComplexFormComponent>(complexForm.Components[^1], null));
        var variant = (await Entries()).SelectMany(e => e.VariantOf).First(v => v.Types.Count > 1);
        await _api.MoveVariantType(variant, variant.Types[0].Id, new BetweenPosition(variant.Types[^1].Id, null));
        var writingSystems = (await _api.GetWritingSystems()).Analysis;
        if (writingSystems.Length > 2) await _api.MoveWritingSystem(writingSystems[2].WsId, WritingSystemType.Analysis, new(writingSystems[0].WsId, writingSystems[1].WsId));
    }

    private async Task Delete()
    {
        // Lists first, while entries still use what is deleted
        var usedPartOfSpeech = (await Entries()).SelectMany(e => e.Senses).First(s => s.PartOfSpeechId is not null).PartOfSpeechId!.Value;
        await _api.DeletePartOfSpeech(usedPartOfSpeech);
        await _api.DeletePublication((await _api.GetPublications().ToArrayAsync())[^1].Id);
        await _api.DeleteSemanticDomain((await Entries()).SelectMany(e => e.Senses).SelectMany(s => s.SemanticDomains).First().Id);
        await _api.DeleteComplexFormType((await Entries()).SelectMany(e => e.ComplexFormTypes).First().Id);

        var translated = Senses(s => s.ExampleSentences.Any(e => e.Translations.Count > 1), await Entries())[0];
        var example = translated.ExampleSentences.First(e => e.Translations.Count > 1);
        await _api.RemoveTranslation(translated.EntryId, translated.Id, example.Id, example.Translations[0].Id);
        var withExample = Senses(s => s.ExampleSentences.Count > 0 && s.Id != translated.Id, await Entries())[0];
        await _api.DeleteExampleSentence(withExample.EntryId, withExample.Id, withExample.ExampleSentences[0].Id);
        if (Senses(s => s.Pictures.Count > 0, await Entries()) is [var withPicture, ..])
            await _api.DeletePicture(withPicture.EntryId, withPicture.Id, withPicture.Pictures[0].Id);

        // One that shares its grammatical info, one of its own, and the only sense
        foreach (var entry in (await Entries()).Where(e => e.Senses.Count > 1).Take(6)) await _api.DeleteSense(entry.Id, entry.Senses[^1].Id);
        var plain = (await PlainEntries(1))[0];
        foreach (var sense in plain.Senses) await _api.DeleteSense(plain.Id, sense.Id);

        var complexForms = (await Entries()).Where(e => e.Components.Count > 1).Take(3).ToArray();
        await _api.DeleteComplexFormComponent(complexForms[0].Components[0]);
        await _api.DeleteEntry(complexForms[1].Components[0].ComponentEntryId);
        await _api.DeleteEntry(complexForms[1].Id);
        await ClearTypes(complexForms[0]);

        // Without its main entry, and a link that goes by itself
        var variants = (await Entries()).SelectMany(e => e.VariantOf).ToArray();
        await _api.DeleteVariant(variants[0]);
        await _api.DeleteEntry(variants.First(v => v.MainEntryId != variants[0].MainEntryId).MainEntryId);
        await _api.DeleteEntry((await Entries()).First(e => e.MorphType == MorphTypeKind.Suffix).Id);
        foreach (var homographs in (await Entries()).GroupBy(e => e.LexemeForm[_vernacular]).Where(g => g.Key != "" && g.Count() > 1).Take(3).ToArray())
            await _api.DeleteEntry(homographs.First().Id);

        async Task ClearTypes(Entry entry)
        {
            foreach (var type in (await _api.GetEntry(entry.Id))!.ComplexFormTypes) await _api.RemoveComplexFormType(entry.Id, type.Id);
        }
    }

    private async Task<Entry[]> Entries() => await _api.GetAllEntries().OrderBy(e => e.Id).ToArrayAsync();

    private static Sense[] Senses(Func<Sense, bool> isWanted, Entry[] entries) => [.. entries.SelectMany(e => e.Senses).Where(isWanted)];

    /// <summary>Entries with a sense and nothing else that could get in the way, others each time.</summary>
    private async Task<Entry[]> PlainEntries(int count)
    {
        var entries = await Entries();
        var forms = entries.CountBy(e => e.LexemeForm[_vernacular]).ToDictionary();
        var plain = entries.Where(e => e is { Components: [], ComplexForms: [], VariantOf: [], Variants: [], Senses.Count: > 0, MorphType: MorphTypeKind.Stem }
            && e.LexemeForm[_vernacular] is { Length: > 0 } form && forms[form] == 1 && !_used.Contains(e.Id)).Take(count).ToArray();
        if (plain.Length < count) throw new InvalidOperationException($"The project has only {plain.Length} plain entries, {count} are needed");
        _used.UnionWith(plain.Select(e => e.Id));
        return plain;
    }

    private void EditTexts(Entry entry, string edited)
    {
        foreach (var (item, property) in FullEntry.TextsOf(entry))
        {
            switch (property.GetValue(item))
            {
                case MultiString text:
                    foreach (var ws in text.Values.Keys.Where(ws => !ws.IsAudio).ToArray()) text[ws] = edited;
                    break;
                case RichMultiString text:
                    foreach (var ws in text.Keys.Where(ws => !ws.IsAudio).ToArray()) text[ws] = new RichString(edited, ws);
                    break;
                case RichString: property.SetValue(item, Text(edited)); break;
            }
        }
    }

    // Edits pick what they change by id, so with random ids each run would test something else
    private Guid NewId() => StableGuids.For($"every edit/{_step}/{++_created}");

    private RichString Text(string text) => new(text, _analysis);

    private ComplexFormComponent Link(Guid complexForm, Guid component, Guid? sense = null) =>
        new() { Id = NewId(), ComplexFormEntryId = complexForm, ComponentEntryId = component, ComponentSenseId = sense };
}
