using FluentAssertions.Execution;
using FwLiteProjectSync.Tests.Fixtures;
using LexCore.Sync;
using MiniLcm;
using MiniLcm.Models;

namespace FwLiteProjectSync.Tests;

/// <summary>
/// LCM renumbers homographs whenever a headword or morph type changes, but CRDT only numbers new entries,
/// so FwData's corrected numbers come back to CRDT one sync later.
/// </summary>
public class HomographSyncTests(SyncFixture fixture) : IClassFixture<SyncFixture>, IAsyncLifetime
{
    private readonly CrdtFwdataProjectSyncService _syncService = fixture.SyncService;

    public Task InitializeAsync()
    {
        fixture.DeleteSyncSnapshot();
        return Task.CompletedTask;
    }

    public async Task DisposeAsync()
    {
        await foreach (var entry in fixture.FwDataApi.GetAllEntries()) await fixture.FwDataApi.DeleteEntry(entry.Id);
        if ((await fixture.CrdtApi.GetWritingSystems()).Vernacular.Length > 0)
        {
            foreach (var entry in await fixture.CrdtApi.GetAllEntries().ToArrayAsync()) await fixture.CrdtApi.DeleteEntry(entry.Id);
        }
        fixture.DeleteSyncSnapshot();
    }

    [Fact]
    [Trait("Category", "Integration")]
    public async Task EditingLexemeFormOfHomographInCrdt_DoesNotEcho()
    {
        var (snapshot, a, b, c) = await CreateSyncedHomographs("run");

        await EditInCrdt(a.Id, e => e.LexemeForm["en"] = "jog");
        var secondSync = await SyncTwice(snapshot);

        (await fixture.FwDataApi.GetEntry(a.Id))!.LexemeForm["en"].Should().Be("jog");

        await AssertHomographNumbersMatch(secondSync, a.Id, b.Id, c.Id);
    }

    [Fact]
    [Trait("Category", "Integration")]
    public async Task EditingCitationFormOfHomographInCrdt_DoesNotEcho()
    {
        var (snapshot, a, b, c) = await CreateSyncedHomographs("run");

        await EditInCrdt(b.Id, e => e.CitationForm["en"] = "sprint");
        var secondSync = await SyncTwice(snapshot);

        (await fixture.FwDataApi.GetEntry(b.Id))!.CitationForm["en"].Should().Be("sprint");

        await AssertHomographNumbersMatch(secondSync, a.Id, b.Id, c.Id);
    }

    [Fact]
    [Trait("Category", "Integration")]
    public async Task DeletingMiddleHomographInCrdt_DoesNotEcho()
    {
        var (snapshot, a, b, c) = await CreateSyncedHomographs("run");

        await fixture.CrdtApi.DeleteEntry(b.Id);
        var secondSync = await SyncTwice(snapshot);

        (await fixture.FwDataApi.GetEntry(b.Id)).Should().BeNull();

        await AssertHomographNumbersMatch(secondSync, a.Id, c.Id);
    }

    [Fact]
    [Trait("Category", "Integration")]
    public async Task ChangingMorphTypeOfHomographInCrdt_DoesNotEcho()
    {
        var (snapshot, a, b, c) = await CreateSyncedHomographs("walk");

        // "-walk" is no longer a homograph of "walk"
        await EditInCrdt(b.Id, e => e.MorphType = MorphTypeKind.Suffix);
        var secondSync = await SyncTwice(snapshot);

        (await fixture.FwDataApi.GetEntry(b.Id))!.MorphType.Should().Be(MorphTypeKind.Suffix);

        await AssertHomographNumbersMatch(secondSync, a.Id, b.Id, c.Id);
    }

    private async Task<(ProjectSnapshot, Entry, Entry, Entry)> CreateSyncedHomographs(string form)
    {
        await _syncService.Import(fixture.CrdtApi, fixture.FwDataApi);
        var snapshot = await fixture.RegenerateAndGetSnapshot();
        var a = await fixture.CrdtApi.CreateEntry(new() { LexemeForm = { { "en", form } } });
        var b = await fixture.CrdtApi.CreateEntry(new() { LexemeForm = { { "en", form } } });
        var c = await fixture.CrdtApi.CreateEntry(new() { LexemeForm = { { "en", form } } });
        await _syncService.Sync(fixture.CrdtApi, fixture.FwDataApi, snapshot);
        return (await fixture.RegenerateAndGetSnapshot(), a, b, c);
    }

    private async Task EditInCrdt(Guid entryId, Action<Entry> edit)
    {
        var entry = (await fixture.CrdtApi.GetEntry(entryId))!;
        var before = entry.Copy();
        edit(entry);
        await fixture.CrdtApi.UpdateEntry(before, entry);
    }

    private async Task<SyncResult> SyncTwice(ProjectSnapshot snapshot)
    {
        await _syncService.Sync(fixture.CrdtApi, fixture.FwDataApi, snapshot);
        snapshot = await fixture.RegenerateAndGetSnapshot();
        return await _syncService.Sync(fixture.CrdtApi, fixture.FwDataApi, snapshot);
    }

    private async Task AssertHomographNumbersMatch(SyncResult secondSync, params Guid[] entryIds)
    {
        using var _ = new AssertionScope();
        foreach (var id in entryIds)
        {
            (await fixture.CrdtApi.GetEntry(id))!.HomographNumber.Should().Be((await fixture.FwDataApi.GetEntry(id))!.HomographNumber);
        }
        secondSync.Should().Be(new SyncResult(0, 0));
    }
}
