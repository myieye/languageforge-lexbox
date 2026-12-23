using System.Text.Json.Nodes;
using LcmCrdt.Changes.Entries;
using Microsoft.EntityFrameworkCore;

namespace LcmCrdt.Tests.Data;

public class ModelVersionUpgradeTests : IAsyncLifetime
{
    private const string ModelVersionsKey = "harmony:modelVersions";
    private readonly MiniLcmApiFixture _fixture = MiniLcmApiFixture.Create();

    public Task InitializeAsync() => _fixture.InitializeAsync();
    public Task DisposeAsync() => _fixture.DisposeAsync();

    private async Task<Entry> CreateEntry(string headword) => await _fixture.Api.CreateEntry(new()
    {
        LexemeForm = { { "en", headword } },
        Senses = [new Sense { Id = Guid.NewGuid(), Gloss = { { "en", headword } } }]
    });

    private async Task<Guid> AddLink(Entry complexForm, Entry component, Guid? senseId = null)
    {
        var id = Guid.NewGuid();
        await _fixture.DataModel.AddChange(Guid.NewGuid(), new AddEntryComponentChange(id, 1, complexForm.Id, component.Id, senseId));
        return id;
    }

    [Fact]
    public async Task ComponentLinksWrittenBeforeVersion3_AreReplayed()
    {
        var a = await CreateEntry("a");
        var b = await CreateEntry("b");
        var c = await CreateEntry("c");
        var other = await CreateEntry("other");
        var plain = await AddLink(other, a);
        var plainToSense = await AddLink(other, b, b.Senses[0].Id);
        var mismatched = await AddLink(other, a, c.Senses[0].Id);
        await AddLink(a, b, b.Senses[0].Id);
        await AddLink(b, c);
        var closesLoop = await AddLink(c, a);
        var expected = await Snapshots();

        // What version 2 stored: the change's own entry, and no loops through a sense
        await Execute($"""
            UPDATE "Snapshots" SET
                "Entity" = json_set("Entity", '$.Obj.ComponentEntryId', {a.Id.ToString()}, '$.Obj.ComponentHeadword', 'a'),
                "References" = json_array({Upper(other.Id)}, {Upper(a.Id)}, {Upper(c.Senses[0].Id)})
            WHERE "EntityId" = {mismatched}
            """);
        await Execute($"""UPDATE "ComplexFormComponents" SET "ComponentEntryId" = {a.Id}, "ComponentHeadword" = 'a' WHERE "Id" = {mismatched}""");
        await Execute($"""DELETE FROM "ComplexFormComponents" WHERE "Id" = {closesLoop}""");
        await Execute($"""
            UPDATE "Snapshots" SET "EntityIsDeleted" = 1, "Entity" = json_set("Entity", '$.Obj.DeletedAt', '2026-01-01T00:00:00+00:00')
            WHERE "EntityId" = {closesLoop}
            """);
        await StoreModelVersion(2);
        (await ComponentEntries(other)).Should().BeEquivalentTo([a.Id, b.Id, a.Id]);
        (await ComponentEntries(c)).Should().BeEmpty();

        var result = await _fixture.DataModel.ReconcileModelVersions();

        result.StoredVersion.Should().Be(2);
        result.FullRegeneration.Should().BeFalse();
        result.OldestInvalidatedCommit.Should().NotBeNull();
        (await ComponentEntries(other)).Should().BeEquivalentTo([a.Id, b.Id, c.Id]);
        (await ComponentEntries(c)).Should().Equal(a.Id);
        var upgraded = await Snapshots();
        upgraded.Should().BeEquivalentTo(expected);
        upgraded.Keys.Should().Contain([plain, plainToSense]);
        await _fixture.DataModel.RegenerateSnapshots();
        (await Snapshots()).Should().BeEquivalentTo(upgraded);
    }

    private static string Upper(Guid id) => id.ToString().ToUpperInvariant();

    private async Task<Guid[]> ComponentEntries(Entry entry) =>
        [.. (await _fixture.Api.GetEntry(entry.Id))!.Components.Select(c => c.ComponentEntryId)];

    private async Task Execute(FormattableString sql) =>
        (await _fixture.DbContext.Database.ExecuteSqlAsync(sql)).Should().Be(1);

    private async Task StoreModelVersion(int version)
    {
        var stored = (await _fixture.DataModel.GetLocalState<JsonNode>(ModelVersionsKey))!;
        var versions = stored["Versions"]!.AsArray();
        while (versions.Count > version + 1) versions.RemoveAt(versions.Count - 1);
        stored["Version"] = version;
        await _fixture.DataModel.SetLocalState(ModelVersionsKey, stored);
    }

    /// <summary>
    /// The stored text of every link. Plain strings, because a row type would be added to the EF model that
    /// DataModelSnapshotTests.VerifyDbModel compares.
    /// </summary>
    private async Task<Dictionary<Guid, string>> Snapshots()
    {
        var rows = await _fixture.DbContext.Database.SqlQuery<string>($"""
            SELECT "EntityId" || ' ' || "CommitId" || ' ' || "EntityIsDeleted" || ' ' || "References" || ' ' || "Entity" AS "Value"
            FROM "Snapshots" WHERE "TypeName" = 'ComplexFormComponent'
            """).ToArrayAsync();
        return rows.ToDictionary(r => Guid.Parse(r[..36]));
    }
}
