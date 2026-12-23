using LcmCrdt.Changes;
using Microsoft.EntityFrameworkCore;
using MiniLcm;
using MiniLcm.Models;
using MiniLcm.SyncHelpers;
using Xunit.Abstractions;

namespace LcmCrdt.Tests.Changes;

/// <summary>
/// Investigation only: pins what happens today when a component pointing at a sense is added
/// concurrently with that sense moving to another entry. A passing test means the stale state is reproduced.
/// </summary>
public class ComponentSenseMoveConcurrencyTests(ITestOutputHelper output) : IAsyncLifetime
{
    private static readonly Guid ProjectId = Guid.NewGuid();
    private readonly MiniLcmApiFixture _a = MiniLcmApiFixture.Create(projectId: ProjectId);
    private readonly MiniLcmApiFixture _b = MiniLcmApiFixture.Create(seedWs: false, projectId: ProjectId);

    private Entry _complexForm = null!;
    private Entry _oldEntry = null!;
    private Entry _newEntry = null!;
    private Guid _senseId;

    public async Task InitializeAsync()
    {
        await _a.InitializeAsync();
        await _b.InitializeAsync();
        _senseId = Guid.NewGuid();
        _oldEntry = await _a.Api.CreateEntry(new()
        {
            LexemeForm = { { "en", "old" } },
            Senses = [new Sense { Id = _senseId, Gloss = { { "en", "moving" } } }]
        });
        _newEntry = await _a.Api.CreateEntry(new() { LexemeForm = { { "en", "new" } } });
        _complexForm = await _a.Api.CreateEntry(new() { LexemeForm = { { "en", "complex" } } });
        await _b.DataModel.SyncWith(_a.DataModel);
    }

    public async Task DisposeAsync()
    {
        await _b.DisposeAsync();
        await _a.DisposeAsync();
    }

    private async Task MoveSenseOnA() =>
        await _a.Api.MoveSense(_newEntry.Id, _senseId, new BetweenPosition(null, null), MoveKind.Reparent);

    private async Task AddComponentOnB(Guid? senseId) =>
        await _b.Api.CreateComplexFormComponent(ComplexFormComponent.FromEntries(_complexForm, _oldEntry, senseId));

    private async Task SyncBothWays()
    {
        await _b.DataModel.SyncWith(_a.DataModel);
        await _a.DataModel.SyncWith(_b.DataModel);
    }

    private async Task<(Entry ComplexForm, Entry Old, Entry New)> Read(MiniLcmApiFixture client, string name)
    {
        var complexForm = (await client.Api.GetEntry(_complexForm.Id))!;
        var old = (await client.Api.GetEntry(_oldEntry.Id))!;
        var @new = (await client.Api.GetEntry(_newEntry.Id))!;
        output.WriteLine($"[{name}] old={_oldEntry.Id} new={_newEntry.Id} sense={_senseId}");
        output.WriteLine($"[{name}] complexForm.Components: {string.Join(" | ", complexForm.Components)}");
        output.WriteLine($"[{name}] old.Senses: {old.Senses.Count}, old.ComplexForms: {string.Join(" | ", old.ComplexForms)}");
        output.WriteLine($"[{name}] new.Senses: {@new.Senses.Count}, new.ComplexForms: {string.Join(" | ", @new.ComplexForms)}");
        foreach (var row in await client.DbContext.ComplexFormComponents.AsNoTracking().ToListAsync())
            output.WriteLine($"[{name}] row: {row}");
        return (complexForm, old, @new);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ComponentAddedConcurrentlyWithSenseMove_StaysOnOldEntry(bool addCommitIsOlder)
    {
        if (addCommitIsOlder)
        {
            await AddComponentOnB(_senseId);
            await MoveSenseOnA();
        }
        else
        {
            await MoveSenseOnA();
            await AddComponentOnB(_senseId);
        }
        await SyncBothWays();

        foreach (var (client, name) in new[] { (_a, "a"), (_b, "b") })
        {
            var (complexForm, old, @new) = await Read(client, name);

            @new.Senses.Should().ContainSingle().Which.Id.Should().Be(_senseId);
            old.Senses.Should().BeEmpty();

            var component = complexForm.Components.Should().ContainSingle().Subject;
            component.ComponentSenseId.Should().Be(_senseId);
            component.ComponentEntryId.Should().Be(_oldEntry.Id, "stale: the sense now lives in the new entry");
            old.ComplexForms.Should().ContainSingle().Which.ComponentSenseId.Should().Be(_senseId);
            @new.ComplexForms.Should().BeEmpty();
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task EntryOnlyComponentAddedConcurrentlyWithSenseMove_StaysValid(bool addCommitIsOlder)
    {
        if (addCommitIsOlder)
        {
            await AddComponentOnB(null);
            await MoveSenseOnA();
        }
        else
        {
            await MoveSenseOnA();
            await AddComponentOnB(null);
        }
        await SyncBothWays();

        var (complexForm, old, @new) = await Read(_a, "a");
        var component = complexForm.Components.Should().ContainSingle().Subject;
        component.ComponentEntryId.Should().Be(_oldEntry.Id);
        component.ComponentSenseId.Should().BeNull();
        old.ComplexForms.Should().ContainSingle();
        @new.ComplexForms.Should().BeEmpty();
    }

    [Fact]
    public async Task ExistingComponent_WhenACrdtClientReparentsTheSense_StaysOnOldEntry()
    {
        await _a.Api.CreateComplexFormComponent(ComplexFormComponent.FromEntries(_complexForm, _oldEntry, _senseId));
        await MoveSenseOnA();

        var (complexForm, old, @new) = await Read(_a, "a");
        complexForm.Components.Should().ContainSingle().Which.ComponentEntryId.Should().Be(_oldEntry.Id);
        old.ComplexForms.Should().ContainSingle();
        @new.ComplexForms.Should().BeEmpty();
    }

    [Fact]
    public async Task StaleComponent_DoesNotBlockTheCorrectedOne()
    {
        await MoveSenseOnA();
        await _a.DataModel.AddChange(Guid.NewGuid(),
            new LcmCrdt.Changes.Entries.AddEntryComponentChange(ComplexFormComponent.FromEntries(_complexForm, _oldEntry, _senseId)));

        // what sync would write to repair it: the same complex form and sense, under the new entry
        await _a.Api.CreateComplexFormComponent(ComplexFormComponent.FromEntries(_complexForm, _newEntry, _senseId));

        var (complexForm, _, _) = await Read(_a, "a");
        complexForm.Components.Should().HaveCount(2, "the unique index includes ComponentEntryId, so both rows fit");
    }
}
