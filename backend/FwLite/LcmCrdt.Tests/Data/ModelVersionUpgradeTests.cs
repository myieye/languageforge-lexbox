using System.Text.Json;
using System.Text.Json.Nodes;
using LcmCrdt.Changes;
using LcmCrdt.Changes.Entries;
using LinqToDB.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using MiniLcm.Media;
using SIL.Harmony;
using SIL.Harmony.Changes;
using SIL.Harmony.Config;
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

    /// <summary>An older app stores the changes it doesn't know as they came from the server, but can't apply them</summary>
    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    public async Task VariantChangesStoredByAnOlderApp_AreAppliedAfterTheUpgrade(int version)
    {
        var entries = new Dictionary<string, Entry>();
        foreach (var name in new[] { "variant", "main", "deleted before", "deleted after", "x", "y", "moved to" })
            entries[name] = await CreateEntry(name);
        var (variant, main) = (entries["variant"], entries["main"]);
        var (type, deletedType) = (Guid.NewGuid(), Guid.NewGuid());
        var link = Guid.NewGuid();
        await Apply(new AddEntryComponentChange(Guid.NewGuid(), 1, main.Id, entries["x"].Id));
        var component = await AddLink(main, entries["y"], entries["y"].Senses[0].Id);
        await Apply(new DeleteChange<Entry>(entries["deleted before"].Id));
        var entriesBefore = await EntrySnapshots();
        await Apply(
            new CreateVariantTypeChange(type, new() { { "en", "spelling" } }),
            new CreateVariantTypeChange(deletedType, new() { { "en", "deleted" } }),
            new JsonPatchChange<VariantType>(type, new JsonPatchDocument<VariantType>().Replace(t => t.Name["en"], "Spelling")),
            new AddVariantChange(link, variant.Id, main.Id, main.Senses[0].Id, [new VariantTypeRef { Id = deletedType }]),
            new AddVariantTypeChange(link, type),
            new RemoveVariantTypeChange(link, deletedType),
            new DeleteChange<VariantType>(deletedType),
            new JsonPatchChange<Variant>(link, new JsonPatchDocument<Variant>().Replace(v => v.HideMinorEntry, true)),
            new AddVariantChange(Guid.NewGuid(), variant.Id, entries["deleted before"].Id),
            new AddVariantChange(Guid.NewGuid(), variant.Id, entries["deleted after"].Id),
            new AddVariantChange(Guid.NewGuid(), entries["x"].Id, entries["y"].Id),
            new MoveSenseToEntryChange(entries["y"].Senses[0].Id, entries["moved to"].Id, 1),
            new MoveComponentWithSenseChange(component));
        // An old app doesn't know that these change variants, or that the component closes a loop with one
        var closesLoop = Guid.NewGuid();
        await Apply(new DeleteChange<Entry>(entries["deleted after"].Id));
        await Apply(new AddEntryComponentChange(closesLoop, 1, entries["y"].Id, entries["x"].Id));
        var expected = await AllSnapshots();
        (await _fixture.DbContext.ComplexFormComponents.AnyAsync(c => c.Id == closesLoop)).Should().BeFalse();

        await StoreAsOlderApp(version, closesLoop, component, entries["y"]);
        await StoreModelVersion(_fixture.DataModel, version);
        _fixture.DbContext.Variants.Should().BeEmpty();
        (await ComponentEntries(main)).Should().Contain(entries["y"].Id);

        var result = await _fixture.DataModel.ReconcileModelVersions();

        result.StoredVersion.Should().Be(version);
        result.FullRegeneration.Should().Be(version < LcmCrdtKernel.ComponentLinksModelVersion);
        (await ComponentEntries(main)).Should().BeEquivalentTo([entries["x"].Id, entries["moved to"].Id]);
        var links = await _fixture.DbContext.Variants.ToLinqToDB().ToArrayAsyncLinqToDB();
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

    /// <summary>
    /// An app at version 4 keeps both words, and adds things to the one that a newer app merged. After its upgrade it has what
    /// the newer app has all along. It stores the changes it doesn't know in camelCase, as they came from the server.
    /// </summary>
    [Fact]
    public async Task AMergeStoredByVersion4_IsAppliedAfterTheUpgrade()
    {
        var (source, target, other, main) = (await CreateEntry("source"), await CreateEntry("target"), await CreateEntry("other"), await CreateEntry("main"));
        await AddLink(other, source);
        await Apply(
            new RepointChange<Sense>(source.Senses[0].Id, source.Id, target.Id, 2),
            new RepointChange<ComplexFormComponent>((await _fixture.DbContext.ComplexFormComponents.SingleAsync()).Id, source.Id, target.Id));
        await _fixture.DataModel.AddChanges(Guid.NewGuid(), [new MergeChange<Entry>(source.Id, target.Id), new TakeMergedChange<Entry>(target.Id, source.Id)]);
        // Two of main's three senses are merged into the third, and one of those comes back
        var (kept, merged, undone) = (main.Senses[0].Id, Guid.NewGuid(), Guid.NewGuid());
        var (picture, undonePicture, example) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        await Apply(
            new CreateSenseChange(new Sense { Id = merged }, main.Id),
            new CreateSenseChange(new Sense { Id = undone }, main.Id),
            new CreateSensePictureChange(new Picture { Id = picture, MediaUri = new MediaUri(picture, "test") }, merged),
            new CreateSensePictureChange(new Picture { Id = undonePicture, MediaUri = new MediaUri(undonePicture, "test") }, undone),
            new CreateExampleSentenceChange(new ExampleSentence { Id = example }, merged),
            new RepointChange<ExampleSentence>(example, merged, kept));
        foreach (var id in new[] { merged, undone })
            await _fixture.DataModel.AddChanges(Guid.NewGuid(), [new MergeChange<Sense>(id, kept), new TakeMergedChange<Sense>(kept, id)]);
        await _fixture.DataModel.AddChanges(Guid.NewGuid(), [new UndoSenseMergeChange(undone, main.Id, kept, [undonePicture]), new RemoveSensePictureChange(undonePicture, kept)]);
        var (lateSense, lateVariant) = (Guid.NewGuid(), Guid.NewGuid());
        await Apply(
            new CreateSenseChange(new Sense { Id = lateSense }, source.Id),
            new AddVariantChange(lateVariant, source.Id, main.Id));
        var expected = await LatestSnapshots(_fixture);

        await using var device = MiniLcmApiFixture.Create(seedWs: false, projectId: _fixture.GetService<CurrentProjectService>().ProjectData.Id);
        await device.InitializeAsync();
        var commits = (await _fixture.DataModel.GetChanges(new SyncState(new Dictionary<Guid, long>()))).MissingFromClient;
        var readUnknown = OldApp(4);
        List<(ChangeEntity<IChange> Change, string Stored)> unknown = [];
        foreach (var commit in commits)
        {
            foreach (var change in commit.ChangeEntities.Where(c => c.EntityId == lateSense || c.EntityId == lateVariant)) change.AuthoredModelVersion = 4;
            // An app that doesn't know a change stores it, but applies nothing
            foreach (var change in commit.ChangeEntities.ToArray())
            {
                if (readUnknown(change.Change) is not { } stored) continue;
                unknown.Add((change, stored));
                commit.ChangeEntities.Remove(change);
            }
        }
        unknown.Should().HaveCount(10);
        await ((ISyncable)device.DataModel).AddRangeFromSync(commits);
        (await device.Api.GetEntry(source.Id))!.Senses.Should().HaveCount(2);
        device.DbContext.ChangeTracker.Clear();
        device.DbContext.AddRange(unknown.Select(u => u.Change));
        await device.DbContext.SaveChangesAsync();
        foreach (var (change, stored) in unknown) await StoreChange(device, change, stored);
        await StoreModelVersion(device.DataModel, 4);

        var result = await device.DataModel.ReconcileModelVersions();

        result.StoredVersion.Should().Be(4);
        result.FullRegeneration.Should().BeFalse();
        (await device.Api.GetEntry(source.Id)).Should().BeNull();
        var upgraded = (await device.Api.GetEntry(target.Id))!;
        upgraded.Senses.Select(s => s.Id).Should().BeEquivalentTo([target.Senses[0].Id, source.Senses[0].Id, lateSense]);
        upgraded.ComplexForms.Should().ContainSingle();
        upgraded.VariantOf.Should().ContainSingle();
        (await device.Api.GetEntry(main.Id))!.Senses.Select(s => (s.Id, s.Pictures.SingleOrDefault()?.Id, s.ExampleSentences.Count)).Should()
            .BeEquivalentTo([(kept, (Guid?)picture, 1), (undone, undonePicture, 0)]);
        (await LatestSnapshots(device)).Should().BeEquivalentTo(expected);
        await device.DataModel.RegenerateSnapshots();
        (await LatestSnapshots(device)).Should().BeEquivalentTo(expected);
    }

    private async Task Apply(params IChange[] changes)
    {
        foreach (var change in changes) await _fixture.DataModel.AddChange(Guid.NewGuid(), change);
    }

    /// <summary>
    /// What an older app has: every commit, no variants, the component it didn't see a loop for, and one that didn't follow its sense.
    /// The changes it doesn't know are in camelCase
    /// </summary>
    private async Task StoreAsOlderApp(int version, Guid closesLoop, Guid component, Entry componentEntry)
    {
        var database = _fixture.DbContext.Database;
        await database.ExecuteSqlAsync($"DELETE FROM \"Variants\"");
        await database.ExecuteSqlAsync($"DELETE FROM \"VariantType\"");
        await database.ExecuteSqlAsync($"DELETE FROM \"Snapshots\" WHERE \"TypeName\" IN ('Variant', 'VariantType')");
        await Execute($"""
            UPDATE "Snapshots" SET "EntityIsDeleted" = 0, "Entity" = json_set("Entity", '$.Obj.DeletedAt', NULL)
            WHERE "EntityId" = {closesLoop}
            """);
        await database.ExecuteSqlAsync($"""
            UPDATE "Snapshots" SET "Entity" = json_set("Entity", '$.Obj.ComponentEntryId', {componentEntry.Id.ToString()})
            WHERE "EntityId" = {component}
            """);
        await Execute($"""UPDATE "ComplexFormComponents" SET "ComponentEntryId" = {componentEntry.Id} WHERE "Id" = {component}""");

        var readUnknown = OldApp(version);
        var unread = 0;
        foreach (var commit in (await _fixture.DataModel.GetChanges(new SyncState(new Dictionary<Guid, long>()))).MissingFromClient)
        {
            foreach (var entity in commit.ChangeEntities)
            {
                if (readUnknown(entity.Change) is not { } stored)
                {
                    await Execute($"""UPDATE "ChangeEntities" SET "AuthoredModelVersion" = {version} WHERE "CommitId" = {commit.Id} AND "Index" = {entity.Index}""");
                    continue;
                }
                await StoreChange(_fixture, entity, stored);
                unread++;
            }
        }
        unread.Should().BeGreaterThan(10);
    }

    /// <returns>what an app at this version stores for a change it receives and doesn't know, or null if it knows it</returns>
    private Func<IChange, string?> OldApp(int version)
    {
        var known = _fixture.HarmonyConfig.ModelVersions.Where(v => v.Number <= version).SelectMany(v => v.Changes).Select(c => c.ChangeType).ToHashSet();
        var options = new HarmonyConfig { UnknownChangeHandling = UnknownChangeHandling.Fallback }.JsonSerializerOptions;
        return change =>
        {
            var received = JsonSerializer.Serialize(change, TestJsonOptions.Sync());
            if (known.Contains(JsonNode.Parse(received)!["$type"]!.GetValue<string>())) return null;
            var stored = JsonSerializer.Serialize(JsonSerializer.Deserialize<IChange>(received, options), options);
            stored.Should().Contain("\"entityId\"");
            return stored;
        };
    }

    private static async Task StoreChange(MiniLcmApiFixture device, ChangeEntity<IChange> change, string json) =>
        (await device.DbContext.Database.ExecuteSqlAsync($"""UPDATE "ChangeEntities" SET "Change" = {json} WHERE "CommitId" = {change.CommitId} AND "Index" = {change.Index}"""))
        .Should().Be(1);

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

    private static async Task<string[]> LatestSnapshots(MiniLcmApiFixture device) =>
    [
        ..await SnapshotRows("Entry", device), ..await SnapshotRows("Sense", device),
        ..await SnapshotRows("ComplexFormComponent", device), ..await SnapshotRows("Variant", device)
    ];

    private Task<string[]> SnapshotRows(string typeName) => SnapshotRows(typeName, _fixture);

    private static async Task<string[]> SnapshotRows(string typeName, MiniLcmApiFixture device)
    {
        return await device.DbContext.Database.SqlQuery<string>($"""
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
