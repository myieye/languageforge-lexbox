using FwLiteProjectSync.Tests.Fixtures;
using MiniLcm;
using MiniLcm.Models;
using MiniLcm.SyncHelpers;
using Xunit.Abstractions;

namespace FwLiteProjectSync.Tests;

/// <summary>
/// Investigation only: a FW Lite client adds a component pointing at a sense under its old entry,
/// concurrently with FLEx moving that sense to another entry. These fail today (sync throws).
/// </summary>
public class StaleComponentAfterSenseMoveSyncTests(SyncFixture fixture, ITestOutputHelper output) : IClassFixture<SyncFixture>, IAsyncLifetime
{
    private readonly Guid _senseId = Guid.NewGuid();
    private readonly Entry _oldEntry = new() { Id = Guid.NewGuid(), LexemeForm = { { "en", "old" } } };
    private readonly Entry _newEntry = new() { Id = Guid.NewGuid(), LexemeForm = { { "en", "new" } } };
    private readonly Entry _complexForm = new() { Id = Guid.NewGuid(), LexemeForm = { { "en", "complex" } } };

    public async Task InitializeAsync()
    {
        fixture.DeleteSyncSnapshot();
        _oldEntry.Senses = [new Sense { Id = _senseId, Gloss = { { "en", "moving" } } }];
        await fixture.FwDataApi.CreateEntry(_oldEntry);
        await fixture.FwDataApi.CreateEntry(_newEntry);
        await fixture.FwDataApi.CreateEntry(_complexForm);
    }

    public async Task DisposeAsync()
    {
        await foreach (var entry in fixture.FwDataApi.GetAllEntries())
            await fixture.FwDataApi.DeleteEntry(entry.Id);
        if ((await fixture.CrdtApi.GetWritingSystems()).Vernacular.Length > 0)
        {
            foreach (var entry in await fixture.CrdtApi.GetAllEntries().ToArrayAsync())
                await fixture.CrdtApi.DeleteEntry(entry.Id);
        }
        fixture.DeleteSyncSnapshot();
    }

    private async Task MoveSenseInFwData() =>
        await fixture.FwDataApi.MoveSense(_newEntry.Id, _senseId, new BetweenPosition(null, null), MoveKind.Reparent);

    private async Task AddStaleComponentInCrdt() =>
        await fixture.CrdtApi.CreateComplexFormComponent(ComplexFormComponent.FromEntries(_complexForm, _oldEntry, _senseId));

    private async Task<Exception?> TrySync(ProjectSnapshot snapshot, string label)
    {
        try
        {
            var result = await fixture.SyncService.Sync(fixture.CrdtApi, fixture.FwDataApi, snapshot);
            output.WriteLine($"{label}: ok, crdt changes {result.CrdtChanges}, fwdata changes {result.FwdataChanges}");
            return null;
        }
        catch (Exception e)
        {
            output.WriteLine($"{label}: threw {e}");
            return e;
        }
    }

    private async Task Dump(string label)
    {
        var crdt = (await fixture.CrdtApi.GetEntry(_complexForm.Id))!;
        var fwdata = (await fixture.FwDataApi.GetEntry(_complexForm.Id))!;
        output.WriteLine($"{label}: old={_oldEntry.Id} new={_newEntry.Id} sense={_senseId}");
        output.WriteLine($"{label}: crdt components: {string.Join(" | ", crdt.Components)}");
        output.WriteLine($"{label}: fwdata components: {string.Join(" | ", fwdata.Components)}");
    }

    private async Task AssertRepaired()
    {
        foreach (var api in new IMiniLcmApi[] { fixture.CrdtApi, fixture.FwDataApi })
        {
            var component = (await api.GetEntry(_complexForm.Id))!.Components.Should().ContainSingle().Subject;
            component.ComponentSenseId.Should().Be(_senseId);
            component.ComponentEntryId.Should().Be(_newEntry.Id);
        }
    }

    [Fact]
    [Trait("Category", "Integration")]
    public async Task ComponentAddedInCrdtBeforeTheSyncThatMovesItsSense_SyncDoesNotThrow()
    {
        await fixture.SyncService.Import(fixture.CrdtApi, fixture.FwDataApi);
        var snapshot = await fixture.RegenerateAndGetSnapshot();

        await MoveSenseInFwData();
        await AddStaleComponentInCrdt();

        var first = await TrySync(snapshot, "first sync");
        await Dump("after first sync");
        var retry = await TrySync(snapshot, "retry");
        await Dump("after retry");

        first.Should().BeNull();
        retry.Should().BeNull();
        await AssertRepaired();
    }

    [Fact]
    [Trait("Category", "Integration")]
    public async Task ComponentAddedInCrdtAfterTheSyncThatMovedItsSense_SyncDoesNotThrow()
    {
        await fixture.SyncService.Import(fixture.CrdtApi, fixture.FwDataApi);
        var snapshot = await fixture.RegenerateAndGetSnapshot();

        await MoveSenseInFwData();
        await fixture.SyncService.Sync(fixture.CrdtApi, fixture.FwDataApi, snapshot);
        snapshot = await fixture.RegenerateAndGetSnapshot();
        await AddStaleComponentInCrdt();
        await Dump("before sync");

        var first = await TrySync(snapshot, "first sync");
        await Dump("after first sync");
        var retry = await TrySync(snapshot, "retry");
        await Dump("after retry");

        first.Should().BeNull();
        retry.Should().BeNull();
        await AssertRepaired();
    }
}
