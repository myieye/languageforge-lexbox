using System.Text.Json.Nodes;
using LcmCrdt.Changes;
using LcmCrdt.Changes.Entries;
using Microsoft.EntityFrameworkCore;
using SIL.Harmony;
using SIL.Harmony.Changes;
using SIL.Harmony.Core;
using SystemTextJsonPatch;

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
    private async Task<MiniLcmApiFixture> ReceiveAsWrittenByVersion2()
    {
        var device = MiniLcmApiFixture.Create(seedWs: false, projectId: _fixture.GetService<CurrentProjectService>().ProjectData.Id);
        await device.InitializeAsync();
        var commits = (await _fixture.DataModel.GetChanges(new SyncState(new Dictionary<Guid, long>()))).MissingFromClient;
        foreach (var change in commits.SelectMany(c => c.ChangeEntities)) change.AuthoredModelVersion = 2;
        await ((ISyncable)device.DataModel).AddRangeFromSync(commits);
        return device;
    }

    private async Task<(Guid, Guid, Guid?)[]> VisibleLinksWhenWrittenByVersion2()
    {
        await using var device = await ReceiveAsWrittenByVersion2();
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

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ALinkFromVersion2_LoopsWithAVariantOnlyBetweenEntries(bool throughSense)
    {
        var a = await CreateEntry("a");
        var b = await CreateEntry("b");
        await Apply(new AddVariantChange(Guid.NewGuid(), a.Id, b.Id, throughSense ? b.Senses[0].Id : null));
        await AddLink(b, a);

        (await VisibleLinksWhenWrittenByVersion2()).Should().HaveCount(throughSense ? 1 : 0);
    }

    /// <summary>An app at version 3 stores variant changes, but can't apply them</summary>
    [Fact]
    public async Task VariantChangesStoredByVersion3_AreAppliedAfterTheUpgrade()
    {
        var entries = new Dictionary<string, Entry>();
        foreach (var name in new[] { "variant", "main", "deleted before", "deleted after", "x", "y" })
            entries[name] = await CreateEntry(name);
        var (variant, main) = (entries["variant"], entries["main"]);
        var (type, deletedType) = (Guid.NewGuid(), Guid.NewGuid());
        var link = Guid.NewGuid();
        await Apply(new AddEntryComponentChange(Guid.NewGuid(), 1, main.Id, entries["x"].Id));
        await Apply(new DeleteChange<Entry>(entries["deleted before"].Id));
        var entriesBefore = await EntrySnapshots();
        await Apply(
            new CreateVariantTypeChange(type, new() { { "en", "spelling" } }),
            new CreateVariantTypeChange(deletedType, new() { { "en", "deleted" } }),
            new JsonPatchChange<VariantType>(type, new JsonPatchDocument<VariantType>().Replace(t => t.Name["en"], "Spelling")),
            new AddVariantChange(link, variant.Id, main.Id, main.Senses[0].Id, [new VariantTypeRef { Id = deletedType }]),
            new AddVariantTypeChange(link, type),
            new ReorderVariantTypeChange(link, type, 0),
            new RemoveVariantTypeChange(link, deletedType),
            new DeleteChange<VariantType>(deletedType),
            new JsonPatchChange<Variant>(link, new JsonPatchDocument<Variant>().Replace(v => v.HideMinorEntry, true)),
            new AddVariantChange(Guid.NewGuid(), variant.Id, entries["deleted before"].Id),
            new AddVariantChange(Guid.NewGuid(), variant.Id, entries["deleted after"].Id),
            new AddVariantChange(Guid.NewGuid(), entries["x"].Id, entries["y"].Id));
        // An old app doesn't know that these change variants, or that the component closes a loop with one
        var closesLoop = Guid.NewGuid();
        await Apply(new DeleteChange<Entry>(entries["deleted after"].Id));
        await Apply(new AddEntryComponentChange(closesLoop, 1, entries["y"].Id, entries["x"].Id));
        var expected = await AllSnapshots();
        (await _fixture.DbContext.ComplexFormComponents.AnyAsync(c => c.Id == closesLoop)).Should().BeFalse();

        await ForgetVariants(closesLoop);
        await StoreModelVersion(3);
        _fixture.DbContext.Variants.Should().BeEmpty();

        var result = await _fixture.DataModel.ReconcileModelVersions();

        result.StoredVersion.Should().Be(3);
        result.FullRegeneration.Should().BeFalse();
        var links = await _fixture.DbContext.Variants.ToArrayAsync();
        links.Select(v => v.Key()).Should().BeEquivalentTo([
            (variant.Id, main.Id, (Guid?)main.Senses[0].Id),
            (entries["x"].Id, entries["y"].Id, null)
        ]);
        var upgraded = links.Single(v => v.Id == link);
        upgraded.Types.Should().ContainSingle().Which.Id.Should().Be(type);
        upgraded.HideMinorEntry.Should().BeTrue();
        (await _fixture.DbContext.VariantTypes.SingleAsync()).Name["en"].Should().Be("Spelling");
        (await _fixture.DbContext.ComplexFormComponents.AnyAsync(c => c.Id == closesLoop)).Should().BeFalse();
        (await AllSnapshots()).Should().BeEquivalentTo(expected);
        (await EntrySnapshots()).Should().Contain(entriesBefore.Where(e => e.Key != entries["deleted after"].Id));
        await _fixture.DataModel.RegenerateSnapshots();
        (await AllSnapshots()).Should().BeEquivalentTo(expected);
    }

    /// <summary>An app at version 4 stores custom field changes, but can't apply them. Its own edits to the same words work</summary>
    [Fact]
    public async Task CustomFieldChangesStoredByVersion4_AreAppliedAfterTheUpgrade()
    {
        var entry = await CreateEntry("word");
        var sense = entry.Senses[0];
        var example = await _fixture.Api.CreateExampleSentence(entry.Id, sense.Id, new ExampleSentence());
        CreateCustomFieldDefinitionChange Create(string @class, string name) => new(
            CustomFieldDefinition.MakeId(@class, CustomFieldType.PlainMultiText, name), @class, CustomFieldType.PlainMultiText, name, name, null, -3, true);
        var (onEntry, onSense, onExample, deleted) = (Create(CustomFieldClass.Entry, "a"), Create(CustomFieldClass.Sense, "a"),
            Create(CustomFieldClass.ExampleSentence, "a"), Create(CustomFieldClass.Sense, "deleted"));
        var text = new RichString("text", "en");
        await Apply(onEntry, onSense, onExample, deleted,
            new EditCustomFieldDefinitionChange(onEntry.EntityId, "label", null, -3, true),
            new SetCustomFieldTextChange<Entry>(entry.Id, onEntry.EntityId, "en", text),
            new SetCustomFieldTextChange<Sense>(sense.Id, onSense.EntityId, "en", text),
            new SetCustomFieldTextChange<Sense>(sense.Id, deleted.EntityId, "en", text),
            new SetCustomFieldTextChange<ExampleSentence>(example.Id, onExample.EntityId, "en", text),
            new DeleteChange<CustomFieldDefinition>(deleted.EntityId));
        await _fixture.Api.UpdateSense(entry.Id, sense.Id, new UpdateObjectInput<Sense>().Set(s => s.Gloss["en"], "edited"));
        string[] types = ["Entry", "Sense", "ExampleSentence", "CustomFieldDefinition"];
        async Task<string[]> Stored() => [.. (await Task.WhenAll(types.Select(SnapshotRows))).SelectMany(r => r)];
        var expected = await Stored();

        // What version 4 has: every commit, but objects without the property and without references to fields
        await _fixture.DbContext.Database.ExecuteSqlAsync($"DELETE FROM \"CustomFieldDefinition\"");
        await _fixture.DbContext.Database.ExecuteSqlAsync($"DELETE FROM \"Snapshots\" WHERE \"TypeName\" = 'CustomFieldDefinition'");
        await _fixture.DbContext.Database.ExecuteSqlAsync($"UPDATE \"Snapshots\" SET \"Entity\" = json_remove(\"Entity\", '$.Obj.CustomFields') WHERE \"TypeName\" IN ('Entry', 'Sense', 'ExampleSentence')");
        foreach (var table in new[] { "Entry", "Sense", "ExampleSentence" })
            await _fixture.DbContext.Database.ExecuteSqlRawAsync($"UPDATE \"{table}\" SET \"CustomFields\" = '{{{{}}}}'");
        await _fixture.DbContext.Database.ExecuteSqlAsync($"""
            UPDATE "ChangeEntities" SET "AuthoredModelVersion" = 4 WHERE json_extract("Change", '$."$type"') NOT LIKE '%CustomField%'
            """);
        await StoreModelVersion(4);
        (await _fixture.Api.GetEntry(entry.Id))!.CustomFields!.Texts.Should().BeEmpty();

        var result = await _fixture.DataModel.ReconcileModelVersions();

        result.StoredVersion.Should().Be(4);
        result.FullRegeneration.Should().BeFalse();
        var upgraded = (await _fixture.Api.GetEntry(entry.Id))!;
        upgraded.CustomFields!.Texts.Keys.Should().Equal(onEntry.EntityId);
        upgraded.Senses[0].CustomFields!.Texts.Keys.Should().Equal(onSense.EntityId);
        upgraded.Senses[0].ExampleSentences[0].CustomFields!.Texts.Keys.Should().Equal(onExample.EntityId);
        upgraded.Senses[0].Gloss["en"].Should().Be("edited");
        (await Stored()).Should().BeEquivalentTo(expected);
        await _fixture.DataModel.RegenerateSnapshots();
        (await Stored()).Should().BeEquivalentTo(expected);
    }

    private async Task Apply(params IChange[] changes)
    {
        foreach (var change in changes) await _fixture.DataModel.AddChange(Guid.NewGuid(), change);
    }

    /// <summary>What version 3 has: every commit, no variants, and the component it didn't see a loop for</summary>
    private async Task ForgetVariants(Guid closesLoop)
    {
        await _fixture.DbContext.Database.ExecuteSqlAsync($"DELETE FROM \"Variants\"");
        await _fixture.DbContext.Database.ExecuteSqlAsync($"DELETE FROM \"VariantType\"");
        await _fixture.DbContext.Database.ExecuteSqlAsync($"DELETE FROM \"Snapshots\" WHERE \"TypeName\" IN ('Variant', 'VariantType')");
        await Execute($"""
            UPDATE "Snapshots" SET "EntityIsDeleted" = 0, "Entity" = json_set("Entity", '$.Obj.DeletedAt', NULL)
            WHERE "EntityId" = {closesLoop}
            """);
        await _fixture.DbContext.Database.ExecuteSqlAsync($"""
            UPDATE "ChangeEntities" SET "AuthoredModelVersion" = 3
            WHERE "EntityId" NOT IN (SELECT "EntityId" FROM "ChangeEntities" WHERE json_extract("Change", '$."$type"') LIKE '%Variant%')
            """);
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
    private async Task<Dictionary<Guid, string>> Snapshots() =>
        (await SnapshotRows("ComplexFormComponent")).ToDictionary(r => Guid.Parse(r[..36]));

    /// <summary>The last one of each entry, because how many are kept depends on the replay</summary>
    private async Task<Dictionary<Guid, string>> EntrySnapshots() =>
        (await SnapshotRows("Entry")).ToDictionary(r => Guid.Parse(r[..36]));

    private async Task<string[]> AllSnapshots() =>
    [
        ..await SnapshotRows("Entry"), ..await SnapshotRows("ComplexFormComponent"),
        ..await SnapshotRows("Variant"), ..await SnapshotRows("VariantType")
    ];

    private async Task<string[]> SnapshotRows(string typeName)
    {
        return await _fixture.DbContext.Database.SqlQuery<string>($"""
            SELECT "EntityId" || ' ' || "CommitId" || ' ' || "EntityIsDeleted" || ' ' || "References" || ' ' || "Entity" AS "Value"
            FROM (
                SELECT s.*, row_number() OVER (PARTITION BY s."EntityId" ORDER BY c."DateTime" DESC, c."Counter" DESC, c."Id" DESC) AS "Rank"
                FROM "Snapshots" s JOIN "Commits" c ON c."Id" = s."CommitId"
                WHERE s."TypeName" = {typeName}
            )
            WHERE "Rank" = 1
            """).ToArrayAsync();
    }
}
