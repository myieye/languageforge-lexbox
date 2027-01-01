using System.Data;
using LcmCrdt.Changes;
using LcmCrdt.Changes.ExampleSentences;
using LcmCrdt.Harmony;
using LcmCrdt.Utils;
using MiniLcm.Media;
using MiniLcm.SyncHelpers;
using SIL.Harmony.Core;

namespace LcmCrdt.Tests;

public class VersionRestoreTests : IAsyncLifetime
{
    private readonly MiniLcmApiFixture _fixture = MiniLcmApiFixture.Create();
    private CrdtMiniLcmApi Api => _fixture.Api;
    private VersionRestoreService Service => _fixture.GetService<VersionRestoreService>();
    private HistoryService History => _fixture.GetService<HistoryService>();

    public Task InitializeAsync() => _fixture.InitializeAsync();
    public Task DisposeAsync() => _fixture.DisposeAsync();

    private static RichMultiString Rich(string text) => new() { ["en"] = new RichString(text, "en") };

    private async Task<Entry> Get(Guid id) => (await Api.GetEntry(id))!;

    private async Task<Entry> Edit(Guid id, Action<Entry> edit)
    {
        var before = await Get(id);
        var after = before.Copy();
        edit(after);
        return await Api.UpdateEntry(before, after);
    }

    /// <summary>The object's commits, oldest first</summary>
    private async Task<Guid[]> Commits(Guid objectId) =>
        [.. (await History.GetHistory(objectId)).Select(h => h.CommitId).Distinct()];

    private async Task<VersionRestore?> GetUndo(Guid commitId, Guid objectId) => (await Service.GetVersionRestores(commitId, objectId)).Undo;
    private async Task<VersionRestore?> GetRestore(Guid commitId, Guid objectId) => (await Service.GetVersionRestores(commitId, objectId)).Restore;

    private async Task<VersionRestore> Undo(Guid commitId, Guid objectId) => await Write(commitId, objectId, await GetUndo(commitId, objectId));
    private async Task<VersionRestore> Restore(Guid commitId, Guid objectId) => await Write(commitId, objectId, await GetRestore(commitId, objectId));

    private async Task<VersionRestore> Write(Guid commitId, Guid objectId, VersionRestore? shown)
    {
        shown.Should().NotBeNull();
        (await Service.RestoreVersion(commitId, objectId, shown!.Undo, shown.CurrentSnapshotId)).Should().BeTrue();
        return shown;
    }

    private async Task<int> CommitCount() => await _fixture.DbContext.Set<SIL.Harmony.Commit>().ToAsyncEnumerable().CountAsync();

    private static void AssertSame<T>(T actual, T expected) => actual.Should().BeEquivalentTo(expected, options => options.WithStrictOrdering());

    // A new property is either restored or has a reason not to be.
    private static readonly Dictionary<string, string?> Properties = new()
    {
        ["Entry.LexemeForm"] = null,
        ["Entry.CitationForm"] = null,
        ["Entry.LiteralMeaning"] = null,
        ["Entry.Note"] = null,
        ["Entry.MorphType"] = null,
        ["Entry.ComplexFormTypes"] = null,
        ["Entry.PublishIn"] = null,
        ["Entry.Id"] = "never changes",
        ["Entry.DeletedAt"] = "EntryRestoreService",
        ["Entry.VariantOf"] = "have their own history",
        ["Entry.Variants"] = "have their own history",
        ["Entry.Merged"] = "Undo merge",
        ["Entry.FromMerged"] = "Undo merge",
        ["Entry.MergedHere"] = "Undo merge",
        ["Sense.Merged"] = "Undo merge",
        ["Sense.FromMerged"] = "Undo merge",
        ["Sense.MergedHere"] = "Undo merge",
        ["Entry.HomographNumber"] = "depends on the other entries of today",
        ["Entry.Senses"] = "have their own history",
        ["Entry.Components"] = "have their own history",
        ["Entry.ComplexForms"] = "have their own history",
        ["Entry.CustomFields"] = null,
        ["Sense.CustomFields"] = null,
        ["ExampleSentence.CustomFields"] = null,
        ["Sense.Gloss"] = null,
        ["Sense.Definition"] = null,
        ["Sense.PartOfSpeech"] = null,
        ["Sense.PartOfSpeechId"] = null,
        ["Sense.SemanticDomains"] = null,
        ["Sense.Pictures"] = null,
        ["Sense.Id"] = "never changes",
        ["Sense.DeletedAt"] = "EntryRestoreService",
        ["Sense.EntryId"] = "a moved sense stays where it is",
        ["Sense.Order"] = "a moved sense stays where it is",
        ["Sense.ParentSenseId"] = "FieldWorks owns the tree",
        ["Sense.ExampleSentences"] = "have their own history",
        ["ExampleSentence.Sentence"] = null,
        ["ExampleSentence.Reference"] = null,
        ["ExampleSentence.Translations"] = null,
        ["ExampleSentence.Id"] = "never changes",
        ["ExampleSentence.DeletedAt"] = "EntryRestoreService",
        ["ExampleSentence.SenseId"] = "a moved example stays where it is",
        ["ExampleSentence.Order"] = "a moved example stays where it is",
        ["ExampleSentence.DefaultFirstTranslationId"] = "calculated",
        ["Picture.Id"] = null,
        ["Picture.MediaUri"] = null,
        ["Picture.Caption"] = null,
        ["Picture.Order"] = "a reordered picture stays where it is",
        ["Translation.Id"] = null,
        ["Translation.Text"] = null,
    };

    [Fact]
    public void EveryPropertyIsConsidered()
    {
        Type[] types = [typeof(Entry), typeof(Sense), typeof(ExampleSentence), typeof(Picture), typeof(Translation)];
        types.SelectMany(t => t.GetProperties(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance).Select(p => $"{t.Name}.{p.Name}"))
            .Should().BeEquivalentTo(Properties.Keys, $"{nameof(VersionRestoreService)} and the tests here must handle a new property");
    }

    private static readonly string[] CustomTextTypes = [CustomFieldType.SingleText, CustomFieldType.PlainMultiText, CustomFieldType.RichMultiText];

    private static CustomFieldDefinition CustomField(string @class, string type) => new()
    {
        Id = CustomFieldDefinition.MakeId(@class, type, type), Class = @class, Type = type, Name = type, Label = $"{@class} {type}", WsSelector = -3, ValuesAreSynced = true
    };

    private async Task CreateCustomFields()
    {
        foreach (var @class in new[] { CustomFieldClass.Entry, CustomFieldClass.Sense, CustomFieldClass.ExampleSentence })
        foreach (var type in CustomTextTypes) await Api.CreateCustomFieldDefinition(CustomField(@class, type));
    }

    /// <summary>In every kind of custom text field</summary>
    private static CustomFieldValues CustomTexts<T>(string text, string ws = "en") where T : IHasCustomFields =>
        new() { Texts = CustomTextTypes.ToDictionary(t => CustomField(CustomFieldClass.Of<T>(), t).Id, _ => new RichMultiString { [ws] = new RichString(text, ws) }) };

    private async Task<Entry> CreateFullEntry(string text)
    {
        if (!await Api.GetCustomFieldDefinitions().AnyAsync()) await CreateCustomFields();
        var values = await NewListItems(text);
        return await Api.CreateEntry(new Entry
        {
            LexemeForm = { ["en"] = text },
            CitationForm = { ["en"] = text },
            LiteralMeaning = Rich(text),
            Note = Rich(text),
            MorphType = MorphTypeKind.Root,
            ComplexFormTypes = [values.Type],
            PublishIn = [values.Publication],
            CustomFields = CustomTexts<Entry>(text),
            Senses =
            [
                new Sense
                {
                    Id = Guid.NewGuid(),
                    Gloss = { ["en"] = text },
                    Definition = Rich(text),
                    CustomFields = CustomTexts<Sense>(text),
                    PartOfSpeech = values.PartOfSpeech,
                    PartOfSpeechId = values.PartOfSpeech.Id,
                    SemanticDomains = [values.Domain],
                    Pictures = [NewPicture(text)],
                    ExampleSentences = [new ExampleSentence { Id = Guid.NewGuid(), CustomFields = CustomTexts<ExampleSentence>(text), Sentence = Rich(text), Reference = new RichString(text, "en"), Translations = [new Translation { Id = Guid.NewGuid(), Text = Rich(text) }] }],
                }
            ],
        }, CreateEntryOptions.AsIs);
    }

    private static Picture NewPicture(string caption) => new() { Id = Guid.NewGuid(), MediaUri = new MediaUri(Guid.NewGuid(), "test"), Caption = Rich(caption) };

    private async Task<(ComplexFormType Type, Publication Publication, PartOfSpeech PartOfSpeech, SemanticDomain Domain)> NewListItems(string name) =>
    (
        await Api.CreateComplexFormType(new ComplexFormType { Id = Guid.NewGuid(), Name = new() { ["en"] = name } }),
        await Api.CreatePublication(new Publication { Id = Guid.NewGuid(), Name = { ["en"] = name } }),
        await Api.CreatePartOfSpeech(new PartOfSpeech { Id = Guid.NewGuid(), Name = { ["en"] = name } }),
        await Api.CreateSemanticDomain(new SemanticDomain { Id = Guid.NewGuid(), Code = "9", Name = { ["en"] = name } })
    );

    [Fact]
    public async Task RestoresEveryField()
    {
        var before = await CreateFullEntry("old");
        var (sense, example) = (before.Senses[0], before.Senses[0].ExampleSentences[0]);
        var items = await NewListItems("new");
        var edited = await Edit(before.Id, e =>
        {
            e.LexemeForm = new() { ["en"] = "new" };
            e.CitationForm = new();
            e.LiteralMeaning = Rich("new");
            e.Note = new() { ["fr"] = new RichString("new", "fr") };
            e.MorphType = MorphTypeKind.Stem;
            e.ComplexFormTypes = [items.Type];
            e.PublishIn = [items.Publication];
            e.CustomFields = CustomTexts<Entry>("new", "fr");
            var s = e.Senses[0];
            s.CustomFields = new();
            s.Gloss = new() { ["en"] = "new", ["fr"] = "new" };
            s.Definition = new();
            s.PartOfSpeechId = items.PartOfSpeech.Id;
            s.PartOfSpeech = items.PartOfSpeech;
            s.SemanticDomains = [items.Domain];
            s.Pictures[0].Caption = Rich("new");
            s.Pictures[0].MediaUri = new MediaUri(Guid.NewGuid(), "test");
            var x = s.ExampleSentences[0];
            x.CustomFields = CustomTexts<ExampleSentence>("new");
            x.Sentence = Rich("new");
            x.Reference = null;
            x.Translations[0].Text = Rich("new");
        });

        foreach (var id in new[] { before.Id, sense.Id, example.Id })
        {
            var shown = await Restore((await Commits(id))[0], id);
            shown.Undo.Should().BeFalse();
            shown.LeftOut.Should().BeEmpty();
            // what was shown is what is there now
            AssertSame(await _fixture.DataModel.GetLatest<IObjectWithId>(id), shown.Restored);
        }

        AssertSame(await Get(before.Id), before);
        await _fixture.DataModel.RegenerateSnapshots();
        AssertSame(await Get(before.Id), before);

        // and back: a restore is undone the same way, from the top of the history
        foreach (var id in new[] { before.Id, sense.Id, example.Id })
        {
            await Undo((await Commits(id))[^1], id);
        }
        AssertSame(await Get(before.Id), edited);
    }

    [Fact]
    public async Task WritesOneLabelledCommitWithOnlyWhatDiffers()
    {
        var entry = await CreateFullEntry("old");
        await Edit(entry.Id, e => e.Note = Rich("new"));
        await Edit(entry.Id, e => e.PublishIn = []);
        var commits = await CommitCount();

        await Restore((await Commits(entry.Id))[0], entry.Id);

        (await CommitCount()).Should().Be(commits + 1);
        var rows = (await History.GetHistory(entry.Id))[^2..];
        rows.Should().AllSatisfy(r => r.Metadata[CommitHelpers.RestoredVersionProp].Should().NotBeNull());
        rows.Select(r => r.change.Change.GetType().Name).Should().BeEquivalentTo("JsonPatchChange`1", "AddPublicationChange");
        var patch = (JsonPatchChange<Entry>)rows.Select(r => r.change.Change).Single(c => c is JsonPatchChange<Entry>);
        patch.PatchDocument.Operations.Select(o => o.Path).Should().Equal("/Note/en");
    }

    [Fact]
    public async Task NotesWhichLexemeFormTheUserSaw()
    {
        var entry = await CreateFullEntry("old");
        await Edit(entry.Id, e => e.LexemeForm["en"] = "new");

        await Restore((await Commits(entry.Id))[0], entry.Id);

        var metadata = (await History.GetHistory(entry.Id))[^1].Metadata;
        LexemeFormEdit.ReadFrom(metadata, entry.Id)!.Value.LexemeForm["en"].Should().Be("new");
    }

    [Fact]
    public async Task PartsAddedSince_Stay()
    {
        var entry = await CreateFullEntry("old");
        var (sense, example) = (entry.Senses[0], entry.Senses[0].ExampleSentences[0]);
        var edited = await Edit(entry.Id, e =>
        {
            var s = e.Senses[0];
            s.ExampleSentences[0].Translations.Add(new Translation { Id = Guid.NewGuid(), Text = Rich("added") });
            s.ExampleSentences[0].Sentence = Rich("new");
            s.ExampleSentences.Add(new ExampleSentence { Id = Guid.NewGuid(), Sentence = Rich("added") });
            s.Pictures.Insert(0, NewPicture("added"));
            s.Gloss["en"] = "new";
            e.Senses.Insert(0, new Sense { Id = Guid.NewGuid(), Gloss = { ["en"] = "added" } });
            e.Note = Rich("new");
        });

        foreach (var id in new[] { entry.Id, sense.Id, example.Id }) await Restore((await Commits(id))[0], id);

        edited.Note = Rich("old");
        edited.Senses[1].Gloss["en"] = "old";
        edited.Senses[1].ExampleSentences[0].Sentence = Rich("old");
        AssertSame(await Get(entry.Id), edited);
    }

    [Fact]
    public async Task PicturesAndTranslationsRemovedSince_ComeBackInTheirPlace()
    {
        var entry = await CreateFullEntry("first");
        var (sense, example) = (entry.Senses[0], entry.Senses[0].ExampleSentences[0]);
        var before = await Edit(entry.Id, e => e.Senses[0].Pictures.AddRange([NewPicture("second"), NewPicture("third")]));
        var version = (await Commits(sense.Id))[^1];
        await Edit(entry.Id, e =>
        {
            e.Senses[0].Pictures.RemoveAt(1);
            e.Senses[0].ExampleSentences[0].Translations.Clear();
        });
        await Edit(entry.Id, e => e.Senses[0].Gloss["en"] = "new");

        await Restore(version, sense.Id);
        await Restore((await Commits(example.Id))[0], example.Id);

        var restored = await Get(entry.Id);
        restored.Senses[0].Pictures.Select(p => p.Caption["en"].GetPlainText()).Should().Equal("first", "second", "third");
        restored.Should().BeEquivalentTo(before, o => o.For(e => e.Senses).For(s => s.Pictures).Exclude(p => p.Order));
    }

    [Fact]
    public async Task AWordThatGetsItsOldNameBack_ChangesTheNumbersOfOthers()
    {
        var other = await Api.CreateEntry(new Entry { LexemeForm = { ["en"] = "bank" } });
        var entry = await Api.CreateEntry(new Entry { LexemeForm = { ["en"] = "bank" } });
        var version = (await Commits(entry.Id))[^1];
        await Edit(entry.Id, e => e.LexemeForm["en"] = "shore");
        (await Get(other.Id)).HomographNumber.Should().Be(0);
        HashSet<Guid> changed = [];

        var shown = await GetRestore(version, entry.Id);
        (await Service.RestoreVersion(version, entry.Id, shown!.Undo, shown.CurrentSnapshotId, changed)).Should().BeTrue();

        (await Get(other.Id)).HomographNumber.Should().NotBe(0);
        changed.Should().Equal(other.Id);
    }

    /// <summary>They come back with new ids then, because the other sense can come back with them too</summary>
    [Theory]
    [InlineData(new int[0])]
    [InlineData(new[] { 0 })]
    [InlineData(new[] { 1 })]
    [InlineData(new[] { 2 })]
    [InlineData(new[] { 0, 2 })]
    public async Task PicturesMovedToASenseThatWasDeleted_ComeBackInTheirPlace(int[] stay)
    {
        var entry = await CreateFullEntry("first");
        var before = await Edit(entry.Id, e => e.Senses[0].Pictures.AddRange([NewPicture("second"), NewPicture("third")]));
        var version = (await Commits(before.Senses[0].Id))[^1];
        var other = await Api.CreateSense(entry.Id, new Sense());
        foreach (var i in new[] { 0, 1, 2 }.Except(stay)) await Api.MovePicture(entry.Id, other.Id, before.Senses[0].Pictures[i].Id, new BetweenPosition(null, null), MoveKind.Reparent);
        await Api.DeleteSense(entry.Id, other.Id);

        await Restore(version, before.Senses[0].Id);

        (await Get(entry.Id)).Senses[0].Pictures.Select(p => p.Caption["en"].GetPlainText()).Should().Equal("first", "second", "third");
    }

    [Fact]
    public async Task PicturesRemovedSince_GetPlacesOfTheirOwn_WhenANewerOneHasTheirs()
    {
        var entry = await CreateFullEntry("first");
        var sense = entry.Senses[0];
        await Edit(entry.Id, e => e.Senses[0].Pictures.AddRange([NewPicture("second"), NewPicture("third")]));
        var version = (await Commits(sense.Id))[^1];
        await Edit(entry.Id, e => e.Senses[0].Pictures.RemoveRange(1, 2));
        await Edit(entry.Id, e => e.Senses[0].Pictures.Add(NewPicture("newer")));

        await Restore(version, sense.Id);

        var pictures = (await Get(entry.Id)).Senses[0].Pictures;
        pictures.Select(p => p.Order).Should().OnlyHaveUniqueItems();
        pictures.Select(p => p.Caption["en"].GetPlainText()).Should().Equal("first", "newer", "second", "third");
    }

    [Fact]
    public async Task PictureThatIsInAnotherSenseNow_StaysThere()
    {
        var entry = await CreateFullEntry("old");
        var (sense, picture) = (entry.Senses[0], entry.Senses[0].Pictures[0]);
        var other = await Api.CreateSense(entry.Id, new Sense { Id = Guid.NewGuid(), Gloss = { ["en"] = "other" } });
        await Edit(entry.Id, e => e.Senses[0].Gloss["en"] = "new");
        await Api.MovePicture(entry.Id, other.Id, picture.Id, new BetweenPosition(null, null), MoveKind.Reparent);

        await Restore((await Commits(sense.Id))[0], sense.Id);

        var restored = await Get(entry.Id);
        restored.Senses.Select(s => s.Pictures.Count).Should().Equal(0, 1);
        restored.Senses[0].Gloss["en"].Should().Be("old");
    }

    [Fact]
    public async Task MovedSense_StaysWhereItIs()
    {
        var entry = await CreateFullEntry("old");
        var target = await CreateFullEntry("target");
        var sense = entry.Senses[0];
        await Edit(entry.Id, e => e.Senses[0].Gloss["en"] = "new");
        await Api.MoveSense(target.Id, sense.Id, new BetweenPosition(null, null), MoveKind.Reparent);

        await Restore((await Commits(sense.Id))[0], sense.Id);

        (await Get(entry.Id)).Senses.Should().BeEmpty();
        (await Get(target.Id)).Senses.Single(s => s.Id == sense.Id).Gloss["en"].Should().Be("old");
    }

    [Fact]
    public async Task TranslationWithARepairedId_IsNotDoubled()
    {
        var entry = await CreateFullEntry("old");
        var example = new ExampleSentence { Id = Guid.NewGuid(), Sentence = Rich("old") };
        example.Translations = [new Translation { Id = example.DefaultFirstTranslationId, Text = Rich("old") }];
        await Edit(entry.Id, e => e.Senses[0].ExampleSentences = [example]);
        var newId = Guid.NewGuid();
        await _fixture.DataModel.AddChange(Guid.NewGuid(), new SetFirstTranslationIdChange(example.Id, newId));
        await Edit(entry.Id, e => e.Senses[0].ExampleSentences[0].Translations[0].Text = Rich("new"));

        await Restore((await Commits(example.Id))[0], example.Id);

        var translation = (await Get(entry.Id)).Senses[0].ExampleSentences[0].Translations.Should().ContainSingle().Subject;
        translation.Id.Should().Be(newId);
        translation.Text["en"].GetPlainText().Should().Be("old");
    }

    [Fact]
    public async Task TranslationThatWasReplacedSince_ComesBackBesideTheNewOne()
    {
        var entry = await CreateFullEntry("old");
        var example = entry.Senses[0].ExampleSentences[0];
        await Edit(entry.Id, e => e.Senses[0].ExampleSentences[0].Translations = [new Translation { Id = Guid.NewGuid(), Text = Rich("new") }]);

        await Restore((await Commits(example.Id))[0], example.Id);

        (await Get(entry.Id)).Senses[0].ExampleSentences[0].Translations.Select(t => t.Text["en"].GetPlainText()).Should().BeEquivalentTo("new", "old");
    }

    [Fact]
    public async Task TranslationWithARepairedId_ThatWasReplacedSince_ComesBackBesideTheNewOne()
    {
        var entry = await CreateFullEntry("old");
        var example = new ExampleSentence { Id = Guid.NewGuid(), Sentence = Rich("old") };
        example.Translations = [new Translation { Id = example.DefaultFirstTranslationId, Text = Rich("old") }];
        await Edit(entry.Id, e => e.Senses[0].ExampleSentences = [example]);
        await _fixture.DataModel.AddChange(Guid.NewGuid(), new SetFirstTranslationIdChange(example.Id, Guid.NewGuid()));
        await Edit(entry.Id, e => e.Senses[0].ExampleSentences[0].Translations = [new Translation { Id = Guid.NewGuid(), Text = Rich("new") }]);

        await Restore((await Commits(example.Id))[0], example.Id);

        (await Get(entry.Id)).Senses[0].ExampleSentences[0].Translations.Select(t => t.Text["en"].GetPlainText()).Should().BeEquivalentTo("new", "old");
    }

    /// <summary>Links stay when a version is restored. In an edit, a word with components can't become a root or lose its last type either</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AVersionWithoutComponents_DoesntMakeTheWordARootWithComponents(bool undo)
    {
        var unspecified = MiniLcm.Wrappers.MiniLcmApiComplexFormDefaultsWrapper.UnspecifiedComplexFormTypeId;
        await Api.CreateComplexFormType(new() { Id = unspecified, Name = new() { ["en"] = "Unspecified Complex Form" } });
        var type = (await NewListItems("type")).Type;
        var entry = await Api.CreateEntry(new() { LexemeForm = { ["en"] = "old" }, MorphType = MorphTypeKind.BoundRoot });
        var component = await Api.CreateEntry(new() { LexemeForm = { ["en"] = "component" } });
        await Edit(entry.Id, e => (e.LexemeForm["en"], e.MorphType, e.ComplexFormTypes) = ("new", MorphTypeKind.Stem, [type]));
        await Api.CreateComplexFormComponent(ComplexFormComponent.FromEntries(entry, component));
        var commits = await Commits(entry.Id);

        if (!undo) await Restore(commits[0], entry.Id);
        // The one that added the component changed nothing in the entry itself
        else foreach (var commit in commits[1..]) if (await GetUndo(commit, entry.Id) is not null) await Undo(commit, entry.Id);

        var now = await Get(entry.Id);
        now.LexemeForm["en"].Should().Be("old");
        now.Components.Should().ContainSingle();
        now.MorphType.Should().Be(MorphTypeKind.BoundStem);
        now.ComplexFormTypes.Select(t => t.Id).Should().Equal(unspecified);
    }

    /// <summary>Stored by an earlier version of the app</summary>
    [Fact]
    public async Task ATextOfOnlySpace_IsntWrittenAgain()
    {
        var entry = await Api.CreateEntry(new() { LexemeForm = { ["en"] = "word" }, CitationForm = { ["en"] = " " } });
        await Edit(entry.Id, e => e.CitationForm["en"] = "cited");

        await Restore((await Commits(entry.Id))[0], entry.Id);

        (await Get(entry.Id)).CitationForm.Values.Should().BeEmpty();
    }

    /// <summary>FieldWorks refuses it, so the next sync would take it back</summary>
    [Fact]
    public async Task AVersionFromBeforeAStemBecameAnAffix_DoesntChangeThatBack()
    {
        var entry = await Api.CreateEntry(new() { LexemeForm = { ["en"] = "old" }, MorphType = MorphTypeKind.Stem });
        await Edit(entry.Id, e => (e.LexemeForm["en"], e.MorphType) = ("new", MorphTypeKind.Suffix));

        await Restore((await Commits(entry.Id))[0], entry.Id);

        var now = await Get(entry.Id);
        (now.LexemeForm["en"], now.MorphType).Should().Be(("old", MorphTypeKind.Suffix));
    }

    [Fact]
    public async Task ThingsDeletedMeanwhile_AreLeftOutAndNamed()
    {
        var entry = await CreateFullEntry("old");
        var sense = entry.Senses[0];
        var items = await NewListItems("new");
        await Edit(entry.Id, e =>
        {
            (e.PublishIn, e.ComplexFormTypes, e.Note) = ([items.Publication], [items.Type], Rich("new"));
            (e.Senses[0].PartOfSpeech, e.Senses[0].PartOfSpeechId, e.Senses[0].SemanticDomains) = (items.PartOfSpeech, items.PartOfSpeech.Id, [items.Domain]);
        });
        await Api.DeletePublication(entry.PublishIn[0].Id);
        await Api.DeleteComplexFormType(entry.ComplexFormTypes[0].Id);
        await Api.DeletePartOfSpeech(sense.PartOfSpeechId!.Value);
        await Api.DeleteSemanticDomain(sense.SemanticDomains[0].Id);

        var restoredEntry = await Restore((await Commits(entry.Id))[0], entry.Id);
        var restoredSense = await Restore((await Commits(sense.Id))[0], sense.Id);

        restoredEntry.LeftOut.Should().BeEquivalentTo([new LeftOutPart(LeftOutPartKind.Publication, "old"), new LeftOutPart(LeftOutPartKind.ComplexFormType, "old")]);
        restoredSense.LeftOut.Should().BeEquivalentTo([new LeftOutPart(LeftOutPartKind.PartOfSpeech, "old"), new LeftOutPart(LeftOutPartKind.SemanticDomain, "9 old")]);
        var now = await Get(entry.Id);
        now.Note.Should().BeEquivalentTo(Rich("old"));
        now.PublishIn.Should().BeEmpty();
        now.ComplexFormTypes.Should().BeEmpty();
        now.Senses[0].SemanticDomains.Should().BeEmpty();
        now.Senses[0].PartOfSpeechId.Should().Be(items.PartOfSpeech.Id, "an old one that is gone doesn't empty the field");
    }

    [Fact]
    public async Task ADeletedPublication_IsNotNamedWhenAnotherChangeIsUndone()
    {
        var entry = await CreateFullEntry("old");
        await Edit(entry.Id, e => e.Note = Rich("new"));
        await Api.DeletePublication(entry.PublishIn[0].Id);
        var shown = await Service.GetVersionRestores((await Commits(entry.Id))[^1], entry.Id);

        shown.Undo!.LeftOut.Should().BeEmpty("it isn't what is taken back");
        ((Entry)shown.Undo.Restored).PublishIn.Should().BeEquivalentTo(((Entry)shown.Undo.Current).PublishIn);
    }

    #region Custom fields

    private static readonly CustomFieldDefinition Single = CustomField(CustomFieldClass.Entry, CustomFieldType.SingleText);
    private static readonly CustomFieldDefinition Multi = CustomField(CustomFieldClass.Entry, CustomFieldType.RichMultiText);

    private Task SetText(Guid entryId, CustomFieldDefinition field, string? text, string ws = "en") =>
        Api.SetCustomFieldTexts<Entry>(entryId, entryId, [new(field.Id, ws, text is null ? null : new RichString(text, ws))]);

    private static string CustomText(IObjectWithId entry, CustomFieldDefinition field) =>
        string.Join(", ", (((Entry)entry).CustomFields?.Texts.GetValueOrDefault(field.Id) ?? []).OrderBy(t => t.Key.Code).Select(t => $"{t.Key}: {t.Value.GetPlainText()}"));

    private async Task<string> CustomText(Guid entryId, CustomFieldDefinition field) => CustomText(await Get(entryId), field);

    private async Task<Guid> NewWord() => (await Api.CreateEntry(new Entry { LexemeForm = { ["en"] = "word" } }, CreateEntryOptions.AsIs)).Id;

    [Fact]
    public async Task Undo_InACustomField_KeepsNewerTextsElsewhere()
    {
        await CreateCustomFields();
        var id = await NewWord();
        await SetText(id, Multi, "one");
        await SetText(id, Multi, "two");
        await SetText(id, Multi, "deux", "fr");
        await SetText(id, Single, "single");
        await Edit(id, e => e.Note = Rich("note"));
        var commits = await Commits(id);

        var shown = await Undo(commits[2], id);

        shown.LeftOut.Should().BeEmpty();
        CustomText(shown.Current, Multi).Should().Be("en: two, fr: deux");
        CustomText(shown.Restored, Multi).Should().Be("en: one, fr: deux");
        (await CustomText(id, Multi)).Should().Be("en: one, fr: deux");
        (await CustomText(id, Single)).Should().Be("en: single");
        (await Get(id)).Note.Should().BeEquivalentTo(Rich("note"));

        // the change that wrote the first text
        await Undo(commits[4], id);
        (await CustomText(id, Single)).Should().BeEmpty();
        (await CustomText(id, Multi)).Should().Be("en: one, fr: deux");
        await _fixture.DataModel.RegenerateSnapshots();
        (await CustomText(id, Multi)).Should().Be("en: one, fr: deux");
    }

    [Fact]
    public async Task ASingleTextInAnotherLanguage_IsReplacedAndNotJoined()
    {
        await CreateCustomFields();
        var id = await NewWord();
        await SetText(id, Single, "one");
        await SetText(id, Single, "deux", "fr");
        await SetText(id, Single, "three", "es");
        var commits = await Commits(id);

        // like other texts, also if there is a newer one
        CustomText((await Undo(commits[2], id)).Restored, Single).Should().Be("en: one");
        (await CustomText(id, Single)).Should().Be("en: one");
        CustomText((await Restore(commits[2], id)).Restored, Single).Should().Be("fr: deux");
        (await CustomText(id, Single)).Should().Be("fr: deux");
    }

    [Fact]
    public async Task ADeletedCustomField_IsLeftOutAndNamed()
    {
        await CreateCustomFields();
        var id = await NewWord();
        await SetText(id, Multi, "one");
        await Api.SetCustomFieldTexts<Entry>(id, id, [new(Multi.Id, "en", new RichString("two", "en")), new(Single.Id, "en", new RichString("single", "en"))]);
        await Edit(id, e => e.Note = Rich("note"));
        await Api.DeleteCustomFieldDefinition(Multi.Id);
        var commits = await Commits(id);

        LeftOutPart[] leftOut = [new(LeftOutPartKind.CustomField, Multi.Label)];
        (await GetUndo(commits[2], id))!.LeftOut.Should().BeEquivalentTo(leftOut);
        (await GetUndo(commits[3], id))!.LeftOut.Should().BeEmpty("that change was in another field");
        (await Restore(commits[2], id)).LeftOut.Should().BeEquivalentTo(leftOut);
        (await CustomText(id, Single)).Should().Be("en: single");
        (await Get(id)).CustomFields!.Texts.Keys.Should().Equal(Single.Id);

        // one that FieldWorks makes again can be filled again
        await Api.CreateCustomFieldDefinition(Multi);
        (await Restore(commits[2], id)).LeftOut.Should().BeEmpty();
        (await CustomText(id, Multi)).Should().Be("en: two");
    }

    /// <summary>FieldWorks may have had the text all the time, and FW Lite only learned about the field after that version</summary>
    [Theory, InlineData(false), InlineData(true)]
    public async Task ACustomFieldThatIsNewerThanTheVersion_KeepsItsText(bool wasKnownWithoutTexts)
    {
        var id = await NewWord();
        if (wasKnownWithoutTexts)
        {
            await Api.CreateCustomFieldDefinition(Multi with { ValuesAreSynced = false });
            await Edit(id, e => e.CitationForm["en"] = "word");
            await Api.UpdateCustomFieldDefinition(Multi);
        }
        else
        {
            await Api.CreateCustomFieldDefinition(Multi);
        }
        await SetText(id, Multi, "from FieldWorks");
        await Edit(id, e => e.Note = Rich("note"));
        await SetText(id, Multi, null);
        await SetText(id, Multi, "newer");
        var commits = await Commits(id);

        await Restore(commits[wasKnownWithoutTexts ? 1 : 0], id);

        (await CustomText(id, Multi)).Should().Be("en: newer");
        (await Get(id)).Note.Should().BeEmpty();
        // the field was there, and empty
        await Restore(commits[^2], id);
        (await CustomText(id, Multi)).Should().BeEmpty();
    }

    #endregion

    #region Undo

    // word -> note A -> citation form B -> note C
    private async Task<(Guid Id, Guid[] Commits)> EntryWithFourVersions()
    {
        var id = (await Api.CreateEntry(new Entry { LexemeForm = { ["en"] = "word" } }, CreateEntryOptions.AsIs)).Id;
        await Edit(id, e => e.Note = Rich("A"));
        await Edit(id, e => e.CitationForm["en"] = "B");
        await Edit(id, e => e.Note = Rich("C"));
        return (id, await Commits(id));
    }

    private static (string? Note, string? Citation) Texts(VersionRestore? restore) => restore?.Restored is not Entry e
        ? (null, null)
        : (e.Note.TryGetValue("en", out var note) ? note.GetPlainText() : "", e.CitationForm["en"]);

    [Fact]
    public async Task EveryLineRestoresItsOwnVersion_AndUndoesOnlyItself()
    {
        var (id, commits) = await EntryWithFourVersions();
        var lines = new List<((string?, string?) Restore, (string?, string?) Undo)>();
        foreach (var commit in commits) lines.Add((Texts(await GetRestore(commit, id)), Texts(await GetUndo(commit, id))));

        lines.Should().Equal(
            (("", ""), (null, null)), // nothing came before the word was created
            (("A", ""), ("", "B")),
            (("A", "B"), ("C", "")),
            ((null, null), ("A", "B"))); // this is the version of now
    }

    [Fact]
    public async Task Undo_BringsAnEmptiedTextBack_AndKeepsNewerEditsInOtherFields()
    {
        var entry = await CreateFullEntry("old");
        await Edit(entry.Id, e => { e.Note = new() { ["fr"] = new RichString("fr", "fr") }; e.PublishIn = []; });
        var commits = (await Commits(entry.Id))[1..];
        commits.Should().HaveCount(2, "the publication has a line of its own");
        var newer = await NewListItems("newer");
        var edited = await Edit(entry.Id, e =>
        {
            e.CitationForm["en"] = "newer";
            e.Note["de"] = new RichString("newer", "de");
            e.PublishIn = [newer.Publication];
        });

        foreach (var commit in commits) await Undo(commit, entry.Id);

        edited.Note.Remove("fr");
        edited.Note["en"] = new RichString("old", "en");
        edited.PublishIn.Add(entry.PublishIn[0]);
        (await Get(entry.Id)).Should().BeEquivalentTo(edited);
        var rows = await History.GetHistory(entry.Id);
        rows[^1].Metadata[CommitHelpers.UndoneChangeProp].Should().Be(commits[^1].ToString());
        rows[^1].Metadata[CommitHelpers.RestoredVersionProp].Should().BeNull();
    }

    [Fact]
    public async Task Undo_InAMeaningAndAnExample_TouchesOnlyWhatTheChangeTouched()
    {
        var entry = await CreateFullEntry("old");
        await Edit(entry.Id, e => e.Senses[0].Pictures.Add(NewPicture("second")));
        await Edit(entry.Id, e => e.Senses[0].ExampleSentences[0].Translations.Add(new Translation { Id = Guid.NewGuid(), Text = Rich("second") }));
        var (sense, example) = (entry.Senses[0].Id, entry.Senses[0].ExampleSentences[0].Id);
        Guid[] earlier = [.. await Commits(sense), .. await Commits(example)];
        var items = await NewListItems("new");
        await Edit(entry.Id, e =>
        {
            var s = e.Senses[0];
            s.Gloss["en"] = "changed";
            (s.PartOfSpeechId, s.PartOfSpeech) = (items.PartOfSpeech.Id, items.PartOfSpeech);
            s.SemanticDomains = [items.Domain];
            s.Pictures[0].Caption = Rich("changed");
            s.Pictures.RemoveAt(1);
            s.ExampleSentences[0].Reference = null;
            s.ExampleSentences[0].Translations[0].Text = Rich("changed");
            s.ExampleSentences[0].Translations.RemoveAt(1);
        });
        var (senseChanges, exampleChanges) = ((await Commits(sense)).Except(earlier).ToArray(), (await Commits(example)).Except(earlier).ToArray());
        var newer = await NewListItems("newer");
        var newUri = new MediaUri(Guid.NewGuid(), "test");
        await Edit(entry.Id, e =>
        {
            var s = e.Senses[0];
            s.Gloss["fr"] = "newer";
            s.Definition = Rich("newer");
            s.SemanticDomains.Add(newer.Domain);
            s.Pictures[0].MediaUri = newUri;
            s.Pictures[0].Caption["fr"] = new RichString("newer", "fr");
            s.Pictures.Add(NewPicture("newer"));
            s.ExampleSentences[0].Sentence = Rich("newer");
            s.ExampleSentences[0].Translations[0].Text["fr"] = new RichString("newer", "fr");
            s.ExampleSentences[0].Translations.Add(new Translation { Id = Guid.NewGuid(), Text = Rich("newer") });
        });

        foreach (var change in senseChanges) await Undo(change, sense);
        foreach (var change in exampleChanges) await Undo(change, example);

        var now = (await Get(entry.Id)).Senses[0];
        now.Gloss.Should().BeEquivalentTo(new MultiString { ["en"] = "old", ["fr"] = "newer" });
        now.Definition.Should().BeEquivalentTo(Rich("newer"));
        now.PartOfSpeechId.Should().Be(entry.Senses[0].PartOfSpeechId);
        now.SemanticDomains.Select(d => d.Id).Should().BeEquivalentTo([entry.Senses[0].SemanticDomains[0].Id, newer.Domain.Id]);
        now.Pictures.Select(p => p.Caption["en"].GetPlainText()).Should().BeEquivalentTo("old", "second", "newer");
        now.Pictures[0].Caption["fr"].GetPlainText().Should().Be("newer");
        now.Pictures[0].MediaUri.Should().Be(newUri);
        var x = now.ExampleSentences[0];
        x.Sentence.Should().BeEquivalentTo(Rich("newer"));
        x.Reference!.GetPlainText().Should().Be("old");
        x.Translations.Select(t => t.Text["en"].GetPlainText()).Should().BeEquivalentTo("old", "second", "newer");
        x.Translations[0].Text["fr"].GetPlainText().Should().Be("newer");
    }

    /// <summary>Somebody corrects texts, and later a merge adds those of another word and meaning. The undo takes back the correction, not what came from the others</summary>
    [Theory]
    [InlineData("first", "corrected", "first; of the other")]
    [InlineData(null, "corrected", "of the other")]
    [InlineData("first", null, "first; of the other")]
    public async Task Undo_AfterAMerge_KeepsTheTextsOfTheMergedOnes(string? before, string? after, string expected)
    {
        await CreateCustomFields();
        var (target, source) = (await Create(before), await Create("of the other"));
        var (createdEntry, createdSense) = (await Commits(target.Id), await Commits(target.Senses[0].Id));
        await Edit(target.Id, e => SetTexts(e, after));
        // one for the custom fields, and one for the others
        var (ofEntry, ofSense) = ((await Commits(target.Id)).Except(createdEntry).ToArray(), (await Commits(target.Senses[0].Id)).Except(createdSense).ToArray());
        ofEntry.Should().HaveCount(2);
        ofSense.Should().HaveCount(2);
        target = await Get(target.Id);
        var result = target.Copy();
        SetTexts(result, after is null ? "of the other" : $"{after}; of the other");
        await Api.MergeEntries(source, target, result, new Dictionary<Guid, Guid> { [source.Senses[0].Id] = target.Senses[0].Id });

        foreach (var commit in ofEntry) await Undo(commit, target.Id);
        foreach (var commit in ofSense) await Undo(commit, target.Senses[0].Id);

        var undone = await Get(target.Id);
        Texts(undone).Should().Equal(Enumerable.Repeat(expected, 4 + 2 * CustomTextTypes.Length));

        async Task<Entry> Create(string? text)
        {
            var entry = new Entry { Id = Guid.NewGuid(), LexemeForm = { ["en"] = "word" }, Senses = [new Sense { Id = Guid.NewGuid() }] };
            SetTexts(entry, text);
            return await Api.CreateEntry(entry);
        }

        static void SetTexts(Entry entry, string? text)
        {
            var sense = entry.Senses[0];
            (entry.Note, entry.LiteralMeaning, sense.Definition) = text is null ? ([], [], []) : (Rich(text), Rich(text), Rich(text));
            (entry.CustomFields, sense.CustomFields) = text is null ? (new(), new()) : (CustomTexts<Entry>(text), CustomTexts<Sense>(text));
            if (text is null) sense.Gloss.Values.Remove("en");
            else sense.Gloss["en"] = text;
        }

        static string?[] Texts(Entry entry) =>
            [entry.Note["en"].GetPlainText(), entry.LiteralMeaning["en"].GetPlainText(), entry.Senses[0].Definition["en"].GetPlainText(), entry.Senses[0].Gloss["en"],
                .. entry.CustomFields!.Texts.Values.Concat(entry.Senses[0].CustomFields!.Texts.Values).Select(t => t["en"].GetPlainText())];
    }

    /// <summary>A single text has one language, and the merge put the other word's text into that</summary>
    [Fact]
    public async Task Undo_AfterAMerge_KeepsASingleTextOfAnotherLanguage()
    {
        await CreateCustomFields();
        var (target, source) = (await Get(await NewWord()), await Get(await NewWord()));
        await SetText(target.Id, Single, "one");
        await SetText(target.Id, Single, "two");
        await SetText(source.Id, Single, "trois", "fr");
        var commit = (await Commits(target.Id))[^1];
        target = await Get(target.Id);
        await Api.MergeEntries(await Get(source.Id), target, target.Copy());
        (await CustomText(target.Id, Single)).Should().Be("en: two; trois");

        await Undo(commit, target.Id);

        (await CustomText(target.Id, Single)).Should().Be("en: one; trois");
    }

    /// <summary>Somebody adds the text of the merged word only after the merge, and takes that back</summary>
    [Fact]
    public async Task Undo_AfterAMerge_TakesATextBackThatWasAddedSince()
    {
        var target = await Api.CreateEntry(new Entry { Id = Guid.NewGuid(), LexemeForm = { ["en"] = "word" }, Note = Rich("first") });
        var source = await Api.CreateEntry(new Entry { Id = Guid.NewGuid(), LexemeForm = { ["en"] = "other" }, Note = Rich("of the other") });
        await Api.MergeEntries(source, target, target.Copy());
        await Edit(target.Id, e => e.Note = Rich("first; of the other"));

        await Undo((await Commits(target.Id))[^1], target.Id);

        (await Get(target.Id)).Note["en"].GetPlainText().Should().Be("first");
    }

    /// <summary>The user left the text of the other word out of the merge</summary>
    [Fact]
    public async Task Undo_AfterAMerge_BringsNoTextOfTheMergedWordBack()
    {
        var target = await Api.CreateEntry(new Entry { Id = Guid.NewGuid(), LexemeForm = { ["en"] = "word" }, Note = Rich("first") });
        var source = await Api.CreateEntry(new Entry { Id = Guid.NewGuid(), LexemeForm = { ["en"] = "other" }, Note = Rich("of the other") });
        await Edit(target.Id, e => e.Note = Rich("corrected"));
        var commit = (await Commits(target.Id))[^1];
        target = await Get(target.Id);
        await Api.MergeEntries(source, target, target.Copy());

        await Undo(commit, target.Id);

        (await Get(target.Id)).Note["en"].GetPlainText().Should().Be("first");
    }

    [Fact]
    public async Task Undo_DeletesNoPictureOrTranslation()
    {
        var entry = await CreateFullEntry("old");
        var other = await Api.CreateSense(entry.Id, new Sense { Id = Guid.NewGuid(), Gloss = { ["en"] = "other" } });
        // the only place where this picture still is
        await Api.MovePicture(entry.Id, other.Id, entry.Senses[0].Pictures[0].Id, new BetweenPosition(null, null), MoveKind.Reparent);
        await Edit(entry.Id, e => e.Senses[0].ExampleSentences[0].Translations.Add(new Translation { Id = Guid.NewGuid(), Text = Rich("added") }));
        var example = entry.Senses[0].ExampleSentences[0].Id;

        (await GetUndo((await Commits(other.Id))[^1], other.Id)).Should().BeNull();
        (await GetUndo((await Commits(entry.Senses[0].Id))[^1], entry.Senses[0].Id)).Should().BeNull("it is in the other sense");
        (await GetUndo((await Commits(example))[^1], example)).Should().BeNull();
    }

    [Fact]
    public async Task Undo_KeepsTheNewerTextOfAPartThatIsBackAlready()
    {
        var entry = await CreateFullEntry("old");
        var (sense, example) = (entry.Senses[0].Id, entry.Senses[0].ExampleSentences[0].Id);
        await Edit(entry.Id, e => { e.Senses[0].Pictures.Clear(); e.Senses[0].ExampleSentences[0].Translations.Clear(); });
        var (senseChange, exampleChange) = ((await Commits(sense))[^1], (await Commits(example))[^1]);
        await Undo(senseChange, sense);
        await Undo(exampleChange, example);
        await Edit(entry.Id, e => (e.Senses[0].Pictures[0].Caption, e.Senses[0].ExampleSentences[0].Translations[0].Text) = (Rich("newer"), Rich("newer")));

        (await GetUndo(senseChange, sense)).Should().BeNull();
        (await GetUndo(exampleChange, example)).Should().BeNull();
    }

    [Fact]
    public async Task Undo_OfARestore()
    {
        var (id, commits) = await EntryWithFourVersions();
        await Restore(commits[1], id);

        Texts(await GetUndo((await Commits(id))[^1], id)).Should().Be(("C", "B"));
    }

    #endregion

    [Fact]
    public async Task NothingToRestore()
    {
        var entry = await CreateFullEntry("first");
        var sense = entry.Senses[0];
        var other = await Api.CreateSense(entry.Id, new Sense { Id = Guid.NewGuid(), Gloss = { ["en"] = "other" } });
        (await Service.GetVersionRestores((await Commits(entry.Id))[0], entry.Id)).Should().Be(new VersionRestores(null, null), "there is no other version");

        await Api.MoveSense(entry.Id, sense.Id, new BetweenPosition(other.Id, null));
        (await Service.GetVersionRestores((await Commits(sense.Id))[^1], sense.Id)).Should().Be(new VersionRestores(null, null), "a new place isn't restored");

        await Edit(entry.Id, e => e.Note = Rich("new"));
        await Api.DeleteEntry(entry.Id);
        (await Service.GetVersionRestores((await Commits(entry.Id))[0], entry.Id)).Should().Be(new VersionRestores(null, null), "the entry is deleted");
        await _fixture.GetService<EntryRestoreService>().RestoreEntry(entry.Id);
        (await Service.GetVersionRestores((await Commits(entry.Id))[^1], entry.Id)).Undo.Should().BeNull("a restored entry isn't deleted again");
        (await Service.GetVersionRestores((await Commits(entry.Id))[^2], entry.Id)).Should().Be(new VersionRestores(null, null), "that version was deleted");

        var publication = entry.PublishIn[0].Id;
        (await Service.GetVersionRestores((await Commits(publication))[0], publication)).Should().Be(new VersionRestores(null, null), "only words, senses and examples");
    }

    [Fact]
    public async Task EmptyTextsAndOtherSpellingsOfTheSameText_AreNoDifference()
    {
        var entry = await CreateFullEntry("first");
        await _fixture.DataModel.AddChanges(Guid.NewGuid(),
        [
            new JsonPatchChange<Entry>(entry.Id, new UpdateObjectInput<Entry>().Set(e => e.LexemeForm["en"], "\u00e9").Set(e => e.CitationForm["fr"], "").Patch),
        ]);
        await _fixture.DataModel.AddChanges(Guid.NewGuid(),
        [
            new JsonPatchChange<Entry>(entry.Id, new UpdateObjectInput<Entry>().Set(e => e.LexemeForm["en"], "e\u0301").Set(e => e.CitationForm["de"], "").Patch),
        ]);

        (await Service.GetVersionRestores((await Commits(entry.Id))[^1], entry.Id)).Should().Be(new VersionRestores(null, null));
        await Edit(entry.Id, e => e.Note = Rich("new"));
        (await GetUndo((await Commits(entry.Id))[^2], entry.Id)).Should().BeNull("only the spelling changed");
        var older = (Entry)(await GetRestore((await Commits(entry.Id))[1], entry.Id))!.Restored;
        older.LexemeForm["en"].Should().Be("e\u0301", "only the spelling is different");

        // a version with the older spelling of a text that is the same now, chosen because its note is different
        await _fixture.DataModel.AddChanges(Guid.NewGuid(),
        [
            new JsonPatchChange<Entry>(entry.Id, new UpdateObjectInput<Entry>().Set(e => e.LexemeForm["en"], "\u00e9").Set(e => e.Note["en"], new RichString("wanted", "en")).Patch),
        ]);
        var wanted = (await Commits(entry.Id))[^1];
        await Edit(entry.Id, e => (e.LexemeForm["en"], e.Note) = ("e\u0301", Rich("new")));
        var restored = (Entry)(await GetRestore(wanted, entry.Id))!.Restored;
        (restored.LexemeForm["en"], restored.Note["en"].GetPlainText()).Should().Be(("e\u0301", "wanted"));

        // the version with the other spelling
        await Edit(entry.Id, e => e.Note = new());
        var version = (await Commits(entry.Id))[^2];
        await _fixture.DataModel.AddChange(Guid.NewGuid(), new JsonPatchChange<Entry>(entry.Id, new UpdateObjectInput<Entry>().Set(e => e.LexemeForm["en"], "\u00e9").Patch));
        (await GetRestore(version, entry.Id))!.Restored.Should().BeOfType<Entry>().Which.LexemeForm["en"].Should().Be("\u00e9");

        await Edit(entry.Id, e => e.LexemeForm["en"] = "other");
        (await GetUndo((await Commits(entry.Id))[2], entry.Id)).Should().BeNull("a change of the spelling alone has nothing to take back");
    }


    [Fact]
    public async Task ChangedAfterItWasShown_WritesNothing()
    {
        var entry = await CreateFullEntry("old");
        await Edit(entry.Id, e => e.Note = Rich("new"));
        var version = (await Commits(entry.Id))[0];
        var shown = await GetRestore(version, entry.Id);
        var edited = await Edit(entry.Id, e => e.CitationForm["en"] = "somebody else's");
        var commits = await CommitCount();

        (await Service.RestoreVersion(version, entry.Id, undo: false, shown!.CurrentSnapshotId)).Should().BeFalse();

        (await CommitCount()).Should().Be(commits);
        AssertSame(await Get(entry.Id), edited);
    }

    [Theory]
    [InlineData(UserProjectRole.Observer)]
    [InlineData(UserProjectRole.Commenter)]
    public async Task RolesThatCannotEdit_CannotRestore(UserProjectRole role)
    {
        var entry = await CreateFullEntry("old");
        await Edit(entry.Id, e => e.Note = Rich("new"));
        var version = (await Commits(entry.Id))[0];
        var shown = await GetRestore(version, entry.Id);
        await _fixture.GetService<CurrentProjectService>().UpdateUserRole(role);

        var restore = () => Service.RestoreVersion(version, entry.Id, undo: false, shown!.CurrentSnapshotId);

        await restore.Should().ThrowAsync<ReadOnlyException>();
    }

    [Fact]
    public async Task Variants_StayAsTheyAre()
    {
        var (entry, main) = (await CreateFullEntry("old"), await CreateFullEntry("main"));
        var edited = await Edit(entry.Id, e =>
        {
            e.Note = Rich("new");
            e.VariantOf = [new Variant { VariantEntryId = e.Id, MainEntryId = main.Id }];
        });

        await Restore((await Commits(entry.Id))[0], entry.Id);

        var restored = await Get(entry.Id);
        restored.Note["en"].GetPlainText().Should().Be("old");
        restored.VariantOf.Should().BeEquivalentTo(edited.VariantOf).And.ContainSingle();
    }

    [Theory]
    [InlineData("undo", "note of the source")]
    [InlineData("restore", null)]
    public async Task AfterAMerge_OnlyAnUndoKeepsWhatItJoined_AndUndoingTheMergeBringsItBack(string way, string? note)
    {
        var target = await CreateFullEntry("old");
        await Edit(target.Id, e => { e.Note = new(); e.Senses[0].Gloss = new() { ["en"] = "first" }; });
        await Edit(target.Id, e => { e.Note = Rich("note of the target"); e.Senses[0].Gloss["en"] = "second"; });
        var commits = await Commits(target.Id);
        target = await Get(target.Id);
        var source = await CreateFullEntry("source");
        source = await Edit(source.Id, e => e.Note = Rich("note of the source"));
        var result = target.Copy();
        result.Note = Rich("note of the target; note of the source");
        await Api.MergeEntries(source, target, result);

        var shown = way == "undo" ? await Undo(commits[^1], target.Id) : await Restore(commits[^2], target.Id);

        ((Entry)shown.Current).Note["en"].GetPlainText().Should().Be("note of the target; note of the source");
        Note((Entry)shown.Restored).Should().Be(note);
        var restored = await Get(target.Id);
        Note(restored).Should().Be(note);
        restored.Senses.Select(s => s.Id).Should().Equal(target.Senses[0].Id, source.Senses[0].Id);

        await Api.UndoMergeEntries(source.Id);
        (await Get(source.Id)).Should().BeEquivalentTo(source);
        (await Get(target.Id)).Senses.Should().ContainSingle();

        static string? Note(Entry entry) => entry.Note.TryGetValue("en", out var text) ? text.GetPlainText() : null;
    }

    [Fact]
    public async Task TheMergeItself_CanHaveItsTextsTakenBack_AndCanStillBeUndone()
    {
        var target = await CreateFullEntry("target");
        var source = await CreateFullEntry("source");
        var result = target.Copy();
        result.Note = Rich("target; source");
        await Api.MergeEntries(source, target, result);

        await Undo((await Commits(target.Id))[^1], target.Id);

        var kept = await Get(target.Id);
        kept.Note["en"].GetPlainText().Should().Be("target");
        kept.Senses.Should().HaveCount(2, "the meanings are not the word's own fields");

        await Api.UndoMergeEntries(source.Id);
        (await Get(source.Id)).Should().BeEquivalentTo(source);
        (await Get(target.Id)).Should().BeEquivalentTo(target);
    }

    [Fact]
    public async Task AMergedWordOrMeaning_OffersNothing()
    {
        var (source, target) = (await CreateFullEntry("source"), await CreateFullEntry("target"));
        source = await Edit(source.Id, e => { e.Note = Rich("new"); e.Senses[0].Gloss["en"] = "new"; });
        await Api.MergeEntries(source, target, target.Copy(), new Dictionary<Guid, Guid> { [source.Senses[0].Id] = target.Senses[0].Id });

        foreach (var id in new[] { source.Id, source.Senses[0].Id })
        foreach (var commit in await Commits(id))
            (await Service.GetVersionRestores(commit, id)).Should().Be(new VersionRestores(null, null));
    }

    [Fact]
    public async Task ARecordingComesBack()
    {
        const string audio = "en-Zxxx-x-audio";
        await Api.CreateWritingSystem(new WritingSystem { Id = Guid.NewGuid(), WsId = audio, Name = "Audio", Abbreviation = "A", Font = "Arial", Type = WritingSystemType.Vernacular });
        await Api.CreateWritingSystem(new WritingSystem { Id = Guid.NewGuid(), WsId = audio, Name = "Audio", Abbreviation = "A", Font = "Arial", Type = WritingSystemType.Analysis });
        var entry = await CreateFullEntry("old");
        var (first, second) = ($"sil-media://test/{Guid.NewGuid()}", $"sil-media://test/{Guid.NewGuid()}");
        await Edit(entry.Id, e => { e.LexemeForm[audio] = first; e.Senses[0].Definition[audio] = new RichString(first, audio); });
        await Edit(entry.Id, e => { e.LexemeForm[audio] = second; e.Senses[0].Definition.Remove(audio); });

        await Undo((await Commits(entry.Id))[^1], entry.Id);
        await Restore((await Commits(entry.Senses[0].Id))[^2], entry.Senses[0].Id);

        var restored = await Get(entry.Id);
        restored.LexemeForm.Values.Should().BeEquivalentTo(new Dictionary<WritingSystemId, string> { ["en"] = "old", [audio] = first });
        restored.Senses[0].Definition[audio].GetPlainText().Should().Be(first);
    }
}
