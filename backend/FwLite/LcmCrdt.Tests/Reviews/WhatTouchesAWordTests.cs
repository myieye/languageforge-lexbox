using LcmCrdt.Changes;
using LcmCrdt.Data;
using LcmCrdt.Changes.Entries;
using LcmCrdt.Changes.ExampleSentences;
using LcmCrdt.Changes.Merging;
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
    public async Task ASubsense()
    {
        var subsense = await Api.CreateSense(_entry.Id, new() { Id = Guid.NewGuid(), Gloss = { ["en"] = "subsense" } });
        await _fixture.Mark(_entry.Id);
        await Check(ReviewState.ChangedSince, () => _fixture.Add(new SetSenseParentChange(subsense.Id, _entry.Senses[0].Id)));
        await Check(ReviewState.ChangedSince, () => Api.UpdateSense(_entry.Id, subsense.Id, new UpdateObjectInput<Sense>().Set(s => s.Gloss["en"], "later")));
        await Check(ReviewState.ChangedSince, () => Api.DeleteSense(_entry.Id, _entry.Senses[0].Id));
    }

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

    private Task Merge() => _fixture.Add(new MergeChange<Entry>(_other.Id, _entry.Id));

    [Fact]
    public Task AnotherWordMergedIntoIt() => Check(ReviewState.ChangedSince, Merge);

    [Fact]
    public async Task ASenseOfAnotherWordMergedIntoItsSense() =>
        await Check(ReviewState.ChangedSince, () => _fixture.Add(new MergeChange<Sense>(_other.Senses[0].Id, _entry.Senses[0].Id)));

    [Fact]
    public async Task AMergeUndone_ChangesBothWords()
    {
        await Merge();
        await _fixture.Mark(_entry.Id);
        await Check(ReviewState.ChangedSince, () => _fixture.Add(new UndoMergeChange<Entry>(_other.Id, _entry.Id)));
        (await _fixture.Review(_other.Id)).State.Should().Be(ReviewState.ChangedSince);
        await _fixture.Mark(_other.Id);
        // two words again
        await Check(ReviewState.Reviewed, () => _fixture.Add(_other.Gloss("later")));
        (await _fixture.Review(_other.Id)).State.Should().Be(ReviewState.ChangedSince);
    }

    [Fact]
    public async Task WhatIsAddedLaterToAWordThatWasMergedIntoIt()
    {
        var publication = await Api.CreatePublication(new() { Id = Guid.NewGuid(), Name = { ["en"] = "School" } });
        await Merge();
        await _fixture.Mark(_entry.Id);
        await Check(ReviewState.ChangedSince, () => _fixture.Add(new AddPublicationChange(_other.Id, publication)));
        (await Api.GetEntry(_entry.Id))!.PublishIn.Should().Contain(p => p.Id == publication.Id);
    }

    [Fact]
    public async Task WhatIsAddedLaterToAWordThatCameInByTwoMerges()
    {
        var publication = await Api.CreatePublication(new() { Id = Guid.NewGuid(), Name = { ["en"] = "School" } });
        var third = await _fixture.SeedEntry("third");
        await _fixture.Add(new MergeChange<Entry>(third.Id, _other.Id));
        await _fixture.Add(new MergeChange<Entry>(_other.Id, _entry.Id, included: [third.Id]));
        await _fixture.Mark(_entry.Id);
        await Check(ReviewState.ChangedSince, () => _fixture.Add(new AddPublicationChange(third.Id, publication)));
        (await Api.GetEntry(_entry.Id))!.PublishIn.Should().Contain(p => p.Id == publication.Id);
    }

    [Fact]
    public async Task AMergeOfSensesUndone_ChangesTheWordThatLosesOne()
    {
        var (sense, into) = (_other.Senses[0].Id, _entry.Senses[0].Id);
        await _fixture.Add(new MergeChange<Sense>(sense, into));
        await _fixture.Mark(_entry.Id);
        await Check(ReviewState.ChangedSince, () => _fixture.Add(new UndoMergeChange<Sense>(sense, into)));
    }

    /// <summary>Such a word is deleted with a change of its own type</summary>
    [Theory, InlineData(true), InlineData(false)]
    public async Task ALinkedWordIsDeleted_WithWhatWasMergedIntoIt(bool variant)
    {
        await _fixture.Add(new MergeChange<Entry>((await _fixture.SeedEntry("third")).Id, _other.Id));
        if (variant) await Api.CreateVariant(Variant.FromEntries(_entry, _other));
        else await Api.CreateComplexFormComponent(ComplexFormComponent.FromEntries(_entry, _other));
        await _fixture.Mark(_entry.Id);
        await Check(ReviewState.ChangedSince, () => Api.DeleteEntry(_other.Id));
    }

    [Fact]
    public async Task WhatIsAddedLaterToASenseThatWasCombinedWithItsSense()
    {
        await _fixture.Add(new MergeChange<Entry>(_other.Id, _entry.Id, [new CombinedSense(_other.Senses[0].Id, _entry.Senses[0].Id)]));
        await _fixture.Mark(_entry.Id);
        var domain = await Api.CreateSemanticDomain(new() { Id = Guid.NewGuid(), Code = "1", Name = { ["en"] = "Sky" } });
        await Check(ReviewState.ChangedSince, () => _fixture.Add(new AddSemanticDomainChange(domain, _other.Senses[0].Id)));
        (await Api.GetEntry(_entry.Id))!.Senses.Single().SemanticDomains.Should().ContainSingle();
    }

    [Fact]
    public async Task ALinkToItsMainWord_ChangesOnlyTheVariant()
    {
        await Check(ReviewState.ChangedSince, () => Api.CreateVariant(Variant.FromEntries(_entry, _other)));
        (await _fixture.Review(_other.Id)).State.Should().Be(ReviewState.Reviewed);
        await Check(ReviewState.ChangedSince, () => Api.DeleteEntry(_other.Id));
        (await Api.GetEntry(_entry.Id))!.VariantOf.Should().BeEmpty();
    }

    [Theory]
    [InlineData(true, true, true)]
    [InlineData(true, true, false)]
    [InlineData(true, false, true)]
    [InlineData(false, true, true)]
    [InlineData(false, true, false)]
    [InlineData(false, false, true)]
    public async Task ALinkThatGoesToAnotherWord(bool variant, bool toItsSense, bool merge)
    {
        var third = await _fixture.SeedEntry("third");
        var sense = _other.Senses[0].Id;
        if (variant) await Api.CreateVariant(Variant.FromEntries(_entry, _other, toItsSense ? sense : null));
        else await Api.CreateComplexFormComponent(ComplexFormComponent.FromEntries(_entry, _other, toItsSense ? sense : null));
        await _fixture.Mark(_entry.Id);
        async Task<Guid> Target() => await Api.GetEntry(_entry.Id) is var entry && variant ? entry!.VariantOf.Single().MainEntryId : entry!.Components.Single().ComponentEntryId;

        await Check(ReviewState.ChangedSince, () => merge ? _fixture.Add(new MergeChange<Entry>(_other.Id, third.Id)) : Api.MoveSense(third.Id, sense, new(null, null), MoveKind.Reparent));
        (await Target()).Should().Be(third.Id);
        await Check(ReviewState.ChangedSince, () => merge ? _fixture.Add(new UndoMergeChange<Entry>(_other.Id, third.Id)) : Api.MoveSense(_other.Id, sense, new(null, null), MoveKind.Reparent));
        (await Target()).Should().Be(_other.Id);

        var fourth = await _fixture.SeedEntry("fourth");
        await Check(ReviewState.Reviewed, () => _fixture.Add(_other.Gloss("later"), new MergeChange<Entry>(fourth.Id, _other.Id)));
    }

    /// <summary>The link names a sense, so it follows that sense first and then the word that has it</summary>
    [Theory, InlineData(true), InlineData(false)]
    public async Task ALinkThatGoesOnToAThirdWord(bool variant)
    {
        var (third, fourth) = (await _fixture.SeedEntry("third"), await _fixture.SeedEntry("fourth"));
        var sense = _other.Senses[0].Id;
        if (variant) await Api.CreateVariant(Variant.FromEntries(_entry, _other, sense));
        else await Api.CreateComplexFormComponent(ComplexFormComponent.FromEntries(_entry, _other, sense));
        await _fixture.Add(new MergeChange<Sense>(sense, third.Senses[0].Id));
        await _fixture.Mark(_entry.Id);

        await Check(ReviewState.ChangedSince, () => _fixture.Add(new MergeChange<Entry>(third.Id, fourth.Id)));
        var entry = (await Api.GetEntry(_entry.Id))!;
        (variant ? entry.VariantOf.Single().MainEntryId : entry.Components.Single().ComponentEntryId).Should().Be(fourth.Id);
    }

    [Theory, InlineData("entry"), InlineData("sense"), InlineData("example")]
    public async Task ACustomText(string on)
    {
        var @class = on switch { "entry" => CustomFieldClass.Entry, "sense" => CustomFieldClass.Sense, _ => CustomFieldClass.ExampleSentence };
        var field = CustomFieldDefinition.MakeId(@class, CustomFieldType.SingleText, "text");
        await Check(ReviewState.Reviewed, () => _fixture.Add(new CreateCustomFieldDefinitionChange(field, @class, CustomFieldType.SingleText, "text", "text", null, -1, null, null, true)));
        Task Set(string? text)
        {
            CustomFieldText[] texts = [new(field, "en", text is null ? null : new RichString(text, "en"))];
            return on switch
            {
                "entry" => Api.SetCustomFieldTexts<Entry>(_entry.Id, _entry.Id, texts),
                "sense" => Api.SetCustomFieldTexts<Sense>(_entry.Id, _entry.Senses[0].Id, texts),
                _ => Api.SetCustomFieldTexts<ExampleSentence>(_entry.Id, ExampleId, texts)
            };
        }
        await Check(ReviewState.ChangedSince, () => Set("one"));
        await Check(ReviewState.ChangedSince, () => Set("two"));
        await Check(ReviewState.ChangedSince, () => Set(null));
        await Check(ReviewState.Reviewed, () => _fixture.Add(new EditCustomFieldDefinitionChange(field, "another label", null, -1, null, null, true)));
        (await _fixture.Review(_other.Id)).State.Should().Be(ReviewState.Reviewed);
    }

    [Fact]
    public async Task TheListByGloss_AlsoLeavesOutReviewedWords()
    {
        async Task<Guid[]> Rows() => await Api.GetGlossRows(null, new() { WritingSystem = "en", HeadwordWritingSystem = "en", NeedsReview = true }).Select(r => r.Entry.Id).ToArrayAsync();
        (await Rows()).Should().BeEmpty();
        await _fixture.Add(_entry.Gloss("later"));
        (await Rows()).Should().Equal(_entry.Id);
        (await Api.CountGlossRows(null, new() { WritingSystem = "en", HeadwordWritingSystem = "en", NeedsReview = true })).Count.Should().Be(1);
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
            SetSenseParentChange.TypeName, "SetOrderChange:Sense", "SetOrderChange:ExampleSentence", "SetOrderChange:ComplexFormComponent",
            nameof(CreateEntryChange), nameof(AddEntryComponentChange),
            nameof(SetPartOfSpeechChange), nameof(AddSemanticDomainChange), nameof(RemoveSemanticDomainChange), nameof(ReplaceSemanticDomainChange),
            nameof(AddTranslationChange), nameof(RemoveTranslationChange), nameof(UpdateTranslationChange), nameof(SetFirstTranslationIdChange),
            nameof(CreateSensePictureChange), nameof(UpdateSensePictureChange), nameof(ReorderSensePictureChange), nameof(RemoveSensePictureChange),
            nameof(AddComplexFormTypeChange), nameof(RemoveComplexFormTypeChange),
            nameof(AddVariantChange), "jsonPatch:Variant", "delete:Variant", nameof(AddVariantTypeChange), nameof(RemoveVariantTypeChange),
            SetCustomFieldTextChange<Entry>.TypeName, SetCustomFieldTextChange<Sense>.TypeName, SetCustomFieldTextChange<ExampleSentence>.TypeName,
            DeleteWithMergedChange<Entry>.TypeName, DeleteWithMergedChange<Sense>.TypeName,
            nameof(AddPublicationChange), nameof(RemovePublicationChange), nameof(ReplacePublicationChange),
        ];
        string[] typesThatAreNotPartOfAWord =
        [
            nameof(WritingSystem), nameof(PartOfSpeech), nameof(SemanticDomain), nameof(ComplexFormType), nameof(MorphType), nameof(Publication),
            nameof(CustomView), nameof(ViewAssignment), nameof(Plugin), nameof(CommentThread), nameof(UserComment), nameof(ReviewMark), "RemoteResource`1",
            nameof(VariantType), nameof(CustomFieldDefinition), nameof(ReversalEntry)
        ];
        LcmCrdtKernel.AllRegisteredChanges()
            .Where(c => !typesThatAreNotPartOfAWord.Contains(EntityType(c.Type).Name))
            .Select(c => c.Discriminator)
            .Should().BeEquivalentTo([.. changesAWordOrAPartOfItInPlace, .. ReviewQueries.MovingChanges, .. ReviewQueries.MergeChanges, .. ReviewQueries.CreatingChanges]);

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
