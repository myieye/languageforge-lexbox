using FwLiteProjectSync.Tests.Fixtures;
using LexCore.Sync;
using Microsoft.Extensions.DependencyInjection;
using MiniLcm;
using MiniLcm.Models;

namespace FwLiteProjectSync.Tests;

/// <summary>Component links that both sides change between two syncs</summary>
public class ComponentLinksOfBothSidesTests : IAsyncLifetime
{
    private readonly SyncFixture _fixture = SyncFixture.Create("links-" + Guid.NewGuid().ToString("N")[..8], nameof(ComponentLinksOfBothSidesTests));
    private ProjectSnapshotService Snapshots => _fixture.Services.GetRequiredService<ProjectSnapshotService>();

    public Task InitializeAsync() => _fixture.InitializeAsync();

    public Task DisposeAsync() => _fixture.DisposeAsync();

    [Fact]
    public async Task ANewLinkToASenseThatFieldWorksMoves_IsKept()
    {
        var senseId = Guid.NewGuid();
        var complexForm = await CreateInFieldWorks("complex form");
        var oldOwner = await CreateInFieldWorks("old owner", new Sense { Id = senseId, Gloss = { { "en", "moves" } } });
        var newOwner = await CreateInFieldWorks("new owner");
        await Import();
        await _fixture.CrdtApi.CreateComplexFormComponent(ComplexFormComponent.FromEntries(complexForm, oldOwner, senseId));
        await _fixture.FwDataApi.MoveSense(newOwner.Id, senseId, new(null, null), MoveKind.Reparent);

        await Sync();
        await Sync(); // the new owner reaches the link in FW Lite
        (await Sync()).Should().Be(new SyncResult(0, 0));

        foreach (var entry in await OnBothSides(complexForm))
        {
            var link = entry.Components.Should().ContainSingle().Subject;
            (link.ComponentEntryId, link.ComponentSenseId).Should().Be((newOwner.Id, senseId));
        }
    }

    [Fact]
    public async Task ALinkTurnedAroundInFwLite_IsTurnedAroundInFieldWorks_AndNotTurnedBack()
    {
        var a = await CreateInFieldWorks("a");
        var b = await CreateInFieldWorks("b");
        var c = await CreateInFieldWorks("c");
        await _fixture.FwDataApi.CreateComplexFormComponent(ComplexFormComponent.FromEntries(a, b));
        await _fixture.FwDataApi.CreateComplexFormComponent(ComplexFormComponent.FromEntries(b, c));
        await Import();
        // a→b→c becomes b→a, and b→c is only deleted
        foreach (var link in (await _fixture.CrdtApi.GetEntry(a.Id))!.Components.Concat((await _fixture.CrdtApi.GetEntry(b.Id))!.Components).ToArray())
            await _fixture.CrdtApi.DeleteComplexFormComponent(link);
        await _fixture.CrdtApi.CreateComplexFormComponent(ComplexFormComponent.FromEntries(b, a));

        await Sync();
        (await Sync()).Should().Be(new SyncResult(0, 0));

        foreach (var entry in await OnBothSides(a)) entry.Components.Should().BeEmpty();
        foreach (var entry in await OnBothSides(b)) entry.Components.Should().ContainSingle().Which.ComponentEntryId.Should().Be(a.Id);
        foreach (var entry in await OnBothSides(c)) entry.ComplexForms.Should().BeEmpty();
    }

    private async Task<Entry> CreateInFieldWorks(string headword, params Sense[] senses) =>
        await _fixture.FwDataApi.CreateEntry(new() { LexemeForm = { { "en", headword } }, Senses = [.. senses] });

    private async Task<Entry[]> OnBothSides(Entry entry) =>
        [(await _fixture.FwDataApi.GetEntry(entry.Id))!, (await _fixture.CrdtApi.GetEntry(entry.Id))!];

    private async Task Import()
    {
        await _fixture.SyncService.Import(_fixture.CrdtApi, _fixture.FwDataApi);
        await SaveSnapshot();
    }

    private Task SaveSnapshot() =>
        Snapshots.RegenerateProjectSnapshot(_fixture.CrdtApi, _fixture.FwDataApi.Project, keepBackup: false);

    private async Task<SyncResult> Sync()
    {
        var snapshot = await Snapshots.GetProjectSnapshot(_fixture.FwDataApi.Project);
        var result = await _fixture.SyncService.Sync(_fixture.CrdtApi, _fixture.FwDataApi, snapshot!);
        await SaveSnapshot();
        return result;
    }
}
