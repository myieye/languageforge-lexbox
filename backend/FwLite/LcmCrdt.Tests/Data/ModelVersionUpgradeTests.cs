using System.Text.Json.Nodes;
using LcmCrdt.Changes;
using LcmCrdt.Changes.Entries;
using Microsoft.EntityFrameworkCore;
using SIL.Harmony;
using SIL.Harmony.Changes;
using SIL.Harmony.Core;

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

    /// <summary>A device that receives the fixture's changes as if an app on model version 2 had made them</summary>
    private async Task<MiniLcmApiFixture> ReceiveAsWrittenByVersion2(Guid? exceptEntity = null)
    {
        var device = MiniLcmApiFixture.Create(seedWs: false, projectId: _fixture.GetService<CurrentProjectService>().ProjectData.Id);
        await device.InitializeAsync();
        var commits = (await _fixture.DataModel.GetChanges(new SyncState(new Dictionary<Guid, long>()))).MissingFromClient;
        foreach (var change in commits.SelectMany(c => c.ChangeEntities).Where(c => c.EntityId != exceptEntity || c.Change is DeleteChange<ComplexFormComponent>)) change.AuthoredModelVersion = 2;
        await ((ISyncable)device.DataModel).AddRangeFromSync(commits);
        return device;
    }

    private async Task<(Guid, Guid, Guid?)[]> VisibleLinksWhenWrittenByVersion2(Guid? exceptEntity = null)
    {
        await using var device = await ReceiveAsWrittenByVersion2(exceptEntity);
        return [.. (await device.Api.GetAllEntries().ToArrayAsync()).SelectMany(e => e.Components)
            .Select(c => (c.ComplexFormEntryId, c.ComponentEntryId, c.ComponentSenseId))];
    }

    [Fact]
    public async Task ALinkFromVersion2_KeepsItsEntry()
    {
        var complexForm = await CreateEntry("complex form");
        var named = await CreateEntry("named");
        var owner = await CreateEntry("owner of the sense");
        await AddLink(complexForm, named, owner.Senses[0].Id);

        (await VisibleLinksWhenWrittenByVersion2()).Should().Equal((complexForm.Id, named.Id, owner.Senses[0].Id));
    }

    [Fact]
    public async Task AWrongEntryThatVersion2Repaired_DoesNotLoseTheLink()
    {
        var complexForm = await CreateEntry("complex form");
        var named = await CreateEntry("named");
        var owner = await CreateEntry("owner of the sense");
        // what a sync with FieldWorks did, depending on the order of the entries
        var wrong = await AddLink(complexForm, named, owner.Senses[0].Id);
        await AddLink(complexForm, owner, owner.Senses[0].Id);
        await _fixture.DataModel.AddChange(Guid.NewGuid(), new DeleteChange<ComplexFormComponent>(wrong));

        (await VisibleLinksWhenWrittenByVersion2()).Should().Equal((complexForm.Id, owner.Id, owner.Senses[0].Id));
    }

    [Fact]
    public async Task ALinkThatVersion2Dropped_DoesNotReplaceALaterOne()
    {
        var a = await CreateEntry("a");
        var b = await CreateEntry("b");
        await AddLink(a, b, b.Senses[0].Id);
        await AddLink(b, a);
        await AddLink(a, b);

        (await VisibleLinksWhenWrittenByVersion2()).Should().BeEquivalentTo([(a.Id, b.Id, (Guid?)b.Senses[0].Id), (a.Id, b.Id, null)]);
    }

    /// <summary>
    /// A new app adds a link while its sense moves. An old FwHeadless sees it under the old entry and replaces it, in one order or the other.
    /// Adding first loses the link, so FwHeadless has to be updated before the apps.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ALinkFromVersion3ThatVersion2Replaces_IsLostWhenTheNewOneIsAddedFirst(bool addFirst)
    {
        var complexForm = await CreateEntry("complex form");
        var oldOwner = await CreateEntry("old owner");
        var newOwner = await CreateEntry("new owner");
        var senseId = oldOwner.Senses[0].Id;
        await _fixture.DataModel.AddChange(Guid.NewGuid(), new MoveSenseToEntryChange(senseId, newOwner.Id, 1));
        var link = await AddLink(complexForm, oldOwner, senseId);
        if (addFirst) await AddLink(complexForm, newOwner, senseId);
        await _fixture.DataModel.AddChange(Guid.NewGuid(), new DeleteChange<ComplexFormComponent>(link));
        if (!addFirst) await AddLink(complexForm, newOwner, senseId);

        (await VisibleLinksWhenWrittenByVersion2(exceptEntity: link)).Should().BeEquivalentTo(
            addFirst ? [] : new[] { (complexForm.Id, newOwner.Id, (Guid?)senseId) });
    }

    [Fact]
    public async Task LinksFromVersion3ThatVersion2Received_AreReplayed()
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
        await StoreModelVersion(_fixture.DataModel, 2);
        (await ComponentEntries(other)).Should().BeEquivalentTo([a.Id, b.Id, a.Id]);
        (await ComponentEntries(c)).Should().BeEmpty();

        var result = await _fixture.DataModel.ReconcileModelVersions();

        result.StoredVersion.Should().Be(2);
        result.FullRegeneration.Should().BeTrue();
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

    /// <summary>Makes the database look like one that an app at this version used last</summary>
    internal static async Task StoreModelVersion(DataModel dataModel, int version)
    {
        var stored = (await dataModel.GetLocalState<JsonNode>(ModelVersionsKey))!;
        var versions = stored["Versions"]!.AsArray();
        while (versions.Count > version + 1) versions.RemoveAt(versions.Count - 1);
        stored["Version"] = version;
        await dataModel.SetLocalState(ModelVersionsKey, stored);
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
