using FwDataMiniLcmBridge.Api;
using FwLiteProjectSync.Tests.Fixtures;
using LcmCrdt;
using LcmCrdt.Tests;
using Microsoft.Extensions.DependencyInjection;
using MiniLcm;
using MiniLcm.Models;
using MiniLcm.SyncHelpers;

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
}
