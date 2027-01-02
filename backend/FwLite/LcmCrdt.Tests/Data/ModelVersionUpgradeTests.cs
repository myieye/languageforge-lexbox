using LcmCrdt.Changes;
using LcmCrdt.Changes.Entries;
using LcmCrdt.Changes.Merging;
using LcmCrdt.MiniLcmImp;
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
    /// <summary>The last one that added links with the old rules</summary>
    private const int OldRulesVersion = 3;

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

    /// <summary>A device that receives the fixture's changes as if an app with the old rules had made them</summary>
    private async Task<MiniLcmApiFixture> ReceiveAsWrittenByOldApp(Guid? exceptEntity = null)
    {
        var device = MiniLcmApiFixture.Create(seedWs: false, projectId: _fixture.GetService<CurrentProjectService>().ProjectData.Id);
        await device.InitializeAsync();
        var commits = (await _fixture.DataModel.GetChanges(new SyncState(new Dictionary<Guid, long>()))).MissingFromClient;
        foreach (var change in commits.SelectMany(c => c.ChangeEntities).Where(c => c.EntityId != exceptEntity || c.Change is DeleteChange<ComplexFormComponent>)) change.AuthoredModelVersion = OldRulesVersion;
        await ((ISyncable)device.DataModel).AddRangeFromSync(commits);
        return device;
    }

    private async Task<(Guid, Guid, Guid?)[]> VisibleLinksWhenWrittenByOldApp(Guid? exceptEntity = null)
    {
        await using var device = await ReceiveAsWrittenByOldApp(exceptEntity);
        return [.. (await device.Api.GetAllEntries().ToArrayAsync()).SelectMany(e => e.Components)
            .Select(c => (c.ComplexFormEntryId, c.ComponentEntryId, c.ComponentSenseId))];
    }

    [Fact]
    public async Task ALinkFromAnOldApp_FollowsItsSense()
    {
        var complexForm = await CreateEntry("complex form");
        var named = await CreateEntry("named");
        var owner = await CreateEntry("owner of the sense");
        await AddLink(complexForm, named, owner.Senses[0].Id);

        (await VisibleLinksWhenWrittenByOldApp()).Should().Equal((complexForm.Id, owner.Id, owner.Senses[0].Id));
    }

    [Fact]
    public async Task AWrongEntryThatAnOldAppRepaired_DoesNotLoseTheLink()
    {
        var complexForm = await CreateEntry("complex form");
        var named = await CreateEntry("named");
        var owner = await CreateEntry("owner of the sense");
        // what a sync with FieldWorks did, depending on the order of the entries
        var wrong = await AddLink(complexForm, named, owner.Senses[0].Id);
        await AddLink(complexForm, owner, owner.Senses[0].Id);
        await _fixture.DataModel.AddChange(Guid.NewGuid(), new DeleteChange<ComplexFormComponent>(wrong));

        (await VisibleLinksWhenWrittenByOldApp()).Should().Equal((complexForm.Id, owner.Id, owner.Senses[0].Id));
    }

    [Fact]
    public async Task ALinkThatAnOldAppDropped_DoesNotReplaceALaterOne()
    {
        var a = await CreateEntry("a");
        var b = await CreateEntry("b");
        await AddLink(a, b, b.Senses[0].Id);
        await AddLink(b, a);
        await AddLink(a, b);

        (await VisibleLinksWhenWrittenByOldApp()).Should().BeEquivalentTo([(a.Id, b.Id, (Guid?)b.Senses[0].Id), (a.Id, b.Id, null)]);
    }

    /// <summary>
    /// A new app adds a link while its sense moves. An old FwHeadless sees it under the old entry and replaces it, in one order or the other.
    /// The one it adds takes the place of the one that followed, so it doesn't matter which change comes first.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ANewLinkThatAnOldAppReplaces_IsKeptOnce(bool addFirst)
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

        (await VisibleLinksWhenWrittenByOldApp(exceptEntity: link)).Should().Equal((complexForm.Id, newOwner.Id, senseId));
    }

    [Theory]
    [InlineData(2)]
    [InlineData(OldRulesVersion)]
    public async Task NewLinksThatAnOldAppReceived_AreReplayed(int version)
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

        // What the old app stored: the change's own entry, and no loops through a sense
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
        await OlderApp.StoreModelVersion(_fixture.DataModel, version);
        (await ComponentEntries(other)).Should().BeEquivalentTo([a.Id, b.Id, a.Id]);
        (await ComponentEntries(c)).Should().BeEmpty();

        var result = await _fixture.DataModel.ReconcileModelVersions();

        result.StoredVersion.Should().Be(version);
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
    public async Task ALinkFromAnOldApp_LoopsWithAVariantOnlyBetweenEntries(bool throughSense)
    {
        var a = await CreateEntry("a");
        var b = await CreateEntry("b");
        await Apply(new AddVariantChange(Guid.NewGuid(), a.Id, b.Id, throughSense ? b.Senses[0].Id : null));
        await AddLink(b, a);

        (await VisibleLinksWhenWrittenByOldApp()).Should().HaveCount(throughSense ? 1 : 0);
    }

    /// <summary>An older app stores the changes it doesn't know as they came from the server, but can't apply them</summary>
    [Theory]
    [InlineData(2)]
    [InlineData(OldRulesVersion)]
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
            new MoveSenseToEntryChange(entries["y"].Senses[0].Id, entries["moved to"].Id, 1));
        // An old app doesn't know that these change variants, or that the component closes a loop with one
        var closesLoop = Guid.NewGuid();
        await Apply(new DeleteChange<Entry>(entries["deleted after"].Id));
        await Apply(new AddEntryComponentChange(closesLoop, 1, entries["y"].Id, entries["x"].Id));
        var expected = await AllSnapshots();
        (await _fixture.DbContext.ComplexFormComponents.AnyAsync(c => c.Id == closesLoop)).Should().BeFalse();

        await StoreAsOlderApp(version, closesLoop, component, entries["y"]);
        await OlderApp.StoreModelVersion(_fixture.DataModel, version);
        _fixture.DbContext.Variants.Should().BeEmpty();
        (await ComponentEntries(main)).Should().Contain(entries["y"].Id);

        var result = await _fixture.DataModel.ReconcileModelVersions();

        result.StoredVersion.Should().Be(version);
        result.FullRegeneration.Should().BeTrue();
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
    /// An app that doesn't know merges keeps both words, and adds things to the one that a newer app merged. After its upgrade
    /// it has what the newer app has all along.
    /// </summary>
    [Fact]
    public async Task AMergeStoredByAnOlderApp_IsAppliedAfterTheUpgrade()
    {
        var (source, target, other, undone) = (await CreateEntry("source"), await CreateEntry("target"), await CreateEntry("other"), await CreateEntry("undone"));
        await AddLink(other, source);
        var (picture, example) = (Guid.NewGuid(), Guid.NewGuid());
        await Apply(
            new CreateSensePictureChange(new Picture { Id = picture, MediaUri = new MediaUri(picture, "test") }, source.Senses[0].Id),
            new CreateExampleSentenceChange(new ExampleSentence { Id = example }, source.Senses[0].Id));
        await _fixture.DataModel.AddChanges(Guid.NewGuid(), [new MergeChange<Entry>(source.Id, target.Id, [new(source.Senses[0].Id, target.Senses[0].Id)])]);
        await _fixture.DataModel.AddChanges(Guid.NewGuid(), [new MergeChange<Sense>(undone.Senses[0].Id, target.Senses[0].Id), new MergeChange<Entry>(undone.Id, target.Id)]);
        await _fixture.DataModel.AddChanges(Guid.NewGuid(), [new UndoMergeChange<Entry>(undone.Id), new UndoMergeChange<Sense>(undone.Senses[0].Id)]);
        // From somebody who sees both
        var (lateSense, latePicture, lateLink) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        Guid[] late = [lateSense, latePicture, lateLink];
        await Apply(
            new CreateSenseChange(new Sense { Id = lateSense }, source.Id),
            new CreateSensePictureChange(new Picture { Id = latePicture, MediaUri = new MediaUri(latePicture, "test") }, source.Senses[0].Id),
            new AddEntryComponentChange(lateLink, 1, source.Id, undone.Id));
        var expected = await LatestSnapshots(_fixture);

        await using var device = await CreateOlderApp();
        var unknown = await Receive(device, c => late.Contains(c.EntityId) || c.Change is CreateSensePictureChange { PictureId: var id } && id == latePicture);
        unknown.Should().HaveCount(5);
        (await device.Api.GetEntry(source.Id))!.Senses.Should().HaveCount(2);
        await Upgrade(device, unknown);

        (await device.Api.GetEntry(source.Id)).Should().BeNull();
        var upgraded = (await device.Api.GetEntry(target.Id))!;
        upgraded.Senses.Select(s => s.Id).Should().BeEquivalentTo([target.Senses[0].Id, lateSense]);
        upgraded.Senses.Single(s => s.Id != lateSense).Pictures.Select(p => p.Id).Should().BeEquivalentTo([picture, latePicture]);
        upgraded.ComplexForms.Should().ContainSingle();
        upgraded.Components.Should().ContainSingle();
        (await device.Api.GetEntry(undone.Id))!.Senses.Should().ContainSingle();
        (await LatestSnapshots(device)).Should().BeEquivalentTo(expected);
        await device.DataModel.RegenerateSnapshots();
        (await LatestSnapshots(device)).Should().BeEquivalentTo(expected);
    }

    /// <summary>With chosen texts, also formatted ones, as the server returns the changes</summary>
    [Fact]
    public async Task EveryKindOfMergeChange_StoredByAnOlderApp_IsAppliedAfterTheUpgrade()
    {
        var bold = new RichString([new RichSpan { Text = "plain ", Ws = "en" }, new RichSpan { Text = "bold", Ws = "en", Bold = RichTextToggle.On }]);
        List<Entry> words = [];
        foreach (var name in new[] { "undone", "remaining", "deleted", "merged", "combined", "other" }) words.Add(await CreateEntry(name));
        var api = _fixture.Api;
        await Merge(words[0], words[1]);
        await api.UndoMergeEntries(words[0].Id);
        await Merge(words[3], words[2]);
        await api.DeleteEntry(words[2].Id);
        await _fixture.GetService<CrdtMergeApi>().SubmitCombineSenses(words[4].Senses[0].Id, words[5].Senses[0].Id);
        await api.DeleteSense(words[5].Id, words[5].Senses[0].Id);
        await Merge(words[4], words[1]);
        var expected = await LatestSnapshots(_fixture);

        await using var device = await CreateOlderApp();
        var unknown = await Receive(device, _ => false);
        unknown.Select(u => u.Change.Change.GetType()).Distinct().Should().BeEquivalentTo([
            typeof(MergeChange<Entry>), typeof(MergeChange<Sense>), typeof(UndoMergeChange<Entry>), typeof(UndoMergeChange<Sense>),
            typeof(DeleteWithMergedChange<Entry>), typeof(DeleteWithMergedChange<Sense>)
        ]);
        (await device.Api.GetAllEntries().CountAsync()).Should().Be(words.Count);
        await Upgrade(device, unknown);

        (await device.Api.GetAllEntries().ToArrayAsync()).Select(e => e.Id).Should().BeEquivalentTo([words[0].Id, words[1].Id, words[5].Id]);
        (await device.Api.GetEntry(words[1].Id))!.Note["en"].Should().Be(bold);
        (await LatestSnapshots(device)).Should().BeEquivalentTo(expected);
        await device.DataModel.RegenerateSnapshots();
        (await LatestSnapshots(device)).Should().BeEquivalentTo(expected);

        async Task Merge(Entry source, Entry target)
        {
            (source, target) = ((await api.GetEntry(source.Id))!, (await api.GetEntry(target.Id))!);
            var result = target.Copy();
            result.LexemeForm["en"] += "; " + source.LexemeForm["en"];
            result.Note["en"] = bold;
            var combined = source.Senses.ToDictionary(s => s.Id, _ => target.Senses[0].Id);
            if (combined.Count > 0) result.Senses[0].Definition["en"] = bold;
            await api.MergeEntries(source, target, result, combined);
        }
    }

    private async Task<MiniLcmApiFixture> CreateOlderApp()
    {
        var device = MiniLcmApiFixture.Create(seedWs: false, projectId: _fixture.GetService<CurrentProjectService>().ProjectData.Id);
        await device.InitializeAsync();
        return device;
    }

    /// <summary>Applies what an app with the old rules knows</summary>
    /// <returns>what it doesn't, as it stores that</returns>
    private async Task<List<(ChangeEntity<IChange> Change, string Stored)>> Receive(MiniLcmApiFixture device, Func<ChangeEntity<IChange>, bool> isByOldApp)
    {
        var commits = (await _fixture.DataModel.GetChanges(new SyncState(new Dictionary<Guid, long>()))).MissingFromClient;
        var readUnknown = OlderApp.UnknownChanges(_fixture.HarmonyConfig, OldRulesVersion);
        List<(ChangeEntity<IChange> Change, string Stored)> unknown = [];
        foreach (var commit in commits)
        {
            foreach (var change in commit.ChangeEntities.Where(isByOldApp))
                change.AuthoredModelVersion = OldRulesVersion;
            // An app that doesn't know a change stores it, but applies nothing
            foreach (var change in commit.ChangeEntities.ToArray())
            {
                if (readUnknown(change.Change) is not { } stored) continue;
                unknown.Add((change, stored));
                commit.ChangeEntities.Remove(change);
            }
        }
        await ((ISyncable)device.DataModel).AddRangeFromSync(commits);
        return unknown;
    }

    private static async Task Upgrade(MiniLcmApiFixture device, List<(ChangeEntity<IChange> Change, string Stored)> unknown)
    {
        device.DbContext.ChangeTracker.Clear();
        device.DbContext.AddRange(unknown.Select(u => u.Change));
        await device.DbContext.SaveChangesAsync();
        foreach (var (change, stored) in unknown) await OlderApp.StoreChange(device, change, stored);
        await OlderApp.StoreModelVersion(device.DataModel, OldRulesVersion);

        (await device.DataModel.ReconcileModelVersions()).StoredVersion.Should().Be(OldRulesVersion);
    }

    private async Task Apply(params IChange[] changes)
    {
        foreach (var change in changes) await _fixture.DataModel.AddChange(Guid.NewGuid(), change);
    }

    /// <summary>
    /// What an older app has: every commit, no variants, the component it didn't see a loop for, and one that didn't follow its sense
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

        (await OlderApp.StoreChanges(_fixture, version)).Should().BeEquivalentTo(
            "CreateVariantTypeChange", "jsonPatch:VariantType", "delete:VariantType", "AddVariantChange", "jsonPatch:Variant",
            "AddVariantTypeChange", "RemoveVariantTypeChange");
    }

    private static string Upper(Guid id) => id.ToString().ToUpperInvariant();

    private async Task<Guid[]> ComponentEntries(Entry entry) =>
        [.. (await _fixture.Api.GetEntry(entry.Id))!.Components.Select(c => c.ComponentEntryId)];

    private async Task Execute(FormattableString sql) =>
        (await _fixture.DbContext.Database.ExecuteSqlAsync(sql)).Should().Be(1);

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
        ..await SnapshotRows("Entry", device), ..await SnapshotRows("Sense", device), ..await SnapshotRows("ExampleSentence", device),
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
