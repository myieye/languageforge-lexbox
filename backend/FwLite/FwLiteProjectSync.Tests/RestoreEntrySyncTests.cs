using FwDataMiniLcmBridge.Api;
using FwLiteProjectSync.Tests.Fixtures;
using LcmCrdt;
using LcmCrdt.Tests;
using Microsoft.Extensions.DependencyInjection;
using MiniLcm;
using MiniLcm.Models;
using MiniLcm.SyncHelpers;
using SIL.Harmony;
using SIL.LCModel;
using SIL.LCModel.Infrastructure;

namespace FwLiteProjectSync.Tests;

public class RestoreEntrySyncTests : IAsyncLifetime
{
    private readonly SyncFixture _fixture = new();
    private IMiniLcmApi Crdt => _fixture.CrdtApi;
    private FwDataMiniLcmApi FwData => _fixture.FwDataApi;

    public Task InitializeAsync() => _fixture.InitializeAsync();
    public Task DisposeAsync() => _fixture.DisposeAsync();

    private async Task<Guid> CreateSyncedEntry()
    {
        var component = await FwData.CreateEntry(new Entry { LexemeForm = { ["en"] = "apple" } });
        var main = await FwData.CreateEntry(new Entry { LexemeForm = { ["en"] = "ananas" }, Senses = [new Sense { Gloss = { ["en"] = "main" } }] });
        var variant = await FwData.CreateEntry(new Entry { LexemeForm = { ["en"] = "pine-apple" } });
        var type = await FwData.GetVariantTypes().FirstOrDefaultAsync()
            ?? await FwData.CreateVariantType(new VariantType { Id = Guid.NewGuid(), Name = new() { ["en"] = "Spelling" } });
        var id = Guid.NewGuid();
        await FwData.CreateEntry(new Entry
        {
            Id = id,
            LexemeForm = { ["en"] = "pineapple" },
            Note = { ["en"] = new RichString("note", "en") },
            Senses =
            [
                new Sense
                {
                    Gloss = { ["en"] = "fruit" },
                    ExampleSentences = [new ExampleSentence { Sentence = { ["en"] = new RichString("example", "en") } }]
                }
            ],
            Components = [new() { ComplexFormEntryId = id, ComponentEntryId = component.Id }],
            VariantOf = [NewVariant(id, main.Id, main.Senses[0].Id)],
            Variants = [NewVariant(variant.Id, id)],
        });
        (await FwData.GetEntry(id)).Should().Match<Entry>(e => e.VariantOf.Count == 1 && e.Variants.Count == 1);
        await _fixture.SyncService.Import(Crdt, FwData);
        (await Sync()).Should().Be((0, 0));
        return id;

        Variant NewVariant(Guid variantId, Guid mainId, Guid? mainSenseId = null) => new()
        {
            VariantEntryId = variantId,
            MainEntryId = mainId,
            MainSenseId = mainSenseId,
            Types = [type.ToRef()],
            HideMinorEntry = true,
            Comment = { ["en"] = new RichString("comment", "en") },
        };
    }

    private async Task<(int CrdtChanges, int FwDataChanges)> Sync()
    {
        var result = await _fixture.SyncService.Sync(Crdt, FwData, await _fixture.RegenerateAndGetSnapshot());
        return (result.CrdtChanges, result.FwdataChanges);
    }

    private async Task Restore(Guid id) =>
        (await _fixture.Services.GetRequiredService<EntryRestoreService>().RestoreEntry(id)).LeftOut.Should().BeEmpty();

    private async Task AssertBothHave(Guid id, Entry expected)
    {
        (await Crdt.GetEntry(id)).Should().BeEquivalentTo(expected, SyncTests.SyncExclusions);
        (await FwData.GetEntry(id)).Should().BeEquivalentTo(expected, SyncTests.SyncExclusions);
    }

    [Fact]
    public async Task RestoredBeforeTheSync_FieldWorksNeverNotices()
    {
        var id = await CreateSyncedEntry();
        var before = (await FwData.GetEntry(id))!;
        var snapshot = await _fixture.RegenerateAndGetSnapshot();

        await Crdt.DeleteEntry(id);
        await Restore(id);
        var result = await _fixture.SyncService.Sync(Crdt, FwData, snapshot);

        result.CrdtChanges.Should().Be(0);
        result.FwdataChanges.Should().Be(0);
        await AssertBothHave(id, before);
    }

    [Fact]
    public async Task RestoredAfterTheSync_ComesBackInFieldWorks()
    {
        var id = await CreateSyncedEntry();
        var before = (await FwData.GetEntry(id))!;
        var snapshot = await _fixture.RegenerateAndGetSnapshot();
        await Crdt.DeleteEntry(id);
        await _fixture.SyncService.Sync(Crdt, FwData, snapshot);
        (await FwData.GetEntry(id)).Should().BeNull();
        snapshot = await _fixture.RegenerateAndGetSnapshot();

        await Restore(id);
        await _fixture.SyncService.Sync(Crdt, FwData, snapshot);

        await AssertBothHave(id, before);
        (await Sync()).Should().Be((0, 0));
    }

    /// <summary>FieldWorks keeps the reference of a variant whose main entry is deleted. The restored link must fill it, not stand beside it</summary>
    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task AMainEntryOfAVariant_ComesBackInTheSameReference(bool deletedInFieldWorks, bool ofSense)
    {
        await CreateSyncedEntry();
        var main = await FwData.CreateEntry(new() { LexemeForm = { { "en", "main" } }, Senses = [new Sense { Gloss = { { "en", "main" } } }] });
        var variant = await FwData.CreateEntry(new() { LexemeForm = { { "en", "variant" } } });
        await FwData.CreateVariant(Variant.FromEntries(variant, main, ofSense ? main.Senses[0].Id : null) with
        {
            Types = [new() { Id = LexEntryTypeTags.kguidLexTypFreeVar }],
            HideMinorEntry = true,
            Comment = new() { { "en", new RichString("a comment", "en") } }
        });
        await _fixture.SyncService.Sync(Crdt, FwData, await _fixture.RegenerateAndGetSnapshot());
        var snapshot = await _fixture.RegenerateAndGetSnapshot();
        var lexVariant = FwData.EntriesRepository.GetObject(variant.Id);
        var reference = lexVariant.EntryRefsOS.Single();

        if (deletedInFieldWorks)
            UndoableUnitOfWorkHelper.DoUsingNewOrCurrentUOW("Do", "Undo", FwData.Cache.ActionHandlerAccessor, () => FwData.EntriesRepository.GetObject(main.Id).Delete());
        else await Crdt.DeleteEntry(main.Id);
        await _fixture.SyncService.Sync(Crdt, FwData, snapshot);
        snapshot = await _fixture.RegenerateAndGetSnapshot();
        lexVariant.EntryRefsOS.Should().Equal(reference);
        reference.ComponentLexemesRS.Should().BeEmpty();
        await Restore(main.Id);
        await _fixture.SyncService.Sync(Crdt, FwData, snapshot);

        lexVariant.EntryRefsOS.Should().Equal(reference);
        reference.ComponentLexemesRS.Should().ContainSingle(c => c.Guid == (ofSense ? main.Senses[0].Id : main.Id));
        reference.VariantEntryTypesRS.Should().ContainSingle();
        reference.Summary.AnalysisDefaultWritingSystem.Text.Should().Be("a comment");
        reference.HideMinorEntry.Should().Be(1);
        (await Sync()).Should().Be((0, 0));
    }

    [Fact]
    public async Task DeletedInFieldWorks_RestoredInLite_ComesBackInFieldWorks()
    {
        var id = await CreateSyncedEntry();
        var before = (await FwData.GetEntry(id))!;
        var snapshot = await _fixture.RegenerateAndGetSnapshot();
        await FwData.DeleteEntry(id);
        await _fixture.SyncService.Sync(Crdt, FwData, snapshot);
        (await Crdt.GetEntry(id)).Should().BeNull();
        snapshot = await _fixture.RegenerateAndGetSnapshot();

        await Restore(id);
        await _fixture.SyncService.Sync(Crdt, FwData, snapshot);

        await AssertBothHave(id, before);
        (await Sync()).Should().Be((0, 0));
    }

    [Fact]
    public async Task EditedInFieldWorksWhileDeletedInLite_TheEditIsRestored()
    {
        var id = await CreateSyncedEntry();
        var snapshot = await _fixture.RegenerateAndGetSnapshot();
        await Crdt.DeleteEntry(id);
        await FwData.UpdateEntry(id, new UpdateObjectInput<Entry>().Set(e => e.CitationForm["en"], "edited in FieldWorks"));
        var edited = (await FwData.GetEntry(id))!;
        await _fixture.SyncService.Sync(Crdt, FwData, snapshot);
        (await FwData.GetEntry(id)).Should().BeNull();
        snapshot = await _fixture.RegenerateAndGetSnapshot();

        await Restore(id);
        await _fixture.SyncService.Sync(Crdt, FwData, snapshot);

        await AssertBothHave(id, edited);
    }

    [Fact]
    public async Task PartsChangedInFieldWorksWhileDeletedInLite_AreRestored()
    {
        var target = await FwData.CreateEntry(new Entry { LexemeForm = { ["en"] = "banana" } });
        var id = await CreateSyncedEntry();
        var fruit = (await FwData.GetEntry(id))!.Senses[0];
        var removed = await FwData.CreateSense(id, new Sense { Gloss = { ["en"] = "removed" } });
        var moved = await FwData.CreateSense(id, new Sense { Gloss = { ["en"] = "moved" } });
        await Sync();
        var snapshot = await _fixture.RegenerateAndGetSnapshot();

        await Crdt.DeleteEntry(id);
        await FwData.UpdateSense(id, fruit.Id, new UpdateObjectInput<Sense>().Set(s => s.Gloss["en"], "edited"));
        await FwData.CreateSense(id, new Sense { Gloss = { ["en"] = "added" } });
        await FwData.DeleteSense(id, removed.Id);
        await FwData.MoveSense(target.Id, moved.Id, new BetweenPosition(null, null), MoveKind.Reparent);
        var (edited, targetEdited) = ((await FwData.GetEntry(id))!, (await FwData.GetEntry(target.Id))!);
        await _fixture.SyncService.Sync(Crdt, FwData, snapshot);
        await Sync();
        snapshot = await _fixture.RegenerateAndGetSnapshot();

        await Restore(id);
        await _fixture.SyncService.Sync(Crdt, FwData, snapshot);

        await AssertBothHave(id, edited);
        await AssertBothHave(target.Id, targetEdited);
        (await Sync()).Should().Be((0, 0));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AddedInFieldWorksWhileDeletedInLite_IsRestoredInItsPlace(bool last)
    {
        var id = await CreateSyncedEntry();
        await FwData.CreateSense(id, new Sense { Gloss = { ["en"] = "second" } });
        var first = (await FwData.GetEntry(id))!.Senses[0];
        await FwData.CreateExampleSentence(id, first.Id, new ExampleSentence { Sentence = { ["en"] = new RichString("example 2", "en") } });
        await Sync();
        var before = (await FwData.GetEntry(id))!;
        var snapshot = await _fixture.RegenerateAndGetSnapshot();
        await Crdt.DeleteEntry(id);
        var (senses, examples) = (before.Senses, before.Senses[0].ExampleSentences);
        for (var i = 0; i < 2; i++)
        {
            await FwData.CreateSense(id, new Sense { Gloss = { ["en"] = $"added {i}" } }, last ? new(senses[^1].Id, null) : new(senses[0].Id, senses[1].Id));
            await FwData.CreateExampleSentence(id, first.Id, new ExampleSentence { Sentence = { ["en"] = new RichString($"added {i}", "en") } },
                last ? new(examples[^1].Id, null) : new(examples[0].Id, examples[1].Id));
        }
        var edited = (await FwData.GetEntry(id))!;
        await _fixture.SyncService.Sync(Crdt, FwData, snapshot);
        snapshot = await _fixture.RegenerateAndGetSnapshot();

        await Restore(id);
        await _fixture.SyncService.Sync(Crdt, FwData, snapshot);

        foreach (var restored in new[] { await Crdt.GetEntry(id), await FwData.GetEntry(id) })
        {
            restored!.Senses.Select(s => s.Id).Should().Equal(edited.Senses.Select(s => s.Id));
            restored.Senses[0].ExampleSentences.Select(e => e.Id).Should().Equal(edited.Senses[0].ExampleSentences.Select(e => e.Id));
        }
        (await Sync()).Should().Be((0, 0));
    }

    [Fact]
    public async Task ReorderedInFieldWorksWhileDeletedInLite_IsRestoredInTheNewOrder()
    {
        var id = await CreateSyncedEntry();
        var first = (await FwData.GetEntry(id))!.Senses[0];
        var second = await FwData.CreateSense(id, new Sense { Gloss = { ["en"] = "second" } });
        var example = await FwData.CreateExampleSentence(id, first.Id, new ExampleSentence { Sentence = { ["en"] = new RichString("example 2", "en") } });
        await Sync();
        var snapshot = await _fixture.RegenerateAndGetSnapshot();
        await Crdt.DeleteEntry(id);
        await FwData.MoveSense(id, first.Id, new(second.Id, null));
        await FwData.MoveExampleSentence(id, first.Id, first.ExampleSentences[0].Id, new(example.Id, null));
        var edited = (await FwData.GetEntry(id))!;
        await _fixture.SyncService.Sync(Crdt, FwData, snapshot);
        snapshot = await _fixture.RegenerateAndGetSnapshot();

        await Restore(id);
        await _fixture.SyncService.Sync(Crdt, FwData, snapshot);

        foreach (var restored in new[] { await Crdt.GetEntry(id), await FwData.GetEntry(id) })
        {
            restored!.Senses.Select(s => s.Id).Should().Equal(second.Id, first.Id);
            restored.Senses[1].ExampleSentences.Select(e => e.Id).Should().Equal(edited.Senses[1].ExampleSentences.Select(e => e.Id));
        }
        (await Sync()).Should().Be((0, 0));
    }

    // The deleted entry has components and is one itself: in both lists FieldWorks adds a component or moves one
    [Theory]
    [InlineData(true, true)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(false, false)]
    public async Task ComponentsChangedInFieldWorksWhileDeletedInLite_AreRestoredInTheirPlace(bool add, bool toItsOwn)
    {
        var words = new List<Entry>();
        foreach (var form in new[] { "a", "b", "c", "new" }) words.Add(await FwData.CreateEntry(new Entry { LexemeForm = { ["en"] = form } }));
        var id = Guid.NewGuid();
        await FwData.CreateEntry(new Entry { Id = id, LexemeForm = { ["en"] = "deleted" }, Components = [.. words.Take(3).Select(w => Link(id, w.Id))] });
        var complexFormId = Guid.NewGuid();
        await FwData.CreateEntry(new Entry
        {
            Id = complexFormId,
            LexemeForm = { ["en"] = "complex form" },
            Components = [Link(complexFormId, words[0].Id), Link(complexFormId, id), Link(complexFormId, words[2].Id)],
        });
        await _fixture.SyncService.Import(Crdt, FwData);
        var snapshot = await _fixture.RegenerateAndGetSnapshot();
        await Crdt.DeleteEntry(id);
        var changedId = toItsOwn ? id : complexFormId;
        var components = (await FwData.GetEntry(changedId))!.Components;
        if (add) await FwData.CreateComplexFormComponent(Link(changedId, words[3].Id), new(components[1], components[2]));
        else await FwData.MoveComplexFormComponent(components[0], new(components[1], components[2]));
        var expected = (await FwData.GetEntry(changedId))!.Components.Select(c => c.ComponentEntryId).ToArray();
        await _fixture.SyncService.Sync(Crdt, FwData, snapshot);
        snapshot = await _fixture.RegenerateAndGetSnapshot();

        await Restore(id);
        await _fixture.SyncService.Sync(Crdt, FwData, snapshot);

        foreach (var restored in new[] { await Crdt.GetEntry(changedId), await FwData.GetEntry(changedId) })
            restored!.Components.Select(c => c.ComponentEntryId).Should().Equal(expected);
        (await Sync()).Should().Be((0, 0));

        static ComplexFormComponent Link(Guid complexFormId, Guid componentId) => new() { ComplexFormEntryId = complexFormId, ComponentEntryId = componentId };
    }

    [Fact]
    public async Task LinkedSenseMovedInFieldWorks_RestoredByADeviceThatHasntHeardOfIt_DoesNotBlockTheSync()
    {
        var target = await FwData.CreateEntry(new Entry { LexemeForm = { ["en"] = "target" } });
        var component = await FwData.CreateEntry(new Entry { LexemeForm = { ["en"] = "component" }, Senses = [new Sense { Gloss = { ["en"] = "moves" } }] });
        var (complexFormId, senseId) = (Guid.NewGuid(), component.Senses[0].Id);
        await FwData.CreateEntry(new Entry
        {
            Id = complexFormId,
            LexemeForm = { ["en"] = "complex form" },
            Components = [new() { ComplexFormEntryId = complexFormId, ComponentEntryId = component.Id, ComponentSenseId = senseId }],
        });
        await _fixture.SyncService.Import(Crdt, FwData);
        var snapshot = await _fixture.RegenerateAndGetSnapshot();
        await using var device = MiniLcmApiFixture.Create(seedWs: false);
        await device.InitializeAsync();
        var server = _fixture.Services.GetRequiredService<DataModel>();
        await device.DataModel.SyncWith(server);
        await device.Api.DeleteEntry(complexFormId);
        await device.DataModel.SyncWith(server);
        await FwData.MoveSense(target.Id, senseId, new BetweenPosition(null, null), MoveKind.Reparent);
        await _fixture.SyncService.Sync(Crdt, FwData, snapshot);
        snapshot = await _fixture.RegenerateAndGetSnapshot();

        await device.GetService<EntryRestoreService>().RestoreEntry(complexFormId);
        await device.DataModel.SyncWith(server);
        await _fixture.SyncService.Sync(Crdt, FwData, snapshot);

        await Sync();
        foreach (var api in new IMiniLcmApi[] { Crdt, FwData })
        {
            var link = (await api.GetEntry(complexFormId))!.Components.Should().ContainSingle().Subject;
            (link.ComponentEntryId, link.ComponentSenseId).Should().Be((target.Id, senseId));
        }
        (await Sync()).Should().Be((0, 0));
    }

    [Fact]
    public async Task LinkedSenseMovedInFieldWorksWhileDeletedInLite_DoesNotBlockTheSync()
    {
        var target = await FwData.CreateEntry(new Entry { LexemeForm = { ["en"] = "target" } });
        var component = await FwData.CreateEntry(new Entry { LexemeForm = { ["en"] = "component" }, Senses = [new Sense { Gloss = { ["en"] = "moves" } }] });
        var (complexFormId, senseId) = (Guid.NewGuid(), component.Senses[0].Id);
        await FwData.CreateEntry(new Entry
        {
            Id = complexFormId,
            LexemeForm = { ["en"] = "complex form" },
            Components = [new() { ComplexFormEntryId = complexFormId, ComponentEntryId = component.Id, ComponentSenseId = senseId }],
        });
        await _fixture.SyncService.Import(Crdt, FwData);
        var snapshot = await _fixture.RegenerateAndGetSnapshot();
        await Crdt.DeleteEntry(component.Id);
        await FwData.MoveSense(target.Id, senseId, new BetweenPosition(null, null), MoveKind.Reparent);
        var expected = (await FwData.GetEntry(complexFormId))!;
        await _fixture.SyncService.Sync(Crdt, FwData, snapshot);
        snapshot = await _fixture.RegenerateAndGetSnapshot();

        await Restore(component.Id);
        await _fixture.SyncService.Sync(Crdt, FwData, snapshot);

        await AssertBothHave(complexFormId, expected);
        (await Sync()).Should().Be((0, 0));
    }

    [Fact]
    public async Task RestoredWithoutTheSyncsResult_WhatFieldWorksAddedAndMovedInComesBack()
    {
        var id = await CreateSyncedEntry();
        var other = await FwData.CreateEntry(new Entry
        {
            LexemeForm = { ["en"] = "other" },
            Senses = [new Sense { Gloss = { ["en"] = "moved in" } }, new Sense { Gloss = { ["en"] = "stays" } }],
        });
        await Sync();
        var snapshot = await _fixture.RegenerateAndGetSnapshot();
        var server = _fixture.Services.GetRequiredService<DataModel>();
        await using var device = MiniLcmApiFixture.Create(seedWs: false);
        await device.InitializeAsync();
        await device.DataModel.SyncWith(server);

        await device.Api.DeleteEntry(id);
        await device.DataModel.SyncWith(server);
        await FwData.CreateSense(id, new Sense
        {
            Gloss = { ["en"] = "added" },
            ExampleSentences = [new ExampleSentence { Sentence = { ["en"] = new RichString("added too", "en") } }],
        });
        await FwData.MoveSense(id, other.Senses[0].Id, new BetweenPosition(null, null), MoveKind.Reparent);
        var expected = (await FwData.GetEntry(id))!;
        expected.Senses.Should().HaveCount(3);
        await _fixture.SyncService.Sync(Crdt, FwData, snapshot);
        (await FwData.GetEntry(id)).Should().BeNull();
        snapshot = await _fixture.RegenerateAndGetSnapshot();

        var restore = device.GetService<EntryRestoreService>();
        await restore.RestoreEntry(id);
        await device.DataModel.SyncWith(server);
        (await restore.RestoreLateParts()).Should().Equal(id);
        await device.DataModel.SyncWith(server);
        await _fixture.SyncService.Sync(Crdt, FwData, snapshot);

        await AssertBothHave(id, expected);
        (await FwData.GetEntry(other.Id))!.Senses.Should().ContainSingle();
        (await Sync()).Should().Be((0, 0));
    }

    /// <summary>
    /// A device that was offline moves something into the entry, and only that arrives after the restore. Until a device of the author has brought it back,
    /// FwHeadless must not take it for deleted: FieldWorks still has it where it was, and knows more about it than FW Lite.
    /// </summary>
    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task MovedIntoARestoredEntryByAnotherDevice_IsNeverDeletedInFieldWorks(bool isExample, bool authorComesBackLater)
    {
        var id = await CreateSyncedEntry();
        var sense = new Sense { Id = Guid.NewGuid(), Gloss = { ["en"] = "moved in" }, ExampleSentences = [new ExampleSentence { Id = Guid.NewGuid(), Sentence = { ["en"] = new RichString("example", "en") } }] };
        var other = await FwData.CreateEntry(new Entry { LexemeForm = { ["en"] = "other" }, Senses = [sense] });
        var into = (await FwData.GetEntry(id))!.Senses[0].Id;
        await Sync();
        var snapshot = await _fixture.RegenerateAndGetSnapshot();
        var server = _fixture.Services.GetRequiredService<DataModel>();
        await using var restorer = MiniLcmApiFixture.Create(seedWs: false);
        await restorer.InitializeAsync();
        await using var offline = MiniLcmApiFixture.Create(seedWs: false);
        await offline.InitializeAsync();
        await offline.DataModel.SyncWith(server);
        if (isExample) await offline.Api.MoveExampleSentence(id, into, sense.ExampleSentences[0].Id, new(null, null), MoveKind.Reparent);
        else await offline.Api.MoveSense(id, sense.Id, new(null, null), MoveKind.Reparent);
        var inFieldWorks = FwData.Cache.ServiceLocator.GetObject(isExample ? sense.ExampleSentences[0].Id : sense.Id);

        await FwData.DeleteEntry(id);
        await _fixture.SyncService.Sync(Crdt, FwData, snapshot);
        snapshot = await _fixture.RegenerateAndGetSnapshot();
        await restorer.DataModel.SyncWith(server);
        await restorer.GetService<EntryRestoreService>().RestoreEntry(id);
        await restorer.DataModel.SyncWith(server);
        await offline.DataModel.SyncWith(server);
        await _fixture.SyncService.Sync(Crdt, FwData, snapshot);

        inFieldWorks.IsValidObject.Should().BeTrue("nobody deleted it");
        if (authorComesBackLater)
        {
            await offline.GetService<EntryRestoreService>().RestoreLateParts();
            await offline.DataModel.SyncWith(server);
            await Sync();
        }
        inFieldWorks.IsValidObject.Should().BeTrue("nobody deleted it");
        foreach (var api in new[] { Crdt, FwData })
        {
            var restored = (await api.GetEntry(id))!;
            if (isExample) restored.Senses.Single().ExampleSentences.Should().HaveCount(2).And.ContainSingle(e => e.Id == inFieldWorks.Guid);
            else restored.Senses.Should().HaveCount(2).And.ContainSingle(s => s.Id == inFieldWorks.Guid);
            (await api.GetEntry(other.Id))!.Senses.Sum(s => s.ExampleSentences.Count).Should().Be(0);
        }
        (await Sync()).Should().Be((0, 0));
    }
}
