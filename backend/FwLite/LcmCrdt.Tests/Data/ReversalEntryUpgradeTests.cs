using LcmCrdt.Changes;
using Microsoft.EntityFrameworkCore;
using SIL.Harmony.Changes;
using SystemTextJsonPatch;

namespace LcmCrdt.Tests.Data;

public class ReversalEntryUpgradeTests : IAsyncLifetime
{
    private readonly MiniLcmApiFixture _fixture = MiniLcmApiFixture.Create();

    public Task InitializeAsync() => _fixture.InitializeAsync();
    public Task DisposeAsync() => _fixture.DisposeAsync();

    /// <summary>An app or FwHeadless that doesn't know reversal entries stores the changes, but can't apply them. Its own edits to the linked sense work</summary>
    [Theory]
    [InlineData(2)]
    [InlineData(LcmCrdtKernel.ReversalEntriesModelVersion - 1)]
    public async Task ReversalEntriesStoredByAnOlderApp_AreThereAfterTheUpgrade(int version)
    {
        var entry = await _fixture.Api.CreateEntry(new()
        {
            LexemeForm = { { "en", "word" } },
            Senses = [new Sense { Id = Guid.NewGuid(), Gloss = { { "en", "gloss" } } }, new Sense { Id = Guid.NewGuid() }]
        });
        var (sense, deletedSense) = (entry.Senses[0], entry.Senses[1]);
        ReversalEntry New(string form) => new() { Id = Guid.NewGuid(), WritingSystem = "es", Form = { { "es", form } } };
        var (parent, subentry, deleted) = (New("fruta"), New("manzana"), New("deleted"));
        subentry.SenseIds = [deletedSense.Id];
        await Apply(new CreateReversalEntryChange(parent), new CreateReversalEntryChange(subentry), new CreateReversalEntryChange(deleted),
            new AddReversalSenseChange(subentry.Id, sense.Id, deletedSense.Id),
            new RemoveReversalSenseChange(subentry.Id, Guid.NewGuid()),
            new SetReversalEntryParentChange(subentry.Id, parent.Id),
            new LcmCrdt.Changes.SetOrderChange<ReversalEntry>(subentry.Id, 2),
            new JsonPatchChange<ReversalEntry>(subentry.Id, new JsonPatchDocument<ReversalEntry>().Replace(e => e.Form["es"], "la manzana")),
            new DeleteChange<ReversalEntry>(deleted.Id));
        await _fixture.Api.UpdateSense(entry.Id, sense.Id, new UpdateObjectInput<Sense>().Set(s => s.Gloss["en"], "edited"));
        await _fixture.Api.DeleteSense(entry.Id, deletedSense.Id);
        var expected = await Read();
        expected.Should().HaveCount(2);

        // What the old app has: every commit, but no reversal entries
        await _fixture.DbContext.Database.ExecuteSqlAsync($"DELETE FROM \"ReversalEntry\"");
        await _fixture.DbContext.Database.ExecuteSqlAsync($"DELETE FROM \"Snapshots\" WHERE \"TypeName\" = 'ReversalEntry'");
        (await OlderApp.StoreChanges(_fixture, version)).Should().BeEquivalentTo(
            "CreateReversalEntryChange", "AddReversalSenseChange", "RemoveReversalSenseChange", "SetParentChange:ReversalEntry",
            "SetOrderChange:ReversalEntry", "jsonPatch:ReversalEntry", "delete:ReversalEntry");
        await OlderApp.StoreModelVersion(_fixture.DataModel, version);
        (await Read()).Should().BeEmpty();

        var result = await _fixture.DataModel.ReconcileModelVersions();

        result.StoredVersion.Should().Be(version);
        result.FullRegeneration.Should().Be(version == 2);
        (await Read()).Should().BeEquivalentTo(expected);
        var upgraded = await _fixture.Api.GetReversalEntriesForSense(sense.Id).SingleAsync();
        upgraded.Should().BeEquivalentTo(new ReversalEntry
        {
            Id = subentry.Id, WritingSystem = "es", Form = { { "es", "la manzana" } }, ParentId = parent.Id, Order = 2, SenseIds = [sense.Id]
        });
        (await _fixture.Api.GetSense(sense.Id))!.Gloss["en"].Should().Be("edited");
    }

    private async Task<ReversalEntry[]> Read() => await _fixture.DbContext.ReversalEntries.ToArrayAsync();

    private async Task Apply(params IChange[] changes)
    {
        foreach (var change in changes) await _fixture.DataModel.AddChange(Guid.NewGuid(), change);
    }
}
