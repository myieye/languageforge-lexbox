using System.Text.Json;
using FwDataMiniLcmBridge.Tests.MiniLcmTests;
using FwLiteProjectSync.Tests.Fixtures;
using LcmCrdt;
using LcmCrdt.Changes;
using LcmCrdt.Changes.CustomJsonPatches;
using LcmCrdt.Changes.ExampleSentences;
using LcmCrdt.Utils;
using LexCore.Sync;
using Microsoft.Extensions.DependencyInjection;
using MiniLcm;
using MiniLcm.Media;
using MiniLcm.Models;
using MiniLcm.SyncHelpers;
using SIL.Harmony.Changes;
using SIL.LCModel;
using SIL.LCModel.Core.Cellar;
using SIL.LCModel.DomainServices;
using SIL.LCModel.Infrastructure;
using SystemTextJsonPatch;

namespace FwLiteProjectSync.Tests;

public class EditsOfTakenOutPartsBeforeTheSyncTests(SyncFixture fixture) : EditsOfTakenOutPartsTests(fixture, isMoveSyncedFirst: false), IClassFixture<SyncFixture>;

public class EditsOfTakenOutPartsAfterTheSyncTests(SyncFixture fixture) : EditsOfTakenOutPartsTests(fixture, isMoveSyncedFirst: true), IClassFixture<SyncFixture>;

/// <summary>FieldWorks takes a sense or example out of a word that FW Lite deletes, see <see cref="LateMoves"/></summary>
/// <param name="isMoveSyncedFirst">What FW Lite did before that arrives only then</param>
[Trait("Category", "Integration")]
public abstract class EditsOfTakenOutPartsTests(SyncFixture fixture, bool isMoveSyncedFirst)
{
    private readonly Dictionary<string, Guid> _ids = [];

    private IMiniLcmApi FwData => fixture.FwDataApi;
    private IMiniLcmApi Crdt => fixture.CrdtApi;

    private record Lite(string Name, Func<Word, (Guid, IChange)[]> Changes);
    private record Flex(string Name, Func<Word, Task> Edit);

    /// <summary>The parts of one word of the table, which all have the same content</summary>
    private record Word(EditsOfTakenOutPartsTests Test, int Number, bool IsDeleted, Taken Taken)
    {
        public string Prefix => $"{Number}{(IsDeleted ? "d" : "k")}.";
        public Guid Id(string name) => Test.Id(Prefix + name);
        /// <summary>Where FieldWorks has the sense now</summary>
        public Guid Place => Id("Into");
        public (Guid Entry, Guid Sense) ExamplePlace => Taken == Taken.Sense ? (Place, Id("moved")) : (Id("Other"), Id("otherSense"));
    }

    /// <summary>What FieldWorks takes out of the word</summary>
    public enum Taken { Sense, Example, SenseAndThenExample }

    /// <summary>
    /// Every edit of FW Lite with every edit that FieldWorks can make of the same thing, each in two words.
    /// Somebody in FW Lite deletes one of the two, which must not change what the sense or example that FieldWorks took out is like.
    /// </summary>
    [Fact]
    public async Task AreTheSameAsWithoutTheDelete()
    {
        fixture.FwDataApi.ReadCustomFieldValues = true;
        foreach (var (kind, tag) in new[] { (CustomFieldClass.Sense, LexSenseTags.kClassId), (CustomFieldClass.ExampleSentence, LexExampleSentenceTags.kClassId) })
        foreach (var (name, type, selector) in new[] { ("One", CellarPropertyType.String, WritingSystemServices.kwsAnal), ("Multi", CellarPropertyType.MultiUnicode, WritingSystemServices.kwsAnals) })
        {
            var field = new FieldDescription(fixture.FwDataApi.Cache) { Class = tag, Name = name + kind, Userlabel = name + kind, HelpString = "", Type = type, WsSelector = selector };
            fixture.FwDataApi.Do(field.UpdateCustomField);
        }
        foreach (var ws in new[] { "de", "es", "fr" })
        foreach (var type in new[] { WritingSystemType.Analysis, WritingSystemType.Vernacular })
            await FwData.CreateWritingSystem(new WritingSystem { Id = Guid.NewGuid(), WsId = ws, Name = ws, Abbreviation = ws, Font = "Arial", Type = type });
        var partsOfSpeech = new List<PartOfSpeech>();
        var domains = new List<SemanticDomain>();
        for (var i = 0; i < 3; i++)
        {
            partsOfSpeech.Add(await FwData.CreatePartOfSpeech(new() { Id = Guid.NewGuid(), Name = { ["en"] = $"{i}" } }));
            domains.Add(await FwData.CreateSemanticDomain(new() { Id = Guid.NewGuid(), Code = $"9.9.{i}", Abbreviation = { ["en"] = $"{i}" }, Name = { ["en"] = $"{i}" } }));
        }

        var cases = Enum.GetValues<Taken>().SelectMany(taken => Cases(taken, partsOfSpeech, domains)).ToArray();
        Word[][] pairs = [.. cases.Select((test, i) => new[] { new Word(this, i, true, test.Taken), new Word(this, i, false, test.Taken) })];
        foreach (var word in pairs.SelectMany(p => p)) await Create(word, partsOfSpeech, domains);
        await fixture.SyncService.Import(fixture.CrdtApi, fixture.FwDataApi);
        await fixture.RegenerateAndGetSnapshot();
        await Task.Delay(10);
        var time = DateTimeOffset.UtcNow;
        await Task.Delay(10);

        var words = pairs.Zip(cases, (pair, test) => pair.Select(word => (Word: word, Test: test))).SelectMany(p => p).ToArray();
        foreach (var (word, test) in words)
        {
            if (test.Taken != Taken.Example) await FwData.MoveSense(word.Place, word.Id("moved"), new(null, null), MoveKind.Reparent);
            if (test.Taken != Taken.Sense) await FwData.MoveExampleSentence(word.Id("Other"), word.Id("otherSense"), word.Id("example"), new(null, null), MoveKind.Reparent);
        }
        if (isMoveSyncedFirst) await Sync();
        List<(Guid, IChange)> changes = [];
        foreach (var (word, test) in words)
        {
            if (test.Flex is { } flex) await flex.Edit(word);
            (Guid, IChange)[] delete = word.IsDeleted ? [(word.Id("From"), new DeleteChange<Entry>(word.Id("From")))] : [];
            var edits = test.Lite.Changes(word);
            changes.AddRange(word.Number % 2 == 0 ? [.. edits, .. delete] : [.. delete, .. edits]);
        }
        await LateMoveSyncTests.Receive(fixture, time, [.. changes]);

        await Sync();
        List<string> differences = [];
        foreach (var (api, name) in new[] { (FwData, "FieldWorks"), (Crdt, "FW Lite") })
        {
            var entries = await api.GetAllEntries().ToDictionaryAsync(e => e.Id);
            foreach (var (pair, test) in pairs.Zip(cases)) Compare(name, entries, pair, test);
        }
        differences.Should().BeEmpty();
        (await Sync()).Should().Be(new SyncResult(0, 0), "the next sync has nothing to do");

        void Compare(string name, Dictionary<Guid, Entry> entries, Word[] pair, (Taken Taken, Lite Lite, Flex? Flex) test)
        {
            var (deleted, kept) = (Content(entries, pair[0]), Content(entries, pair[1]));
            var what = $"{name} with {test.Taken} taken out, {test.Lite.Name}, {test.Flex?.Name ?? "nothing"} in FieldWorks{(pair[0].Number % 2 == 0 ? "" : ", edited after the delete")}";
            if (!deleted.Parts.SequenceEqual(kept.Parts)) differences.Add($"{what}: {string.Join("; ", deleted.Parts.Except(kept.Parts))} instead of {string.Join("; ", kept.Parts.Except(deleted.Parts))}");
            // It is where one of the two wanted it, but without the word that isn't always the same one
            else if (deleted.Places != kept.Places && !test.Lite.Name.EndsWith("moved away") && !BothArranged(test)) differences.Add($"{what}: {deleted.Places} instead of {kept.Places}");
        }

        static bool BothArranged((Taken, Lite Lite, Flex? Flex) test) => Arranges(test.Lite.Name) && Arranges(test.Flex?.Name);
        static bool Arranges(string? edit) => edit is not null && (edit.Contains("added") || edit.EndsWith("order") || edit.EndsWith("moved in")) && (edit.StartsWith("example") || edit.StartsWith("picture"));

        // Each part with what is in it, and where the parts are
        (string[] Parts, string Places) Content(Dictionary<Guid, Entry> entries, Word word)
        {
            var senses = new[] { "Into", "Other", "Third" }.SelectMany(name => entries[word.Id(name)].Senses).ToArray();
            var names = _ids.Where(id => id.Key.StartsWith(word.Prefix)).ToDictionary(id => id.Value, id => id.Key[word.Prefix.Length..]);
            return ([.. senses.Select(s => $"{names[s.Id]} {Serialize(Simple(s))}").Concat(senses.SelectMany(s => s.ExampleSentences).Select(e => $"{names[e.Id]} {Serialize(SimpleExample(e))}"))
                .Concat(senses.SelectMany(s => s.Pictures).Select(p => $"{names[p.Id]} {Serialize(Texts(p.Caption))}")).Order()],
                string.Join(" ", senses.Select(s => $"{names[s.Id]}({string.Join(",", s.ExampleSentences.Select(e => names[e.Id]).Concat(s.Pictures.Select(p => names[p.Id])))})")));
        }

        string Serialize(object value) => JsonSerializer.Serialize(value);
        object Simple(Sense s) => new
        {
            Gloss = s.Gloss.Values.Select(v => $"{v.Key}:{v.Value}").Order(), Definition = Texts(s.Definition), PartOfSpeech = partsOfSpeech.FindIndex(p => p.Id == s.PartOfSpeechId),
            Domains = s.SemanticDomains.Select(d => domains.FindIndex(x => x.Id == d.Id)).Order(), Custom = Custom(s.CustomFields),
        };
        object SimpleExample(ExampleSentence e) => new
        {
            Sentence = Texts(e.Sentence), Reference = e.Reference?.GetPlainText(), Custom = Custom(e.CustomFields), Translations = e.Translations.Select(t => string.Join(",", Texts(t.Text))).Order()
        };
        static IEnumerable<string> Texts(RichMultiString texts) => texts.Select(t => $"{t.Key}:{t.Value.GetPlainText()}").Order();
        static IEnumerable<string> Custom(CustomFieldValues? values) => values?.Texts.SelectMany(f => Texts(f.Value).Select(t => $"{FieldNames[f.Key]} {t}")).Order().ToArray() ?? [];
    }

    private Guid Id(string name)
    {
        if (!_ids.TryGetValue(name, out var id)) _ids[name] = id = Guid.NewGuid();
        return id;
    }

    private async Task<SyncResult> Sync()
    {
        using var stamp = fixture.Services.GetRequiredService<CommitMetadataInterceptor>().Intercept(metadata => metadata.AuthorName = CommitHelpers.FieldWorksAuthorName);
        var snapshot = await fixture.Services.GetRequiredService<ProjectSnapshotService>().GetProjectSnapshot(fixture.FwDataApi.Project);
        var result = await fixture.SyncService.Sync(fixture.CrdtApi, fixture.FwDataApi, snapshot!);
        await fixture.RegenerateAndGetSnapshot();
        return result;
    }

    private static readonly Dictionary<Guid, string> FieldNames = new[] { CustomFieldClass.Sense, CustomFieldClass.ExampleSentence }
        .SelectMany(kind => new[] { (Id: One(kind), Name: "one"), (Id: Multi(kind), Name: "multi") }).ToDictionary(f => f.Id, f => f.Name);
    private static Guid One(string kind) => CustomFieldDefinition.MakeId(kind, "String", "One" + kind);
    private static Guid Multi(string kind) => CustomFieldDefinition.MakeId(kind, "MultiUnicode", "Multi" + kind);
    private static RichString Text(string text, string ws = "en") => new(text, ws);

    private async Task Create(Word word, List<PartOfSpeech> partsOfSpeech, List<SemanticDomain> domains)
    {
        await FwData.CreateEntry(new Entry
        {
            Id = word.Id("From"), LexemeForm = { ["en"] = word.Prefix + "From" },
            Senses =
            [
                new Sense
                {
                    Id = word.Id("moved"), Gloss = { ["en"] = "old", ["fr"] = "old" }, Definition = { ["en"] = Text("old") }, PartOfSpeechId = partsOfSpeech[0].Id, SemanticDomains = [domains[0]],
                    Pictures = [Picture("picture"), Picture("picture2")], CustomFields = CustomFields(CustomFieldClass.Sense),
                    ExampleSentences =
                    [
                        new() { Id = word.Id("example"), Sentence = { ["en"] = Text("old") }, Reference = Text("old"), Translations = [Translation("first"), Translation("second")], CustomFields = CustomFields(CustomFieldClass.ExampleSentence) },
                        new() { Id = word.Id("example2"), Sentence = { ["en"] = Text("old") } }
                    ],
                }
            ],
        });
        await FwData.CreateEntry(new Entry { Id = word.Id("Into"), LexemeForm = { ["en"] = word.Prefix + "Into" }, Senses = [new() { Id = word.Id("own"), Gloss = { ["en"] = "own" } }] });
        await FwData.CreateEntry(new Entry { Id = word.Id("Other"), LexemeForm = { ["en"] = word.Prefix + "Other" }, Senses = [new() { Id = word.Id("otherSense"), Gloss = { ["en"] = "other" } }] });
        await FwData.CreateEntry(new Entry { Id = word.Id("Third"), LexemeForm = { ["en"] = word.Prefix + "Third" }, Senses = [new() { Id = word.Id("thirdSense"), Gloss = { ["en"] = "third" }, ExampleSentences = [new() { Id = word.Id("thirdExample"), Sentence = { ["en"] = Text("third") } }] }] });

        Picture Picture(string name) => new() { Id = word.Id(name), MediaUri = new(Guid.NewGuid(), "localhost"), Caption = { ["en"] = Text("old") } };
        CustomFieldValues CustomFields(string kind) => new() { Texts = { [One(kind)] = new() { ["en"] = Text("old") }, [Multi(kind)] = new() { ["en"] = Text("old") } } };
        Translation Translation(string name) => new() { Id = word.Id(name), Text = { ["en"] = Text("old " + name) } };
    }

    private static IEnumerable<(Taken Taken, Lite Lite, Flex? Flex)> Cases(Taken taken, List<PartOfSpeech> partsOfSpeech, List<SemanticDomain> domains)
    {
        var senseFields = (One: One(CustomFieldClass.Sense), Multi: Multi(CustomFieldClass.Sense));
        var exampleFields = (One: One(CustomFieldClass.ExampleSentence), Multi: Multi(CustomFieldClass.ExampleSentence));

        // By what they change. Those of the same kind are combined with each other
        Dictionary<string, (Lite[] Lite, Flex[] Flex)> kinds = new()
        {
            ["sense"] = ([new("sense moved away", w => [(w.Id("moved"), new MoveSenseToEntryChange(w.Id("moved"), w.Id("Third"), 9))])],
            [
                FlexSense("gloss", new UpdateObjectInput<Sense>().Set(s => s.Gloss["en"], "Flex")),
                new("example removed", w => w.Test.FwData.DeleteExampleSentence(w.Place, w.Id("moved"), w.Id("example2")))]),
            ["gloss"] = ([
                OnSense("gloss changed", new UpdateObjectInput<Sense>().Set(s => s.Gloss["en"], "Lite")),
                OnSense("gloss added", new UpdateObjectInput<Sense>().Set(s => s.Gloss["de"], "Lite")),
                OnSense("gloss removed", new UpdateObjectInput<Sense>(new JsonPatchDocument<Sense>().Remove(s => s.Gloss["fr"])))],
            [
                FlexSense("same gloss", new UpdateObjectInput<Sense>().Set(s => s.Gloss["en"], "Flex").Set(s => s.Gloss["de"], "Flex").Set(s => s.Gloss["fr"], "Flex")),
                FlexSense("other gloss", new UpdateObjectInput<Sense>().Set(s => s.Gloss["es"], "Flex"))]),
            ["definition"] = ([OnSense("definition", new UpdateObjectInput<Sense>().Set(s => s.Definition["en"], Text("Lite")))],
                [FlexSense("same definition", new UpdateObjectInput<Sense>().Set(s => s.Definition["en"], Text("Flex")))]),
            ["partOfSpeech"] = ([
                new("part of speech", w => [(w.Id("moved"), new SetPartOfSpeechChange(w.Id("moved"), partsOfSpeech[1].Id))]),
                new("no part of speech", w => [(w.Id("moved"), new SetPartOfSpeechChange(w.Id("moved"), null))])],
            [
                new("other part of speech", w => w.Test.FwData.SetSensePartOfSpeech(w.Id("moved"), partsOfSpeech[2].Id)),
                new("no part of speech", w => w.Test.FwData.SetSensePartOfSpeech(w.Id("moved"), null))]),
            ["domain"] = ([
                new("domain added", w => [(w.Id("moved"), new AddSemanticDomainChange(domains[1], w.Id("moved")))]),
                new("domain removed", w => [(w.Id("moved"), new RemoveSemanticDomainChange(domains[0].Id, w.Id("moved")))])],
            [
                new("other domain", w => w.Test.FwData.AddSemanticDomainToSense(w.Id("moved"), domains[2])),
                new("same domain", w => w.Test.FwData.AddSemanticDomainToSense(w.Id("moved"), domains[1])),
                new("removed domain", w => w.Test.FwData.RemoveSemanticDomainFromSense(w.Id("moved"), domains[0].Id))]),
            ["picture"] = ([
                new("picture added", w => [(w.Id("moved"), new CreateSensePictureChange(new Picture { Id = w.Id("added"), Order = 3, MediaUri = MediaUri.NotFound }, w.Id("moved")))]),
                new("picture removed", w => [(w.Id("moved"), new RemoveSensePictureChange(w.Id("picture"), w.Id("moved")))]),
                new("caption", w => [(w.Id("moved"), new UpdateSensePictureChange(w.Id("picture"), w.Id("moved"), new UpdateObjectInput<Picture>().Set(p => p.Caption["en"], Text("Lite")).Patch))]),
                new("picture order", w => [(w.Id("moved"), new ReorderSensePictureChange(w.Id("picture"), w.Id("moved"), 9))])],
            [
                new("picture removed", w => w.Test.FwData.DeletePicture(w.Place, w.Id("moved"), w.Id("picture"))),
                new("picture moved", w => w.Test.FwData.MovePicture(w.Place, w.Id("own"), w.Id("picture"), new(null, null), MoveKind.Reparent)),
                new("caption", w => w.Test.FwData.UpdatePicture(w.Place, w.Id("moved"), w.Id("picture"), new UpdateObjectInput<Picture>().Set(p => p.Caption["en"], Text("Flex")))),
                new("picture added", w => w.Test.FwData.CreatePicture(w.Place, w.Id("moved"), new Picture { Id = w.Id("flexPicture"), MediaUri = new(Guid.NewGuid(), "localhost") }))]),
            ["senseText"] = (CustomTexts<Sense>("moved", senseFields), FlexCustomTexts<Sense>("moved", senseFields)),
            ["examples"] = ([
                new("example added", w => [(w.Id("added"), new CreateExampleSentenceChange(new ExampleSentence { Id = w.Id("added"), Order = 9, Sentence = { ["en"] = Text("Lite") } }, w.Id("moved")))]),
                new("example added first", w => [(w.Id("added"), new CreateExampleSentenceChange(new ExampleSentence { Id = w.Id("added"), Order = 0.5, Sentence = { ["en"] = Text("Lite") } }, w.Id("moved")))]),
                new("example text", w => [(w.Id("example2"), new JsonPatchExampleSentenceChange(w.Id("example2"), new UpdateObjectInput<ExampleSentence>().Set(e => e.Sentence["de"], Text("Lite")).Patch))]),
                new("example removed", w => [(w.Id("example2"), new DeleteChange<ExampleSentence>(w.Id("example2")))]),
                new("example order", w => [(w.Id("example2"), new LcmCrdt.Changes.SetOrderChange<ExampleSentence>(w.Id("example2"), 0.5))]),
                new("example moved in", w => [(w.Id("thirdExample"), new MoveExampleSentenceToSenseChange(w.Id("thirdExample"), w.Id("moved"), 9))]),
                new("example moved away", w => [(w.Id("example2"), new MoveExampleSentenceToSenseChange(w.Id("example2"), w.Id("thirdSense"), 9))])],
            [
                new("example added", w => w.Test.FwData.CreateExampleSentence(w.Place, w.Id("moved"), new() { Id = w.Id("flexExample"), Sentence = { ["en"] = Text("Flex") } })),
                new("example removed", w => w.Test.FwData.DeleteExampleSentence(w.Place, w.Id("moved"), w.Id("example2"))),
                new("moved in example text", w => w.Test.FwData.UpdateExampleSentence(w.Id("Third"), w.Id("thirdSense"), w.Id("thirdExample"), new UpdateObjectInput<ExampleSentence>().Set(e => e.Sentence["en"], Text("Flex")))),
                new("moved in example removed", w => w.Test.FwData.DeleteExampleSentence(w.Id("Third"), w.Id("thirdSense"), w.Id("thirdExample"))),
                // Not when the other one isn't there any more
                new("example order", w => w.Taken != Taken.Sense ? Task.CompletedTask : w.Test.FwData.MoveExampleSentence(w.Place, w.Id("moved"), w.Id("example2"), new(null, w.Id("example")))),
                new("example text", w => w.Test.FwData.UpdateExampleSentence(w.Place, w.Id("moved"), w.Id("example2"), new UpdateObjectInput<ExampleSentence>().Set(e => e.Sentence["en"], Text("Flex"))))]),
            ["sentence"] = ([
                OnExample("sentence", new UpdateObjectInput<ExampleSentence>().Set(e => e.Sentence["en"], Text("Lite"))),
                OnExample("sentence added", new UpdateObjectInput<ExampleSentence>().Set(e => e.Sentence["de"], Text("Lite"))),
                OnExample("reference", new UpdateObjectInput<ExampleSentence>().Set(e => e.Reference, Text("Lite"))),
                OnExample("no reference", new UpdateObjectInput<ExampleSentence>().Set(e => e.Reference, null)),
                new("example removed", w => [(w.Id("example"), new DeleteChange<ExampleSentence>(w.Id("example")))]),
                new("example moved away", w => [(w.Id("example"), new MoveExampleSentenceToSenseChange(w.Id("example"), w.Id("thirdSense"), 9))])],
            [
                FlexExample("same sentence", new UpdateObjectInput<ExampleSentence>().Set(e => e.Sentence["en"], Text("Flex"))),
                FlexExample("same reference", new UpdateObjectInput<ExampleSentence>().Set(e => e.Reference, Text("Flex")))]),
            ["translation"] = ([
                new("translation added", w => [(w.Id("example"), new AddTranslationChange(w.Id("example"), new Translation { Id = w.Id("added"), Text = { ["en"] = Text("Lite") } }))]),
                new("translation removed", w => [(w.Id("example"), new RemoveTranslationChange(w.Id("example"), w.Id("first")))]),
                new("translation", w => [(w.Id("example"), new UpdateTranslationChange(w.Id("example"), w.Id("first"), new UpdateObjectInput<Translation>().Set(t => t.Text["en"], Text("Lite")).Patch))])],
            [
                new("translation removed", w => w.Test.FwData.RemoveTranslation(w.ExamplePlace.Entry, w.ExamplePlace.Sense, w.Id("example"), w.Id("first"))),
                new("translation", w => w.Test.FwData.UpdateTranslation(w.ExamplePlace.Entry, w.ExamplePlace.Sense, w.Id("example"), w.Id("first"), new UpdateObjectInput<Translation>().Set(t => t.Text["en"], Text("Flex")))),
                new("translation added", w => w.Test.FwData.AddTranslation(w.ExamplePlace.Entry, w.ExamplePlace.Sense, w.Id("example"), new Translation { Id = w.Id("flexTranslation"), Text = { ["en"] = Text("Flex") } }))]),
            ["exampleText"] = (CustomTexts<ExampleSentence>("example", exampleFields), FlexCustomTexts<ExampleSentence>("example", exampleFields)),
        };
        // Without the sense, only what is in the example is left to look at
        var movedAway = new Lite("example moved away", w => [(w.Id("example"), new MoveExampleSentenceToSenseChange(w.Id("example"), w.Id("thirdSense"), 9))]);
        foreach (var kind in new[] { "translation", "exampleText" }) kinds[kind] = ([.. kinds[kind].Lite, movedAway], kinds[kind].Flex);
        foreach (var (lite, flex) in kinds.Where(k => taken == Taken.Sense || k.Key is "sentence" or "translation" or "exampleText" || (taken == Taken.SenseAndThenExample && k.Key == "examples")).Select(k => k.Value))
        foreach (var edit in lite)
        {
            // Once before the delete, and once after it
            yield return (taken, edit, null);
            yield return (taken, edit, null);
            foreach (var other in flex) yield return (taken, edit, other);
        }

        static Lite OnSense(string name, UpdateObjectInput<Sense> update) => new(name, w => [(w.Id("moved"), new JsonPatchChange<Sense>(w.Id("moved"), update.Patch))]);
        static Lite OnExample(string name, UpdateObjectInput<ExampleSentence> update) => new(name, w => [(w.Id("example"), new JsonPatchExampleSentenceChange(w.Id("example"), update.Patch))]);
        static Flex FlexSense(string name, UpdateObjectInput<Sense> update) => new(name, w => w.Test.FwData.UpdateSense(w.Place, w.Id("moved"), update));
        static Flex FlexExample(string name, UpdateObjectInput<ExampleSentence> update) => new(name, w => w.Test.FwData.UpdateExampleSentence(w.ExamplePlace.Entry, w.ExamplePlace.Sense, w.Id("example"), update));
        static Lite[] CustomTexts<T>(string part, (Guid One, Guid Multi) fields) where T : class, IHasCustomFields
        {
            return
            [
                Set("single text", fields.One, "en", "Lite"), Set("single text in French", fields.One, "fr", "Lite"), Set("no single text", fields.One, "en", null),
                Set("multi text", fields.Multi, "en", "Lite"), Set("multi text in French", fields.Multi, "fr", "Lite"), Set("no multi text", fields.Multi, "en", null),
            ];

            Lite Set(string name, Guid field, string ws, string? text) =>
                new(name, w => [(w.Id(part), new SetCustomFieldTextChange<T>(w.Id(part), field, ws, text is null ? null : Text(text, ws)))]);
        }
        static Flex[] FlexCustomTexts<T>(string part, (Guid One, Guid Multi) fields) where T : class, IHasCustomFields
        {
            return
            [
                Set("same texts", new(fields.One, "en", Text("Flex")), new(fields.Multi, "en", Text("Flex"))), Set("French texts", new(fields.One, "fr", Text("Flex", "fr")), new(fields.Multi, "fr", Text("Flex", "fr"))),
                Set("no texts", new(fields.One, "en", null), new(fields.Multi, "en", null)),
            ];

            Flex Set(string name, params CustomFieldText[] texts) => new(name, w => w.Test.FwData.SetCustomFieldTexts<T>(w.Id("From"), w.Id(part), texts));
        }
    }
}
