using System.Data;
using LcmCrdt.Changes;
using LcmCrdt.Data;
using LcmCrdt.Utils;
using MiniLcm.Exceptions;
using MiniLcm.Media;
using MiniLcm.SyncHelpers;
using SIL.Harmony;
using SIL.Harmony.Changes;

namespace LcmCrdt.Tests;

/// <summary>Restoring a sense or an example sentence that was deleted from an entry.</summary>
public class PartRestoreTests : IAsyncLifetime
{
    private readonly List<MiniLcmApiFixture> _devices = [];
    private MiniLcmApiFixture _fixture = null!;
    private CrdtMiniLcmApi Api => _fixture.Api;

    public async Task InitializeAsync() => _fixture = await AddDevice();

    public async Task DisposeAsync()
    {
        foreach (var device in _devices) await device.DisposeAsync();
    }

    private async Task<MiniLcmApiFixture> AddDevice()
    {
        var device = MiniLcmApiFixture.Create(seedWs: _devices.Count == 0);
        await device.InitializeAsync();
        _devices.Add(device);
        if (_devices.Count > 1) await SyncWith(device);
        return device;
    }

    private Task SyncWith(MiniLcmApiFixture device) => _fixture.DataModel.SyncWith(device.DataModel);

    private static EntryRestoreService Service(MiniLcmApiFixture device) => device.GetService<EntryRestoreService>();
    private Task<RestoredEntry> Restore(Guid id) => Service(_fixture).RestorePart(id);
    private Task<int> CommitCount() => _fixture.DbContext.Set<Commit>().ToAsyncEnumerable().CountAsync().AsTask();

    private static RichMultiString Rich(string text) => new() { ["en"] = new RichString(text, "en") };
    private static ExampleSentence NewExample(string text) => new() { Id = Guid.NewGuid(), Sentence = Rich(text) };
    private static Sense NewSense(string gloss, params string[] examples) => new()
    {
        Id = Guid.NewGuid(),
        Gloss = { ["en"] = gloss },
        ExampleSentences = [.. examples.Select(NewExample)],
    };

    private Task<Entry> CreateEntry(string headword, params Sense[] senses) =>
        Api.CreateEntry(new Entry { LexemeForm = { ["en"] = headword }, Senses = [.. senses] });

    private Task<ComplexFormComponent> Link(Entry complexForm, Entry component, Sense? sense = null) => Api.CreateComplexFormComponent(
        new() { ComplexFormEntryId = complexForm.Id, ComponentEntryId = component.Id, ComponentSenseId = sense?.Id });

    private async Task<Entry> Get(Entry entry, MiniLcmApiFixture? device = null) => (await (device ?? _fixture).Api.GetEntry(entry.Id))!;

    /// <summary>Also after the snapshots were made again from the changes, as a new device does.</summary>
    private async Task AssertIs(Entry expected)
    {
        AssertSame(await Get(expected), expected);
        await _fixture.DataModel.RegenerateSnapshots();
        AssertSame(await Get(expected), expected);
    }

    private static void AssertSame(Entry actual, Entry expected) =>
        actual.Should().BeEquivalentTo(expected, options => options.WithStrictOrdering());

    /// <summary>A word with three meanings; the middle one has everything a meaning can have.</summary>
    private async Task<Entry> CreateFullEntry()
    {
        var partOfSpeech = await Api.CreatePartOfSpeech(new PartOfSpeech { Id = Guid.NewGuid(), Name = { ["en"] = "noun" } });
        var domain = await Api.CreateSemanticDomain(new SemanticDomain { Id = Guid.NewGuid(), Code = "1.1", Name = { ["en"] = "Sky" } });
        var full = NewSense("full", "one", "two");
        full.Definition = Rich("definition");
        (full.PartOfSpeech, full.PartOfSpeechId) = (partOfSpeech, partOfSpeech.Id);
        full.SemanticDomains = [domain];
        full.Pictures =
        [
            new Picture { Id = Guid.NewGuid(), MediaUri = new MediaUri(Guid.NewGuid(), "test"), Caption = Rich("caption") },
            new Picture { Id = Guid.NewGuid(), MediaUri = new MediaUri(Guid.NewGuid(), "test"), Caption = Rich("second") },
        ];
        full.ExampleSentences[0].Translations = [new Translation { Id = Guid.NewGuid(), Text = Rich("translation") }];
        full.ExampleSentences[0].Reference = new RichString("reference", "en");
        var entry = await CreateEntry("word", NewSense("before"), full, NewSense("after"));
        await Link(await CreateEntry("compound"), entry, full);
        return await Get(entry);
    }

    [Fact]
    public async Task ASenseComesBackWithEverythingAtItsPlace()
    {
        var before = await CreateFullEntry();
        await Api.DeleteSense(before.Id, before.Senses[1].Id);
        (await Get(before)).ComplexForms.Should().BeEmpty();

        var restored = await Restore(before.Senses[1].Id);

        restored.LeftOut.Should().BeEmpty();
        AssertSame(restored.Entry, before);
        await AssertIs(before);
    }

    [Fact]
    public async Task AnExampleComesBackWithEverythingAtItsPlace()
    {
        var before = await CreateFullEntry();
        await Api.DeleteExampleSentence(before.Id, before.Senses[1].Id, before.Senses[1].ExampleSentences[0].Id);

        AssertSame((await Restore(before.Senses[1].ExampleSentences[0].Id)).Entry, before);
        await AssertIs(before);
    }

    [Fact]
    public async Task OnlyWhatWasDeletedWithTheSenseComesBack()
    {
        var entry = await CreateEntry("word", NewSense("a", "deleted before", "kept"));
        var (sense, first) = (entry.Senses[0].Id, entry.Senses[0].ExampleSentences[0].Id);
        await Api.DeleteExampleSentence(entry.Id, sense, first);
        var before = await Get(entry);
        await Api.DeleteSense(entry.Id, sense);
        (await Service(_fixture).GetDeletedParts(entry.Id)).Should().Match<DeletedParts>(p => p.Senses.Length == 1 && p.ExampleSentences.Length == 0);

        await Restore(sense);

        await AssertIs(before);
        var parts = await Service(_fixture).GetDeletedParts(entry.Id);
        parts.Senses.Should().BeEmpty();
        parts.ExampleSentences.Should().ContainSingle(e => e.Id == first);
        await Restore(first);
        await AssertIs(entry);
    }

    [Fact]
    public async Task WritesOneCommitThatIsCalledARestore()
    {
        var entry = await CreateEntry("word", NewSense("a", "example"));
        await Api.DeleteSense(entry.Id, entry.Senses[0].Id);
        var commits = await CommitCount();

        await Restore(entry.Senses[0].Id);

        (await CommitCount()).Should().Be(commits + 1);
        var history = _fixture.GetService<HistoryService>();
        (await history.ProjectActivity(0, 1))[0].ChangeName.Should().Be("Restore sense");
        (await history.GetHistory(entry.Senses[0].Id)).Should().SatisfyRespectively(
            created => created.change.Change.Should().BeOfType<CreateSenseChange>(),
            deleted => deleted.change.Change.Should().BeOfType<DeleteChange<Sense>>(),
            restored => restored.change.Change.Should().BeOfType<JsonPatchChange<Sense>>());
        await Api.DeleteExampleSentence(entry.Id, entry.Senses[0].Id, entry.Senses[0].ExampleSentences[0].Id);
        await Restore(entry.Senses[0].ExampleSentences[0].Id);
        (await history.ProjectActivity(0, 1))[0].ChangeName.Should().Be("Restore example sentence");
    }

    [Fact]
    public async Task DoesNothingWhenItIsNotDeleted()
    {
        var entry = await CreateEntry("word", NewSense("a", "example"));
        var commits = await CommitCount();
        AssertSame((await Restore(entry.Senses[0].Id)).Entry, entry);
        AssertSame((await Restore(entry.Senses[0].ExampleSentences[0].Id)).Entry, entry);
        (await CommitCount()).Should().Be(commits);
        await FluentActions.Awaiting(() => Restore(Guid.NewGuid())).Should().ThrowAsync<NotFoundException>();
    }

    [Fact]
    public async Task ThePlaceIsKeptWhenOthersWereAddedAndMoved()
    {
        var entry = await CreateEntry("word", NewSense("a"), NewSense("b"), NewSense("c"));
        await Api.DeleteSense(entry.Id, entry.Senses[1].Id);
        await Api.CreateSense(entry.Id, NewSense("new"), new(entry.Senses[2].Id, null));
        await Api.CreateSense(entry.Id, NewSense("first"), new(null, entry.Senses[0].Id));

        (await Restore(entry.Senses[1].Id)).Entry.Senses.Select(s => s.Gloss["en"]).Should().Equal("first", "a", "b", "c", "new");
    }

    // What is added last gets the number that the deleted one had, and then the ids would decide which one is first
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task TheLastOneComesBackBeforeWhatWasAddedSince(bool addedHasSmallerId)
    {
        var (deletedId, addedId) = addedHasSmallerId ? (new Guid("f0000000-0000-0000-0000-000000000001"), new Guid("00000000-0000-0000-0000-000000000001"))
            : (new Guid("00000000-0000-0000-0000-000000000002"), new Guid("f0000000-0000-0000-0000-000000000002"));
        var (exampleId, addedExampleId) = addedHasSmallerId ? (new Guid("f0000000-0000-0000-0000-000000000003"), new Guid("00000000-0000-0000-0000-000000000003"))
            : (new Guid("00000000-0000-0000-0000-000000000004"), new Guid("f0000000-0000-0000-0000-000000000004"));
        var (last, added, lastExample, addedExample) = (NewSense("last"), NewSense("added"), NewExample("last"), NewExample("added"));
        (last.Id, added.Id, lastExample.Id, addedExample.Id) = (deletedId, addedId, exampleId, addedExampleId);
        var entry = await CreateEntry("word", NewSense("a", "one"), last);
        var senseId = entry.Senses[0].Id;
        await Api.CreateExampleSentence(entry.Id, senseId, lastExample);
        await Api.DeleteSense(entry.Id, last.Id);
        await Api.DeleteExampleSentence(entry.Id, senseId, lastExample.Id);
        await Api.CreateSense(entry.Id, added);
        await Api.CreateExampleSentence(entry.Id, senseId, addedExample);

        await Restore(last.Id);
        var restored = (await Restore(lastExample.Id)).Entry;

        restored.Senses.Select(s => s.Gloss["en"]).Should().Equal("a", "last", "added");
        restored.Senses[0].ExampleSentences.Select(e => e.Sentence["en"].GetPlainText()).Should().Equal("one", "last", "added");
        restored.Senses.Select(s => s.Order).Should().OnlyHaveUniqueItems("something can still be put between them");
    }

    [Fact]
    public async Task ReferencesToThingsDeletedMeanwhile_AreLeftOutAndNamed()
    {
        var before = await CreateFullEntry();
        var sense = before.Senses[1];
        await Api.DeleteSense(before.Id, sense.Id);
        await Api.DeletePartOfSpeech(sense.PartOfSpeechId!.Value);
        await Api.DeleteSemanticDomain(sense.SemanticDomains[0].Id);
        await Api.DeleteEntry(before.ComplexForms[0].ComplexFormEntryId);

        var (entry, leftOut) = await Restore(sense.Id);

        leftOut.Should().BeEquivalentTo(
        [
            new LeftOutPart(LeftOutPartKind.PartOfSpeech, "noun"),
            new LeftOutPart(LeftOutPartKind.SemanticDomain, "1.1 Sky"),
            new LeftOutPart(LeftOutPartKind.ComplexForm, "compound"),
        ]);
        entry.Senses[1].PartOfSpeechId.Should().BeNull();
        entry.Senses[1].SemanticDomains.Should().BeEmpty();
        entry.ComplexForms.Should().BeEmpty();
        await AssertIs(entry);
    }

    [Fact]
    public async Task ALinkThatWasRemovedBefore_StaysRemoved()
    {
        var before = await CreateFullEntry();
        await Api.DeleteComplexFormComponent(before.ComplexForms[0]);
        await Api.DeleteSense(before.Id, before.Senses[1].Id);
        (await Restore(before.Senses[1].Id)).Entry.ComplexForms.Should().BeEmpty();
    }

    [Theory]
    [InlineData(true, true)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(false, false)]
    public async Task BothEndsOfALinkDeleted_TheLinkComesBackWithTheSecondOne(bool deleteSenseFirst, bool restoreSenseFirst)
    {
        var before = await CreateFullEntry();
        var (sense, complexForm) = (before.Senses[1].Id, before.ComplexForms[0].ComplexFormEntryId);
        if (deleteSenseFirst) await Api.DeleteSense(before.Id, sense);
        await Api.DeleteEntry(complexForm);
        if (!deleteSenseFirst) await Api.DeleteSense(before.Id, sense);

        if (restoreSenseFirst) await Restore(sense);
        await Service(_fixture).RestoreEntry(complexForm);
        if (!restoreSenseFirst) await Restore(sense);

        await AssertIs(before);
    }

    [Theory]
    [InlineData(true, true)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(false, false)]
    public async Task WhatItBelongsToWasDeletedToo_ThatComesBackFirst(bool ownDeleteFirst, bool example)
    {
        var other = await AddDevice();
        var entry = await CreateEntry("word", NewSense("a", "one", "two"), NewSense("b"));
        await SyncWith(other);
        var sense = entry.Senses[0];
        async Task DeletePart(MiniLcmApiFixture device)
        {
            if (example) await device.Api.DeleteExampleSentence(entry.Id, sense.Id, sense.ExampleSentences[0].Id);
            else await device.Api.DeleteSense(entry.Id, sense.Id);
        }
        if (ownDeleteFirst) await DeletePart(_fixture);
        await Api.DeleteEntry(entry.Id);
        // by somebody who didn't know that it was gone already
        if (!ownDeleteFirst) await DeletePart(other);
        await SyncWith(other);

        await Restore(example ? sense.ExampleSentences[0].Id : sense.Id);

        await AssertIs(entry);
    }

    [Fact]
    public async Task AMovedSense_ComesBackInTheEntryItWasDeletedFrom()
    {
        var entry = await CreateEntry("word", NewSense("a", "example"), NewSense("b"));
        var other = await CreateEntry("other", NewSense("c"));
        await Api.MoveSense(other.Id, entry.Senses[0].Id, new(other.Senses[0].Id, null), MoveKind.Reparent);
        var before = await Get(other);
        await Api.DeleteSense(other.Id, entry.Senses[0].Id);

        await Restore(entry.Senses[0].Id);

        await AssertIs(before);
        (await Get(entry)).Senses.Should().ContainSingle();
    }

    [Fact]
    public async Task ASenseThatWasDeletedInTwoEntries_IsOfferedInTheLastOne()
    {
        var (first, second) = (await CreateEntry("first", NewSense("a")), await CreateEntry("second", NewSense("b")));
        var id = first.Senses[0].Id;
        await Api.DeleteSense(first.Id, id);
        await Restore(id);
        await Api.MoveSense(second.Id, id, new(second.Senses[0].Id, null), MoveKind.Reparent);
        await Api.DeleteSense(second.Id, id);

        (await Service(_fixture).GetDeletedParts(first.Id)).Senses.Should().BeEmpty();
        (await Service(_fixture).GetDeletedParts(second.Id)).Senses.Should().ContainSingle(s => s.Id == id);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task MovedWhileItWasDeleted_ComesBackWhereItWasMoved(bool targetStillExists)
    {
        var offline = await AddDevice();
        var entry = await CreateEntry("word", NewSense("a", "example"), NewSense("b"));
        var target = await CreateEntry("target", NewSense("c"));
        await SyncWith(offline);
        await Api.DeleteSense(entry.Id, entry.Senses[0].Id);
        await offline.Api.MoveSense(target.Id, entry.Senses[0].Id, new(null, null), MoveKind.Reparent);
        if (!targetStillExists) await Api.DeleteEntry(target.Id);
        await SyncWith(offline);

        var restored = (await Restore(entry.Senses[0].Id)).Entry;

        restored.Id.Should().Be(targetStillExists ? target.Id : entry.Id);
        restored.Senses.Should().HaveCount(2).And.ContainSingle(s => s.Id == entry.Senses[0].Id && s.ExampleSentences.Count == 1);
        await AssertIs(restored);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ADeleteOfWhatItBelongsTo_ThatArrivesLater_TakesItAlong(bool example)
    {
        var offline = await AddDevice();
        var entry = await CreateEntry("word", NewSense("a", "example"));
        await SyncWith(offline);
        var sense = entry.Senses[0];
        if (example) await Api.DeleteExampleSentence(entry.Id, sense.Id, sense.ExampleSentences[0].Id);
        else await Api.DeleteSense(entry.Id, sense.Id);
        if (example) await offline.Api.DeleteSense(entry.Id, sense.Id);
        else await offline.Api.DeleteEntry(entry.Id);

        await Restore(example ? sense.ExampleSentences[0].Id : sense.Id);
        await SyncWith(offline);

        foreach (var device in _devices)
        {
            // Something alive under a deleted parent blocks every later sync with FieldWorks
            device.DbContext.Set<ExampleSentence>().Should().BeEmpty();
            device.DbContext.Set<Sense>().Should().BeEmpty();
        }
        // and nothing is lost: it all comes back
        await Restore(sense.ExampleSentences[0].Id);
        await AssertIs(entry);
    }

    [Fact]
    public async Task RestoredOnTwoDevicesAtOnce_BothEndUpTheSame()
    {
        var other = await AddDevice();
        var before = await CreateFullEntry();
        await Api.DeleteSense(before.Id, before.Senses[1].Id);
        await SyncWith(other);

        await Restore(before.Senses[1].Id);
        await Service(other).RestorePart(before.Senses[1].Id);
        await SyncWith(other);

        await AssertIs(before);
        AssertSame(await Get(before, other), before);
    }

    [Fact]
    public async Task EditsOfOthers_AreKept_AlsoWhenTheyArriveAfterTheRestore()
    {
        var other = await AddDevice();
        var before = await CreateFullEntry();
        var sense = before.Senses[1];
        await SyncWith(other);
        await Api.DeleteSense(before.Id, sense.Id);
        await other.Api.UpdateSense(before.Id, sense.Id, new UpdateObjectInput<Sense>().Set(s => s.Gloss["en"], "edited"));
        await Restore(sense.Id);
        await SyncWith(other);

        sense.Gloss["en"] = "edited";
        await AssertIs(before);
    }

    [Fact]
    public async Task DeletedRestoredAndDeletedAgain_RestoresTheLatestVersion()
    {
        var entry = await CreateEntry("word", NewSense("a", "one", "two"));
        var sense = entry.Senses[0].Id;
        await Api.DeleteSense(entry.Id, sense);
        await Restore(sense);
        await Api.DeleteExampleSentence(entry.Id, sense, entry.Senses[0].ExampleSentences[0].Id);
        await Api.CreateExampleSentence(entry.Id, sense, NewExample("three"));
        var before = await Get(entry);
        await Api.DeleteSense(entry.Id, sense);
        await Restore(sense);
        await AssertIs(before);
    }

    [Fact]
    public async Task ARestoredSense_GoesAndComesBackWithItsEntry()
    {
        var entry = await CreateEntry("word", NewSense("a", "one"), NewSense("b"));
        await Api.DeleteSense(entry.Id, entry.Senses[0].Id);
        await Restore(entry.Senses[0].Id);
        await Api.DeleteEntry(entry.Id);
        await Service(_fixture).RestoreEntry(entry.Id);
        await AssertIs(entry);
    }

    [Theory]
    [InlineData(UserProjectRole.Observer)]
    [InlineData(UserProjectRole.Commenter)]
    public async Task RolesThatCannotEdit_CannotRestore(UserProjectRole role)
    {
        var entry = await CreateEntry("word", NewSense("a"));
        await Api.DeleteSense(entry.Id, entry.Senses[0].Id);
        await _fixture.GetService<CurrentProjectService>().UpdateUserRole(role);
        await FluentActions.Awaiting(() => Restore(entry.Senses[0].Id)).Should().ThrowAsync<ReadOnlyException>();
        (await Get(entry)).Senses.Should().BeEmpty();
    }

    [Fact]
    public async Task CommentsAndSearchFindIt()
    {
        var entry = await CreateEntry("word", NewSense("findable"), NewSense("b"));
        var sense = entry.Senses[0].Id;
        await _fixture.GetService<CurrentProjectService>().UpdateLastUser("user", "user-id");
        var thread = new CommentThread { Id = Guid.NewGuid(), SubjectId = sense, SubjectType = SubjectType.Sense };
        await Api.CreateCommentThread(thread, new UserComment { Id = Guid.NewGuid(), CommentThreadId = thread.Id, Text = "hello" });
        await Api.DeleteSense(entry.Id, sense);
        (await Api.SearchEntries("findable").ToArrayAsync()).Should().BeEmpty();
        await Restore(sense);
        (await Api.SearchEntries("findable").ToArrayAsync()).Should().ContainSingle();
        (await Api.GetCommentThreads(SubjectType.Sense, sense).ToArrayAsync()).Should().ContainSingle();
    }
}
