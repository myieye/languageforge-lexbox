using FwDataMiniLcmBridge.Api;
using FwDataMiniLcmBridge.Tests.Fixtures;
using MiniLcm.Models;
using MiniLcm.SyncHelpers;
using SIL.LCModel;
using SIL.LCModel.Infrastructure;

namespace FwDataMiniLcmBridge.Tests.MiniLcmTests;

[Collection(ProjectLoaderFixture.Name)]
public class UpdateEntryTests(ProjectLoaderFixture fixture) : UpdateEntryTestsBase
{
    protected override Task<IMiniLcmApi> NewApi()
    {
        return Task.FromResult<IMiniLcmApi>(fixture.NewProjectApi("update-entry-test", "en", "en"));
    }

    protected override bool ApiUsesImplicitOrdering => true;
    protected override bool EditsWhatMoved => false;

    [Fact]
    public async Task UpdateEntry_WithNullLexemeFormOA_CreatesNewLexemeForm()
    {
        // Arrange
        var entry = await Api.CreateEntry(new Entry
        {
            LexemeForm = new MultiString { { "en", "test" } }
        });

        var fwApi = (FwDataMiniLcmApi)BaseApi;
        var lexEntry = fwApi.EntriesRepository.GetObject(entry.Id);
        UndoableUnitOfWorkHelper.DoUsingNewOrCurrentUOW("Set LexemeFormOA to null",
            "Restore LexemeFormOA",
            fwApi.Cache.ServiceLocator.ActionHandler,
            () =>
            {
                lexEntry.LexemeFormOA = null;
            });

        // Act
        var updatedEntry = await Api.UpdateEntry(entry, entry with
        {
            LexemeForm = new MultiString { { "en", "updated test" } }
        });

        // Assert
        updatedEntry.LexemeForm.Should().NotBeNull();
        updatedEntry.LexemeForm["en"].Should().Be("updated test");
    }

    [Fact]
    public async Task UpdateEntry_CanUpdateExampleSentenceTranslations_WhenNoTranslationsExists()
    {
        // Arrange
        var entry = await Api.CreateEntry(new Entry
        {
            LexemeForm = { { "en", "test" } },
            Note = { { "en", new RichString("this is a test note") } },
            CitationForm = { { "en", "test" } },
            LiteralMeaning = { { "en", new RichString("test") } },
            Senses =
            [
                new Sense
                {
                    Gloss = { { "en", "test" } },
                    Definition = { { "en", new RichString("test") } },
                    ExampleSentences =
                    [
                        new()
                        {
                            Sentence = { { "en", new RichString("testing is good") } },
                            Translations = [],
                        }
                    ]
                }
            ]
        });

        var fwApi = (FwDataMiniLcmApi)BaseApi;
        var lexEntry = fwApi.EntriesRepository.GetObject(entry.Id);
        lexEntry.SensesOS[0].ExamplesOS[0].TranslationsOC.Should().BeEmpty();

        var before = entry.Copy();
        var exampleSentence = entry.Senses[0].ExampleSentences[0];
        exampleSentence.Translations =
        [
            new() { Id = Guid.NewGuid(), Text = { { "en", new RichString("updated") } } }
        ];

        // Act
        var updatedEntry = await Api.UpdateEntry(before, entry);
        var updatedExampleSentence = updatedEntry.Senses[0].ExampleSentences[0];

        // Assert
        var translation = updatedExampleSentence.Translations.Should().ContainSingle().Subject;
        translation.Text["en"].Should().BeEquivalentTo(new RichString("updated", "en"));
        updatedEntry.Should().BeEquivalentTo(entry, options => options);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task UpdateEntry_MoveSenseBetweenSubsenses_StaysOutsideOfThem(bool useNext)
    {
        // Arrange
        var entryId = Guid.NewGuid();
        var senseId1 = Guid.NewGuid();
        var senseId2 = Guid.NewGuid();
        var senseId1_1 = Guid.NewGuid();
        var senseId1_2 = Guid.NewGuid();
        await Api.CreateEntry(new Entry
        {
            Id = entryId,
            LexemeForm = new MultiString { { "en", "entry" } },
            Senses =
            [
                new Sense { Id = senseId1, Gloss = new MultiString { { "en", "sense 1" } }},
                new Sense { Id = senseId2, Gloss = new MultiString { { "en", "sense 2" } }},
            ]
        });

        var fwApi = (FwDataMiniLcmApi)BaseApi;
        var lexEntry = fwApi.EntriesRepository.GetObject(entryId);
        var senseFactory = fwApi.Cache.ServiceLocator.GetInstance<ILexSenseFactory>();
        UndoableUnitOfWorkHelper.DoUsingNewOrCurrentUOW("Add subsenses to sense 1",
            "Remove subsenses from sense 1",
            fwApi.Cache.ServiceLocator.ActionHandler,
            () =>
            {
                var sense1 = lexEntry.SensesOS[0];
                sense1.SensesOS.Add(senseFactory.Create(senseId1_1));
                sense1.SensesOS.Add(senseFactory.Create(senseId1_2));
            });

        var entry = await Api.GetEntry(entryId);
        entry.Should().NotBeNull();
        entry.Senses.Select(s => s.Id).Should()
            .BeEquivalentTo([senseId1, senseId1_1, senseId1_2, senseId2],
            options => options.WithStrictOrdering());

        // Act
        var between = useNext
            ? new BetweenPosition(null, senseId1_2)
            : new BetweenPosition(senseId1_1, null);
        await Api.MoveSense(entryId, senseId2, between);

        // Assert: only FieldWorks changes the tree
        var updatedEntry = await Api.GetEntry(entryId);
        updatedEntry.Should().NotBeNull();
        updatedEntry.Senses.Select(s => s.Id).Should()
            .BeEquivalentTo(useNext ? [senseId2, senseId1, senseId1_1, senseId1_2] : new[] { senseId1, senseId1_1, senseId1_2, senseId2 },
            options => options.WithStrictOrdering());

        lexEntry = fwApi.EntriesRepository.GetObject(entryId);
        lexEntry.SensesOS.Select(s => s.Id.Guid).Should()
            .BeEquivalentTo([senseId1, senseId2]);
        lexEntry.SensesOS.Single(s => s.Guid == senseId1).SensesOS.Select(s => s.Id.Guid).Should()
            .BeEquivalentTo([senseId1_1, senseId1_2]);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task UpdateEntry_MoveSenseAfterSubsenses(bool useNext)
    {
        // Arrange
        var entryId = Guid.NewGuid();
        var senseId1 = Guid.NewGuid();
        var senseId2 = Guid.NewGuid();
        var senseId3 = Guid.NewGuid();
        var senseId1_1 = Guid.NewGuid();
        var senseId1_2 = Guid.NewGuid();
        await Api.CreateEntry(new Entry
        {
            Id = entryId,
            LexemeForm = new MultiString { { "en", "entry" } },
            Senses =
            [
                new Sense { Id = senseId1, Gloss = new MultiString { { "en", "sense 1" } }},
                new Sense { Id = senseId2, Gloss = new MultiString { { "en", "sense 2" } }},
                new Sense { Id = senseId3, Gloss = new MultiString { { "en", "sense 3" } }},
            ]
        });

        var fwApi = (FwDataMiniLcmApi)BaseApi;
        var lexEntry = fwApi.EntriesRepository.GetObject(entryId);
        var senseFactory = fwApi.Cache.ServiceLocator.GetInstance<ILexSenseFactory>();
        UndoableUnitOfWorkHelper.DoUsingNewOrCurrentUOW("Add subsenses to sense 1",
            "Remove subsenses from sense 1",
            fwApi.Cache.ServiceLocator.ActionHandler,
            () =>
            {
                var sense1 = lexEntry.SensesOS[0];
                sense1.SensesOS.Add(senseFactory.Create(senseId1_1));
                sense1.SensesOS.Add(senseFactory.Create(senseId1_2));
            });

        var entry = await Api.GetEntry(entryId);
        entry.Should().NotBeNull();
        entry.Senses.Select(s => s.Id).Should()
            .BeEquivalentTo([senseId1, senseId1_1, senseId1_2, senseId2, senseId3],
            options => options.WithStrictOrdering());

        // Act
        var between = useNext
            ? new BetweenPosition(null, senseId2)
            : new BetweenPosition(senseId1_2, null);
        await Api.MoveSense(entryId, senseId3, between);

        // Assert
        var updatedEntry = await Api.GetEntry(entryId);
        updatedEntry.Should().NotBeNull();
        updatedEntry.Senses.Select(s => s.Id).Should()
            .BeEquivalentTo([senseId1, senseId1_1, senseId1_2, senseId3, senseId2],
            options => options.WithStrictOrdering());

        lexEntry = fwApi.EntriesRepository.GetObject(entryId);
        lexEntry.SensesOS.Select(s => s.Id.Guid).Should()
            .BeEquivalentTo([senseId1, senseId3, senseId2],
            options => options.WithStrictOrdering());
        lexEntry.SensesOS[0].SensesOS.Select(s => s.Id.Guid).Should()
            .BeEquivalentTo([senseId1_1, senseId1_2],
            options => options.WithStrictOrdering());
    }

    [Fact]
    public async Task UpdateEntry_KeepsMorphTypeThatDoesNotFitTheLexemeForm()
    {
        // The type is read from an allomorph when the lexeme form has none
        var entry = await Api.CreateEntry(new Entry { LexemeForm = { { "en", "word" } } });
        var fwApi = (FwDataMiniLcmApi)BaseApi;
        var lexEntry = fwApi.EntriesRepository.GetObject(entry.Id);
        UndoableUnitOfWorkHelper.DoUsingNewOrCurrentUOW("Leave only the allomorph's type",
            "Restore type",
            fwApi.Cache.ServiceLocator.ActionHandler,
            () =>
            {
                lexEntry.LexemeFormOA.MorphTypeRA = null;
                var allomorph = fwApi.Cache.ServiceLocator.GetInstance<IMoAffixAllomorphFactory>().Create();
                lexEntry.AlternateFormsOS.Add(allomorph);
                allomorph.MorphTypeRA = fwApi.Cache.ServiceLocator.GetInstance<IMoMorphTypeRepository>()
                    .GetObject(MoMorphTypeTags.kguidMorphSuffix);
            });
        var before = (await Api.GetEntry(entry.Id))!;
        before.MorphType.Should().Be(MorphTypeKind.Suffix);
        var after = before.Copy();
        after.MorphType = MorphTypeKind.Prefix;

        await Api.UpdateEntry(before, after);

        lexEntry.LexemeFormOA.MorphTypeRA.Should().BeNull();
        (await Api.GetEntry(entry.Id))!.MorphType.Should().Be(MorphTypeKind.Suffix);
    }

    [Fact]
    public async Task UpdateEntry_MorphTypeChangeKeepsFormAllomorphsAndGrammaticalInfo()
    {
        var partOfSpeech = await Api.CreatePartOfSpeech(new PartOfSpeech { Id = Guid.NewGuid(), Name = { { "en", "Noun" } } });
        var before = await Api.CreateEntry(new Entry
        {
            LexemeForm = { { "en", "word" } },
            Senses = [new Sense { Gloss = { { "en", "gloss" } }, PartOfSpeech = partOfSpeech, PartOfSpeechId = partOfSpeech.Id }]
        });
        var fwApi = (FwDataMiniLcmApi)BaseApi;
        var lexEntry = fwApi.EntriesRepository.GetObject(before.Id);
        IMoAffixAllomorph allomorph = null!;
        UndoableUnitOfWorkHelper.DoUsingNewOrCurrentUOW("Add an allomorph of the other family",
            "Remove allomorph",
            fwApi.Cache.ServiceLocator.ActionHandler,
            () =>
            {
                allomorph = fwApi.Cache.ServiceLocator.GetInstance<IMoAffixAllomorphFactory>().Create();
                lexEntry.AlternateFormsOS.Add(allomorph);
                allomorph.MorphTypeRA = fwApi.Cache.ServiceLocator.GetInstance<IMoMorphTypeRepository>()
                    .GetObject(MoMorphTypeTags.kguidMorphSuffix);
            });
        var form = lexEntry.LexemeFormOA;
        var msa = lexEntry.SensesOS[0].MorphoSyntaxAnalysisRA;
        var after = before.Copy();
        after.MorphType = MorphTypeKind.Phrase;

        await Api.UpdateEntry(before, after);

        lexEntry.LexemeFormOA.Should().BeSameAs(form);
        lexEntry.LexemeFormOA.MorphTypeRA.Guid.Should().Be(MoMorphTypeTags.kguidMorphPhrase);
        lexEntry.SensesOS[0].MorphoSyntaxAnalysisRA.Should().BeSameAs(msa);
        lexEntry.AlternateFormsOS.Should().ContainSingle();
        allomorph.MorphTypeRA.Guid.Should().Be(MoMorphTypeTags.kguidMorphSuffix);
        lexEntry.EntryRefsOS.Should().BeEmpty("the empty complex form link that FLEx adds to a phrase holds no information");
    }

    [Theory]
    [InlineData(MorphTypeKind.Stem)]
    [InlineData(MorphTypeKind.Enclitic)]
    public async Task UpdateEntry_GivesAnEntryWithoutAMorphTypeOne(MorphTypeKind to)
    {
        var before = await CreateEntryWithMorphType(null);
        var after = before.Copy();
        after.MorphType = to;

        var updated = await Api.UpdateEntry(before, after);

        updated.MorphType.Should().Be(to);
    }

    [Theory]
    [InlineData(MorphTypeKind.Suffix)]
    [InlineData(MorphTypeKind.Circumfix)]
    public async Task UpdateEntry_RejectsTurningAnEntryWithoutAMorphTypeIntoAnAffix(MorphTypeKind to)
    {
        var before = await CreateEntryWithMorphType(null);
        var after = before.Copy();
        after.MorphType = to;

        await FluentActions.Awaiting(() => Api.UpdateEntry(before, after)).Should().ThrowAsync<FluentValidation.ValidationException>();
    }

    [Fact]
    public async Task UpdateEntry_KeepsAMorphTypeThatTheProjectAdded()
    {
        var fwApi = (FwDataMiniLcmApi)BaseApi;
        IMoMorphType ownType = null!;
        UndoableUnitOfWorkHelper.DoUsingNewOrCurrentUOW("Add morph type", "Remove morph type", fwApi.Cache.ServiceLocator.ActionHandler, () =>
        {
            ownType = fwApi.Cache.ServiceLocator.GetInstance<IMoMorphTypeFactory>().Create();
            fwApi.Cache.LangProject.LexDbOA.MorphTypesOA.PossibilitiesOS.Add(ownType);
        });
        var before = await CreateEntryWithMorphType(ownType);
        var after = before.Copy();
        after.MorphType = MorphTypeKind.Stem;

        await Api.UpdateEntry(before, after);

        fwApi.EntriesRepository.GetObject(before.Id).LexemeFormOA.MorphTypeRA.Should().Be(ownType);
    }

    private async Task<Entry> CreateEntryWithMorphType(IMoMorphType? morphType)
    {
        var entry = await Api.CreateEntry(new Entry { LexemeForm = { { "en", "word" } } });
        var fwApi = (FwDataMiniLcmApi)BaseApi;
        UndoableUnitOfWorkHelper.DoUsingNewOrCurrentUOW("Set morph type", "Restore morph type", fwApi.Cache.ServiceLocator.ActionHandler,
            () => fwApi.EntriesRepository.GetObject(entry.Id).LexemeFormOA.MorphTypeRA = morphType);
        entry = (await Api.GetEntry(entry.Id))!;
        entry.MorphType.Should().Be(MorphTypeKind.Unknown);
        return entry;
    }

    [Fact]
    public async Task UpdateEntry_FirstLexemeFormGetsAMorphType()
    {
        var entry = await Api.CreateEntry(new Entry { CitationForm = { { "en", "word" } } });
        var fwApi = (FwDataMiniLcmApi)BaseApi;
        var lexEntry = fwApi.EntriesRepository.GetObject(entry.Id);
        UndoableUnitOfWorkHelper.DoUsingNewOrCurrentUOW("Remove lexeme form", "Restore lexeme form", fwApi.Cache.ServiceLocator.ActionHandler,
            () => lexEntry.LexemeFormOA = null);
        var before = (await Api.GetEntry(entry.Id))!;
        before.MorphType.Should().Be(MorphTypeKind.Unknown);
        var after = before.Copy();
        after.LexemeForm["en"] = "word";

        await Api.UpdateEntry(before, after);

        lexEntry.LexemeFormOA.MorphTypeRA.Guid.Should().Be(MoMorphTypeTags.kguidMorphStem);
    }
}
