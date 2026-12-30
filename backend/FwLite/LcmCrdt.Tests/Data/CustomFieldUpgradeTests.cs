using System.Text.Json;
using LcmCrdt.Changes;
using Microsoft.EntityFrameworkCore;
using SIL.Harmony.Changes;

namespace LcmCrdt.Tests.Data;

public class CustomFieldUpgradeTests : IAsyncLifetime
{
    private readonly MiniLcmApiFixture _fixture = MiniLcmApiFixture.Create();

    public Task InitializeAsync() => _fixture.InitializeAsync();
    public Task DisposeAsync() => _fixture.DisposeAsync();

    private async Task<Entry> CreateEntry(string headword) => await _fixture.Api.CreateEntry(new()
    {
        LexemeForm = { { "en", headword } },
        Senses = [new Sense { Id = Guid.NewGuid(), Gloss = { { "en", headword } } }]
    });

    /// <summary>An app that doesn't know custom fields stores their changes, but can't apply them. Its own edits to the same words work</summary>
    [Theory]
    [InlineData(2)]
    [InlineData(LcmCrdtKernel.CustomFieldsModelVersion - 1)]
    public async Task CustomFieldChangesStoredByAnOlderApp_AreAppliedAfterTheUpgrade(int version)
    {
        var entry = await CreateEntry("word");
        var sense = entry.Senses[0];
        var example = await _fixture.Api.CreateExampleSentence(entry.Id, sense.Id, new ExampleSentence());
        CreateCustomFieldDefinitionChange Create(string @class, string name) => new(
            CustomFieldDefinition.MakeId(@class, CustomFieldType.PlainMultiText, name), @class, CustomFieldType.PlainMultiText, name, name, null, -3, null, null, true);
        var (onEntry, onSense, onExample, deleted) = (Create(CustomFieldClass.Entry, "a"), Create(CustomFieldClass.Sense, "a"),
            Create(CustomFieldClass.ExampleSentence, "a"), Create(CustomFieldClass.Sense, "deleted"));
        var text = new RichString("text", "en");
        await Apply(onEntry, onSense, onExample, deleted,
            new EditCustomFieldDefinitionChange(onEntry.EntityId, "label", null, -3, null, null, true),
            // The old app keeps them unread, and with it whether a member is missing or null
            Edit(onEntry.EntityId, "\"Help\":\"help\","),
            Edit(onExample.EntityId, "\"Help\":\"help\","),
            Edit(onExample.EntityId, "\"Help\":null,"),
            new SetCustomFieldTextChange<Entry>(entry.Id, onEntry.EntityId, "en", text),
            new SetCustomFieldTextChange<Sense>(sense.Id, onSense.EntityId, "en", text),
            new SetCustomFieldTextChange<Sense>(sense.Id, deleted.EntityId, "en", text),
            new SetCustomFieldTextChange<ExampleSentence>(example.Id, onExample.EntityId, "en", text),
            new DeleteChange<CustomFieldDefinition>(deleted.EntityId));
        await _fixture.Api.UpdateSense(entry.Id, sense.Id, new UpdateObjectInput<Sense>().Set(s => s.Gloss["en"], "edited"));
        string[] types = ["Entry", "Sense", "ExampleSentence", "CustomFieldDefinition"];
        async Task<string[]> Stored() => [.. (await Task.WhenAll(types.Select(SnapshotRows))).SelectMany(r => r)];
        var expected = await Stored();

        // What the old app has: every commit, but objects without the property and without references to fields
        await _fixture.DbContext.Database.ExecuteSqlAsync($"DELETE FROM \"CustomFieldDefinition\"");
        await _fixture.DbContext.Database.ExecuteSqlAsync($"DELETE FROM \"Snapshots\" WHERE \"TypeName\" = 'CustomFieldDefinition'");
        await _fixture.DbContext.Database.ExecuteSqlAsync($"UPDATE \"Snapshots\" SET \"Entity\" = json_remove(\"Entity\", '$.Obj.CustomFields') WHERE \"TypeName\" IN ('Entry', 'Sense', 'ExampleSentence')");
        foreach (var table in new[] { "Entry", "Sense", "ExampleSentence" })
            await _fixture.DbContext.Database.ExecuteSqlRawAsync($"UPDATE \"{table}\" SET \"CustomFields\" = '{{{{}}}}'");
        (await OlderApp.StoreChanges(_fixture, version)).Should().BeEquivalentTo(
            "CreateCustomFieldDefinitionChange", "EditCustomFieldDefinitionChange", "delete:CustomFieldDefinition",
            "SetCustomFieldText:Entry", "SetCustomFieldText:Sense", "SetCustomFieldText:ExampleSentence");
        await OlderApp.StoreModelVersion(_fixture.DataModel, version);
        (await _fixture.Api.GetEntry(entry.Id))!.CustomFields!.Texts.Should().BeEmpty();

        var result = await _fixture.DataModel.ReconcileModelVersions();

        result.StoredVersion.Should().Be(version);
        result.FullRegeneration.Should().Be(version == 2);
        var upgraded = (await _fixture.Api.GetEntry(entry.Id))!;
        upgraded.CustomFields!.Texts.Keys.Should().Equal(onEntry.EntityId);
        upgraded.Senses[0].CustomFields!.Texts.Keys.Should().Equal(onSense.EntityId);
        upgraded.Senses[0].ExampleSentences[0].CustomFields!.Texts.Keys.Should().Equal(onExample.EntityId);
        upgraded.Senses[0].Gloss["en"].Should().Be("edited");
        var definitions = await _fixture.Api.GetCustomFieldDefinitions().ToDictionaryAsync(f => f.Id);
        definitions[onEntry.EntityId].Should().Match<CustomFieldDefinition>(f => f.Label == "label" && f.Help == "help" && f.ValuesAreSynced);
        definitions[onExample.EntityId].Should().Match<CustomFieldDefinition>(f => f.Label == "a" && f.Help == null && f.ValuesAreSynced);
        (await Stored()).Should().BeEquivalentTo(expected);
        await _fixture.DataModel.RegenerateSnapshots();
        (await Stored()).Should().BeEquivalentTo(expected);
    }

    private static IChange Edit(Guid id, string members) =>
        JsonSerializer.Deserialize<IChange>($$"""{"$type":"EditCustomFieldDefinitionChange",{{members}}"EntityId":"{{id}}"}""", TestJsonOptions.Harmony())!;

    private async Task Apply(params IChange[] changes)
    {
        foreach (var change in changes) await _fixture.DataModel.AddChange(Guid.NewGuid(), change);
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
