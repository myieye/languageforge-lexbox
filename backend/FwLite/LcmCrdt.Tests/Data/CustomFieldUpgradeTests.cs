using System.Text.Json.Nodes;
using LcmCrdt.Changes;
using Microsoft.EntityFrameworkCore;
using SIL.Harmony.Changes;

namespace LcmCrdt.Tests.Data;

public class CustomFieldUpgradeTests : IAsyncLifetime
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

    /// <summary>An app from before custom fields stores their changes, but can't apply them. Its own edits to the same words work</summary>
    [Theory]
    [InlineData(2)]
    [InlineData(4)]
    public async Task CustomFieldChangesStoredByAnOlderVersion_AreAppliedAfterTheUpgrade(int version)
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

        // What the older version has: every commit, but objects without the property and without references to fields
        await _fixture.DbContext.Database.ExecuteSqlAsync($"DELETE FROM \"CustomFieldDefinition\"");
        await _fixture.DbContext.Database.ExecuteSqlAsync($"DELETE FROM \"Snapshots\" WHERE \"TypeName\" = 'CustomFieldDefinition'");
        await _fixture.DbContext.Database.ExecuteSqlAsync($"UPDATE \"Snapshots\" SET \"Entity\" = json_remove(\"Entity\", '$.Obj.CustomFields') WHERE \"TypeName\" IN ('Entry', 'Sense', 'ExampleSentence')");
        foreach (var table in new[] { "Entry", "Sense", "ExampleSentence" })
            await _fixture.DbContext.Database.ExecuteSqlRawAsync($"UPDATE \"{table}\" SET \"CustomFields\" = '{{{{}}}}'");
        await _fixture.DbContext.Database.ExecuteSqlAsync($"""
            UPDATE "ChangeEntities" SET "AuthoredModelVersion" = {version} WHERE json_extract("Change", '$."$type"') NOT LIKE '%CustomField%'
            """);
        await StoreModelVersion(version);
        (await _fixture.Api.GetEntry(entry.Id))!.CustomFields!.Texts.Should().BeEmpty();

        var result = await _fixture.DataModel.ReconcileModelVersions();

        result.StoredVersion.Should().Be(version);
        result.FullRegeneration.Should().Be(version < LcmCrdtKernel.ComponentLinksModelVersion, "version 3 is a major one");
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

    private async Task StoreModelVersion(int version)
    {
        var stored = (await _fixture.DataModel.GetLocalState<JsonNode>(ModelVersionsKey))!;
        var versions = stored["Versions"]!.AsArray();
        while (versions.Count > version + 1) versions.RemoveAt(versions.Count - 1);
        stored["Version"] = version;
        await _fixture.DataModel.SetLocalState(ModelVersionsKey, stored);
    }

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
