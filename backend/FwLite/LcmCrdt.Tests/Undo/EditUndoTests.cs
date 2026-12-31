using MiniLcm.Media;
using MiniLcm.SyncHelpers;

namespace LcmCrdt.Tests.Undo;

/// <summary>Experiment, model A: undo by writing the previous values back as a normal commit.</summary>
public class EditUndoTests : IAsyncLifetime
{
    private readonly MiniLcmApiFixture _mine = MiniLcmApiFixture.Create();
    private readonly MiniLcmApiFixture _theirs = MiniLcmApiFixture.Create(seedWs: false);
    private Entry _entry = null!, _other = null!, _complexForm = null!;
    private PartOfSpeech _noun = null!, _verb = null!;
    private SemanticDomain _sky = null!, _sea = null!;
    private Publication _publication = null!;
    private ComplexFormType _type = null!;
    private EditUndoService Service => _mine.GetService<EditUndoService>();
    private Guid SenseId => _entry.Senses[0].Id;

    private static RichMultiString Rich(string text) => new() { ["en"] = new RichString(text, "en") };

    public async Task InitializeAsync()
    {
        await _mine.InitializeAsync();
        await _theirs.InitializeAsync();
        var api = _mine.Api;
        _noun = await api.CreatePartOfSpeech(new PartOfSpeech { Id = Guid.NewGuid(), Name = { ["en"] = "noun" } });
        _verb = await api.CreatePartOfSpeech(new PartOfSpeech { Id = Guid.NewGuid(), Name = { ["en"] = "verb" } });
        _sky = await api.CreateSemanticDomain(new SemanticDomain { Id = Guid.NewGuid(), Code = "1.1", Name = { ["en"] = "Sky" } });
        _sea = await api.CreateSemanticDomain(new SemanticDomain { Id = Guid.NewGuid(), Code = "1.2", Name = { ["en"] = "Sea" } });
        _publication = await api.CreatePublication(new Publication { Id = Guid.NewGuid(), Name = { ["en"] = "Main" } });
        _type = await api.CreateComplexFormType(new ComplexFormType { Id = Guid.NewGuid(), Name = new() { ["en"] = "Compound" } });
        _other = await api.CreateEntry(new Entry { LexemeForm = { ["en"] = "other" }, Senses = [new Sense { Gloss = { ["en"] = "other gloss" } }] });
        _complexForm = await api.CreateEntry(new Entry { LexemeForm = { ["en"] = "complex" } });
        _entry = await api.CreateEntry(new Entry
        {
            LexemeForm = { ["en"] = "word" },
            Note = Rich("note"),
            PublishIn = [_publication],
            Senses =
            [
                new Sense
                {
                    Gloss = { ["en"] = "first" }, Definition = Rich("definition"), PartOfSpeechId = _noun.Id, SemanticDomains = [_sky],
                    Pictures =
                    [
                        new Picture { Id = Guid.NewGuid(), MediaUri = new MediaUri(Guid.NewGuid(), "test"), Caption = Rich("one") },
                        new Picture { Id = Guid.NewGuid(), MediaUri = new MediaUri(Guid.NewGuid(), "test"), Caption = Rich("two") },
                    ],
                    ExampleSentences =
                    [
                        new ExampleSentence { Id = Guid.NewGuid(), Sentence = Rich("example"), Reference = new RichString("ref", "en"), Translations = [new Translation { Id = Guid.NewGuid(), Text = Rich("translation") }] },
                        new ExampleSentence { Id = Guid.NewGuid(), Sentence = Rich("example 2") },
                    ],
                },
                new Sense { Gloss = { ["en"] = "second" } },
            ],
        });
        await api.CreateComplexFormComponent(new ComplexFormComponent { ComplexFormEntryId = _complexForm.Id, ComponentEntryId = _entry.Id, ComponentSenseId = SenseId });
        await api.CreateComplexFormComponent(new ComplexFormComponent { ComplexFormEntryId = _entry.Id, ComponentEntryId = _other.Id });
        _entry = (await api.GetEntry(_entry.Id))!;
        await Sync();
    }

    public async Task DisposeAsync()
    {
        await _theirs.DisposeAsync();
        await _mine.DisposeAsync();
    }

    private async Task Sync() => await _mine.DataModel.SyncWith(_theirs.DataModel);
    private static async Task<Entry[]> State(MiniLcmApiFixture device) => [.. (await device.Api.GetAllEntries().ToArrayAsync()).OrderBy(e => e.Id)];

    private static void AssertSame(Entry[] actual, Entry[] expected, string because) =>
        // the order of senses, examples, pictures and components counts, that of lists of choices doesn't
        actual.Should().BeEquivalentTo(expected, o => o.WithStrictOrderingFor(e => e.Senses)
            .WithStrictOrderingFor(i => i.Path.EndsWith("ExampleSentences") || i.Path.EndsWith("Pictures") || i.Path.EndsWith("Components")), because);

    private Task Edit(Func<CrdtMiniLcmApi, Task> edit) => Service.Edit(async () => { await edit(_mine.Api); return true; });

    /// <summary>What the entry editor does: the entry as it was opened, and as it is now.</summary>
    private static async Task Change(CrdtMiniLcmApi api, Guid id, Action<Entry> change)
    {
        var before = (await api.GetEntry(id))!;
        var after = before.Copy();
        change(after);
        await api.UpdateEntry(before, after);
    }

    private Dictionary<string, Func<CrdtMiniLcmApi, Task>> Edits => new()
    {
        ["change text"] = api => Change(api, _entry.Id, e => e.LexemeForm["en"] = "typo"),
        ["clear text"] = api => Change(api, _entry.Id, e => { e.LexemeForm.Remove("en"); e.Note.Remove("en"); }),
        ["add text"] = api => Change(api, _entry.Id, e => { e.CitationForm["en"] = "citation"; e.LiteralMeaning["en"] = new RichString("literal", "en"); }),
        ["morph type"] = api => Change(api, _entry.Id, e => e.MorphType = MorphTypeKind.Root),
        ["lists of the entry"] = api => Change(api, _entry.Id, e => { e.PublishIn.Clear(); e.ComplexFormTypes.Add(_type); }),
        ["sense fields"] = api => Change(api, _entry.Id, e => { var s = e.Senses[0]; s.Gloss["en"] = "x"; s.Definition.Remove("en"); s.PartOfSpeech = _verb; s.PartOfSpeechId = _verb.Id; s.SemanticDomains = [_sea]; }),
        ["no part of speech"] = api => Change(api, _entry.Id, e => { e.Senses[0].PartOfSpeech = null; e.Senses[0].PartOfSpeechId = null; }),
        ["example"] = api => Change(api, _entry.Id, e => { var x = e.Senses[0].ExampleSentences[0]; x.Sentence = Rich("y"); x.Reference = null; x.Translations[0].Text = Rich("z"); }),
        ["remove translation"] = api => Change(api, _entry.Id, e => e.Senses[0].ExampleSentences[0].Translations.Clear()),
        ["add translation"] = api => Change(api, _entry.Id, e => e.Senses[0].ExampleSentences[1].Translations.Add(new Translation { Id = Guid.NewGuid(), Text = Rich("new") })),
        ["delete sense"] = api => Change(api, _entry.Id, e => e.Senses.RemoveAt(0)),
        ["delete example"] = api => Change(api, _entry.Id, e => e.Senses[0].ExampleSentences.RemoveAt(0)),
        ["new sense"] = api => Change(api, _entry.Id, e => e.Senses.Insert(1, new Sense { Id = Guid.NewGuid(), Gloss = { ["en"] = "new" }, ExampleSentences = [new ExampleSentence { Id = Guid.NewGuid(), Sentence = Rich("s") }] })),
        ["new example"] = api => Change(api, _entry.Id, e => e.Senses[1].ExampleSentences.Add(new ExampleSentence { Id = Guid.NewGuid(), Sentence = Rich("s") })),
        ["reorder senses"] = api => Change(api, _entry.Id, e => e.Senses.Reverse()),
        ["move sense"] = api => api.MoveSense(_other.Id, SenseId, new BetweenPosition(null, _other.Senses[0].Id), MoveKind.Reparent),
        ["move example"] = api => api.MoveExampleSentence(_other.Id, _other.Senses[0].Id, _entry.Senses[0].ExampleSentences[0].Id, new BetweenPosition(null, null), MoveKind.Reparent),
        ["delete entry"] = api => api.DeleteEntry(_entry.Id),
        ["new entry"] = api => api.CreateEntry(new Entry { Id = Guid.NewGuid(), LexemeForm = { ["en"] = "brand new" }, Senses = [new Sense { Id = Guid.NewGuid(), Gloss = { ["en"] = "g" } }], Components = [new ComplexFormComponent { ComplexFormEntryId = Guid.Empty, ComponentEntryId = _entry.Id }] }),
        ["new homograph"] = api => api.CreateEntry(new Entry { Id = Guid.NewGuid(), LexemeForm = { ["en"] = "word" } }),
        ["new link"] = api => api.CreateComplexFormComponent(new ComplexFormComponent { ComplexFormEntryId = _complexForm.Id, ComponentEntryId = _other.Id }),
        ["remove link"] = api => Change(api, _entry.Id, e => e.Components.Clear()),
        ["new picture"] = api => api.CreatePicture(_entry.Id, SenseId, new Picture { Id = Guid.NewGuid(), MediaUri = new MediaUri(Guid.NewGuid(), "test"), Caption = Rich("three") }),
        ["remove picture"] = api => api.DeletePicture(_entry.Id, SenseId, _entry.Senses[0].Pictures[0].Id),
        ["picture caption"] = api => Change(api, _entry.Id, e => e.Senses[0].Pictures[0].Caption = Rich("caption")),
        ["reorder pictures"] = api => api.MovePicture(_entry.Id, SenseId, _entry.Senses[0].Pictures[1].Id, new BetweenPosition(null, _entry.Senses[0].Pictures[0].Id)),
        ["move picture"] = api => api.MovePicture(_entry.Id, _entry.Senses[1].Id, _entry.Senses[0].Pictures[0].Id, new BetweenPosition(null, null), MoveKind.Reparent),
        ["everything at once"] = api => Change(api, _entry.Id, e =>
        {
            e.LexemeForm["en"] = "x"; e.Senses[1].Gloss["en"] = "y"; e.Senses[1].ExampleSentences.Add(new ExampleSentence { Id = Guid.NewGuid(), Sentence = Rich("s") });
            e.Senses.RemoveAt(0); e.Components.Clear(); e.PublishIn.Clear(); e.Senses.Add(new Sense { Id = Guid.NewGuid(), Gloss = { ["en"] = "z" } });
        }),
    };

    public static TheoryData<string, bool> EveryEdit()
    {
        var data = new TheoryData<string, bool>();
        foreach (var name in new EditUndoTests().Edits.Keys)
        {
            data.Add(name, false);
            data.Add(name, true);
        }
        return data;
    }

    // Sent or not makes no difference
    [Theory]
    [MemberData(nameof(EveryEdit))]
    public async Task UndoAndRedo(string name, bool sentInBetween)
    {
        var before = await State(_mine);
        await Edit(Edits[name]);
        var after = await State(_mine);
        after.Should().NotBeEquivalentTo(before);

        foreach (var (step, expected) in new[] { ("undo", before), ("redo", after), ("undo again", before) })
        {
            if (sentInBetween) await Sync();
            var result = step == "redo" ? await Service.Redo() : await Service.Undo();
            result.Outcome.Should().Be(UndoOutcome.Done);
            AssertSame(await State(_mine), expected, step);
        }

        await Sync();
        AssertSame(await State(_theirs), before, "synced");
        await _mine.DataModel.RegenerateSnapshots();
        AssertSame(await State(_mine), before, "regenerated");
    }

    [Fact]
    public async Task SeveralUndosAndRedos()
    {
        List<Entry[]> states = [await State(_mine)];
        foreach (var name in new[] { "change text", "delete sense", "new entry", "sense fields 2", "delete entry" })
        {
            await Edit(name == "sense fields 2" ? api => Change(api, _entry.Id, e => e.Senses[0].Gloss["en"] = "changed") : Edits[name]);
            states.Add(await State(_mine));
        }

        for (var i = states.Count - 2; i >= 0; i--)
        {
            (await Service.Undo()).Outcome.Should().Be(UndoOutcome.Done);
            AssertSame(await State(_mine), states[i], $"undo to {i}");
        }
        (await Service.Undo()).Outcome.Should().Be(UndoOutcome.NothingToUndo);
        for (var i = 1; i < states.Count; i++)
        {
            (await Service.Redo()).Outcome.Should().Be(UndoOutcome.Done);
            AssertSame(await State(_mine), states[i], $"redo to {i}");
        }
        (await Service.Redo()).Outcome.Should().Be(UndoOutcome.NothingToUndo);
    }

    [Fact]
    public async Task ANewEditDropsTheRedo()
    {
        await Edit(Edits["change text"]);
        await Service.Undo();
        await Edit(Edits["morph type"]);
        Service.Depth.Should().Be(new UndoDepth(1, 0));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task SomebodyElseChangedTheSameField(bool swapWholeEntry)
    {
        var before = (await _mine.Api.GetEntry(_entry.Id))!;
        await Edit(Edits["change text"]);
        var after = (await _mine.Api.GetEntry(_entry.Id))!;
        await Sync();
        await Change(_theirs.Api, _entry.Id, e => e.LexemeForm["en"] = "theirs");
        await Sync();

        // the simplest form of model A: the normal update with before and after swapped
        if (swapWholeEntry) await _mine.Api.UpdateEntry(after, before);
        else (await Service.Undo()).Outcome.Should().Be(UndoOutcome.ChangedSince);

        (await _mine.Api.GetEntry(_entry.Id))!.LexemeForm["en"].Should().Be(swapWholeEntry ? "word" : "theirs");
    }

    [Fact]
    public async Task SomebodyElseChangedAnotherField()
    {
        await Edit(api => Change(api, _entry.Id, e => { e.LexemeForm["en"] = "typo"; e.Note = Rich("mine"); }));
        await Sync();
        await Change(_theirs.Api, _entry.Id, e => { e.Note = Rich("theirs"); e.CitationForm["en"] = "theirs"; });
        await Sync();

        (await Service.Undo()).Outcome.Should().Be(UndoOutcome.DoneInPart);

        var entry = (await _mine.Api.GetEntry(_entry.Id))!;
        (entry.LexemeForm["en"], entry.Note["en"].GetPlainText(), entry.CitationForm["en"]).Should().Be(("word", "theirs", "theirs"));
    }

    // Nobody can know about an edit that hasn't arrived. The later one wins, as with any two edits, and the history keeps both.
    [Fact]
    public async Task SomebodyElseChangedTheSameFieldOffline_TheUndoWins()
    {
        await Edit(Edits["change text"]);
        await Change(_theirs.Api, _entry.Id, e => e.LexemeForm["en"] = "theirs");
        await Service.Undo();
        await Sync();
        (await _theirs.Api.GetEntry(_entry.Id))!.LexemeForm["en"].Should().Be("word");
        AssertSame(await State(_mine), await State(_theirs), "synced");
    }

    [Theory]
    [InlineData("sense fields", true)]
    [InlineData("sense fields", false)]
    [InlineData("delete sense", true)]
    [InlineData("delete sense", false)]
    [InlineData("move sense", true)]
    [InlineData("move sense", false)]
    [InlineData("delete example", true)]
    [InlineData("delete example", false)]
    [InlineData("remove link", true)]
    [InlineData("remove link", false)]
    [InlineData("remove picture", true)]
    [InlineData("remove picture", false)]
    public async Task SomebodyElseDeletedTheWord(string name, bool arrivesBeforeTheUndo)
    {
        await Edit(Edits[name]);
        await _theirs.Api.DeleteEntry(_entry.Id);
        if (arrivesBeforeTheUndo) await Sync();
        (await Service.Undo()).Outcome.Should().Be(arrivesBeforeTheUndo ? UndoOutcome.ChangedSince : UndoOutcome.Done);
        await Sync();

        (await _mine.Api.GetEntry(_entry.Id)).Should().BeNull();
        await AssertHealthy();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task SomebodyElseMovedTheSenseWhoseTextIsUndone(bool arrivesBeforeTheUndo)
    {
        await Edit(Edits["sense fields"]);
        await _theirs.Api.MoveSense(_other.Id, SenseId, new BetweenPosition(null, null), MoveKind.Reparent);
        if (arrivesBeforeTheUndo) await Sync();
        (await Service.Undo()).Outcome.Should().Be(UndoOutcome.Done);
        await Sync();

        (await _mine.Api.GetEntry(_other.Id))!.Senses.Single(s => s.Id == SenseId).Gloss["en"].Should().Be("first");
        await AssertHealthy();
    }

    [Theory]
    [InlineData("new sense")]
    [InlineData("new entry")]
    public async Task SomebodyElseUsedWhatIsUndone_ItStays(string name)
    {
        await Edit(Edits[name]);
        await Sync();
        var entry = name == "new entry" ? (await _theirs.Api.GetAllEntries().ToArrayAsync()).Single(e => e.Headword() == "brand new") : (await _theirs.Api.GetEntry(_entry.Id))!;
        var sense = entry.Senses.Single(s => s.Gloss.Values.TryGetValue("en", out var gloss) && gloss is ("new" or "g"));
        await _theirs.Api.CreateExampleSentence(entry.Id, sense.Id, new ExampleSentence { Id = Guid.NewGuid(), Sentence = Rich("theirs") });
        await Sync();

        (await Service.Undo()).Outcome.Should().NotBe(UndoOutcome.Done);
        await Sync();

        (await _mine.Api.GetEntry(entry.Id))!.Senses.Single(s => s.Id == sense.Id).ExampleSentences.Should().HaveCount(sense.ExampleSentences.Count + 1);
        await AssertHealthy();
    }

    [Fact]
    public async Task EditsOfAnotherWindow_AreNotUndone()
    {
        await Edit(Edits["change text"]);
        await _mine.Api.UpdateEntry((await _mine.Api.GetEntry(_other.Id))!, (await _mine.Api.GetEntry(_other.Id))! with { LexemeForm = new() { ["en"] = "other window" } });

        (await Service.Undo()).EntryIds.Should().Equal(_entry.Id);

        (await _mine.Api.GetEntry(_other.Id))!.LexemeForm["en"].Should().Be("other window");
    }

    [Fact]
    public async Task HistoryShowsTheUndo()
    {
        await Edit(Edits["change text"]);
        await Service.Undo();
        var activity = await _mine.GetService<HistoryService>().ProjectActivity(take: 2);
        activity[0].Metadata[LcmCrdt.Utils.CommitHelpers.UndoProp].Should().Be(activity[1].CommitId.ToString());
    }

    private async Task AssertHealthy()
    {
        var state = await State(_mine);
        await _mine.DataModel.RegenerateSnapshots();
        AssertSame(await State(_mine), state, "regenerated");
        // without it, a commit that arrives late can leave rows out: Harmony fork PR 4 fixes that, and it happens without an undo too
        await _theirs.DataModel.RegenerateSnapshots();
        AssertSame(await State(_theirs), state, "synced");
    }
}
