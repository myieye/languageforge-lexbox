using MiniLcm.Exceptions;
using MiniLcm.SyncHelpers;

namespace MiniLcm.Tests;

public abstract class ExampleSentenceTestsBase : MiniLcmTestBase
{
    private readonly Guid _entryId = Guid.NewGuid();
    private readonly Guid _senseId = Guid.NewGuid();
    private readonly Guid _exampleSentenceId = Guid.NewGuid();

    public override async Task InitializeAsync()
    {
        await base.InitializeAsync();
        await Api.CreateEntry(new Entry()
        {
            Id = _entryId,
            LexemeForm = { { "en", "new-lexeme-form" } },
            Senses =
            [
                new Sense()
                {
                    Id = _senseId,
                    Gloss = { { "en", "new-sense-gloss" } },
                    ExampleSentences = [ new()
                    {
                        Id = _exampleSentenceId,
                        Sentence = { { "en", new("new-example-sentence") } },
                    }]
                }
            ]
        });
    }

    [Fact]
    public async Task Get_MissingExampleSentence_ReturnsNull()
    {
        var exampleSentence = await Api.GetExampleSentence(_entryId, _senseId, Guid.NewGuid());
        exampleSentence.Should().BeNull();
    }

    [Fact]
    public async Task Get_ExistingExampleSentence_ReturnsExampleSentence()
    {
        var exampleSentence = await Api.GetExampleSentence(_entryId, _senseId, _exampleSentenceId);
        exampleSentence.Should().NotBeNull();
        exampleSentence.SenseId.Should().Be(_senseId);
        exampleSentence.Sentence["en"].Should().BeEquivalentTo(new RichString("new-example-sentence", "en"));
    }

    [Fact]
    public async Task Get_ExampleSentenceFromWrongSense_Throws()
    {
        var otherSenseId = Guid.NewGuid();
        await Api.CreateSense(_entryId, new Sense { Id = otherSenseId, Gloss = { { "en", "other" } } });

        var act = () => Api.GetExampleSentence(_entryId, otherSenseId, _exampleSentenceId);
        await act.Should().ThrowAsync<ParentMismatchException>();
    }

    [Fact]
    public async Task Get_ExampleSentenceFromWrongEntry_Throws()
    {
        var otherEntryId = Guid.NewGuid();
        await Api.CreateEntry(new Entry { Id = otherEntryId, LexemeForm = { { "en", "other" } } });

        var act = () => Api.GetExampleSentence(otherEntryId, _senseId, _exampleSentenceId);
        await act.Should().ThrowAsync<ParentMismatchException>();
    }

    [Fact]
    public async Task CanCreateExampleSentence()
    {
        var expectedExampleSentence = new ExampleSentence()
        {
            Id = Guid.NewGuid(),
            SenseId = _senseId,
            Reference = new RichString("This is a reference", "en"),
            Sentence = { { "en", new RichString("test", "en") } },
            Translations = {
                new Translation()
                {
                    Id = Guid.NewGuid(),
                    Text = { { "en", new RichString("test", "en") } },
                }
            }
        };
        var actualSentence = await Api.CreateExampleSentence(_entryId, _senseId, expectedExampleSentence);
        actualSentence.Should().BeEquivalentTo(expectedExampleSentence,
            options => options.Excluding(s => s.Order));
    }

    [Fact]
    public async Task MoveExampleSentence_ReordersWithinTheSameSense()
    {
        var second = await Api.CreateExampleSentence(_entryId, _senseId, new ExampleSentence
        {
            Id = Guid.NewGuid(),
            Sentence = { { "en", new RichString("second", "en") } }
        });

        await Api.MoveExampleSentence(_entryId, _senseId, second.Id, new BetweenPosition(null, _exampleSentenceId));

        var sense = await Api.GetSense(_entryId, _senseId);
        sense.Should().NotBeNull();
        sense.ExampleSentences.Select(e => e.Id).Should().Equal([second.Id, _exampleSentenceId]);
    }

    [Theory]
    [InlineData(MoveKind.Reorder)]
    [InlineData(MoveKind.Reparent)]
    public async Task MoveExampleSentence_ToItsOwnSenseWithoutNeighbours_KeepsItOnce(MoveKind kind)
    {
        await Api.MoveExampleSentence(_entryId, _senseId, _exampleSentenceId, new BetweenPosition(null, null), kind);

        (await Api.GetSense(_entryId, _senseId))!.ExampleSentences.Should().ContainSingle();
    }

    [Fact]
    public async Task MoveExampleSentence_WrongSense_Throws()
    {
        var otherSenseId = Guid.NewGuid();
        await Api.CreateSense(_entryId, new Sense { Id = otherSenseId, Gloss = { { "en", "other" } } });

        var act = () => Api.MoveExampleSentence(_entryId, otherSenseId, _exampleSentenceId, new BetweenPosition(null, null));
        await act.Should().ThrowAsync<ParentMismatchException>()
            .WithMessage($"*ExampleSentence {_exampleSentenceId}*{otherSenseId}*");

        // a plain move must never re-parent
        var example = await Api.GetExampleSentence(_entryId, _senseId, _exampleSentenceId);
        example.Should().NotBeNull();
    }

    [Fact]
    public async Task MoveExampleSentence_WrongEntry_Throws()
    {
        var otherEntryId = Guid.NewGuid();
        await Api.CreateEntry(new Entry { Id = otherEntryId, LexemeForm = { { "en", "other" } } });

        var act = () => Api.MoveExampleSentence(otherEntryId, _senseId, _exampleSentenceId, new BetweenPosition(null, null));
        await act.Should().ThrowAsync<ParentMismatchException>();
    }

    [Fact]
    public async Task MoveExampleSentence_Reparent_ReparentsToDifferentSense()
    {
        var targetSenseId = Guid.NewGuid();
        await Api.CreateSense(_entryId, new Sense { Id = targetSenseId, Gloss = { { "en", "target" } } });

        await Api.MoveExampleSentence(_entryId, targetSenseId, _exampleSentenceId, new BetweenPosition(null, null), MoveKind.Reparent);

        var moved = await Api.GetExampleSentence(_entryId, targetSenseId, _exampleSentenceId);
        moved.Should().NotBeNull();
        moved.SenseId.Should().Be(targetSenseId);

        var getFromSourceSense = () => Api.GetExampleSentence(_entryId, _senseId, _exampleSentenceId);
        await getFromSourceSense.Should().ThrowAsync<ParentMismatchException>();

        var targetSense = await Api.GetSense(_entryId, targetSenseId);
        targetSense.Should().NotBeNull();
        targetSense.ExampleSentences.Should().ContainSingle(e => e.Id == _exampleSentenceId);

        var sourceSense = await Api.GetSense(_entryId, _senseId);
        sourceSense.Should().NotBeNull();
        sourceSense.ExampleSentences.Should().BeEmpty();
    }

    [Fact]
    public async Task CanCreateEmptyExampleSentence()
    {
        var expectedExampleSentence = new ExampleSentence()
        {
            Id = Guid.NewGuid(),
            SenseId = _senseId
        };
        var actualSentence = await Api.CreateExampleSentence(_entryId, _senseId, expectedExampleSentence);
        actualSentence.Should().BeEquivalentTo(expectedExampleSentence,
            options => options.Excluding(s => s.Order));
    }

    [Fact]
    public async Task AddTranslation_AddsTranslationToExampleSentence()
    {
        // Arrange: create an example sentence without translations
        var example = await Api.CreateExampleSentence(_entryId, _senseId, new ExampleSentence
        {
            SenseId = _senseId,
            Sentence = { { "en", new RichString("example", "en") } }
        });

        var translation = new Translation
        {
            Id = Guid.NewGuid(),
            Text = { { "en", new RichString("translation", "en") } }
        };

        // Act
        await Api.AddTranslation(_entryId, _senseId, example.Id, translation);

        // Assert
        var updatedExample = await Api.GetExampleSentence(_entryId, _senseId, example.Id);
        updatedExample.Should().NotBeNull();
        updatedExample.Translations.Should().ContainSingle();
        var added = updatedExample.Translations[0];
        added.Id.Should().Be(translation.Id);
        added.Text["en"].Should().BeEquivalentTo(new RichString("translation", "en"));
    }

    [Fact]
    public async Task UpdateTranslation_UpdatesExistingTranslation()
    {
        // Arrange: create an example sentence with one translation
        var exampleId = Guid.NewGuid();
        var translationId = Guid.NewGuid();
        var example = await Api.CreateExampleSentence(_entryId, _senseId, new ExampleSentence
        {
            Id = exampleId,
            SenseId = _senseId,
            Sentence = { { "en", new RichString("example", "en") } },
            Translations =
            [
                new Translation { Id = translationId, Text = { { "en", new RichString("old", "en") } } }
            ]
        });
        example.Translations.Should().ContainSingle();

        // Act
        await Api.UpdateTranslation(_entryId, _senseId, exampleId, translationId,
            new UpdateObjectInput<Translation>().Set(t => t.Text["en"], new RichString("updated", "en")));

        // Assert
        var updatedExample = await Api.GetExampleSentence(_entryId, _senseId, exampleId);
        updatedExample.Should().NotBeNull();
        updatedExample.Translations.Should().ContainSingle();
        var updated = updatedExample.Translations[0];
        updated.Id.Should().Be(translationId);
        updated.Text["en"].Should().BeEquivalentTo(new RichString("updated", "en"));
    }

    [Fact]
    public async Task RemoveTranslation_RemovesExistingTranslation()
    {
        // Arrange: create an example sentence with one translation
        var exampleId = Guid.NewGuid();
        var translationId = Guid.NewGuid();
        var example = await Api.CreateExampleSentence(_entryId, _senseId, new ExampleSentence
        {
            Id = exampleId,
            SenseId = _senseId,
            Sentence = { { "en", new RichString("example", "en") } },
            Translations =
            [
                new Translation { Id = translationId, Text = { { "en", new RichString("to remove", "en") } } }
            ]
        });
        example.Translations.Should().ContainSingle();

        // Act
        await Api.RemoveTranslation(_entryId, _senseId, exampleId, translationId);

        // Assert
        var reloaded = await Api.GetExampleSentence(_entryId, _senseId, exampleId);
        reloaded.Should().NotBeNull();
        reloaded.Translations.Should().BeEmpty();
    }

    private static ExampleSentence ExampleWithoutTranslationIds() => new()
    {
        Id = Guid.NewGuid(),
        Translations =
        [
            new Translation { Text = { { "en", new RichString("first", "en") } } },
            new Translation { Text = { { "en", new RichString("second", "en") } } },
        ]
    };

    private async Task AssertTranslationsHaveOwnIds(Guid entryId, int expectedCount)
    {
        var entry = await Api.GetEntry(entryId);
        entry.Should().NotBeNull();
        var ids = entry.Senses.SelectMany(s => s.ExampleSentences).SelectMany(e => e.Translations).Select(t => t.Id).ToArray();
        ids.Should().HaveCount(expectedCount).And.OnlyHaveUniqueItems().And.NotContain(Guid.Empty);
    }

    [Fact]
    public async Task CreateEntry_GivesTranslationsIds()
    {
        var entry = await Api.CreateEntry(new Entry
        {
            LexemeForm = { { "en", "entry" } },
            Senses = [new Sense { ExampleSentences = [ExampleWithoutTranslationIds(), ExampleWithoutTranslationIds()] }]
        });
        await AssertTranslationsHaveOwnIds(entry.Id, 4);
    }

    [Fact]
    public async Task CreateSense_GivesTranslationsIds()
    {
        await Api.CreateSense(_entryId, new Sense { Id = Guid.NewGuid(), ExampleSentences = [ExampleWithoutTranslationIds()] });
        await AssertTranslationsHaveOwnIds(_entryId, 2);
    }

    [Fact]
    public async Task CreateExampleSentence_GivesTranslationsIds()
    {
        await Api.CreateExampleSentence(_entryId, _senseId, ExampleWithoutTranslationIds());
        await AssertTranslationsHaveOwnIds(_entryId, 2);
    }

    [Fact]
    public async Task UpdateEntry_AddingAnExample_GivesTranslationsIds()
    {
        var before = await Api.GetEntry(_entryId);
        var after = before!.Copy();
        after.Senses[0].ExampleSentences.Add(ExampleWithoutTranslationIds());
        await Api.UpdateEntry(before, after);
        await AssertTranslationsHaveOwnIds(_entryId, 2);
    }

    [Fact]
    public async Task UpdateEntry_AddingTranslationsToAnExample_GivesThemIds()
    {
        var before = await Api.GetEntry(_entryId);
        var after = before!.Copy();
        after.Senses[0].ExampleSentences[0].Translations = ExampleWithoutTranslationIds().Translations;
        await Api.UpdateEntry(before, after);
        await AssertTranslationsHaveOwnIds(_entryId, 2);
    }

    /// <summary>
    /// Sync recreates a deleted example sentence through SubmitCreateExampleSentence when Chorus brings it back in a merge.
    /// </summary>
    [Fact]
    public async Task RecreateDeletedExampleSentence()
    {
        var initial = await Api.GetExampleSentence(_entryId, _senseId, _exampleSentenceId);
        initial.Should().NotBeNull();

        await Api.DeleteExampleSentence(_entryId, _senseId, _exampleSentenceId);
        var deleted = await Api.GetExampleSentence(_entryId, _senseId, _exampleSentenceId);
        deleted.Should().BeNull();

        await Api.SubmitCreateExampleSentence(_entryId, _senseId, initial);
        var recreated = await Api.GetExampleSentence(_entryId, _senseId, _exampleSentenceId);
        recreated.Should().NotBeNull();
        recreated.Should().BeEquivalentTo(initial);
    }

    [Fact]
    public async Task CreateExampleSentence_RejectsIdInUse()
    {
        var initial = await Api.GetExampleSentence(_entryId, _senseId, _exampleSentenceId);

        var act = () => Api.CreateExampleSentence(_entryId, _senseId,
            new ExampleSentence { Id = _exampleSentenceId, Sentence = { { "en", new RichString("new", "en") } } });

        await act.Should().ThrowAsync<DuplicateObjectException>();
        (await Api.GetExampleSentence(_entryId, _senseId, _exampleSentenceId)).Should().BeEquivalentTo(initial);
    }
}
