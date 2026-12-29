using LcmCrdt.Changes;
using LcmCrdt.Data;
using LcmCrdt.Changes.Entries;
using LcmCrdt.Changes.ExampleSentences;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using SIL.Harmony.Changes;

namespace LcmCrdt.Tests.Reviews;

/// <summary>After which changes a reviewed word needs another check. Each case again after a replay, and then cleared by marking the word again</summary>
public class WhatTouchesAWordTests : IAsyncLifetime
{
    private readonly MiniLcmApiFixture _fixture = MiniLcmApiFixture.Create();
    private CrdtMiniLcmApi Api => _fixture.Api;
    private Entry _entry = null!;
    private Entry _other = null!;
    private PartOfSpeech _partOfSpeech = null!;
    private Guid ExampleId => _entry.Senses[0].ExampleSentences[0].Id;

    public async Task InitializeAsync()
    {
        await _fixture.InitializeAsync();
        await _fixture.GetService<CurrentProjectService>().UpdateLastUser("somebody", "somebody");
        _partOfSpeech = await Api.CreatePartOfSpeech(new() { Id = Guid.NewGuid(), Name = { ["en"] = "Noun" } });
        _other = await _fixture.SeedEntry("other");
        _entry = await Api.CreateEntry(new()
        {
            LexemeForm = { ["en"] = "word" },
            Senses =
            [
                new()
                {
                    Id = Guid.NewGuid(), Gloss = { ["en"] = "gloss" }, PartOfSpeechId = _partOfSpeech.Id, PartOfSpeech = _partOfSpeech,
                    ExampleSentences = [new() { Id = Guid.NewGuid(), Sentence = { ["en"] = new RichString("example", "en") } }]
                }
            ]
        });
        await _fixture.Mark(_entry.Id, _other.Id);
    }

    public Task DisposeAsync() => _fixture.DisposeAsync();

    private async Task Check(ReviewState expected, Func<Task> happens, Guid? entryId = null)
    {
        var id = entryId ?? _entry.Id;
        (await _fixture.Review(id)).State.Should().Be(ReviewState.Reviewed);
        await happens();
        (await _fixture.Review(id)).State.Should().Be(expected);
        await _fixture.DataModel.RegenerateSnapshots();
        (await _fixture.Review(id)).State.Should().Be(expected, "replaying everything changes nothing");
        (await _fixture.GetService<HistoryService>().ChangesSinceReview(id)).Any().Should().Be(expected == ReviewState.ChangedSince);
        await _fixture.Mark(id);
        (await _fixture.Review(id)).State.Should().Be(ReviewState.Reviewed);
    }

    [Fact]
    public Task AnEditedSense() => Check(ReviewState.ChangedSince, () => _fixture.Add(_entry.Gloss("later")));

    [Fact]
    public Task ANewExample() => Check(ReviewState.ChangedSince, () => Api.CreateExampleSentence(_entry.Id, _entry.Senses[0].Id, new() { Id = Guid.NewGuid() }));

    [Fact]
    public Task ADeletedExample() => Check(ReviewState.ChangedSince, () => Api.DeleteExampleSentence(_entry.Id, _entry.Senses[0].Id, ExampleId));

    [Fact]
    public Task ADeletedSense() => Check(ReviewState.ChangedSince, () => Api.DeleteSense(_entry.Id, _entry.Senses[0].Id));

    [Fact]
    public async Task ASenseThatMovesToAnotherWord()
    {
        var sense = _entry.Senses[0].Id;
        Task Move(Entry to) => Api.MoveSense(to.Id, sense, new(null, null), MoveKind.Reparent);
        await Check(ReviewState.ChangedSince, () => Move(_other));
        await Check(ReviewState.Reviewed, () => _fixture.Add(_entry.Gloss("in its new word")));
        await _fixture.Mark(_other.Id);
        await Check(ReviewState.ChangedSince, () => _fixture.Add(_entry.Gloss("again in its new word")), _other.Id);
    }

    [Fact]
    public async Task ASenseThatArrives() =>
        await Check(ReviewState.ChangedSince, () => Api.MoveSense(_other.Id, _entry.Senses[0].Id, new(null, null), MoveKind.Reparent), _other.Id);

    [Fact]
    public async Task AnExampleThatMovesToAnotherWord()
    {
        Task Move() => Api.MoveExampleSentence(_other.Id, _other.Senses[0].Id, ExampleId, new(null, null), MoveKind.Reparent);
        await Check(ReviewState.ChangedSince, Move);
        (await _fixture.Review(_other.Id)).State.Should().Be(ReviewState.ChangedSince);
    }

    [Fact]
    public async Task AComponent_ChangesTheComplexForm_ButNotTheComponent()
    {
        ComplexFormComponent? link = null;
        await Check(ReviewState.ChangedSince, async () => link = await Api.CreateComplexFormComponent(ComplexFormComponent.FromEntries(_entry, _other)));
        await Check(ReviewState.ChangedSince, () => Api.DeleteComplexFormComponent(link!));
        var other = await _fixture.Review(_other.Id);
        other.State.Should().Be(ReviewState.Reviewed);
        other.Seen.Should().HaveCount(3, "they are noted all the same, so that the rule can count them one day");
    }

    [Theory, InlineData(true), InlineData(false)]
    public async Task AComponentThatIsDeletedItself(bool onlyItsSense)
    {
        await Api.CreateComplexFormComponent(ComplexFormComponent.FromEntries(_entry, _other, onlyItsSense ? _other.Senses[0].Id : null));
        await _fixture.Mark(_entry.Id);
        await Check(ReviewState.ChangedSince, () => onlyItsSense ? Api.DeleteSense(_other.Id, _other.Senses[0].Id) : Api.DeleteEntry(_other.Id));
        (await Api.GetEntry(_entry.Id))!.Components.Should().BeEmpty();
    }

    [Theory, InlineData(true), InlineData(false)]
    public async Task AComponentWhoseSenseGoesToADeletedWord(bool deletedFirst)
    {
        var third = await _fixture.SeedEntry("third");
        await Api.CreateComplexFormComponent(ComplexFormComponent.FromEntries(_entry, _other, _other.Senses[0].Id));
        Task Delete() => Api.DeleteEntry(third.Id);
        //what a device sends that didn't know about the deletion
        Task Move() => _fixture.Add(new MoveSenseToEntryChange(_other.Senses[0].Id, third.Id, 1));
        await (deletedFirst ? Delete() : Move());
        await _fixture.Mark(_entry.Id);
        await Check(ReviewState.ChangedSince, deletedFirst ? Move : Delete);
        (await Api.GetEntry(_entry.Id))!.Components.Should().BeEmpty();
    }

    [Fact]
    public Task AComment() => Check(ReviewState.Reviewed, () => Api.CreateCommentThread(
        new() { SubjectId = _entry.Id, SubjectType = SubjectType.Entry }, new() { Text = "Is this right?" }));

    [Fact]
    public Task ARenamedPartOfSpeech() => Check(ReviewState.Reviewed, () =>
    {
        var after = _partOfSpeech.Copy();
        after.Name["en"] = "Substantive";
        return Api.UpdatePartOfSpeech(_partOfSpeech, after, null);
    });

    [Fact]
    public async Task AHomographNumber()
    {
        await Check(ReviewState.Reviewed, async () =>
        {
            await _fixture.SeedEntry();
            (await Api.GetEntry(_entry.Id))!.HomographNumber.Should().Be(1);
        });
        await Check(ReviewState.ChangedSince, () => _fixture.Add(new JsonPatchChange<Entry>(_entry.Id, new()
        {
            Operations = { new("replace", "/HomographNumber", null, 3), new("replace", "/LexemeForm/en", null, "other word") }
        })));
    }

    /// <summary>
    /// The rule finds a word's changes by what they change. A type that puts something into another word must be known to <see cref="ReviewQueries"/>
    /// by name, or the word it came from still counts as reviewed. So decide for each new type, and then list it here
    /// </summary>
    [Fact]
    public void EveryTypeOfChangeIsKnownToTheRule()
    {
        string[] changesAWordOrAPartOfItInPlace =
        [
            "jsonPatch:Entry", "jsonPatch:Sense", "jsonPatch:ExampleSentence", "delete:Entry", "delete:Sense", "delete:ExampleSentence", "delete:ComplexFormComponent",
            "SetOrderChange:Sense", "SetOrderChange:ExampleSentence", "SetOrderChange:ComplexFormComponent",
            nameof(CreateEntryChange), nameof(AddEntryComponentChange),
            nameof(SetPartOfSpeechChange), nameof(AddSemanticDomainChange), nameof(RemoveSemanticDomainChange), nameof(ReplaceSemanticDomainChange),
            nameof(AddTranslationChange), nameof(RemoveTranslationChange), nameof(UpdateTranslationChange), nameof(SetFirstTranslationIdChange),
            nameof(CreateSensePictureChange), nameof(UpdateSensePictureChange), nameof(ReorderSensePictureChange), nameof(RemoveSensePictureChange),
            nameof(AddComplexFormTypeChange), nameof(RemoveComplexFormTypeChange),
            nameof(AddPublicationChange), nameof(RemovePublicationChange), nameof(ReplacePublicationChange),
        ];
        string[] typesThatAreNotPartOfAWord =
        [
            nameof(WritingSystem), nameof(PartOfSpeech), nameof(SemanticDomain), nameof(ComplexFormType), nameof(MorphType), nameof(Publication),
            nameof(CustomView), nameof(Plugin), nameof(CommentThread), nameof(UserComment), nameof(ReviewMark), "RemoteResource`1"
        ];
        LcmCrdtKernel.AllRegisteredChanges()
            .Where(c => !typesThatAreNotPartOfAWord.Contains(EntityType(c.Type).Name))
            .Select(c => c.Discriminator)
            .Should().BeEquivalentTo([.. changesAWordOrAPartOfItInPlace, .. ReviewQueries.MovingChanges, .. ReviewQueries.CreatingChanges]);

        static Type EntityType(Type change) => change.BaseType is { IsGenericType: true } b && b.GetGenericTypeDefinition() == typeof(Change<>)
            ? b.GenericTypeArguments[0]
            : EntityType(change.BaseType ?? throw new InvalidOperationException($"{change} is no change of a known type"));
    }

    /// <summary>Loading a word asks for this each time. A scan of the changes took 0.4 s in a project with 20,000 words</summary>
    [Fact]
    public async Task AskingForOneWord_ReadsNoWholeTable()
    {
        await using var connection = new SqliteConnection(_fixture.DbContext.Database.GetConnectionString());
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = "EXPLAIN QUERY PLAN " + _fixture.GetService<ReviewQueries>().UnseenChangesOfOneWord;
        command.Parameters.AddWithValue("$entryIds", $"[\"{_entry.Id}\"]");
        await using var reader = await command.ExecuteReaderAsync();
        var plan = new List<string>();
        while (await reader.ReadAsync()) plan.Add(reader.GetString(3));
        plan.Should().Contain(p => p.Contains("IX_ChangeEntities_Type")).And.Contain(p => p.Contains("IX_ChangeEntities_EntityId"));
        plan.Where(p => p.StartsWith("SCAN")).Select(p => p.Split(' ')[1]).Should()
            .NotContain(["ChangeEntities", "c", "Snapshots", "Sense", "ExampleSentence", "x", "ComplexFormComponents", "Commits"], string.Join('\n', plan));
    }
}
