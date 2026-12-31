using FluentAssertions.Equivalency;
using FwDataMiniLcmBridge.LcmUtils;
using FwDataMiniLcmBridge.Media;
using FwLiteProjectSync.Tests.Fixtures;
using LcmCrdt;
using LcmCrdt.Changes;
using LcmCrdt.Harmony;
using LcmCrdt.Tests;
using LexCore.Sync;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using MiniLcm;
using MiniLcm.Media;
using MiniLcm.Models;
using MiniLcm.SyncHelpers;
using SIL.Harmony;
using SIL.LCModel;
using SIL.LCModel.Infrastructure;

namespace FwLiteProjectSync.Tests;

public class SyncTests : IClassFixture<SyncFixture>, IAsyncLifetime
{
    private readonly SyncFixture _fixture;
    private readonly CrdtFwdataProjectSyncService _syncService;

    private readonly Guid _complexEntryId = Guid.NewGuid();
    private readonly Entry _testEntry = new()
    {
        Id = Guid.NewGuid(),
        LexemeForm = { { "en", "Apple" } },
        Note = { { "en", new RichString("this is a test note") } },
        Senses =
        [
            new Sense
            {
                Gloss = { { "en", "Apple" } },
                Definition = { { "en", new RichString("a round fruit with a hard, crisp skin") } },
                ExampleSentences =
                [
                    new ExampleSentence { Sentence = { { "en", new RichString("I went to the store to buy an apple.") } } }
                ]
            }
        ]
    };

    public async Task InitializeAsync()
    {
        _fixture.DeleteSyncSnapshot();
        await _fixture.FwDataApi.CreateEntry(_testEntry);
        await _fixture.FwDataApi.CreateEntry(new Entry()
        {
            Id = _complexEntryId,
            LexemeForm = { { "en", "Pineapple" } },
            Components =
            [
                new ComplexFormComponent()
                {
                    Id = Guid.NewGuid(),
                    ComplexFormEntryId = _complexEntryId,
                    ComplexFormHeadword = "Pineapple",
                    ComponentEntryId = _testEntry.Id,
                    ComponentHeadword = "Apple"
                }
            ]
        });
    }

    public async Task DisposeAsync()
    {
        await foreach (var entry in _fixture.FwDataApi.GetAllEntries())
        {
            await _fixture.FwDataApi.DeleteEntry(entry.Id);
        }
        // GetAllEntries needs a vernacular WS, which the shared CRDT only gets once a test syncs into it
        if ((await _fixture.CrdtApi.GetWritingSystems()).Vernacular.Length > 0)
        {
            foreach (var entry in await _fixture.CrdtApi.GetAllEntries().ToArrayAsync())
            {
                await _fixture.CrdtApi.DeleteEntry(entry.Id);
            }
        }
        await foreach (var pos in _fixture.FwDataApi.GetPartsOfSpeech())
        {
            await _fixture.FwDataApi.DeletePartOfSpeech(pos.Id);
        }
        foreach (var pos in await _fixture.CrdtApi.GetPartsOfSpeech().ToArrayAsync())
        {
            await _fixture.CrdtApi.DeletePartOfSpeech(pos.Id);
        }
        _fixture.DeleteSyncSnapshot();
    }

    public SyncTests(SyncFixture fixture)
    {
        _fixture = fixture;
        _syncService = _fixture.SyncService;
    }

    internal static EquivalencyOptions<Entry> SyncExclusions(EquivalencyOptions<Entry> options)
    {
        options = options
            .For(e => e.Senses).Exclude(s => s.Order)
            .For(e => e.Senses).For(s => s.ExampleSentences).Exclude(s => s.Order)
            .For(e => e.Senses).For(s => s.Pictures).Exclude(s => s.Order)
            .For(e => e.Components).Exclude(c => c.Id)
            .For(e => e.Components).Exclude(c => c.Order)
            .For(e => e.ComplexForms).Exclude(c => c.Id)
            .For(e => e.ComplexForms).Exclude(c => c.Order)
            .For(e => e.VariantOf).Exclude(v => v.Id)
            .For(e => e.Variants).Exclude(v => v.Id);
        return options;
    }

    internal static void AssertSnapshotsAreEquivalent(ProjectSnapshot expected, ProjectSnapshot actual)
    {
        var excludeOrderTypes = new[] { typeof(Sense), typeof(ExampleSentence), typeof(Picture), typeof(ComplexFormComponent), typeof(WritingSystem), typeof(ReversalEntry) };
        var excludeIds = new[] { typeof(ComplexFormComponent), typeof(Variant), typeof(WritingSystem) };
        actual.Should().BeEquivalentTo(expected,
            options =>
                options
                    .WithStrictOrdering()
                    .WithoutStrictOrderingFor(x => x.PartsOfSpeech)
                    .WithoutStrictOrderingFor(x => x.Publications)
                    .WithoutStrictOrderingFor(x => x.SemanticDomains)
                    .WithoutStrictOrderingFor(x => x.ComplexFormTypes)
                    .WithoutStrictOrderingFor(x => x.MorphTypes)
                    .WithoutStrictOrderingFor(x => x.VariantTypes)
                    .WithoutStrictOrderingFor(info => info.ParentType == typeof(Variant) && info.Path.EndsWith($".{nameof(Variant.Types)}"))
                    .WithoutStrictOrderingFor(x => x.ReversalEntries)
                    .WithoutStrictOrderingFor(x => x.CustomFieldDefinitions)
                    //when excluding properties consider https://github.com/sillsdev/languageforge-lexbox/issues/1912
                    .Using<double>(Exclude)
                    .When(info => info.RuntimeType == typeof(double) && info.Path.EndsWith(".Order") && excludeOrderTypes.Contains(info.ParentType))
                    .Using<Guid>(Exclude)
                    .When(info => info.RuntimeType == typeof(Guid) && info.Path.EndsWith(".Id") && excludeIds.Contains(info.ParentType))
                    .Using<Guid?>(Exclude)
                    .When(info => info.RuntimeType == typeof(Guid?) && info.Path.EndsWith(".MaybeId") && excludeIds.Contains(info.ParentType))

                    //exclude exemplars since they're not updated properly and we don't really support them for now.
                    .Using<string[]>(Exclude)
                    .When(info => info.RuntimeType == typeof(string[]) && info.Path.EndsWith($".{nameof(WritingSystem.Exemplars)}") && info.ParentType == typeof(WritingSystem))
        );

        void Exclude<T>(IAssertionContext<T> context)
        {
            //don't compare
        }
    }

    [Fact]
    [Trait("Category", "Integration")]
    public async Task FirstSyncJustDoesAnImport()
    {
        var crdtApi = _fixture.CrdtApi;
        var fwdataApi = _fixture.FwDataApi;
        var result = await _syncService.Import(crdtApi, fwdataApi);
        await _fixture.RegenerateAndGetSnapshot();

        AssertSnapshotsAreEquivalent(await fwdataApi.TakeProjectSnapshot(), await crdtApi.TakeProjectSnapshot());
        result.Should().Be(new SyncResult(fwdataApi.EntryCount, 0));
    }

    [Fact]
    [Trait("Category", "Integration")]
    public async Task SecondSyncDoesNothing()
    {
        var crdtApi = _fixture.CrdtApi;
        var fwdataApi = _fixture.FwDataApi;
        await _syncService.Import(crdtApi, fwdataApi);
        var projectSnapshot = await _fixture.RegenerateAndGetSnapshot();
        var secondSync = await _syncService.Sync(crdtApi, fwdataApi, projectSnapshot);
        secondSync.CrdtChanges.Should().Be(0);
        secondSync.FwdataChanges.Should().Be(0);
    }

    [Fact]
    [Trait("Category", "Integration")]
    public async Task ListsInAnotherOrderAreNotAnEdit()
    {
        await using var fixture = SyncFixture.Create();
        await fixture.InitializeAsync();
        var crdtApi = fixture.CrdtApi;
        var fwdataApi = fixture.FwDataApi;
        foreach (var code in (string[])["1", "2"])
        {
            await fwdataApi.CreatePartOfSpeech(new PartOfSpeech { Id = Guid.NewGuid(), Name = { { "en", code } } });
            await fwdataApi.CreatePublication(new Publication { Id = Guid.NewGuid(), Name = { { "en", code } } });
            await fwdataApi.CreateSemanticDomain(new SemanticDomain { Id = Guid.NewGuid(), Code = code, Name = { { "en", code } } });
        }
        await fixture.SyncService.Import(crdtApi, fwdataApi);
        var projectSnapshot = await fixture.RegenerateAndGetSnapshot();
        projectSnapshot.SemanticDomains.Should().HaveCountGreaterThan(1);
        projectSnapshot.ComplexFormTypes.Should().HaveCountGreaterThan(1);
        // Snapshots saved by older versions have the lists in whatever order the rows had
        var reordered = projectSnapshot with
        {
            PartsOfSpeech = [.. projectSnapshot.PartsOfSpeech.Reverse()],
            Publications = [.. projectSnapshot.Publications.Reverse()],
            SemanticDomains = [.. projectSnapshot.SemanticDomains.Reverse()],
            ComplexFormTypes = [.. projectSnapshot.ComplexFormTypes.Reverse()],
        };

        var sync = await fixture.SyncService.Sync(crdtApi, fwdataApi, reordered);

        sync.CrdtChanges.Should().Be(0);
        sync.FwdataChanges.Should().Be(0);
    }

    [Fact]
    [Trait("Category", "Integration")]
    public async Task CommentsStayInFwLite_AndOutliveTheSenseThatFieldWorksDeletes()
    {
        await _syncService.Import(_fixture.CrdtApi, _fixture.FwDataApi);
        var snapshot = await _fixture.RegenerateAndGetSnapshot();
        await _fixture.Services.GetRequiredService<CurrentProjectService>().UpdateLastUser("author", "author");
        var sense = (await _fixture.CrdtApi.GetEntry(_testEntry.Id))!.Senses.Single();
        var comments = new[] { (SubjectType.Sense, sense.Id), (SubjectType.ExampleSentence, sense.ExampleSentences.Single().Id) };
        foreach (var (type, id) in comments)
            await _fixture.CrdtApi.CreateCommentThread(new CommentThread { SubjectType = type, SubjectId = id }, new UserComment { Text = "why?" });

        var onlyComments = await _syncService.Sync(_fixture.CrdtApi, _fixture.FwDataApi, snapshot);
        onlyComments.CrdtChanges.Should().Be(0);
        onlyComments.FwdataChanges.Should().Be(0);

        await _fixture.FwDataApi.DeleteSense(_testEntry.Id, sense.Id);
        await _syncService.Sync(_fixture.CrdtApi, _fixture.FwDataApi, await _fixture.RegenerateAndGetSnapshot());

        (await _fixture.CrdtApi.GetEntry(_testEntry.Id))!.Senses.Should().BeEmpty();
        var left = await _fixture.CrdtApi.GetEntryComments(_testEntry.Id);
        left.Threads.Select(t => (t.SubjectType, t.SubjectId)).Should().BeEquivalentTo(comments);
        left.DeletedSenses.Should().ContainSingle();
        left.DeletedExamples.Should().ContainSingle();
    }

    [Fact]
    [Trait("Category", "Integration")]
    public async Task SyncFailsWithMismatchedProjectIds()
    {
        var fixture = SyncFixture.Create();
        await fixture.InitializeAsync();
        var crdtApi = fixture.CrdtApi;
        var fwdataApi = fixture.FwDataApi;
        await fixture.SyncService.Import(crdtApi, fwdataApi);
        var projectSnapshot = await fixture.RegenerateAndGetSnapshot();

        var newFwProjectId = Guid.NewGuid();
        await using var dbContext = await fixture.Services.GetRequiredService<IDbContextFactory<LcmCrdtDbContext>>().CreateDbContextAsync();
        await dbContext.ProjectData.ExecuteUpdateAsync(updates => updates.SetProperty(p => p.FwProjectId, newFwProjectId));
        await fixture.Services.GetRequiredService<CurrentProjectService>().RefreshProjectData();

        Func<Task> syncTask = async () => await fixture.SyncService.Sync(crdtApi, fwdataApi, projectSnapshot);
        await syncTask.Should().ThrowAsync<InvalidOperationException>();
        fixture.DeleteSyncSnapshot();
        await fixture.DisposeAsync();
    }

    [Fact]
    [Trait("Category", "Integration")]
    public async Task CreatingAnEntryInEachProjectSyncsAcrossBoth()
    {
        var crdtApi = _fixture.CrdtApi;
        var fwdataApi = _fixture.FwDataApi;
        await _syncService.Import(crdtApi, fwdataApi);
        var projectSnapshot = await _fixture.RegenerateAndGetSnapshot();

        await fwdataApi.CreateEntry(new Entry()
        {
            LexemeForm = { { "en", "Pear" } },
            Senses =
            [
                new Sense() { Gloss = { { "en", "Pear" } }, }
            ]
        });
        await crdtApi.CreateEntry(new Entry()
        {
            LexemeForm = { { "en", "Banana" } },
            Senses =
            [
                new Sense() { Gloss = { { "en", "Banana" } }, }
            ]
        });
        await _syncService.Sync(crdtApi, fwdataApi, projectSnapshot);

        AssertSnapshotsAreEquivalent(await fwdataApi.TakeProjectSnapshot(), await crdtApi.TakeProjectSnapshot());
    }

    [Fact]
    [Trait("Category", "Integration")]
    public async Task OnlySensesNewInCrdtGetEmptyGrammaticalInfo()
    {
        var crdtApi = _fixture.CrdtApi;
        var fwdataApi = _fixture.FwDataApi;
        ILexSense LexSense(Guid id) => fwdataApi.Cache.ServiceLocator.GetInstance<ILexSenseRepository>().GetObject(id);
        var oldSense = _testEntry.Senses[0];
        UndoableUnitOfWorkHelper.DoUsingNewOrCurrentUOW("test", "undo test", fwdataApi.Cache.ActionHandlerAccessor,
            () => LexSense(oldSense.Id).MorphoSyntaxAnalysisRA = null);
        await _syncService.Import(crdtApi, fwdataApi);
        var projectSnapshot = await _fixture.RegenerateAndGetSnapshot();

        await crdtApi.UpdateSense(_testEntry.Id, oldSense.Id, new UpdateObjectInput<Sense>().Set(s => s.Gloss["en"], "changed"));
        var added = await crdtApi.CreateSense(_testEntry.Id, new Sense { Gloss = { { "en", "added" } } });
        var suffix = await crdtApi.CreateEntry(new Entry
        {
            LexemeForm = { { "en", "ish" } },
            MorphType = MorphTypeKind.Suffix,
            Senses = [new Sense { Gloss = { { "en", "a bit" } } }, new Sense { Gloss = { { "en", "moved" } } }]
        });
        await _syncService.Sync(crdtApi, fwdataApi, projectSnapshot);

        LexSense(oldSense.Id).MorphoSyntaxAnalysisRA.Should().BeNull();
        LexSense(added.Id).MorphoSyntaxAnalysisRA.Should().BeAssignableTo<IMoStemMsa>().Which.PartOfSpeechRA.Should().BeNull();
        LexSense(suffix.Senses[0].Id).MorphoSyntaxAnalysisRA.Should().BeAssignableTo<IMoUnclassifiedAffixMsa>().Which.PartOfSpeechRA.Should().BeNull();

        projectSnapshot = await _fixture.RegenerateAndGetSnapshot();
        var secondSync = await _syncService.Sync(crdtApi, fwdataApi, projectSnapshot);
        secondSync.CrdtChanges.Should().Be(0);
        secondSync.FwdataChanges.Should().Be(0);

        await crdtApi.MoveSense(_testEntry.Id, suffix.Senses[1].Id, new BetweenPosition(added.Id, null), MoveKind.Reparent);
        await crdtApi.DeleteEntry(suffix.Id);
        await _syncService.Sync(crdtApi, fwdataApi, projectSnapshot);
        LexSense(suffix.Senses[1].Id).MorphoSyntaxAnalysisRA.Owner.Guid.Should().Be(_testEntry.Id);
    }

    [Fact]
    [Trait("Category", "Integration")]
    public async Task SenseWithPartOfSpeechSyncsNextToADerivationStep()
    {
        var crdtApi = _fixture.CrdtApi;
        var fwdataApi = _fixture.FwDataApi;
        var noun = await fwdataApi.CreatePartOfSpeech(new PartOfSpeech { Id = Guid.NewGuid(), Name = { { "en", "Noun" } } });
        var lexEntry = fwdataApi.EntriesRepository.GetObject(_testEntry.Id);
        // LIFT imports create these
        UndoableUnitOfWorkHelper.DoUsingNewOrCurrentUOW("test", "undo test", fwdataApi.Cache.ActionHandlerAccessor, () =>
        {
            var step = fwdataApi.Cache.ServiceLocator.GetInstance<IMoDerivStepMsaFactory>().Create();
            lexEntry.MorphoSyntaxAnalysesOC.Add(step);
            lexEntry.SensesOS[0].MorphoSyntaxAnalysisRA = step;
        });
        await _syncService.Import(crdtApi, fwdataApi);
        var projectSnapshot = await _fixture.RegenerateAndGetSnapshot();
        var added = await crdtApi.CreateSense(_testEntry.Id, new Sense { Gloss = { { "en", "added" } }, PartOfSpeechId = noun.Id });

        await _syncService.Sync(crdtApi, fwdataApi, projectSnapshot);
        var secondSync = await _syncService.Sync(crdtApi, fwdataApi, await _fixture.RegenerateAndGetSnapshot());

        (await fwdataApi.GetSense(_testEntry.Id, added.Id))!.PartOfSpeechId.Should().Be(noun.Id);
        lexEntry.SensesOS[0].MorphoSyntaxAnalysisRA.Should().BeAssignableTo<IMoDerivStepMsa>();
        secondSync.CrdtChanges.Should().Be(0);
        secondSync.FwdataChanges.Should().Be(0);
    }

    [Fact]
    [Trait("Category", "Integration")]
    public async Task MovingASenseAndAnExampleSentenceInEachProjectSyncsAcrossBoth()
    {
        var crdtApi = _fixture.CrdtApi;
        var fwdataApi = _fixture.FwDataApi;
        var targetSense = await fwdataApi.CreateSense(_testEntry.Id, new Sense { Gloss = { { "en", "Fruit" } } });
        var targetEntry = await fwdataApi.CreateEntry(new Entry { LexemeForm = { { "en", "Pear" } } });
        await _syncService.Import(crdtApi, fwdataApi);
        var projectSnapshot = await _fixture.RegenerateAndGetSnapshot();
        var sourceSense = (await fwdataApi.GetEntry(_testEntry.Id))!.Senses.Single(s => s.ExampleSentences.Count == 1);
        var example = sourceSense.ExampleSentences[0];

        // FieldWorks moves the example to the other sense while FieldWorks Lite moves its old sense to the other entry
        await fwdataApi.MoveExampleSentence(_testEntry.Id, targetSense.Id, example.Id, new BetweenPosition(null, null), MoveKind.Reparent);
        await crdtApi.MoveSense(targetEntry.Id, sourceSense.Id, new BetweenPosition(null, null), MoveKind.Reparent);

        await _syncService.Sync(crdtApi, fwdataApi, projectSnapshot);

        AssertSnapshotsAreEquivalent(await fwdataApi.TakeProjectSnapshot(), await crdtApi.TakeProjectSnapshot());
        (await crdtApi.GetSense(_testEntry.Id, targetSense.Id))!.ExampleSentences.Select(e => e.Id).Should().Equal(example.Id);
        (await fwdataApi.GetEntry(targetEntry.Id))!.Senses.Select(s => s.Id).Should().Equal(sourceSense.Id);
        (await fwdataApi.GetSense(targetEntry.Id, sourceSense.Id))!.ExampleSentences.Should().BeEmpty();
    }

    /// <summary>a complex form links to a sense, then the sense moves to another entry, with or without the link being removed as well</summary>
    [Theory]
    [InlineData(true, false)]
    [InlineData(true, true)]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [Trait("Category", "Integration")]
    public async Task MovingASenseTakesItsComplexFormLinkAlongAndARemovedLinkStaysRemoved(bool inFieldWorks, bool removeLink)
    {
        var crdtApi = _fixture.CrdtApi;
        var fwdataApi = _fixture.FwDataApi;
        var targetEntry = await fwdataApi.CreateEntry(new Entry { LexemeForm = { { "en", "Pear" } } });
        var otherComponent = await fwdataApi.CreateEntry(new Entry { LexemeForm = { { "en", "Tree" } } });
        var complexForm = await fwdataApi.CreateEntry(new Entry { LexemeForm = { { "en", "Fruit tree" } } });
        var sense = _testEntry.Senses[0];
        await fwdataApi.CreateComplexFormComponent(ComplexFormComponent.FromEntries(complexForm, _testEntry, sense.Id));
        await fwdataApi.CreateComplexFormComponent(ComplexFormComponent.FromEntries(complexForm, otherComponent));
        await _syncService.Import(crdtApi, fwdataApi);
        var projectSnapshot = await _fixture.RegenerateAndGetSnapshot();

        IMiniLcmApi api = inFieldWorks ? fwdataApi : crdtApi;
        await api.MoveSense(targetEntry.Id, sense.Id, new BetweenPosition(null, null), MoveKind.Reparent);
        if (removeLink)
        {
            var link = (await api.GetEntry(complexForm.Id))!.Components.Single(c => c.ComponentSenseId == sense.Id);
            await api.DeleteComplexFormComponent(link);
        }

        await _syncService.Sync(crdtApi, fwdataApi, projectSnapshot);

        foreach (var synced in new IMiniLcmApi[] { crdtApi, fwdataApi })
        {
            (await synced.GetEntry(complexForm.Id))!.Components.Select(c => (c.ComponentEntryId, c.ComponentSenseId)).Should()
                .Equal(removeLink ? [(otherComponent.Id, null)] : [(targetEntry.Id, sense.Id), (otherComponent.Id, null)]);
        }
        AssertSnapshotsAreEquivalent(await fwdataApi.TakeProjectSnapshot(), await crdtApi.TakeProjectSnapshot());
        var secondSync = await _syncService.Sync(crdtApi, fwdataApi, await _fixture.RegenerateAndGetSnapshot());
        (secondSync.CrdtChanges, secondSync.FwdataChanges).Should().Be((0, 0));
    }

    [Fact]
    [Trait("Category", "Integration")]
    public async Task MergingEntriesInFieldWorks_KeepsTheExampleSentencesOnAReceivingDevice()
    {
        var crdtApi = _fixture.CrdtApi;
        var fwdataApi = _fixture.FwDataApi;
        var dataModel = _fixture.Services.GetRequiredService<DataModel>();
        await using var device = MiniLcmApiFixture.Create(seedWs: false);
        await device.InitializeAsync();
        var survivor = await fwdataApi.CreateEntry(new Entry { LexemeForm = { { "en", "apple" } } });
        await _syncService.Import(crdtApi, fwdataApi);
        await device.DataModel.SyncWith(dataModel);

        var entries = fwdataApi.Cache.ServiceLocator.GetInstance<ILexEntryRepository>();
        UndoableUnitOfWorkHelper.DoUsingNewOrCurrentUOW("Merge entries", "Unmerge entries",
            fwdataApi.Cache.ServiceLocator.ActionHandler,
            () => entries.GetObject(survivor.Id).MergeObject(entries.GetObject(_testEntry.Id), true));
        await _syncService.Sync(crdtApi, fwdataApi, await _fixture.RegenerateAndGetSnapshot());
        await device.DataModel.SyncWith(dataModel);

        (await device.Api.GetEntry(_testEntry.Id)).Should().BeNull();
        var received = await device.Api.GetEntry(survivor.Id);
        received!.Senses.Should().ContainSingle().Which.ExampleSentences.Should().ContainSingle();
        received.Should().BeEquivalentTo(await crdtApi.GetEntry(survivor.Id));
    }

    [Fact]
    [Trait("Category", "Integration")]
    public async Task CanSyncAfterTheOnlySenseMovesToItsOwnEntryInFieldWorks()
    {
        var crdtApi = _fixture.CrdtApi;
        var fwdataApi = _fixture.FwDataApi;
        await _syncService.Import(crdtApi, fwdataApi);
        var projectSnapshot = await _fixture.RegenerateAndGetSnapshot();
        var sense = (await fwdataApi.GetEntry(_testEntry.Id))!.Senses.Single();

        await fwdataApi.MoveSense(_testEntry.Id, sense.Id, new BetweenPosition(null, null));

        var result = await _syncService.Sync(crdtApi, fwdataApi, projectSnapshot);
        (result.CrdtChanges, result.FwdataChanges).Should().Be((0, 0));
        (await crdtApi.GetEntry(_testEntry.Id))!.Senses.Select(s => s.Id).Should().Equal(sense.Id);
    }

    [Theory]
    [Trait("Category", "Integration")]
    [InlineData(true)]
    [InlineData(false)]
    public async Task CanSyncManySenseMovesAtOnceWithEditsOnTheOtherSide(bool movedInFieldWorks)
    {
        var crdtApi = _fixture.CrdtApi;
        var fwdataApi = _fixture.FwDataApi;
        var first = await fwdataApi.CreateEntry(EntryWithSenses("first", "swap 1", "stays", "to new"));
        var second = await fwdataApi.CreateEntry(EntryWithSenses("second", "swap 2"));
        var deleted = await fwdataApi.CreateEntry(EntryWithSenses("deleted", "rescued 1", "rescued 2"));
        await _syncService.Import(crdtApi, fwdataApi);
        var projectSnapshot = await _fixture.RegenerateAndGetSnapshot();
        var (swap1, stays, toNew) = (first.Senses[0], first.Senses[1], first.Senses[2]);
        var swap2 = second.Senses[0];

        IMiniLcmApi moving = movedInFieldWorks ? fwdataApi : crdtApi;
        IMiniLcmApi editing = movedInFieldWorks ? crdtApi : fwdataApi;
        await moving.MoveSense(second.Id, swap1.Id, new BetweenPosition(null, swap2.Id), MoveKind.Reparent);
        await moving.MoveSense(first.Id, swap2.Id, new BetweenPosition(null, stays.Id), MoveKind.Reparent);
        var created = await moving.CreateEntry(new Entry { LexemeForm = { { "en", "created" } } });
        await moving.MoveSense(created.Id, toNew.Id, new BetweenPosition(null, null), MoveKind.Reparent);
        await moving.MoveSense(second.Id, deleted.Senses[0].Id, new BetweenPosition(swap1.Id, null), MoveKind.Reparent);
        await moving.MoveSense(created.Id, deleted.Senses[1].Id, new BetweenPosition(toNew.Id, null), MoveKind.Reparent);
        await moving.DeleteEntry(deleted.Id);
        foreach (var (entry, sense) in new[] { (first, swap1), (second, swap2), (first, toNew), (deleted, deleted.Senses[0]) })
        {
            var edited = sense.Copy();
            edited.Gloss["en"] += " edited";
            await editing.UpdateSense(entry.Id, sense, edited);
        }

        await _syncService.Sync(crdtApi, fwdataApi, projectSnapshot);

        AssertSnapshotsAreEquivalent(await fwdataApi.TakeProjectSnapshot(), await crdtApi.TakeProjectSnapshot());
        foreach (var api in new IMiniLcmApi[] { crdtApi, fwdataApi })
        {
            (await Glosses(api, first)).Should().Equal("swap 2 edited", "stays");
            (await Glosses(api, second)).Should().Equal("swap 1 edited", "rescued 1 edited");
            (await Glosses(api, created)).Should().Equal("to new edited", "rescued 2");
            (await api.GetEntry(deleted.Id)).Should().BeNull();
        }

        projectSnapshot = await _fixture.RegenerateAndGetSnapshot();
        var repeated = await _syncService.Sync(crdtApi, fwdataApi, projectSnapshot);
        (repeated.CrdtChanges, repeated.FwdataChanges).Should().Be((0, 0));

        static Entry EntryWithSenses(string lexeme, params string[] glosses) => new()
        {
            LexemeForm = { { "en", lexeme } },
            Senses = [.. glosses.Select(gloss => new Sense { Gloss = { { "en", gloss } } })]
        };
        static async Task<string[]> Glosses(IMiniLcmApi api, Entry entry) =>
            [.. (await api.GetEntry(entry.Id))!.Senses.Select(s => s.Gloss["en"])];
    }

    [Fact]
    [Trait("Category", "Integration")]
    public async Task RebuildingAllSnapshots_LeavesNothingToSync()
    {
        var crdtApi = _fixture.CrdtApi;
        var fwdataApi = _fixture.FwDataApi;
        await _syncService.Import(crdtApi, fwdataApi);
        await crdtApi.CreateEntry(new Entry { LexemeForm = { { "en", "Pear" } }, Senses = [new Sense { Gloss = { { "en", "Pear" } } }] });
        await _syncService.Sync(crdtApi, fwdataApi, await _fixture.RegenerateAndGetSnapshot());
        var projectSnapshot = await _fixture.RegenerateAndGetSnapshot();

        // what FwHeadless does after an update, before its next merge
        var dataModel = _fixture.Services.GetRequiredService<DataModel>();
        await dataModel.RemoveLocalState("harmony:modelVersions");
        (await dataModel.ReconcileModelVersions()).FullRegeneration.Should().BeTrue();

        AssertSnapshotsAreEquivalent(projectSnapshot, await crdtApi.TakeProjectSnapshot());
        var result = await _syncService.Sync(crdtApi, fwdataApi, projectSnapshot);
        result.CrdtChanges.Should().Be(0);
        result.FwdataChanges.Should().Be(0);
    }

    /// <summary>
    /// The server has a commit it couldn't read, so neither its projected tables nor FieldWorks got the edit. The rebuild
    /// reads it. FieldWorks then gets the edit, unless somebody changed the same field in FieldWorks since.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    [Trait("Category", "Integration")]
    public async Task AnEditThatARebuildRepairs_ReachesFieldWorksUnlessItIsOlder(bool changedInFieldWorksSince)
    {
        var crdtApi = _fixture.CrdtApi;
        var fwdataApi = _fixture.FwDataApi;
        var senseId = _testEntry.Senses[0].Id;
        async Task Edit(IMiniLcmApi api, string text)
        {
            var before = (await api.GetSense(senseId))!;
            var after = before.Copy();
            after.Definition["en"] = new RichString(text, "en");
            await api.UpdateSense(_testEntry.Id, before, after);
        }
        async Task<string?> Definition(IMiniLcmApi api) => (await api.GetSense(senseId))!.Definition["en"].GetPlainText();

        await _syncService.Import(crdtApi, fwdataApi);
        await Edit(crdtApi, "repaired");
        await using (var dbContext = await _fixture.Services.GetRequiredService<IDbContextFactory<LcmCrdtDbContext>>().CreateDbContextAsync())
        {
            var original = await Definition(fwdataApi);
            await dbContext.Database.ExecuteSqlAsync($"UPDATE Snapshots SET Entity = replace(Entity, 'repaired', {original})");
            await dbContext.Database.ExecuteSqlAsync($"UPDATE Sense SET Definition = replace(Definition, 'repaired', {original})");
        }
        var projectSnapshot = await _fixture.RegenerateAndGetSnapshot();
        if (changedInFieldWorksSince)
        {
            await Edit(fwdataApi, "newer");
            await _syncService.Sync(crdtApi, fwdataApi, projectSnapshot);
            projectSnapshot = await _fixture.RegenerateAndGetSnapshot();
        }

        var dataModel = _fixture.Services.GetRequiredService<DataModel>();
        await dataModel.RemoveLocalState("harmony:modelVersions");
        await dataModel.ReconcileModelVersions();
        var result = await _syncService.Sync(crdtApi, fwdataApi, projectSnapshot);

        var expected = changedInFieldWorksSince ? "newer" : "repaired";
        (await Definition(crdtApi)).Should().Be(expected);
        (await Definition(fwdataApi)).Should().Be(expected);
        result.CrdtChanges.Should().Be(0);
        result.FwdataChanges.Should().Be(changedInFieldWorksSince ? 0 : 1);
    }

    [Fact]
    [Trait("Category", "Integration")]
    public async Task SyncDryRun_NoChangesAreSynced()
    {
        var crdtApi = _fixture.CrdtApi;
        var fwdataApi = _fixture.FwDataApi;
        await _syncService.Import(crdtApi, fwdataApi);
        var projectSnapshot = await _fixture.RegenerateAndGetSnapshot();
        var fwDataEntryId = Guid.NewGuid();
        var crdtEntryId = Guid.NewGuid();

        await fwdataApi.CreateEntry(new Entry()
        {
            Id = fwDataEntryId,
            LexemeForm = { { "en", "Pear" } },
            Senses =
            [
                new Sense() { Gloss = { { "en", "Pear" } }, }
            ]
        });
        await crdtApi.CreateEntry(new Entry()
        {
            Id = crdtEntryId,
            LexemeForm = { { "en", "Banana" } },
            Senses =
            [
                new Sense() { Gloss = { { "en", "Banana" } }, }
            ]
        });
        await _syncService.SyncDryRun(crdtApi, fwdataApi, projectSnapshot);

        var crdtEntries = await crdtApi.GetAllEntries().ToArrayAsync();
        var fwdataEntries = await fwdataApi.GetAllEntries().ToArrayAsync();
        crdtEntries.Select(e => e.Id).Should().NotContain(fwDataEntryId);
        fwdataEntries.Select(e => e.Id).Should().NotContain(crdtEntryId);
    }

    [Fact]
    [Trait("Category", "Integration")]
    public async Task CreatingAComplexEntryInFwDataSyncsWithoutIssue()
    {
        var crdtApi = _fixture.CrdtApi;
        var fwdataApi = _fixture.FwDataApi;
        await _syncService.Import(crdtApi, fwdataApi);
        var projectSnapshot = await _fixture.RegenerateAndGetSnapshot();

        var hat = await fwdataApi.CreateEntry(new Entry()
        {
            LexemeForm = { { "en", "Hat" } },
            Senses =
            [
                new Sense() { Gloss = { { "en", "Hat" } }, }
            ]
        });
        var stand = await fwdataApi.CreateEntry(new Entry()
        {
            LexemeForm = { { "en", "Stand" } },
            Senses =
            [
                new Sense() { Gloss = { { "en", "Stand" } }, }
            ]
        });
        var hatstand = new Entry()
        {
            Id = Guid.NewGuid(),
            LexemeForm = { { "en", "Hatstand" } },
            Senses =
            [
                new Sense() { Gloss = { { "en", "Hatstand" } }, }
            ],
        };
        var component1 = ComplexFormComponent.FromEntries(hatstand, hat);
        var component2 = ComplexFormComponent.FromEntries(hatstand, stand);
        hatstand.Components = [component1, component2];
        await fwdataApi.CreateEntry(hatstand);

        await _syncService.Sync(crdtApi, fwdataApi, projectSnapshot);

        AssertSnapshotsAreEquivalent(await fwdataApi.TakeProjectSnapshot(), await crdtApi.TakeProjectSnapshot());

        // Sync again, ensure no problems or changes
        var secondSnapshot = await _fixture.RegenerateAndGetSnapshot();
        var secondSync = await _syncService.Sync(crdtApi, fwdataApi, secondSnapshot);
        secondSync.CrdtChanges.Should().Be(0);
        secondSync.FwdataChanges.Should().Be(0);
    }


    [Fact]
    [Trait("Category", "Integration")]
    public async Task ComponentInsertedInCrdt_ShowsTheComplexFormInFieldWorks()
    {
        var crdtApi = _fixture.CrdtApi;
        var fwdataApi = _fixture.FwDataApi;
        await _syncService.Import(crdtApi, fwdataApi);
        var snapshot = await _fixture.RegenerateAndGetSnapshot();
        var pine = await crdtApi.CreateEntry(new Entry { LexemeForm = { { "en", "Pine" } } });
        var before = (await crdtApi.GetEntry(_complexEntryId))!;
        var after = before.Copy();
        after.Components.Insert(0, ComplexFormComponent.FromEntries(after, pine));
        await crdtApi.UpdateEntry(before, after);

        await _syncService.Sync(crdtApi, fwdataApi, snapshot);

        var entryRef = fwdataApi.EntriesRepository.GetObject(_complexEntryId).ComplexFormEntryRefs.Should().ContainSingle().Subject;
        entryRef.ComponentLexemesRS.Select(c => c.Guid).Should().Equal(pine.Id, _testEntry.Id);
        entryRef.PrimaryLexemesRS.Select(c => c.Guid).Should().Equal(_testEntry.Id);
        entryRef.ShowComplexFormsInRS.Select(c => c.Guid).Should().Equal(_testEntry.Id, pine.Id);

        var secondSync = await _syncService.Sync(crdtApi, fwdataApi, await _fixture.RegenerateAndGetSnapshot());
        secondSync.CrdtChanges.Should().Be(0);
        secondSync.FwdataChanges.Should().Be(0);
    }

    [Fact]
    [Trait("Category", "Integration")]
    public async Task PartsOfSpeechSyncBothWays()
    {
        var crdtApi = _fixture.CrdtApi;
        var fwdataApi = _fixture.FwDataApi;
        await _syncService.Import(crdtApi, fwdataApi);
        var projectSnapshot = await _fixture.RegenerateAndGetSnapshot();

        var noun = new PartOfSpeech()
        {
            Id = new Guid("a8e41fd3-e343-4c7c-aa05-01ea3dd5cfb5"),
            Name = { { "en", "noun" } },
            Predefined = true,
        };
        await fwdataApi.CreatePartOfSpeech(noun);

        var verb = new PartOfSpeech()
        {
            Id = new Guid("86ff66f6-0774-407a-a0dc-3eeaf873daf7"),
            Name = { { "en", "verb" } },
            Predefined = true,
        };
        await crdtApi.CreatePartOfSpeech(verb);

        await _syncService.Sync(crdtApi, fwdataApi, projectSnapshot);

        var crdtPartsOfSpeech = await crdtApi.GetPartsOfSpeech().ToArrayAsync();
        var fwdataPartsOfSpeech = await fwdataApi.GetPartsOfSpeech().ToArrayAsync();
        crdtPartsOfSpeech.Should().ContainEquivalentOf(noun);
        crdtPartsOfSpeech.Should().ContainEquivalentOf(verb);
        fwdataPartsOfSpeech.Should().ContainEquivalentOf(noun);
        fwdataPartsOfSpeech.Should().ContainEquivalentOf(verb);

        crdtPartsOfSpeech.Should().BeEquivalentTo(fwdataPartsOfSpeech);
    }

    [Theory]
    [InlineData(EntrySyncTestsBase.ApiType.Crdt)]
    [InlineData(EntrySyncTestsBase.ApiType.FwData)]
    [Trait("Category", "Integration")]
    public async Task PartOfSpeechReplacedThenDeleted_KeepsReplacement(EntrySyncTestsBase.ApiType editedApi)
    {
        var (oldPos, newPos, replacedSenseId, otherSenseId, snapshot) = await CreateSensesWithPartOfSpeechAndSync();
        IMiniLcmApi api = editedApi == EntrySyncTestsBase.ApiType.Crdt ? _fixture.CrdtApi : _fixture.FwDataApi;

        await api.CreatePartOfSpeech(newPos);
        await api.SetSensePartOfSpeech(replacedSenseId, newPos.Id);
        await api.DeletePartOfSpeech(oldPos.Id);
        await SyncAndAssertSettled(snapshot);

        (await GetPartOfSpeechIds(replacedSenseId)).Should().Be((newPos.Id, newPos.Id));
        (await GetPartOfSpeechIds(otherSenseId)).Should().Be((null, null));
    }

    [Theory]
    [InlineData(EntrySyncTestsBase.ApiType.Crdt)]
    [InlineData(EntrySyncTestsBase.ApiType.FwData)]
    [Trait("Category", "Integration")]
    public async Task PartOfSpeechReplacedInOneApiAndDeletedInTheOther_KeepsReplacement(EntrySyncTestsBase.ApiType replacingApi)
    {
        var (oldPos, newPos, replacedSenseId, otherSenseId, snapshot) = await CreateSensesWithPartOfSpeechAndSync();
        var (replacing, deleting) = replacingApi == EntrySyncTestsBase.ApiType.Crdt
            ? ((IMiniLcmApi)_fixture.CrdtApi, (IMiniLcmApi)_fixture.FwDataApi)
            : (_fixture.FwDataApi, _fixture.CrdtApi);

        await replacing.CreatePartOfSpeech(newPos);
        await replacing.SetSensePartOfSpeech(replacedSenseId, newPos.Id);
        await deleting.DeletePartOfSpeech(oldPos.Id);
        await SyncAndAssertSettled(snapshot);

        (await GetPartOfSpeechIds(replacedSenseId)).Should().Be((newPos.Id, newPos.Id));
        (await GetPartOfSpeechIds(otherSenseId)).Should().Be((null, null));
    }

    [Fact]
    [Trait("Category", "Integration")]
    public async Task PartOfSpeechReplacedInBothThenDeletedInCrdt_KeepsFwDataReplacement()
    {
        var (oldPos, newPos, senseId, _, snapshot) = await CreateSensesWithPartOfSpeechAndSync();
        var fwdataPos = new PartOfSpeech { Id = Guid.NewGuid(), Name = { { "en", "adverb" } } };

        await _fixture.CrdtApi.CreatePartOfSpeech(newPos);
        await _fixture.CrdtApi.SetSensePartOfSpeech(senseId, newPos.Id);
        await _fixture.CrdtApi.DeletePartOfSpeech(oldPos.Id);
        await _fixture.FwDataApi.CreatePartOfSpeech(fwdataPos);
        await _fixture.FwDataApi.SetSensePartOfSpeech(senseId, fwdataPos.Id);
        await SyncAndAssertSettled(snapshot);

        (await GetPartOfSpeechIds(senseId)).Should().Be((fwdataPos.Id, fwdataPos.Id));
    }

    [Fact]
    [Trait("Category", "Integration")]
    public async Task PartOfSpeechDeletedInCrdtWhileFwDataStartsUsingIt_ClearsIt()
    {
        var (oldPos, newPos, senseId, _, _) = await CreateSensesWithPartOfSpeechAndSync();
        await _fixture.FwDataApi.CreatePartOfSpeech(newPos);
        await _syncService.Sync(_fixture.CrdtApi, _fixture.FwDataApi, await _fixture.RegenerateAndGetSnapshot());
        var snapshot = await _fixture.RegenerateAndGetSnapshot();

        await _fixture.CrdtApi.DeletePartOfSpeech(newPos.Id);
        await _fixture.FwDataApi.SetSensePartOfSpeech(senseId, newPos.Id);
        await SyncAndAssertSettled(snapshot);

        (await GetPartOfSpeechIds(senseId)).Should().Be((null, null));
        (await _fixture.FwDataApi.GetPartOfSpeech(oldPos.Id)).Should().NotBeNull();
    }

    [Theory]
    [InlineData(EntrySyncTestsBase.ApiType.Crdt)]
    [InlineData(EntrySyncTestsBase.ApiType.FwData)]
    [Trait("Category", "Integration")]
    public async Task PartOfSpeechDeleted_KeepsOtherEditsInTheEntry(EntrySyncTestsBase.ApiType deletingApi)
    {
        var partsOfSpeech = new[] { "noun", "verb", "adverb" }
            .Select(name => new PartOfSpeech { Id = Guid.NewGuid(), Name = { { "en", name } } }).ToArray();
        var (deletedPos, otherPos, newPos) = (partsOfSpeech[0], partsOfSpeech[1], partsOfSpeech[2]);
        foreach (var pos in partsOfSpeech) await _fixture.FwDataApi.CreatePartOfSpeech(pos);
        var entry = await _fixture.FwDataApi.CreateEntry(new Entry
        {
            LexemeForm = { { "en", "Pear" } },
            Senses =
            [
                new Sense { Gloss = { { "en", "fruit" } }, PartOfSpeechId = deletedPos.Id },
                new Sense { Gloss = { { "en", "tree" } }, PartOfSpeechId = otherPos.Id },
                new Sense { Gloss = { { "en", "color" } } }
            ]
        });
        await _syncService.Import(_fixture.CrdtApi, _fixture.FwDataApi);
        var snapshot = await _fixture.RegenerateAndGetSnapshot();

        foreach (var sense in entry.Senses.Take(2))
        {
            await _fixture.CrdtApi.UpdateSense(entry.Id, sense.Id, new UpdateObjectInput<Sense>().Set(s => s.Gloss["en"], $"new {sense.Gloss["en"]}"));
        }
        await _fixture.CrdtApi.SetSensePartOfSpeech(entry.Senses[1].Id, newPos.Id);
        await _fixture.FwDataApi.DeleteSense(entry.Id, entry.Senses[2].Id);
        IMiniLcmApi api = deletingApi == EntrySyncTestsBase.ApiType.Crdt ? _fixture.CrdtApi : _fixture.FwDataApi;
        await api.DeletePartOfSpeech(deletedPos.Id);
        await SyncAndAssertSettled(snapshot);

        foreach (var synced in new[] { await _fixture.CrdtApi.GetEntry(entry.Id), await _fixture.FwDataApi.GetEntry(entry.Id) })
        {
            synced!.Senses.Select(s => (s.Gloss["en"], s.PartOfSpeechId))
                .Should().Equal(("new fruit", null), ("new tree", newPos.Id));
        }
    }

    [Theory]
    [InlineData(EntrySyncTestsBase.ApiType.Crdt)]
    [InlineData(EntrySyncTestsBase.ApiType.FwData)]
    [Trait("Category", "Integration")]
    public async Task PartOfSpeechReplacedThenDeleted_DryRunRecordsReplacementOnly(EntrySyncTestsBase.ApiType editedApi)
    {
        var (oldPos, newPos, replacedSenseId, _, snapshot) = await CreateSensesWithPartOfSpeechAndSync();
        IMiniLcmApi api = editedApi == EntrySyncTestsBase.ApiType.Crdt ? _fixture.CrdtApi : _fixture.FwDataApi;

        await api.CreatePartOfSpeech(newPos);
        await api.SetSensePartOfSpeech(replacedSenseId, newPos.Id);
        await api.DeletePartOfSpeech(oldPos.Id);
        var result = await _syncService.SyncDryRun(_fixture.CrdtApi, _fixture.FwDataApi, snapshot);

        var (target, unchanged) = editedApi == EntrySyncTestsBase.ApiType.Crdt
            ? (result.FwDataDryRunRecords, result.CrdtDryRunRecords)
            : (result.CrdtDryRunRecords, result.FwDataDryRunRecords);
        unchanged.Should().BeEmpty();
        target.Should().ContainSingle(r => r.Method == nameof(IMiniLcmApi.SetSensePartOfSpeech)
            && r.Description.Contains(newPos.Id.ToString()));
        snapshot.Entries.SelectMany(e => e.Senses).Should().Contain(s => s.PartOfSpeechId == oldPos.Id);
    }

    private async Task<(PartOfSpeech oldPos, PartOfSpeech newPos, Guid replacedSenseId, Guid otherSenseId, ProjectSnapshot snapshot)> CreateSensesWithPartOfSpeechAndSync()
    {
        var oldPos = new PartOfSpeech { Id = Guid.NewGuid(), Name = { { "en", "noun" } } };
        var newPos = new PartOfSpeech { Id = Guid.NewGuid(), Name = { { "en", "verb" } } };
        await _fixture.FwDataApi.CreatePartOfSpeech(oldPos);
        // in different entries, because senses of one entry share their grammatical info in FwData
        var replaced = await _fixture.FwDataApi.CreateEntry(new Entry
        {
            LexemeForm = { { "en", "Pear" } },
            Senses = [new Sense { Gloss = { { "en", "Pear" } }, PartOfSpeechId = oldPos.Id }]
        });
        var other = await _fixture.FwDataApi.CreateEntry(new Entry
        {
            LexemeForm = { { "en", "Plum" } },
            Senses = [new Sense { Gloss = { { "en", "Plum" } }, PartOfSpeechId = oldPos.Id }]
        });
        await _syncService.Import(_fixture.CrdtApi, _fixture.FwDataApi);
        return (oldPos, newPos, replaced.Senses.Single().Id, other.Senses.Single().Id, await _fixture.RegenerateAndGetSnapshot());
    }

    private async Task<(Guid? crdt, Guid? fwdata)> GetPartOfSpeechIds(Guid senseId)
    {
        return (await GetFrom(_fixture.CrdtApi), await GetFrom(_fixture.FwDataApi));

        async Task<Guid?> GetFrom(IMiniLcmApi api) => (await api.GetAllEntries().ToArrayAsync())
            .SelectMany(e => e.Senses).Single(s => s.Id == senseId).PartOfSpeechId;
    }

    private async Task SyncAndAssertSettled(ProjectSnapshot snapshot)
    {
        await _syncService.Sync(_fixture.CrdtApi, _fixture.FwDataApi, snapshot);
        AssertSnapshotsAreEquivalent(await _fixture.FwDataApi.TakeProjectSnapshot(), await _fixture.CrdtApi.TakeProjectSnapshot());
        // the records also show changes that sync doesn't count
        var secondSync = await _syncService.SyncDryRun(_fixture.CrdtApi, _fixture.FwDataApi, await _fixture.RegenerateAndGetSnapshot());
        secondSync.CrdtDryRunRecords.Should().BeEmpty();
        secondSync.FwDataDryRunRecords.Should().BeEmpty();
    }

    [Theory]
    [InlineData(EntrySyncTestsBase.ApiType.Crdt)]
    [InlineData(EntrySyncTestsBase.ApiType.FwData)]
    [Trait("Category", "Integration")]
    public async Task ListItemsReplacedThenDeleted_KeepReplacements(EntrySyncTestsBase.ApiType editedApi)
    {
        var domains = new[] { "1", "2" }.Select(code => new SemanticDomain
        {
            Id = Guid.NewGuid(), Code = code, Name = { { "en", $"domain {code}" } }, Abbreviation = { { "en", code } }
        }).ToArray();
        var types = new[] { "a", "b" }.Select(name => new ComplexFormType { Id = Guid.NewGuid(), Name = new() { { "en", name } } }).ToArray();
        var publications = new[] { "a", "b" }.Select(name => new Publication { Id = Guid.NewGuid(), Name = { { "en", name } } }).ToArray();
        foreach (var domain in domains) await _fixture.FwDataApi.CreateSemanticDomain(domain);
        foreach (var type in types) await _fixture.FwDataApi.CreateComplexFormType(type);
        foreach (var publication in publications) await _fixture.FwDataApi.CreatePublication(publication);
        var entry = await _fixture.FwDataApi.CreateEntry(new Entry
        {
            LexemeForm = { { "en", "Pear" } },
            ComplexFormTypes = [types[0]],
            PublishIn = [publications[0]],
            Senses = [new Sense { Gloss = { { "en", "Pear" } }, SemanticDomains = [domains[0]] }]
        });
        await _syncService.Import(_fixture.CrdtApi, _fixture.FwDataApi);
        var snapshot = await _fixture.RegenerateAndGetSnapshot();

        IMiniLcmApi api = editedApi == EntrySyncTestsBase.ApiType.Crdt ? _fixture.CrdtApi : _fixture.FwDataApi;
        var senseId = entry.Senses.Single().Id;
        await api.AddSemanticDomainToSense(senseId, domains[1]);
        await api.RemoveSemanticDomainFromSense(senseId, domains[0].Id);
        await api.AddComplexFormType(entry.Id, types[1].Id);
        await api.RemoveComplexFormType(entry.Id, types[0].Id);
        await api.AddPublication(entry.Id, publications[1].Id);
        await api.RemovePublication(entry.Id, publications[0].Id);
        await api.DeleteSemanticDomain(domains[0].Id);
        await api.DeleteComplexFormType(types[0].Id);
        await api.DeletePublication(publications[0].Id);
        await SyncAndAssertSettled(snapshot);

        foreach (var synced in new[] { await _fixture.CrdtApi.GetEntry(entry.Id), await _fixture.FwDataApi.GetEntry(entry.Id) })
        {
            synced!.Senses.Single().SemanticDomains.Select(d => d.Id).Should().Equal(domains[1].Id);
            synced.ComplexFormTypes.Select(t => t.Id).Should().Equal(types[1].Id);
            synced.PublishIn.Select(p => p.Id).Should().Contain(publications[1].Id).And.NotContain(publications[0].Id);
        }
    }

    [Fact]
    [Trait("Category", "Integration")]
    public async Task StandardPartOfSpeechAddedOnBothSides_StaysOneItemWhereFieldWorksPutIt()
    {
        var crdtApi = _fixture.CrdtApi;
        var fwdataApi = _fixture.FwDataApi;
        var verb = await CreatePartOfSpeechInFwData("Verb");
        await _syncService.Import(crdtApi, fwdataApi);
        var projectSnapshot = await _fixture.RegenerateAndGetSnapshot();

        // FieldWorks nests it below Verb, FW Lite only has a flat list
        var transitiveVerbId = new Guid("54712931-442f-42d5-8634-f12bd2e310ce");
        var partOfSpeechRepository = fwdataApi.Cache.ServiceLocator.GetInstance<IPartOfSpeechRepository>();
        UndoableUnitOfWorkHelper.DoUsingNewOrCurrentUOW("Create nested POS",
            "Remove nested POS",
            fwdataApi.Cache.ServiceLocator.ActionHandler,
            () =>
            {
                var transitiveVerb = fwdataApi.Cache.ServiceLocator.GetInstance<IPartOfSpeechFactory>()
                    .Create(transitiveVerbId, partOfSpeechRepository.GetObject(verb.Id));
                transitiveVerb.Name.set_String(fwdataApi.Cache.DefaultAnalWs, "Transitive verb");
            });
        await crdtApi.CreatePartOfSpeech(new() { Id = transitiveVerbId, Name = { { "en", "Transitive verb" } }, Predefined = true });

        await _syncService.Sync(crdtApi, fwdataApi, projectSnapshot);

        (await crdtApi.GetPartsOfSpeech().CountAsync(pos => pos.Id == transitiveVerbId)).Should().Be(1);
        partOfSpeechRepository.GetObject(transitiveVerbId).Owner.Guid.Should().Be(verb.Id);
        await AssertNextSyncIsQuiet();
    }

    [Fact]
    [Trait("Category", "Integration")]
    public async Task PartOfSpeechAddedUsedAndRenamedInCrdt_ReachesFwData()
    {
        var crdtApi = _fixture.CrdtApi;
        var fwdataApi = _fixture.FwDataApi;
        await _syncService.Import(crdtApi, fwdataApi);
        var projectSnapshot = await _fixture.RegenerateAndGetSnapshot();
        var senseId = (await crdtApi.GetEntry(_testEntry.Id))!.Senses[0].Id;

        var created = await crdtApi.CreatePartOfSpeech(new() { Name = { { "en", "Ideofone" } } });
        await crdtApi.SetSensePartOfSpeech(senseId, created.Id);
        await _syncService.Sync(crdtApi, fwdataApi, projectSnapshot);

        (await fwdataApi.GetPartOfSpeech(created.Id))!.Name["en"].Should().Be("Ideofone");
        (await fwdataApi.GetEntry(_testEntry.Id))!.Senses[0].PartOfSpeechId.Should().Be(created.Id);

        projectSnapshot = await _fixture.RegenerateAndGetSnapshot();
        var renamed = created.Copy();
        renamed.Name["en"] = "Ideophone";
        await crdtApi.UpdatePartOfSpeech(created, renamed, crdtApi);
        await _syncService.Sync(crdtApi, fwdataApi, projectSnapshot);

        (await fwdataApi.GetPartOfSpeech(created.Id))!.Name["en"].Should().Be("Ideophone");
        // someone may have changed it in FieldWorks, so a rename leaves it alone
        fwdataApi.Cache.ServiceLocator.GetInstance<IPartOfSpeechRepository>().GetObject(created.Id)
            .Abbreviation.AnalysisDefaultWritingSystem.Text.Should().Be("Ideofone");
        await AssertNextSyncIsQuiet();
    }

    [Fact]
    [Trait("Category", "Integration")]
    public async Task PartOfSpeechDeletedInFwData_CanBeAddedAgainInCrdt()
    {
        var crdtApi = _fixture.CrdtApi;
        var fwdataApi = _fixture.FwDataApi;
        var verb = new PartOfSpeech { Id = new Guid("86ff66f6-0774-407a-a0dc-3eeaf873daf7"), Name = { { "en", "Verb" } }, Predefined = true };
        await fwdataApi.CreatePartOfSpeech(verb);
        await _syncService.Import(crdtApi, fwdataApi);
        await fwdataApi.DeletePartOfSpeech(verb.Id);
        await _syncService.Sync(crdtApi, fwdataApi, await _fixture.RegenerateAndGetSnapshot());
        (await crdtApi.GetPartOfSpeech(verb.Id)).Should().BeNull();
        var projectSnapshot = await _fixture.RegenerateAndGetSnapshot();
        var senseId = (await crdtApi.GetEntry(_testEntry.Id))!.Senses[0].Id;

        await crdtApi.CreatePartOfSpeech(verb);
        await crdtApi.SetSensePartOfSpeech(senseId, verb.Id);
        await _syncService.Sync(crdtApi, fwdataApi, projectSnapshot);

        (await fwdataApi.GetPartOfSpeech(verb.Id))!.Name["en"].Should().Be("Verb");
        (await fwdataApi.GetEntry(_testEntry.Id))!.Senses[0].PartOfSpeechId.Should().Be(verb.Id);
        await AssertNextSyncIsQuiet();
    }

    [Fact]
    [Trait("Category", "Integration")]
    public async Task PartOfSpeechRenamedOnBothSides_KeepsTheNameFromFieldWorks()
    {
        var crdtApi = _fixture.CrdtApi;
        var fwdataApi = _fixture.FwDataApi;
        var before = await CreatePartOfSpeechInFwData("Adverb");
        var lcmPos = fwdataApi.Cache.ServiceLocator.GetInstance<IPartOfSpeechRepository>().GetObject(before.Id);
        void EditInFieldWorks(Action edit) => UndoableUnitOfWorkHelper.DoUsingNewOrCurrentUOW("Edit POS",
            "Revert POS", fwdataApi.Cache.ServiceLocator.ActionHandler, edit);
        await _syncService.Import(crdtApi, fwdataApi);
        var projectSnapshot = await _fixture.RegenerateAndGetSnapshot();

        EditInFieldWorks(() => lcmPos.Name.set_String(fwdataApi.Cache.DefaultAnalWs, "From FieldWorks"));
        var after = before.Copy();
        after.Name["en"] = "From Lite";
        await crdtApi.UpdatePartOfSpeech(before, after, crdtApi);
        await _syncService.Sync(crdtApi, fwdataApi, projectSnapshot);

        (await crdtApi.GetPartOfSpeech(before.Id))!.Name["en"].Should().Be("From FieldWorks");
        (await fwdataApi.GetPartOfSpeech(before.Id))!.Name["en"].Should().Be("From FieldWorks");
        await AssertNextSyncIsQuiet();
    }

    [Fact]
    [Trait("Category", "Integration")]
    public async Task PartsOfSpeechSyncInEntries()
    {
        var crdtApi = _fixture.CrdtApi;
        var fwdataApi = _fixture.FwDataApi;
        await _syncService.Import(crdtApi, fwdataApi);
        var projectSnapshot = await _fixture.RegenerateAndGetSnapshot();

        var noun = new PartOfSpeech()
        {
            Id = new Guid("a8e41fd3-e343-4c7c-aa05-01ea3dd5cfb5"),
            Name = { { "en", "noun" } },
            Predefined = true,
        };
        await fwdataApi.CreatePartOfSpeech(noun);
        // Note we do *not* call crdtApi.CreatePartOfSpeech(noun);

        var verb = new PartOfSpeech()
        {
            Id = new Guid("86ff66f6-0774-407a-a0dc-3eeaf873daf7"),
            Name = { { "en", "verb" } },
            Predefined = true,
        };
        await crdtApi.CreatePartOfSpeech(verb);

        await fwdataApi.CreateEntry(new Entry()
        {
            LexemeForm = { { "en", "Pear" } },
            Senses =
            [
                new Sense() { Gloss = { { "en", "Pear" } }, PartOfSpeechId = noun.Id }
            ]
        });
        await crdtApi.CreateEntry(new Entry()
        {
            LexemeForm = { { "en", "Eat" } },
            Senses =
            [
                new Sense() { Gloss = { { "en", "Eat" } }, PartOfSpeechId = verb.Id }
            ]
        });
        await _syncService.Sync(crdtApi, fwdataApi, projectSnapshot);

        AssertSnapshotsAreEquivalent(await fwdataApi.TakeProjectSnapshot(), await crdtApi.TakeProjectSnapshot());
    }

    private async Task<PartOfSpeech> CreatePartOfSpeechInFwData(string name)
    {
        return await _fixture.FwDataApi.CreatePartOfSpeech(new PartOfSpeech() { Id = Guid.NewGuid(), Name = { { "en", name } } });
    }

    private async Task AssertNextSyncIsQuiet()
    {
        var crdtApi = _fixture.CrdtApi;
        var fwdataApi = _fixture.FwDataApi;
        var result = await _syncService.Sync(crdtApi, fwdataApi, await _fixture.RegenerateAndGetSnapshot());
        result.Should().Be(new SyncResult(CrdtChanges: 0, FwdataChanges: 0));
        AssertSnapshotsAreEquivalent(await fwdataApi.TakeProjectSnapshot(), await crdtApi.TakeProjectSnapshot());
    }

    [Theory]
    [Trait("Category", "Integration")]
    [InlineData(MorphTypeKind.Stem, "noun", "verb")]
    [InlineData(MorphTypeKind.Stem, "noun", null)]
    [InlineData(MorphTypeKind.Stem, null, "verb")]
    [InlineData(MorphTypeKind.Suffix, "noun", "verb")]
    [InlineData(MorphTypeKind.Suffix, "noun", null)]
    [InlineData(MorphTypeKind.Suffix, null, "verb")]
    public async Task PartOfSpeechOnlyEditInCrdt_IsCountedOnce(MorphTypeKind morphType, string? before, string? after)
    {
        var crdtApi = _fixture.CrdtApi;
        var fwdataApi = _fixture.FwDataApi;
        var beforeId = before is null ? (Guid?)null : (await CreatePartOfSpeechInFwData(before)).Id;
        var afterId = after is null ? (Guid?)null : (await CreatePartOfSpeechInFwData(after)).Id;
        var entry = await fwdataApi.CreateEntry(new Entry()
        {
            LexemeForm = { { "en", "Pear" } },
            MorphType = morphType,
            Senses = [new Sense() { Gloss = { { "en", "Pear" } }, PartOfSpeechId = beforeId }]
        });
        await _syncService.Import(crdtApi, fwdataApi);
        var projectSnapshot = await _fixture.RegenerateAndGetSnapshot();

        await crdtApi.SetSensePartOfSpeech(entry.Senses[0].Id, afterId);
        var result = await _syncService.Sync(crdtApi, fwdataApi, projectSnapshot);

        result.Should().Be(new SyncResult(CrdtChanges: 0, FwdataChanges: 1));
        (await fwdataApi.GetEntry(entry.Id))!.Senses.Single().PartOfSpeechId.Should().Be(afterId);
        await AssertNextSyncIsQuiet();
    }

    [Fact]
    [Trait("Category", "Integration")]
    public async Task PartOfSpeechOnlyEditInFwData_IsCountedOnce()
    {
        var crdtApi = _fixture.CrdtApi;
        var fwdataApi = _fixture.FwDataApi;
        var verb = await CreatePartOfSpeechInFwData("verb");
        await _syncService.Import(crdtApi, fwdataApi);
        var projectSnapshot = await _fixture.RegenerateAndGetSnapshot();

        var senseId = (await fwdataApi.GetEntry(_testEntry.Id))!.Senses[0].Id;
        await fwdataApi.SetSensePartOfSpeech(senseId, verb.Id);
        var result = await _syncService.Sync(crdtApi, fwdataApi, projectSnapshot);

        result.Should().Be(new SyncResult(CrdtChanges: 1, FwdataChanges: 0));
        (await crdtApi.GetEntry(_testEntry.Id))!.Senses[0].PartOfSpeechId.Should().Be(verb.Id);
        await AssertNextSyncIsQuiet();
    }

    [Theory]
    [Trait("Category", "Integration")]
    [InlineData(false)]
    [InlineData(true)]
    public async Task PartOfSpeechEditInCrdt_LeavesSensesThatSharedIt(bool editSecondSenseToo)
    {
        var crdtApi = _fixture.CrdtApi;
        var fwdataApi = _fixture.FwDataApi;
        var noun = await CreatePartOfSpeechInFwData("noun");
        var verb = await CreatePartOfSpeechInFwData("verb");
        var adverb = await CreatePartOfSpeechInFwData("adverb");
        var entry = await fwdataApi.CreateEntry(new Entry()
        {
            LexemeForm = { { "en", "Pear" } },
            Senses =
            [
                new Sense() { Gloss = { { "en", "1" } }, PartOfSpeechId = noun.Id },
                new Sense() { Gloss = { { "en", "2" } }, PartOfSpeechId = noun.Id }
            ]
        });
        await _syncService.Import(crdtApi, fwdataApi);
        var projectSnapshot = await _fixture.RegenerateAndGetSnapshot();

        await crdtApi.SetSensePartOfSpeech(entry.Senses[0].Id, verb.Id);
        if (editSecondSenseToo) await crdtApi.SetSensePartOfSpeech(entry.Senses[1].Id, adverb.Id);
        var result = await _syncService.Sync(crdtApi, fwdataApi, projectSnapshot);

        result.FwdataChanges.Should().Be(editSecondSenseToo ? 2 : 1);
        await AssertNextSyncIsQuiet();
        (await crdtApi.GetEntry(entry.Id))!.Senses.Select(s => s.PartOfSpeechId)
            .Should().Equal(verb.Id, editSecondSenseToo ? adverb.Id : noun.Id);
    }

    [Fact]
    [Trait("Category", "Integration")]
    public async Task DeletingUsedPartOfSpeechInCrdt_CountsOneFwDataChange()
    {
        var crdtApi = _fixture.CrdtApi;
        var fwdataApi = _fixture.FwDataApi;
        var noun = await CreatePartOfSpeechInFwData("noun");
        await fwdataApi.CreateEntry(new Entry()
        {
            LexemeForm = { { "en", "Pear" } },
            Senses =
            [
                new Sense() { Gloss = { { "en", "1" } }, PartOfSpeechId = noun.Id },
                new Sense() { Gloss = { { "en", "2" } }, PartOfSpeechId = noun.Id }
            ]
        });
        await _syncService.Import(crdtApi, fwdataApi);
        var projectSnapshot = await _fixture.RegenerateAndGetSnapshot();

        await crdtApi.DeletePartOfSpeech(noun.Id);
        var result = await _syncService.Sync(crdtApi, fwdataApi, projectSnapshot);

        result.FwdataChanges.Should().Be(1, "FieldWorks clears the senses itself when the part of speech is deleted");
        result.CrdtChanges.Should().Be(0, "CRDT already cleared the senses itself");
        await AssertNextSyncIsQuiet();
    }

    // FwData can nest parts of speech; MiniLcm (and so CRDT) sees them as a flat list.
    // FwData lists parts of speech by name and sync deletes them in that order, so the parent's name sorts first.
    private async Task<(Guid parentId, Guid childId, ProjectSnapshot snapshot)> CreateNestedPartsOfSpeechInFwDataAndSync()
    {
        var crdtApi = _fixture.CrdtApi;
        var fwdataApi = _fixture.FwDataApi;
        await _syncService.Import(crdtApi, fwdataApi);
        var parentId = Guid.NewGuid();
        var childId = Guid.NewGuid();
        UndoableUnitOfWorkHelper.DoUsingNewOrCurrentUOW("Create nested POS",
            "Remove nested POS",
            fwdataApi.Cache.ServiceLocator.ActionHandler,
            () =>
            {
                var factory = fwdataApi.Cache.ServiceLocator.GetInstance<IPartOfSpeechFactory>();
                var parent = factory.Create(parentId, fwdataApi.Cache.LangProject.PartsOfSpeechOA);
                parent.Name.set_String(fwdataApi.Cache.DefaultAnalWs, "a parent");
                var child = factory.Create(childId, parent);
                child.Name.set_String(fwdataApi.Cache.DefaultAnalWs, "b child");
            });
        await _syncService.Sync(crdtApi, fwdataApi, await _fixture.RegenerateAndGetSnapshot());
        (await crdtApi.GetPartOfSpeech(parentId)).Should().NotBeNull();
        (await crdtApi.GetPartOfSpeech(childId)).Should().NotBeNull();
        return (parentId, childId, await _fixture.RegenerateAndGetSnapshot());
    }

    [Fact]
    [Trait("Category", "Integration")]
    public async Task DeletingNestedPartsOfSpeechInCrdt_SyncsToFwData()
    {
        var crdtApi = _fixture.CrdtApi;
        var fwdataApi = _fixture.FwDataApi;
        var (parentId, childId, snapshot) = await CreateNestedPartsOfSpeechInFwDataAndSync();

        await crdtApi.DeletePartOfSpeech(parentId);
        await crdtApi.DeletePartOfSpeech(childId);
        await _syncService.Sync(crdtApi, fwdataApi, snapshot);

        (await fwdataApi.GetPartOfSpeech(parentId)).Should().BeNull();
        (await fwdataApi.GetPartOfSpeech(childId)).Should().BeNull();
        AssertSnapshotsAreEquivalent(await fwdataApi.TakeProjectSnapshot(), await crdtApi.TakeProjectSnapshot());
    }

    [Fact]
    [Trait("Category", "Integration")]
    public async Task DeletingParentPartOfSpeechInCrdt_KeepsSubPartOfSpeechInFwData()
    {
        var crdtApi = _fixture.CrdtApi;
        var fwdataApi = _fixture.FwDataApi;
        var (parentId, childId, snapshot) = await CreateNestedPartsOfSpeechInFwDataAndSync();

        await crdtApi.DeletePartOfSpeech(parentId);
        var entry = await crdtApi.CreateEntry(new Entry()
        {
            LexemeForm = { { "en", "Pronoun" } },
            Senses = [new Sense() { Gloss = { { "en", "Pronoun" } }, PartOfSpeechId = childId }]
        });
        await _syncService.Sync(crdtApi, fwdataApi, snapshot);

        (await fwdataApi.GetPartOfSpeech(parentId)).Should().BeNull();
        (await fwdataApi.GetPartOfSpeech(childId)).Should().NotBeNull();
        var fwdataEntry = await fwdataApi.GetEntry(entry.Id);
        fwdataEntry.Should().NotBeNull();
        fwdataEntry!.Senses.Single().PartOfSpeechId.Should().Be(childId);
        AssertSnapshotsAreEquivalent(await fwdataApi.TakeProjectSnapshot(), await crdtApi.TakeProjectSnapshot());
    }

    // Syncs twice, because it's the second sync that would carry a cascaded delete in FwData back to CRDT.
    private async Task ImportThenDeleteInCrdtAndSyncTwice(Func<IMiniLcmApi, Task> delete)
    {
        var crdtApi = _fixture.CrdtApi;
        var fwdataApi = _fixture.FwDataApi;
        await _syncService.Import(crdtApi, fwdataApi);
        var projectSnapshot = await _fixture.RegenerateAndGetSnapshot();

        await delete(crdtApi);
        await _syncService.Sync(crdtApi, fwdataApi, projectSnapshot);

        var secondSync = await _syncService.Sync(crdtApi, fwdataApi, await _fixture.RegenerateAndGetSnapshot());

        secondSync.Should().Be(new SyncResult(CrdtChanges: 0, FwdataChanges: 0));
        AssertSnapshotsAreEquivalent(await fwdataApi.TakeProjectSnapshot(), await crdtApi.TakeProjectSnapshot());
    }

    private async Task<(Guid parentId, Guid childId, Guid entryId)> CreateNestedSemanticDomainsInFwData()
    {
        var fwdataApi = _fixture.FwDataApi;
        Guid parentId = Guid.NewGuid(), childId = Guid.NewGuid();
        UndoableUnitOfWorkHelper.DoUsingNewOrCurrentUOW("Create nested semantic domain",
            "Remove nested semantic domain",
            fwdataApi.Cache.ServiceLocator.ActionHandler,
            () =>
            {
                var factory = fwdataApi.Cache.ServiceLocator.GetInstance<ICmSemanticDomainFactory>();
                var parent = factory.Create(parentId, fwdataApi.Cache.LangProject.SemanticDomainListOA);
                parent.Abbreviation.set_String(fwdataApi.Cache.DefaultAnalWs, "99");
                var child = factory.Create(childId, parent);
                child.Abbreviation.set_String(fwdataApi.Cache.DefaultAnalWs, "99.1");
            });
        var entry = await fwdataApi.CreateEntry(new Entry()
        {
            LexemeForm = { { "en", "Pear" } },
            Senses = [new Sense() { Gloss = { { "en", "Pear" } }, SemanticDomains = [(await fwdataApi.GetSemanticDomain(childId))!] }]
        });
        return (parentId, childId, entry.Id);
    }

    [Fact]
    [Trait("Category", "Integration")]
    public async Task DeletingParentSemanticDomainInCrdt_KeepsSubDomain()
    {
        var crdtApi = _fixture.CrdtApi;
        var (parentId, childId, entryId) = await CreateNestedSemanticDomainsInFwData();

        await ImportThenDeleteInCrdtAndSyncTwice(api => api.DeleteSemanticDomain(parentId));

        (await crdtApi.GetSemanticDomain(parentId)).Should().BeNull();
        (await crdtApi.GetSemanticDomain(childId)).Should().NotBeNull();
        (await crdtApi.GetEntry(entryId))!.Senses.Single().SemanticDomains.Select(d => d.Id).Should().Equal(childId);
    }

    [Fact]
    [Trait("Category", "Integration")]
    public async Task DeletingNestedSemanticDomainsInCrdt_SyncsToFwData()
    {
        var fwdataApi = _fixture.FwDataApi;
        var (parentId, childId, _) = await CreateNestedSemanticDomainsInFwData();

        await ImportThenDeleteInCrdtAndSyncTwice(async api =>
        {
            await api.DeleteSemanticDomain(parentId);
            await api.DeleteSemanticDomain(childId);
        });

        (await fwdataApi.GetSemanticDomain(parentId)).Should().BeNull();
        (await fwdataApi.GetSemanticDomain(childId)).Should().BeNull();
    }

    [Fact]
    [Trait("Category", "Integration")]
    public async Task DeletingParentSemanticDomainInFieldWorks_DeletesSubDomainInCrdt()
    {
        var crdtApi = _fixture.CrdtApi;
        var fwdataApi = _fixture.FwDataApi;
        var (parentId, childId, _) = await CreateNestedSemanticDomainsInFwData();
        await _syncService.Import(crdtApi, fwdataApi);
        var projectSnapshot = await _fixture.RegenerateAndGetSnapshot();

        // not through our API, which would keep the child
        UndoableUnitOfWorkHelper.DoUsingNewOrCurrentUOW("Delete semantic domain",
            "Restore semantic domain",
            fwdataApi.Cache.ServiceLocator.ActionHandler,
            () => fwdataApi.Cache.ServiceLocator.GetObject(parentId).Delete());
        await _syncService.Sync(crdtApi, fwdataApi, projectSnapshot);

        (await crdtApi.GetSemanticDomain(parentId)).Should().BeNull();
        (await crdtApi.GetSemanticDomain(childId)).Should().BeNull();
        AssertSnapshotsAreEquivalent(await fwdataApi.TakeProjectSnapshot(), await crdtApi.TakeProjectSnapshot());
    }

    [Fact]
    [Trait("Category", "Integration")]
    public async Task DeletingParentComplexFormTypeInCrdt_KeepsSubType()
    {
        var crdtApi = _fixture.CrdtApi;
        var fwdataApi = _fixture.FwDataApi;
        Guid parentId = Guid.NewGuid(), childId = Guid.NewGuid();
        UndoableUnitOfWorkHelper.DoUsingNewOrCurrentUOW("Create nested complex form type",
            "Remove nested complex form type",
            fwdataApi.Cache.ServiceLocator.ActionHandler,
            () =>
            {
                var factory = fwdataApi.Cache.ServiceLocator.GetInstance<ILexEntryTypeFactory>();
                var parent = factory.Create(parentId);
                fwdataApi.Cache.LangProject.LexDbOA.ComplexEntryTypesOA.PossibilitiesOS.Add(parent);
                parent.Name.set_String(fwdataApi.Cache.DefaultAnalWs, "parent");
                var child = factory.Create(childId);
                parent.SubPossibilitiesOS.Add(child);
                child.Name.set_String(fwdataApi.Cache.DefaultAnalWs, "child");
            });
        await fwdataApi.AddComplexFormType(_complexEntryId, childId);

        await ImportThenDeleteInCrdtAndSyncTwice(api => api.DeleteComplexFormType(parentId));

        (await crdtApi.GetComplexFormType(parentId)).Should().BeNull();
        (await crdtApi.GetComplexFormType(childId)).Should().NotBeNull();
        (await crdtApi.GetEntry(_complexEntryId))!.ComplexFormTypes.Select(t => t.Id).Should().Contain(childId);
    }

    [Fact]
    [Trait("Category", "Integration")]
    public async Task DeletingParentSenseInCrdt_KeepsSubsense()
    {
        var crdtApi = _fixture.CrdtApi;
        var fwdataApi = _fixture.FwDataApi;
        Guid parentId = Guid.NewGuid(), childId = Guid.NewGuid(), afterId = Guid.NewGuid();
        var entry = await fwdataApi.CreateEntry(new Entry()
        {
            LexemeForm = { { "en", "Pear" } },
            Senses = [new Sense() { Id = parentId, Gloss = { { "en", "parent" } } }, new Sense() { Id = afterId, Gloss = { { "en", "after" } } }]
        });
        UndoableUnitOfWorkHelper.DoUsingNewOrCurrentUOW("Create subsense",
            "Remove subsense",
            fwdataApi.Cache.ServiceLocator.ActionHandler,
            () =>
            {
                var child = fwdataApi.Cache.ServiceLocator.GetInstance<ILexSenseFactory>().Create(childId);
                fwdataApi.EntriesRepository.GetObject(entry.Id).SensesOS[0].SensesOS.Add(child);
                child.Gloss.set_String(fwdataApi.Cache.DefaultAnalWs, "child");
            });

        await ImportThenDeleteInCrdtAndSyncTwice(api => api.DeleteSense(entry.Id, parentId));

        (await crdtApi.GetEntry(entry.Id))!.Senses.Select(s => s.Id).Should().Equal(childId, afterId);
    }

    [Fact]
    [Trait("Category", "Integration")]
    public async Task DeletingParentSenseInCrdt_WithNewLinkToSubsense_Syncs()
    {
        var crdtApi = _fixture.CrdtApi;
        var fwdataApi = _fixture.FwDataApi;
        Guid parentId = Guid.NewGuid(), childId = Guid.NewGuid();
        var entry = await fwdataApi.CreateEntry(new Entry()
        {
            LexemeForm = { { "en", "Pear" } },
            Senses = [new Sense() { Id = parentId, Gloss = { { "en", "parent" } } }]
        });
        var complexForm = (await fwdataApi.GetEntry(_complexEntryId))!;
        UndoableUnitOfWorkHelper.DoUsingNewOrCurrentUOW("Create subsense",
            "Remove subsense",
            fwdataApi.Cache.ServiceLocator.ActionHandler,
            () =>
            {
                var child = fwdataApi.Cache.ServiceLocator.GetInstance<ILexSenseFactory>().Create(childId);
                fwdataApi.EntriesRepository.GetObject(entry.Id).SensesOS[0].SensesOS.Add(child);
                child.Gloss.set_String(fwdataApi.Cache.DefaultAnalWs, "child");
            });

        // The delete used to take the subsense along, and then no sync could add the link any more
        await ImportThenDeleteInCrdtAndSyncTwice(async api =>
        {
            await api.CreateComplexFormComponent(ComplexFormComponent.FromEntries(complexForm, entry, childId));
            await api.DeleteSense(entry.Id, parentId);
        });

        (await crdtApi.GetEntry(entry.Id))!.Senses.Select(s => s.Id).Should().Equal(childId);
        (await crdtApi.GetEntry(complexForm.Id))!.Components.Select(c => c.ComponentSenseId).Should().Contain(childId);
    }

    [Fact]
    [Trait("Category", "Integration")]
    public async Task SemanticDomainsSyncBothWays()
    {
        var crdtApi = _fixture.CrdtApi;
        var fwdataApi = _fixture.FwDataApi;
        await _syncService.Import(crdtApi, fwdataApi);
        var projectSnapshot = await _fixture.RegenerateAndGetSnapshot();

        var semdom3 = new SemanticDomain()
        {
            Id = new Guid("f4491f9b-3c5e-42ab-afc0-f22e19d0fff5"),
            Name = new MultiString() { { "en", "Language and thought" } },
            Abbreviation = new MultiString() { { "en", "3" } },
            Code = "3",
            Predefined = true,
        };
        await fwdataApi.CreateSemanticDomain(semdom3);

        var semdom4 = new SemanticDomain()
        {
            Id = new Guid("62b4ae33-f3c2-447a-9ef7-7e41805b6a02"),
            Name = new MultiString() { { "en", "Social behavior" } },
            Abbreviation = new MultiString() { { "en", "4" } },
            Code = "4",
            Predefined = true,
        };
        await crdtApi.CreateSemanticDomain(semdom4);

        await _syncService.Sync(crdtApi, fwdataApi, projectSnapshot);

        var crdtSemanticDomains = await crdtApi.GetSemanticDomains().ToArrayAsync();
        var fwdataSemanticDomains = await fwdataApi.GetSemanticDomains().ToArrayAsync();
        crdtSemanticDomains.Should().ContainEquivalentOf(semdom3);
        crdtSemanticDomains.Should().ContainEquivalentOf(semdom4);
        fwdataSemanticDomains.Should().ContainEquivalentOf(semdom3);
        fwdataSemanticDomains.Should().ContainEquivalentOf(semdom4);

        crdtSemanticDomains.Should().BeEquivalentTo(fwdataSemanticDomains);
    }

    [Fact]
    [Trait("Category", "Integration")]
    public async Task SemanticDomainsSyncInEntries()
    {
        var crdtApi = _fixture.CrdtApi;
        var fwdataApi = _fixture.FwDataApi;
        await _syncService.Import(crdtApi, fwdataApi);
        var projectSnapshot = await _fixture.RegenerateAndGetSnapshot();

        var semdom3 = new SemanticDomain()
        {
            Id = new Guid("f4491f9b-3c5e-42ab-afc0-f22e19d0fff5"),
            Name = new MultiString() { { "en", "Language and thought" } },
            Abbreviation = new MultiString() { { "en", "3" } },
            Code = "3",
            Predefined = true,
        };
        await fwdataApi.CreateSemanticDomain(semdom3);
        // Note we do *not* call crdtApi.CreateSemanticDomain(semdom3);

        await fwdataApi.CreateEntry(new Entry()
        {
            LexemeForm = { { "en", "Pear" } },
            Senses =
            [
                new Sense() { Gloss = { { "en", "Pear" } }, SemanticDomains = [semdom3] }
            ]
        });
        await crdtApi.CreateEntry(new Entry()
        {
            LexemeForm = { { "en", "Banana" } },
            Senses =
            [
                new Sense() { Gloss = { { "en", "Banana" } }, SemanticDomains = [semdom3] }
            ]
        });
        await _syncService.Sync(crdtApi, fwdataApi, projectSnapshot);

        AssertSnapshotsAreEquivalent(await fwdataApi.TakeProjectSnapshot(), await crdtApi.TakeProjectSnapshot());
    }

    /// <summary>
    /// The entry a sense moves to was a complex form of the entry that links the sense. That link is removed in the
    /// same session, so the move closes no circle, and the link to the sense has to survive on both sides.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    [Trait("Category", "Integration")]
    public async Task ALinkSurvivesWhenItsSenseMovesToAnEntryWhoseReverseLinkWasRemoved(bool inFieldWorks)
    {
        var crdtApi = _fixture.CrdtApi;
        var fwdataApi = _fixture.FwDataApi;
        var targetEntry = await fwdataApi.CreateEntry(new Entry { LexemeForm = { { "en", "Pear" } } });
        var complexForm = await fwdataApi.CreateEntry(new Entry { LexemeForm = { { "en", "Fruit tree" } } });
        var sense = _testEntry.Senses[0];
        await fwdataApi.CreateComplexFormComponent(ComplexFormComponent.FromEntries(complexForm, _testEntry, sense.Id));
        await fwdataApi.CreateComplexFormComponent(ComplexFormComponent.FromEntries(targetEntry, complexForm));
        await _syncService.Import(crdtApi, fwdataApi);
        var projectSnapshot = await _fixture.RegenerateAndGetSnapshot();

        IMiniLcmApi api = inFieldWorks ? fwdataApi : crdtApi;
        await api.DeleteComplexFormComponent((await api.GetEntry(targetEntry.Id))!.Components.Single());
        await api.MoveSense(targetEntry.Id, sense.Id, new BetweenPosition(null, null), MoveKind.Reparent);

        await _syncService.Sync(crdtApi, fwdataApi, projectSnapshot);

        foreach (var synced in new IMiniLcmApi[] { crdtApi, fwdataApi })
        {
            (await synced.GetEntry(complexForm.Id))!.Components.Select(c => (c.ComponentEntryId, c.ComponentSenseId)).Should()
                .Equal([(targetEntry.Id, sense.Id)]);
            (await synced.GetEntry(targetEntry.Id))!.Components.Should().BeEmpty();
        }
        AssertSnapshotsAreEquivalent(await fwdataApi.TakeProjectSnapshot(), await crdtApi.TakeProjectSnapshot());
        var secondSync = await _syncService.Sync(crdtApi, fwdataApi, await _fixture.RegenerateAndGetSnapshot());
        (secondSync.CrdtChanges, secondSync.FwdataChanges).Should().Be((0, 0));
    }

    /// <summary>one side moves the sense, the other removes the link to it, before or after the move is synced</summary>
    [Theory]
    [InlineData(true, false)]
    [InlineData(false, false)]
    [InlineData(true, true)]
    [InlineData(false, true)]
    [Trait("Category", "Integration")]
    public async Task ALinkRemovedOnTheSideThatDidNotMoveItsSenseStaysRemoved(bool moveInFieldWorks, bool syncTheMoveFirst)
    {
        var crdtApi = _fixture.CrdtApi;
        var fwdataApi = _fixture.FwDataApi;
        var targetEntry = await fwdataApi.CreateEntry(new Entry { LexemeForm = { { "en", "Pear" } } });
        var otherComponent = await fwdataApi.CreateEntry(new Entry { LexemeForm = { { "en", "Tree" } } });
        var complexForm = await fwdataApi.CreateEntry(new Entry { LexemeForm = { { "en", "Fruit tree" } } });
        var sense = _testEntry.Senses[0];
        await fwdataApi.CreateComplexFormComponent(ComplexFormComponent.FromEntries(complexForm, _testEntry, sense.Id));
        await fwdataApi.CreateComplexFormComponent(ComplexFormComponent.FromEntries(complexForm, otherComponent));
        await _syncService.Import(crdtApi, fwdataApi);
        var projectSnapshot = await _fixture.RegenerateAndGetSnapshot();

        IMiniLcmApi mover = moveInFieldWorks ? fwdataApi : crdtApi;
        IMiniLcmApi remover = moveInFieldWorks ? crdtApi : fwdataApi;
        await mover.MoveSense(targetEntry.Id, sense.Id, new BetweenPosition(null, null), MoveKind.Reparent);
        if (syncTheMoveFirst)
        {
            await _syncService.Sync(crdtApi, fwdataApi, projectSnapshot);
            projectSnapshot = await _fixture.RegenerateAndGetSnapshot();
        }

        var link = (await remover.GetEntry(complexForm.Id))!.Components.Single(c => c.ComponentSenseId == sense.Id);
        await remover.DeleteComplexFormComponent(link);

        await _syncService.Sync(crdtApi, fwdataApi, projectSnapshot);
        await _fixture.Services.GetRequiredService<SIL.Harmony.DataModel>().RegenerateSnapshots();

        foreach (var synced in new IMiniLcmApi[] { crdtApi, fwdataApi })
        {
            (await synced.GetEntry(complexForm.Id))!.Components.Select(c => (c.ComponentEntryId, c.ComponentSenseId)).Should()
                .Equal([(otherComponent.Id, null)]);
            (await synced.GetEntry(targetEntry.Id))!.Senses.Should().Contain(s => s.Id == sense.Id);
        }
        AssertSnapshotsAreEquivalent(await fwdataApi.TakeProjectSnapshot(), await crdtApi.TakeProjectSnapshot());
        var secondSync = await _syncService.Sync(crdtApi, fwdataApi, await _fixture.RegenerateAndGetSnapshot());
        (secondSync.CrdtChanges, secondSync.FwdataChanges).Should().Be((0, 0));
    }

    /// <summary>The link only arrives after the merge has moved the sense and deleted the entry it was in</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    [Trait("Category", "Integration")]
    public async Task ALinkMadeOfflineWhileFieldWorksMergesItsEntrySurvives(bool madeBeforeTheMerge)
    {
        var crdtApi = _fixture.CrdtApi;
        var fwdataApi = _fixture.FwDataApi;
        var survivor = await fwdataApi.CreateEntry(new Entry { LexemeForm = { { "en", "Pear" } } });
        var complexForm = await fwdataApi.CreateEntry(new Entry { LexemeForm = { { "en", "Fruit tree" } } });
        await _syncService.Import(crdtApi, fwdataApi);
        var projectSnapshot = await _fixture.RegenerateAndGetSnapshot();
        var dataModel = _fixture.Services.GetRequiredService<DataModel>();
        await using var device = MiniLcmApiFixture.Create(seedWs: false);
        await device.InitializeAsync();
        await device.DataModel.SyncWith(dataModel);

        var link = ComplexFormComponent.FromEntries(complexForm, _testEntry, _testEntry.Senses[0].Id);
        if (madeBeforeTheMerge) await device.Api.CreateComplexFormComponent(link);
        UndoableUnitOfWorkHelper.DoUsingNewOrCurrentUOW("Merge", "Undo merge", fwdataApi.Cache.ActionHandlerAccessor, () =>
            fwdataApi.EntriesRepository.GetObject(survivor.Id).MergeObject(fwdataApi.EntriesRepository.GetObject(_testEntry.Id), true));
        await _syncService.Sync(crdtApi, fwdataApi, projectSnapshot);
        projectSnapshot = await _fixture.RegenerateAndGetSnapshot();
        if (!madeBeforeTheMerge) await device.Api.CreateComplexFormComponent(link);
        await device.DataModel.SyncWith(dataModel);

        await _syncService.Sync(crdtApi, fwdataApi, projectSnapshot);
        await device.DataModel.SyncWith(dataModel);

        foreach (var synced in new IMiniLcmApi[] { crdtApi, fwdataApi, device.Api })
        {
            (await synced.GetEntry(_testEntry.Id)).Should().BeNull();
            (await synced.GetEntry(complexForm.Id))!.Components.Select(c => (c.ComponentEntryId, c.ComponentSenseId)).Should()
                .Equal([(survivor.Id, _testEntry.Senses[0].Id)]);
        }
        // FieldWorks gave the new complex form a type
        await _syncService.Sync(crdtApi, fwdataApi, await _fixture.RegenerateAndGetSnapshot());
        var lastSync = await _syncService.Sync(crdtApi, fwdataApi, await _fixture.RegenerateAndGetSnapshot());
        (lastSync.CrdtChanges, lastSync.FwdataChanges).Should().Be((0, 0));
    }

    [Theory]
    [Trait("Category", "Integration")]
    [InlineData(true, false)]
    [InlineData(true, true)]
    [InlineData(false, false)]
    [InlineData(false, true)]
    public async Task ComplexFormTypeAddedToEntryInCrdtAndThenDeleted_DoesNotBlockSync(bool deletedInCrdt, bool newEntry)
    {
        var crdtApi = _fixture.CrdtApi;
        var fwdataApi = _fixture.FwDataApi;
        var type = await fwdataApi.CreateComplexFormType(new ComplexFormType() { Id = Guid.NewGuid(), Name = new() { { "en", "test type" } } });
        var keptType = await fwdataApi.CreateComplexFormType(new ComplexFormType() { Id = Guid.NewGuid(), Name = new() { { "en", "kept type" } } });
        await _syncService.Import(crdtApi, fwdataApi);
        var projectSnapshot = await _fixture.RegenerateAndGetSnapshot();

        var entryId = newEntry ? (await crdtApi.CreateEntry(new Entry() { LexemeForm = { { "en", "Pear" } } })).Id : _testEntry.Id;
        await crdtApi.AddComplexFormType(entryId, type.Id);
        await crdtApi.AddComplexFormType(entryId, keptType.Id);
        await (deletedInCrdt ? crdtApi.DeleteComplexFormType(type.Id) : fwdataApi.DeleteComplexFormType(type.Id));

        await AssertSyncsWithoutDeletedReference(projectSnapshot, entryId, entry => entry.ComplexFormTypes.Select(t => t.Id), type.Id, keptType.Id);
    }

    [Theory]
    [Trait("Category", "Integration")]
    [InlineData(true, false)]
    [InlineData(true, true)]
    [InlineData(false, false)]
    [InlineData(false, true)]
    public async Task PublicationAddedToEntryInCrdtAndThenDeleted_DoesNotBlockSync(bool deletedInCrdt, bool newEntry)
    {
        var crdtApi = _fixture.CrdtApi;
        var fwdataApi = _fixture.FwDataApi;
        var publication = await fwdataApi.CreatePublication(new Publication() { Id = Guid.NewGuid(), Name = new() { { "en", "test publication" } } });
        var keptPublication = await fwdataApi.CreatePublication(new Publication() { Id = Guid.NewGuid(), Name = new() { { "en", "kept publication" } } });
        // FwData puts existing entries in a new publication
        await fwdataApi.RemovePublication(_testEntry.Id, publication.Id);
        await fwdataApi.RemovePublication(_testEntry.Id, keptPublication.Id);
        await _syncService.Import(crdtApi, fwdataApi);
        var projectSnapshot = await _fixture.RegenerateAndGetSnapshot();

        var entryId = newEntry ? (await crdtApi.CreateEntry(new Entry() { LexemeForm = { { "en", "Pear" } } })).Id : _testEntry.Id;
        await crdtApi.AddPublication(entryId, publication.Id);
        await crdtApi.AddPublication(entryId, keptPublication.Id);
        await (deletedInCrdt ? crdtApi.DeletePublication(publication.Id) : fwdataApi.DeletePublication(publication.Id));

        await AssertSyncsWithoutDeletedReference(projectSnapshot, entryId, entry => entry.PublishIn.Select(p => p.Id), publication.Id, keptPublication.Id);
    }

    private async Task AssertSyncsWithoutDeletedReference(ProjectSnapshot projectSnapshot, Guid entryId, Func<Entry, IEnumerable<Guid>> references, Guid deletedId, Guid keptId)
    {
        var crdtApi = _fixture.CrdtApi;
        var fwdataApi = _fixture.FwDataApi;
        await _syncService.Sync(crdtApi, fwdataApi, projectSnapshot);
        references((await fwdataApi.GetEntry(entryId))!).Should().Contain(keptId).And.NotContain(deletedId);

        // the next sync sees that FwData doesn't have the reference and removes it from CRDT
        await _syncService.Sync(crdtApi, fwdataApi, await _fixture.RegenerateAndGetSnapshot());
        references((await crdtApi.GetEntry(entryId))!).Should().Contain(keptId).And.NotContain(deletedId);

        var thirdSync = await _syncService.Sync(crdtApi, fwdataApi, await _fixture.RegenerateAndGetSnapshot());
        thirdSync.Should().Be(new SyncResult(CrdtChanges: 0, FwdataChanges: 0));
    }

    [Theory]
    [Trait("Category", "Integration")]
    [InlineData(true)]
    [InlineData(false)]
    public async Task SemanticDomainDescriptionOnOnlyOneSideOfASenseIsNoChange(bool inSnapshot)
    {
        var crdtApi = _fixture.CrdtApi;
        var fwdataApi = _fixture.FwDataApi;
        var domain = await fwdataApi.CreateSemanticDomain(new SemanticDomain
        {
            Id = Guid.NewGuid(),
            Name = { { "en", "Sky" } },
            Abbreviation = { { "en", "1.1" } },
            Description = { { "en", new RichString("Use this domain for words related to the sky.", "en") } },
        });
        var entry = await fwdataApi.CreateEntry(new Entry
        {
            LexemeForm = { { "en", "cloud" } },
            Senses = [new Sense { Gloss = { { "en", "cloud" } }, SemanticDomains = [domain] }],
        });
        await _syncService.Import(crdtApi, fwdataApi);
        var projectSnapshot = await _fixture.RegenerateAndGetSnapshot();
        var snapshotDomain = projectSnapshot.Entries.Single(e => e.Id == entry.Id).Senses.Single().SemanticDomains.Single();
        snapshotDomain.Description.Should().BeEmpty();
        // what a sync by an older version left behind
        if (inSnapshot) snapshotDomain.Description = domain.Description;

        var result = await _syncService.Sync(crdtApi, fwdataApi, projectSnapshot);

        result.CrdtChanges.Should().Be(0);
        result.FwdataChanges.Should().Be(0);
        (await crdtApi.GetSemanticDomain(domain.Id)).Should().BeEquivalentTo(domain);
    }

    [Fact]
    [Trait("Category", "Integration")]
    public async Task LegacySnapshotWithoutMorphTypesAddsThemToEmptyCrdt()
    {
        var fixture = SyncFixture.Create("legacy-snapshot", "LegacySnapshotSync");
        await fixture.InitializeAsync();
        var crdtApi = fixture.CrdtApi;
        var fwdataApi = fixture.FwDataApi;
        (await crdtApi.GetMorphTypes().ToArrayAsync()).Should().BeEmpty();
        // A snapshot JSON written before morph-type support deserializes MorphTypes as null
        var legacySnapshot = ProjectSnapshot.Empty with { MorphTypes = null! };
        await ProjectSnapshotService.SaveProjectSnapshot(fwdataApi.Project, legacySnapshot);

        var syncResult = await fixture.SyncService.Sync(crdtApi, fwdataApi, legacySnapshot);

        var fwdataMorphTypes = await fwdataApi.GetMorphTypes().ToArrayAsync();
        fwdataMorphTypes.Should().NotBeEmpty();
        (await crdtApi.GetMorphTypes().ToArrayAsync()).Should().BeEquivalentTo(fwdataMorphTypes);
        syncResult.FwdataChanges.Should().Be(0);
        fixture.DeleteSyncSnapshot();
        await fixture.DisposeAsync();
    }

    [Fact]
    [Trait("Category", "Integration")]
    public async Task MorphTypesSyncFwToCrdtAtProjectImport()
    {
        var crdtApi = _fixture.CrdtApi;
        var fwdataApi = _fixture.FwDataApi;
        await _syncService.Import(crdtApi, fwdataApi);
        var fwdataMorphTypes = await fwdataApi.GetMorphTypes().ToArrayAsync();
        var crdtMorphTypes = await crdtApi.GetMorphTypes().ToArrayAsync();
        crdtMorphTypes.Length.Should().Be(fwdataMorphTypes.Length);
        crdtMorphTypes.Should().BeEquivalentTo(fwdataMorphTypes);
        // Should be one of each kind
        var allKinds = Enum.GetValues<MorphTypeKind>().Where(kind => kind != MorphTypeKind.Unknown);
        crdtMorphTypes.Select(mt => mt.Kind).Should().BeEquivalentTo(allKinds, config => config.WithoutStrictOrdering());
    }

    [Fact]
    [Trait("Category", "Integration")]
    public async Task MorphTypeUpdatesSyncBothWays()
    {
        var crdtApi = _fixture.CrdtApi;
        var fwdataApi = _fixture.FwDataApi;
        await _syncService.Import(crdtApi, fwdataApi);
        var projectSnapshot = await _fixture.RegenerateAndGetSnapshot();
        var fwdataStem = await fwdataApi.GetMorphType(MorphTypeKind.Stem);
        fwdataStem.Should().NotBeNull();
        var crdtStem = await crdtApi.GetMorphType(MorphTypeKind.Stem);
        crdtStem.Should().NotBeNull();

        var newName = "new name for test";
        var newAbbr = "new abbr fr tst";
        var editedfwdataStem = SyncTestHelpers.UpdateMorphType(fwdataStem, newAbbreviation: newAbbr);
        var editedCrdtStem = SyncTestHelpers.UpdateMorphType(crdtStem, newName: newName);
        await fwdataApi.UpdateMorphType(fwdataStem, editedfwdataStem);
        await crdtApi.UpdateMorphType(crdtStem, editedCrdtStem);
        var syncResult = await _syncService.Sync(crdtApi, fwdataApi, projectSnapshot);
        syncResult.CrdtChanges.Should().Be(1);
        syncResult.FwdataChanges.Should().Be(1);

        var fwdataStemAfterSync = await fwdataApi.GetMorphType(MorphTypeKind.Stem);
        var crdtStemAfterSync = await crdtApi.GetMorphType(MorphTypeKind.Stem);
        fwdataStemAfterSync.Should().NotBeNull();
        crdtStemAfterSync.Should().NotBeNull();
        crdtStemAfterSync.Should().BeEquivalentTo(fwdataStemAfterSync);

        crdtStemAfterSync.Name["en"].Should().Be(newName);
        crdtStemAfterSync.Abbreviation["en"].Should().Be(newAbbr);
        fwdataStemAfterSync.Name["en"].Should().Be(newName);
        fwdataStemAfterSync.Abbreviation["en"].Should().Be(newAbbr);
    }

    [Fact]
    [Trait("Category", "Integration")]
    public async Task UpdatingAnEntryInEachProjectSyncsAcrossBoth()
    {
        var crdtApi = _fixture.CrdtApi;
        var fwdataApi = _fixture.FwDataApi;
        await fwdataApi.CreateWritingSystem(new WritingSystem() { Id = Guid.NewGuid(), Type = WritingSystemType.Vernacular, WsId = new WritingSystemId("es"), Name = "Spanish", Abbreviation = "es", Font = "Arial" });
        await fwdataApi.CreateWritingSystem(new WritingSystem() { Id = Guid.NewGuid(), Type = WritingSystemType.Vernacular, WsId = new WritingSystemId("fr"), Name = "French", Abbreviation = "fr", Font = "Arial" });
        await _syncService.Import(crdtApi, fwdataApi);
        var projectSnapshot = await _fixture.RegenerateAndGetSnapshot();

        await crdtApi.UpdateEntry(_testEntry.Id, new UpdateObjectInput<Entry>().Set(entry => entry.LexemeForm["es"], "Manzana"));

        await fwdataApi.UpdateEntry(_testEntry.Id, new UpdateObjectInput<Entry>().Set(entry => entry.LexemeForm["fr"], "Pomme"));
        var results = await _syncService.Sync(crdtApi, fwdataApi, projectSnapshot);
        results.CrdtChanges.Should().Be(1);
        results.FwdataChanges.Should().Be(1);

        var crdtEntries = await crdtApi.GetAllEntries().ToArrayAsync();
        var fwdataEntries = await fwdataApi.GetAllEntries().ToArrayAsync();
        crdtEntries.Should().BeEquivalentTo(fwdataEntries,
            options => SyncExclusions(options)
                //todo the headwords should be changed
                .For(e => e.Components).Exclude(c => c.ComponentHeadword)
                .For(e => e.ComplexForms).Exclude(c => c.ComponentHeadword));
    }

    [Fact]
    [Trait("Category", "Integration")]
    public async Task ClearingValuesInFwDataSyncs_WhenWritingSystemEndsInDigit()
    {
        const string ws = "qaa-x-minority2";
        var crdtApi = _fixture.CrdtApi;
        var fwdataApi = _fixture.FwDataApi;
        foreach (var type in new[] { WritingSystemType.Vernacular, WritingSystemType.Analysis })
        {
            await fwdataApi.CreateWritingSystem(new WritingSystem() { Id = Guid.NewGuid(), Type = type, WsId = ws, Name = ws, Abbreviation = ws, Font = "Arial" });
        }
        var before = await fwdataApi.CreateEntry(new Entry()
        {
            LexemeForm = { { "en", "Pear" }, { ws, "Pera" } },
            Senses =
            [
                new Sense()
                {
                    Gloss = { { "en", "Pear" }, { ws, "Pera" } },
                    Definition = { { "en", new RichString("a fruit", "en") }, { ws, new RichString("una fruta", ws) } },
                    ExampleSentences =
                    [
                        new ExampleSentence() { Sentence = { { "en", new RichString("I ate a pear", "en") }, { ws, new RichString("Comí una pera", ws) } } }
                    ]
                }
            ]
        });
        await _syncService.Import(crdtApi, fwdataApi);
        var projectSnapshot = await _fixture.RegenerateAndGetSnapshot();
        (await crdtApi.GetEntry(before.Id))!.LexemeForm[ws].Should().Be("Pera");

        var after = before.Copy();
        after.LexemeForm.Remove(ws);
        after.Senses[0].Gloss.Remove(ws);
        after.Senses[0].Definition.Remove(ws);
        after.Senses[0].ExampleSentences[0].Sentence.Remove(ws);
        await fwdataApi.UpdateEntry(before, after);

        var results = await _syncService.Sync(crdtApi, fwdataApi, projectSnapshot);

        results.CrdtChanges.Should().Be(3, "the entry, sense and example sentence each changed");
        results.FwdataChanges.Should().Be(0);
        var crdtEntry = (await crdtApi.GetEntry(before.Id))!;
        crdtEntry.LexemeForm.Values.Keys.Should().Equal("en");
        crdtEntry.Senses[0].Gloss.Values.Keys.Should().Equal("en");
        crdtEntry.Senses[0].Definition.Keys.Should().Equal("en");
        crdtEntry.Senses[0].ExampleSentences[0].Sentence.Keys.Should().Equal("en");
    }

    [Fact]
    [Trait("Category", "Integration")]
    public async Task CanSyncAnyEntryWithDeletedComplexForm()
    {
        var crdtApi = _fixture.CrdtApi;
        var fwdataApi = _fixture.FwDataApi;
        await _syncService.Import(crdtApi, fwdataApi);
        var projectSnapshot = await _fixture.RegenerateAndGetSnapshot();
        await crdtApi.DeleteEntry(_testEntry.Id);
        var newEntryId = Guid.NewGuid();
        await fwdataApi.CreateEntry(new Entry()
        {
            Id = newEntryId,
            LexemeForm = { { "en", "pineapple" } },
            Senses =
            [
                new Sense
                {
                    Gloss = { { "en", "fruit" } },
                    Definition = { { "en", new RichString("a citris fruit") } },
                }
            ],
            Components =
            [
                new ComplexFormComponent()
                {
                    ComponentEntryId = _testEntry.Id,
                    ComponentHeadword = "apple",
                    ComplexFormEntryId = newEntryId,
                    ComplexFormHeadword = "pineapple"
                }
            ]
        });

        // Regression: creating the complex-form component for the CRDT-deleted _testEntry once used to throw and wedge the sync.
        await _syncService.Sync(crdtApi, fwdataApi, projectSnapshot);

        (await crdtApi.GetEntry(_testEntry.Id)).Should().BeNull();
        (await fwdataApi.GetEntry(_testEntry.Id)).Should().BeNull();
        var crdtComplexForm = await crdtApi.GetEntry(newEntryId);
        crdtComplexForm.Should().NotBeNull();
        crdtComplexForm.Components.Should().BeEmpty();
        (await fwdataApi.GetEntry(newEntryId)).Should().NotBeNull();
    }

    [Fact]
    [Trait("Category", "Integration")]
    public async Task EntryEditedInFwDataButDeletedInCrdt_SyncDoesNotThrow()
    {
        var crdtApi = _fixture.CrdtApi;
        var fwdataApi = _fixture.FwDataApi;
        await _syncService.Import(crdtApi, fwdataApi);
        var projectSnapshot = await _fixture.RegenerateAndGetSnapshot();

        await fwdataApi.UpdateEntry(_testEntry.Id, new UpdateObjectInput<Entry>().Set(e => e.CitationForm["en"], "edited"));
        await crdtApi.DeleteEntry(_testEntry.Id);

        // Regression: the fwdata vs snapshot diff calls SubmitUpdateEntry on the CRDT-deleted entry, which used to throw NotFound.
        await _syncService.Sync(crdtApi, fwdataApi, projectSnapshot);

        (await crdtApi.GetEntry(_testEntry.Id)).Should().BeNull();
        (await fwdataApi.GetEntry(_testEntry.Id)).Should().BeNull();
    }

    [Fact]
    [Trait("Category", "Integration")]
    public async Task AnEntryThatWasSavedAtOnceInCrdt_SyncsToFwData()
    {
        var crdtApi = _fixture.CrdtApi;
        var fwdataApi = _fixture.FwDataApi;
        await _syncService.Import(crdtApi, fwdataApi);
        var projectSnapshot = await _fixture.RegenerateAndGetSnapshot();
        var before = (await crdtApi.GetEntry(_testEntry.Id))!;
        var after = before.Copy();
        after.LexemeForm["en"] = "changed";
        after.Senses.Insert(0, new Sense { Id = Guid.NewGuid(), Gloss = { { "en", "first" } } });
        after.Senses.Add(new Sense
        {
            Id = Guid.NewGuid(),
            Gloss = { { "en", "last" } },
            ExampleSentences = [new ExampleSentence { Id = Guid.NewGuid(), Sentence = { { "en", new RichString("example", "en") } } }],
        });
        await crdtApi.UpdateEntry(before, after);

        await _syncService.Sync(crdtApi, fwdataApi, projectSnapshot);

        var synced = (await fwdataApi.GetEntry(_testEntry.Id))!;
        synced.LexemeForm["en"].Should().Be("changed");
        synced.Senses.Select(s => s.Id).Should().Equal(after.Senses.Select(s => s.Id));
        AssertSnapshotsAreEquivalent(await fwdataApi.TakeProjectSnapshot(), await crdtApi.TakeProjectSnapshot());
        var again = await _syncService.Sync(crdtApi, fwdataApi, await _fixture.RegenerateAndGetSnapshot());
        (again.CrdtChanges, again.FwdataChanges).Should().Be((0, 0));
    }

    [Fact]
    [Trait("Category", "Integration")]
    public async Task AddingASenseToAnEntryInEachProjectSyncsAcrossBoth()
    {
        var crdtApi = _fixture.CrdtApi;
        var fwdataApi = _fixture.FwDataApi;
        await _syncService.Import(crdtApi, fwdataApi);
        var projectSnapshot = await _fixture.RegenerateAndGetSnapshot();

        await fwdataApi.CreateSense(_testEntry.Id, new Sense()
        {
            Gloss = { { "en", "Fruit" } },
            Definition = { { "en", new RichString("a round fruit, red or yellow") } },
        });
        await crdtApi.CreateSense(_testEntry.Id, new Sense()
        {
            Gloss = { { "en", "Tree" } },
            Definition = { { "en", new RichString("a tall, woody plant, which grows fruit") } },
        });

        await _syncService.Sync(crdtApi, fwdataApi, projectSnapshot);

        AssertSnapshotsAreEquivalent(await fwdataApi.TakeProjectSnapshot(), await crdtApi.TakeProjectSnapshot());
    }

    [Fact]
    [Trait("Category", "Integration")]
    public async Task CanCreateAComplexFormAndItsComponentInOneSync()
    {
        //ensure they are synced so a real sync will happen when we want it to
        await _fixture.SyncService.Import(_fixture.CrdtApi, _fixture.FwDataApi);
        var projectSnapshot = await _fixture.RegenerateAndGetSnapshot();

        var complexFormEntry = await _fixture.CrdtApi.CreateEntry(new() { LexemeForm = { { "en", "complexForm" } } });
        await _fixture.CrdtApi.CreateEntry(new()
        {
            LexemeForm = { { "en", "component" } },
            ComplexForms =
            [
                new ComplexFormComponent() { ComplexFormEntryId = complexFormEntry.Id, ComponentEntryId = Guid.Empty }
            ]
        });

        //one of the entries will be created first, it will try to create the reference to the other but it won't exist yet
        await _fixture.SyncService.Sync(_fixture.CrdtApi, _fixture.FwDataApi, projectSnapshot);
    }

    private Task<SyncResult> SyncAgain(ProjectSnapshot snapshot) =>
        _fixture.SyncService.Sync(_fixture.CrdtApi, _fixture.FwDataApi, snapshot);

    [Fact]
    [Trait("Category", "Integration")]
    public async Task AComponentLiblcmRefuses_IsRemovedFromTheCrdtByTheNextSync()
    {
        // The CRDT allows this loop, because it goes through a sense
        var variant = await _fixture.FwDataApi.CreateEntry(new() { LexemeForm = { { "en", "variant" } } });
        var main = await _fixture.FwDataApi.CreateEntry(new() { LexemeForm = { { "en", "main" } }, Senses = [new Sense { Gloss = { { "en", "main" } } }] });
        await _fixture.FwDataApi.CreateVariant(Variant.FromEntries(variant, main, main.Senses[0].Id));
        await _fixture.SyncService.Import(_fixture.CrdtApi, _fixture.FwDataApi);
        var snapshot = await _fixture.RegenerateAndGetSnapshot();
        await _fixture.CrdtApi.CreateComplexFormComponent(ComplexFormComponent.FromEntries(main, variant));

        await SyncAgain(snapshot);
        (await _fixture.FwDataApi.GetEntry(main.Id))!.Components.Should().BeEmpty();

        await SyncAgain(await _fixture.RegenerateAndGetSnapshot());
        (await _fixture.CrdtApi.GetEntry(main.Id))!.Components.Should().BeEmpty();
        _fixture.FwDataApi.EntriesRepository.GetObject(variant.Id).VariantEntryRefs.Should().ContainSingle();

        var third = await SyncAgain(await _fixture.RegenerateAndGetSnapshot());
        third.CrdtChanges.Should().Be(0);
        third.FwdataChanges.Should().Be(0);
    }

    [Theory]
    [InlineData("a", "b")]
    [InlineData("b", "a")]
    [Trait("Category", "Integration")]
    public async Task ALinkToASenseThatMovedInTheCrdt_StaysInFwData(string from, string to)
    {
        var senseId = Guid.NewGuid();
        var complexForm = await _fixture.FwDataApi.CreateEntry(new() { LexemeForm = { { "en", "complex form" } } });
        var oldOwner = await _fixture.FwDataApi.CreateEntry(new()
        {
            LexemeForm = { { "en", from } },
            Senses = [new Sense { Id = senseId, Gloss = { { "en", "moves" } } }]
        });
        var newOwner = await _fixture.FwDataApi.CreateEntry(new() { LexemeForm = { { "en", to } } });
        await _fixture.SyncService.Import(_fixture.CrdtApi, _fixture.FwDataApi);
        var snapshot = await _fixture.RegenerateAndGetSnapshot();
        await _fixture.CrdtApi.SubmitMoveSense(newOwner.Id, senseId, new(null, null), MoveKind.Reparent);
        await _fixture.FwDataApi.CreateComplexFormComponent(ComplexFormComponent.FromEntries(complexForm, oldOwner, senseId));

        await SyncAgain(snapshot);
        (await _fixture.FwDataApi.GetEntry(complexForm.Id))!.Components.Should().ContainSingle().Which.ComponentEntryId.Should().Be(newOwner.Id);
        await SyncAgain(await _fixture.RegenerateAndGetSnapshot());

        (await _fixture.FwDataApi.GetEntry(complexForm.Id))!.Components.Should().ContainSingle();
        (await _fixture.CrdtApi.GetEntry(complexForm.Id))!.Components.Should().ContainSingle().Which.ComponentEntryId.Should().Be(newOwner.Id);
    }

    [Fact]
    [Trait("Category", "Integration")]
    public async Task ALoopThroughASense_StaysInFwData()
    {
        async Task<Entry> CreateEntry(string headword) => await _fixture.FwDataApi.CreateEntry(new()
        {
            LexemeForm = { { "en", headword } },
            Senses = [new Sense { Gloss = { { "en", headword } } }]
        });
        var a = await CreateEntry("a");
        var b = await CreateEntry("b");
        var c = await CreateEntry("c");
        // the order liblcm accepts
        await _fixture.FwDataApi.CreateComplexFormComponent(ComplexFormComponent.FromEntries(a, b, b.Senses[0].Id));
        await _fixture.FwDataApi.CreateComplexFormComponent(ComplexFormComponent.FromEntries(b, c));
        await _fixture.FwDataApi.CreateComplexFormComponent(ComplexFormComponent.FromEntries(c, a));

        await _fixture.SyncService.Import(_fixture.CrdtApi, _fixture.FwDataApi);
        for (var i = 0; i < 2; i++)
        {
            var result = await SyncAgain(await _fixture.RegenerateAndGetSnapshot());
            result.CrdtChanges.Should().Be(0);
            result.FwdataChanges.Should().Be(0);
        }

        foreach (var entry in new[] { a, b, c })
        {
            (await _fixture.FwDataApi.GetEntry(entry.Id))!.Components.Should().ContainSingle();
            (await _fixture.CrdtApi.GetEntry(entry.Id))!.Components.Should().ContainSingle();
        }
    }

    [Fact]
    [Trait("Category", "Integration")]
    public async Task CanCreateAComplexFormTypeAndSyncsIt()
    {
        //ensure they are synced so a real sync will happen when we want it to
        await _fixture.SyncService.Import(_fixture.CrdtApi, _fixture.FwDataApi);
        var projectSnapshot = await _fixture.RegenerateAndGetSnapshot();

        var complexFormEntry = await _fixture.CrdtApi.CreateComplexFormType(new() { Name = new() { { "en", "complexFormType" } } });

        //one of the entries will be created first, it will try to create the reference to the other but it won't exist yet
        await _fixture.SyncService.Sync(_fixture.CrdtApi, _fixture.FwDataApi, projectSnapshot);

        _fixture.FwDataApi.GetComplexFormTypes().ToBlockingEnumerable().Should().ContainEquivalentOf(complexFormEntry);
    }

    [Theory]
    [InlineData(MorphTypeKind.Stem)]
    [InlineData(MorphTypeKind.Root)]
    [Trait("Category", "Integration")]
    public async Task FirstComponentFromCrdtWithoutDefaults_StaysAsItIs(MorphTypeKind morphType)
    {
        await AddFirstComponentAndSync(_fixture.CrdtApi, morphType, [], morphType);
    }

    [Theory]
    [InlineData(MorphTypeKind.Stem, MorphTypeKind.Stem)]
    [InlineData(MorphTypeKind.Root, MorphTypeKind.Stem)]
    [Trait("Category", "Integration")]
    public async Task FirstComponentAddedByAPerson_SyncsUnspecifiedAndStem(MorphTypeKind morphType, MorphTypeKind expected)
    {
        var userApi = MiniLcm.Tests.TestMiniLcmWrappers.CreateUserFacingWrappers().Apply(_fixture.CrdtApi, null!);
        await AddFirstComponentAndSync(userApi, morphType, ["Unspecified Complex Form"], expected);
    }

    private async Task AddFirstComponentAndSync(IMiniLcmApi api, MorphTypeKind morphType, string[] expectedTypes, MorphTypeKind expectedMorphType)
    {
        await _syncService.Import(_fixture.CrdtApi, _fixture.FwDataApi);
        var snapshot = await _fixture.RegenerateAndGetSnapshot();
        var complexForm = await api.CreateEntry(new() { LexemeForm = { { "en", "bloodshed" } }, MorphType = morphType });
        await _syncService.Sync(_fixture.CrdtApi, _fixture.FwDataApi, snapshot);
        snapshot = await _fixture.RegenerateAndGetSnapshot();
        var edited = complexForm.Copy();
        edited.Components = [ComplexFormComponent.FromEntries(edited, _testEntry)];
        await api.UpdateEntry(complexForm, edited);

        var sync = await _syncService.Sync(_fixture.CrdtApi, _fixture.FwDataApi, snapshot);
        var secondSync = await _syncService.Sync(_fixture.CrdtApi, _fixture.FwDataApi, await _fixture.RegenerateAndGetSnapshot());

        sync.CrdtChanges.Should().Be(0);
        secondSync.CrdtChanges.Should().Be(0);
        secondSync.FwdataChanges.Should().Be(0);
        foreach (var project in new IMiniLcmApi[] { _fixture.CrdtApi, _fixture.FwDataApi })
        {
            var entry = (await project.GetEntry(complexForm.Id))!;
            entry.Components.Should().ContainSingle();
            entry.ComplexFormTypes.Select(t => t.Name["en"]).Should().Equal(expectedTypes);
            entry.MorphType.Should().Be(expectedMorphType);
        }
    }

    [Fact]
    [Trait("Category", "Integration")]
    public async Task EntryWithoutAMorphType_StaysWithoutOne()
    {
        var crdtApi = _fixture.CrdtApi;
        var fwdataApi = _fixture.FwDataApi;
        await _syncService.Import(crdtApi, fwdataApi);
        var snapshot = await _fixture.RegenerateAndGetSnapshot();
        var entry = await crdtApi.CreateEntry(new()
        {
            LexemeForm = { { "en", "walk" } },
            MorphType = MorphTypeKind.Unknown,
            Senses = [new Sense { Gloss = { { "en", "go on foot" } } }],
        });

        await _syncService.Sync(crdtApi, fwdataApi, snapshot);
        var secondSync = await _syncService.Sync(crdtApi, fwdataApi, await _fixture.RegenerateAndGetSnapshot());

        fwdataApi.EntriesRepository.GetObject(entry.Id).LexemeFormOA.MorphTypeRA.Should().BeNull();
        (await fwdataApi.GetEntry(entry.Id))!.MorphType.Should().Be(MorphTypeKind.Unknown);
        (await crdtApi.GetEntry(entry.Id))!.MorphType.Should().Be(MorphTypeKind.Unknown);
        secondSync.CrdtChanges.Should().Be(0);
        secondSync.FwdataChanges.Should().Be(0);
    }

    [Fact]
    [Trait("Category", "Integration")]
    public async Task HomographNumbers_AreRightAfterADelete_WithoutASecondSync()
    {
        var crdtApi = _fixture.CrdtApi;
        var fwdataApi = _fixture.FwDataApi;

        // Import and establish sync baseline
        await _syncService.Import(crdtApi, fwdataApi);
        var projectSnapshot = await _fixture.RegenerateAndGetSnapshot();

        // Create two entries in CRDT with the same headword. Auto-assignment gives them (1, 2).
        var entry1 = await crdtApi.CreateEntry(new Entry
        {
            LexemeForm = { { "en", "homographtest" } },
        });
        var entry2 = await crdtApi.CreateEntry(new Entry
        {
            LexemeForm = { { "en", "homographtest" } },
        });
        entry1 = await crdtApi.GetEntry(entry1.Id) ?? throw new NullReferenceException();
        entry1.HomographNumber.Should().Be(1);
        entry2.HomographNumber.Should().Be(2);

        // Delete entry1 in CRDT
        await crdtApi.DeleteEntry(entry1.Id);

        // The one that is left has no number, at once
        (await crdtApi.GetEntry(entry2.Id))!.HomographNumber.Should().Be(0);

        await _syncService.Sync(crdtApi, fwdataApi, projectSnapshot);

        (await fwdataApi.GetEntry(entry2.Id))!.HomographNumber.Should().Be(0);
        (await crdtApi.GetEntry(entry2.Id))!.HomographNumber.Should().Be(0);
        projectSnapshot = await _fixture.RegenerateAndGetSnapshot();
        (await _syncService.Sync(crdtApi, fwdataApi, projectSnapshot)).Should().Be(new SyncResult(0, 0));
    }

    [Theory]
    [InlineData(EntrySyncTestsBase.ApiType.Crdt)]
    [InlineData(EntrySyncTestsBase.ApiType.FwData)]
    [Trait("Category", "Integration")]
    public async Task AddingAPictureToASenseInOneApiSyncsToTheOther(EntrySyncTestsBase.ApiType pictureOwner)
    {
        var crdtApi = _fixture.CrdtApi;
        var fwdataApi = _fixture.FwDataApi;
        IMiniLcmApi owningApi = pictureOwner == EntrySyncTestsBase.ApiType.Crdt ? crdtApi : fwdataApi;
        IMiniLcmApi otherApi = pictureOwner == EntrySyncTestsBase.ApiType.Crdt ? fwdataApi : crdtApi;
        await _syncService.Import(crdtApi, fwdataApi);
        var projectSnapshot = await _fixture.RegenerateAndGetSnapshot();

        var filename = "LinkedFiles/Pictures/apple.jpg";
        var path = Path.Join(Path.GetFullPath(fwdataApi.Project.ProjectFolder), filename);
        var mediaAdapter = _fixture.Services.GetRequiredService<IMediaAdapter>();

        var sense = _testEntry.Senses[0];
        var picture = new Picture
        {
            Id = Guid.NewGuid(),
            MediaUri = mediaAdapter.MediaUriFromPath(path, fwdataApi.Cache),
            Caption = new RichMultiString { { "en", new RichString("An apple") } },
        };
        await owningApi.CreatePicture(_testEntry.Id, sense.Id, picture);

        await _syncService.Sync(crdtApi, fwdataApi, projectSnapshot);

        var otherApiSense = await otherApi.GetSense(_testEntry.Id, sense.Id);
        otherApiSense.Should().NotBeNull();
        otherApiSense.Pictures.Should().HaveCount(1);
        otherApiSense.Pictures[0].Id.Should().Be(picture.Id);
        otherApiSense.Pictures[0].Caption["en"].Should().BeEquivalentTo(picture.Caption["en"]);
    }

    [Fact(Skip = "Two concurrent picture moves leave the picture in both CRDT senses, and FwData then flips between them every sync. Needs harmony#48; FW Lite can't reparent a picture yet.")]
    [Trait("Category", "Integration")]
    public async Task PictureMovedConcurrentlyToTwoSenses_SyncSettles()
    {
        var crdtApi = _fixture.CrdtApi;
        var fwdataApi = _fixture.FwDataApi;
        var senseA = _testEntry.Senses[0];
        var senseB = await fwdataApi.CreateSense(_testEntry.Id, new Sense { Gloss = { { "en", "b" } } });
        var senseC = await fwdataApi.CreateSense(_testEntry.Id, new Sense { Gloss = { { "en", "c" } } });
        var picture = await fwdataApi.CreatePicture(_testEntry.Id, senseA.Id,
            new Picture { Id = Guid.NewGuid(), MediaUri = new MediaUri(Guid.NewGuid(), "localhost") });
        await _syncService.Import(crdtApi, fwdataApi);
        var projectSnapshot = await _fixture.RegenerateAndGetSnapshot();

        // two clients moved the picture out of sense A, neither having seen the other's move
        var changeWriter = _fixture.Services.GetRequiredService<HarmonyChangeWriter>();
        foreach (var target in new[] { senseB.Id, senseC.Id })
        {
            await changeWriter.AddChanges([
                new RemoveSensePictureChange(picture.Id, senseA.Id),
                new CreateSensePictureChange(picture, target),
            ]);
        }

        await _syncService.Sync(crdtApi, fwdataApi, projectSnapshot);
        projectSnapshot = await _fixture.RegenerateAndGetSnapshot();
        var secondSync = await _syncService.Sync(crdtApi, fwdataApi, projectSnapshot);

        secondSync.FwdataChanges.Should().Be(0);
        secondSync.CrdtChanges.Should().Be(0);
    }

    [Theory]
    [InlineData(EntrySyncTestsBase.ApiType.Crdt)]
    [InlineData(EntrySyncTestsBase.ApiType.FwData)]
    [Trait("Category", "Integration")]
    public async Task PictureCaptionUpdateSyncsFromOneApiToTheOther(EntrySyncTestsBase.ApiType pictureOwner)
    {
        var crdtApi = _fixture.CrdtApi;
        var fwdataApi = _fixture.FwDataApi;
        IMiniLcmApi owningApi = pictureOwner == EntrySyncTestsBase.ApiType.Crdt ? crdtApi : fwdataApi;
        IMiniLcmApi otherApi = pictureOwner == EntrySyncTestsBase.ApiType.Crdt ? fwdataApi : crdtApi;

        var filename = "LinkedFiles/Pictures/apple.jpg";
        var path = Path.Join(Path.GetFullPath(fwdataApi.Project.ProjectFolder), filename);
        var mediaAdapter = _fixture.Services.GetRequiredService<IMediaAdapter>();

        // Arrange - create a picture in FwData before importing so both APIs see it
        var sense = _testEntry.Senses[0];
        var picture = new Picture
        {
            Id = Guid.NewGuid(),
            MediaUri = mediaAdapter.MediaUriFromPath(path, fwdataApi.Cache),
            Caption = new RichMultiString { { "en", new RichString("original caption") } },
        };
        await fwdataApi.CreatePicture(_testEntry.Id, sense.Id, picture);

        await _syncService.Import(crdtApi, fwdataApi);
        var projectSnapshot = await _fixture.RegenerateAndGetSnapshot();

        // Act - update caption in one API
        var pictureBefore = await owningApi.GetPicture(_testEntry.Id, sense.Id, picture.Id);
        pictureBefore.Should().NotBeNull();
        var pictureAfter = pictureBefore.Copy();
        pictureAfter.Caption = new RichMultiString { { "en", new RichString("updated caption") } };
        await owningApi.UpdatePicture(_testEntry.Id, sense.Id, pictureBefore, pictureAfter);

        await _syncService.Sync(crdtApi, fwdataApi, projectSnapshot);

        // Assert - other API should reflect the updated caption
        var otherPicture = await otherApi.GetPicture(_testEntry.Id, sense.Id, picture.Id);
        otherPicture.Should().NotBeNull();
        otherPicture.Caption["en"].Should().BeEquivalentTo(pictureAfter.Caption["en"]);
    }

    [Theory]
    [InlineData(EntrySyncTestsBase.ApiType.Crdt)]
    [InlineData(EntrySyncTestsBase.ApiType.FwData)]
    [Trait("Category", "Integration")]
    public async Task DeletingAPictureInOneApiSyncsToTheOther(EntrySyncTestsBase.ApiType pictureOwner)
    {
        var crdtApi = _fixture.CrdtApi;
        var fwdataApi = _fixture.FwDataApi;
        IMiniLcmApi owningApi = pictureOwner == EntrySyncTestsBase.ApiType.Crdt ? crdtApi : fwdataApi;
        IMiniLcmApi otherApi = pictureOwner == EntrySyncTestsBase.ApiType.Crdt ? fwdataApi : crdtApi;

        var filename = "LinkedFiles/Pictures/apple.jpg";
        var path = Path.Join(Path.GetFullPath(fwdataApi.Project.ProjectFolder), filename);
        var mediaAdapter = _fixture.Services.GetRequiredService<IMediaAdapter>();

        // Arrange - create a picture in FwData before importing so both APIs see it
        var sense = _testEntry.Senses[0];
        var picture = new Picture
        {
            Id = Guid.NewGuid(),
            MediaUri = mediaAdapter.MediaUriFromPath(path, fwdataApi.Cache),
            Caption = new RichMultiString { { "en", new RichString("a picture to delete") } },
        };
        await fwdataApi.CreatePicture(_testEntry.Id, sense.Id, picture);

        await _syncService.Import(crdtApi, fwdataApi);
        var projectSnapshot = await _fixture.RegenerateAndGetSnapshot();

        // verify picture arrived in CRDT after import
        var crdtSense = await crdtApi.GetSense(_testEntry.Id, sense.Id);
        crdtSense.Should().NotBeNull();
        crdtSense.Pictures.Should().HaveCount(1, "picture should have been imported");

        // Act - delete picture in owning API
        await owningApi.DeletePicture(_testEntry.Id, sense.Id, picture.Id);

        await _syncService.Sync(crdtApi, fwdataApi, projectSnapshot);

        // Assert - other API should no longer have the picture
        var otherApiSense = await otherApi.GetSense(_testEntry.Id, sense.Id);
        otherApiSense.Should().NotBeNull();
        otherApiSense.Pictures.Should().BeEmpty();
    }

    [Fact]
    [Trait("Category", "Integration")]
    public async Task InfixesNewInCrdtSharePosition()
    {
        var crdtApi = _fixture.CrdtApi;
        var fwdataApi = _fixture.FwDataApi;
        var environments = fwdataApi.Cache.LangProject.PhonologicalDataOA.EnvironmentsOS;
        IEnumerable<IPhEnvironment> PositionOf(Guid id) => ((IMoAffixAllomorph)fwdataApi.EntriesRepository.GetObject(id).LexemeFormOA).PositionRS;
        var old = await fwdataApi.CreateEntry(new Entry { LexemeForm = { { "en", "old" } }, MorphType = MorphTypeKind.Infix });
        UndoableUnitOfWorkHelper.DoUsingNewOrCurrentUOW("test", "undo test", fwdataApi.Cache.ActionHandlerAccessor, environments.Clear);
        await _syncService.Import(crdtApi, fwdataApi);
        var projectSnapshot = await _fixture.RegenerateAndGetSnapshot();

        var changed = old.Copy();
        changed.Note["en"] = new RichString("changed", "en");
        await crdtApi.UpdateEntry(old, changed);
        var um = await crdtApi.CreateEntry(new Entry { LexemeForm = { { "en", "um" } }, MorphType = MorphTypeKind.Infix });
        var ini = await crdtApi.CreateEntry(new Entry { LexemeForm = { { "en", "in" } }, MorphType = MorphTypeKind.Infix });
        await _syncService.Sync(crdtApi, fwdataApi, projectSnapshot);

        PositionOf(um.Id).Should().Equal(environments.Should().ContainSingle().Subject);
        PositionOf(ini.Id).Should().Equal(environments);
        PositionOf(old.Id).Should().BeEmpty("only new words get one");

        var secondSync = await _syncService.Sync(crdtApi, fwdataApi, await _fixture.RegenerateAndGetSnapshot());
        secondSync.CrdtChanges.Should().Be(0);
        secondSync.FwdataChanges.Should().Be(0);
        environments.Should().ContainSingle();
    }

    [Fact]
    [Trait("Category", "Integration")]
    public async Task CircumfixesNewInCrdtGetTheirParts()
    {
        var crdtApi = _fixture.CrdtApi;
        var fwdataApi = _fixture.FwDataApi;
        string?[] PartsOf(Guid id) => [.. fwdataApi.EntriesRepository.GetObject(id).AlternateFormsOS.Select(f => f.Form.VernacularDefaultWritingSystem.Text)];
        var old = await fwdataApi.CreateEntry(new Entry { LexemeForm = { { "en", "old- -one" } }, MorphType = MorphTypeKind.Circumfix });
        UndoableUnitOfWorkHelper.DoUsingNewOrCurrentUOW("test", "undo test", fwdataApi.Cache.ActionHandlerAccessor, () =>
        {
            var entry = fwdataApi.EntriesRepository.GetObject(old.Id);
            entry.AlternateFormsOS.Clear();
            entry.LexemeFormOA.IsAbstract = false;
        });
        await _syncService.Import(crdtApi, fwdataApi);
        var projectSnapshot = await _fixture.RegenerateAndGetSnapshot();

        var changed = old.Copy();
        changed.LexemeForm["en"] = "older- -one";
        await crdtApi.UpdateEntry(old, changed);
        var added = await crdtApi.CreateEntry(new Entry { LexemeForm = { { "en", "a- -b" } }, MorphType = MorphTypeKind.Circumfix });
        await _syncService.Sync(crdtApi, fwdataApi, projectSnapshot);

        PartsOf(added.Id).Should().Equal("a", "b");
        PartsOf(old.Id).Should().BeEmpty("only new words get them");
        fwdataApi.EntriesRepository.GetObject(old.Id).LexemeFormOA.IsAbstract.Should().BeFalse();

        var secondSync = await _syncService.Sync(crdtApi, fwdataApi, await _fixture.RegenerateAndGetSnapshot());
        secondSync.CrdtChanges.Should().Be(0);
        secondSync.FwdataChanges.Should().Be(0);
        (await crdtApi.GetEntry(added.Id))!.MorphType.Should().Be(MorphTypeKind.Circumfix);
    }

    /// <summary>Lite doesn't know the parts, so nothing it or FieldWorks does with the word may touch them or look like a difference</summary>
    [Fact]
    [Trait("Category", "Integration")]
    public async Task PartsOfACircumfix_StayAsTheyAreInLaterSyncs()
    {
        var crdtApi = _fixture.CrdtApi;
        var fwdataApi = _fixture.FwDataApi;
        await _syncService.Import(crdtApi, fwdataApi);
        var snapshot = await _fixture.RegenerateAndGetSnapshot();
        var added = await crdtApi.CreateEntry(new Entry { LexemeForm = { { "en", "ke\u0301- -b" } }, MorphType = MorphTypeKind.Circumfix });
        await Sync();
        var lexEntry = fwdataApi.EntriesRepository.GetObject(added.Id);
        var parts = lexEntry.AlternateFormsOS.ToArray();
        parts.Should().HaveCount(2);

        var before = (await crdtApi.GetEntry(added.Id))!;
        var after = before.Copy();
        after.LexemeForm["en"] = "c- -d";
        after.CitationForm["en"] = "shown";
        await crdtApi.UpdateEntry(before, after);
        (await Sync()).CrdtChanges.Should().Be(0);
        UndoableUnitOfWorkHelper.DoUsingNewOrCurrentUOW("test", "undo test", fwdataApi.Cache.ActionHandlerAccessor, () =>
            parts[0].Form.SetVernacularDefaultWritingSystem("in FieldWorks"));

        (await Sync()).Should().Be(new SyncResult(0, 0));
        lexEntry.AlternateFormsOS.Should().Equal(parts);
        lexEntry.LexemeFormOA.Form.VernacularDefaultWritingSystem.Text.Should().Be("c- -d");
        lexEntry.LexemeFormOA.IsAbstract.Should().BeTrue();
        await crdtApi.DeleteEntry(added.Id);
        await Sync();
        parts.Should().AllSatisfy(p => p.IsValidObject.Should().BeFalse());

        async Task<SyncResult> Sync()
        {
            var result = await _syncService.Sync(crdtApi, fwdataApi, snapshot);
            snapshot = await _fixture.RegenerateAndGetSnapshot();
            return result;
        }
    }
}
