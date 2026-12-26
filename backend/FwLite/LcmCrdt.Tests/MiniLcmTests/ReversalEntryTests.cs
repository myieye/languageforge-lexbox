using System.Text.Json;
using LcmCrdt.Changes;
using Microsoft.EntityFrameworkCore;
using MiniLcm.SyncHelpers;
using SIL.Harmony.Db;

namespace LcmCrdt.Tests.MiniLcmTests;

public class ReversalEntryTests : MiniLcmTestBase
{
    private readonly MiniLcmApiFixture _fixture = new();

    protected override async Task<IMiniLcmApi> NewApi()
    {
        await _fixture.InitializeAsync();
        return _fixture.Api;
    }

    public override async Task DisposeAsync()
    {
        await base.DisposeAsync();
        await _fixture.DisposeAsync();
    }

    private static ReversalEntry NewEntry(string form, string writingSystem = "es", ReversalEntry? parent = null, double order = 0, params Guid[] senseIds) =>
        new() { Id = Guid.NewGuid(), WritingSystem = writingSystem, Form = { { writingSystem, form } }, ParentId = parent?.Id, Order = order, SenseIds = [.. senseIds] };

    private async Task<Entry> CreateEntry(int senseCount) => await Api.CreateEntry(new Entry
    {
        LexemeForm = { { "en", "word" } },
        Senses = [.. Enumerable.Range(0, senseCount).Select(i => new Sense { Gloss = { { "en", "gloss" + i } } })]
    });

    [Fact]
    public async Task ReadsEveryFieldBack()
    {
        var senses = (await CreateEntry(2)).Senses;
        var parent = NewEntry("fruta");
        var entry = NewEntry("manzana", parent: parent, order: 2, senseIds: [senses[1].Id, senses[0].Id]);
        entry.Form["en"] = "apple";
        entry.PartOfSpeechId = Guid.NewGuid();
        var empty = new ReversalEntry { Id = Guid.NewGuid(), WritingSystem = "fr" };

        await Api.CreateReversalEntries([parent, entry, empty]);

        (await Api.GetReversalEntries().ToArrayAsync()).Should().BeEquivalentTo([parent, entry, empty]);
        (await Api.GetReversalEntry(entry.Id)).Should().BeEquivalentTo(entry, options => options.WithStrictOrdering());
        (await Api.GetReversalEntry(Guid.NewGuid())).Should().BeNull();
        (await Api.GetReversalEntriesForSense(senses[0].Id).ToArrayAsync()).Should().BeEquivalentTo([entry]);
        (await Api.GetReversalEntriesForSense(Guid.NewGuid()).ToArrayAsync()).Should().BeEmpty();
    }

    [Fact]
    public async Task ReturnsOneIndexWithSubentriesInOrder()
    {
        var fruit = NewEntry("fruta", "es-MX");
        var pear = NewEntry("pera", "es-MX", fruit, 1);
        var apple = NewEntry("manzana", "es-mx", fruit, 2);
        var redApple = NewEntry("manzana roja", "es-MX", apple, 1);
        var fig = NewEntry("higo", "es-MX", fruit, 3);
        var french = NewEntry("fruit", "fr");
        await Api.CreateReversalEntries([fruit, fig, apple, french, redApple, pear]);

        foreach (var code in new[] { "es-MX", "es-mx" })
            (await Api.GetReversalEntries(code).Select(e => e.Id).ToArrayAsync()).Should().Equal(fruit.Id, pear.Id, apple.Id, redApple.Id, fig.Id);
        (await Api.GetReversalEntries("fr").Select(e => e.Id).ToArrayAsync()).Should().Equal(french.Id);
    }

    [Fact]
    public async Task AParentInAnotherIndexDoesNotCount()
    {
        var parent = NewEntry("fruit", "fr");
        var entry = NewEntry("manzana", "es", parent);
        await Api.CreateReversalEntries([parent, entry]);

        (await Api.GetReversalEntries("es").ToArrayAsync()).Should().ContainSingle().Which.ParentId.Should().BeNull();
        (await Api.GetReversalEntry(entry.Id))!.ParentId.Should().BeNull();
    }

    [Fact]
    public async Task UpdateChangesOnlyWhatIsDifferent()
    {
        var senses = (await CreateEntry(4)).Senses.Select(s => s.Id).ToArray();
        var parent = NewEntry("fruta");
        var before = NewEntry("manzana", senseIds: [senses[0], senses[1], senses[2]]);
        await Api.CreateReversalEntries([parent, before]);
        var after = before.Copy();
        after.Form = new() { { "en", "apple" } };
        after.WritingSystem = "es-MX";
        after.PartOfSpeechId = Guid.NewGuid();
        after.ParentId = parent.Id;
        after.Order = 2;
        after.SenseIds = [senses[2], senses[3], senses[0]];

        await Api.UpdateReversalEntries([(before, after)]);

        var stored = await _fixture.DbContext.ReversalEntries.SingleAsync(e => e.Id == before.Id);
        stored.Should().BeEquivalentTo(after, options => options.WithStrictOrdering());

        var commits = await ((ICrdtDbContext)_fixture.DbContext).Commits.CountAsync();
        await Api.UpdateReversalEntries([(after, after.Copy())]);
        (await ((ICrdtDbContext)_fixture.DbContext).Commits.CountAsync()).Should().Be(commits);
        after.PartOfSpeechId = null;
        await Api.UpdateReversalEntries([(stored, after)]);
        (await Api.GetReversalEntry(before.Id))!.PartOfSpeechId.Should().BeNull();
    }

    [Fact]
    public async Task DeletedSenseIsHidden_ButStaysStored()
    {
        var entry = await CreateEntry(2);
        var reversalEntry = NewEntry("fruta", senseIds: [entry.Senses[0].Id, entry.Senses[1].Id]);
        await Api.CreateReversalEntries([reversalEntry]);

        await Api.DeleteSense(entry.Id, entry.Senses[0].Id);

        (await Api.GetReversalEntry(reversalEntry.Id))!.SenseIds.Should().Equal(entry.Senses[1].Id);
        (await Api.GetReversalEntries().SingleAsync()).SenseIds.Should().Equal(entry.Senses[1].Id);
        (await Api.GetReversalEntriesForSense(entry.Senses[0].Id).ToArrayAsync()).Should().BeEmpty();
        (await _fixture.DbContext.ReversalEntries.SingleAsync()).SenseIds.Should().Equal(reversalEntry.SenseIds);
    }

    /// <summary>An index with thousands of entries can get another writing system, or be deleted</summary>
    [Fact]
    public async Task ManyUpdatesAndDeletesNeedFewCommits_AndASyncThatStoppedHalfwayGoesOn()
    {
        var fruit = NewEntry("fruta");
        ReversalEntry[] entries = [fruit, .. Enumerable.Range(1, 249).Select(i => NewEntry("fruta " + i, parent: fruit, order: i))];
        await Api.CreateReversalEntries(entries);
        var recoded = entries.Select(e => e with { WritingSystem = "fr" }).ToArray();

        await Api.UpdateReversalEntries([.. entries.Zip(recoded).Take(100)]);
        (await CommitsOf(() => ReversalEntrySync.Sync([.. recoded.Select(e => e.Copy())], new HashSet<Guid>(), Api))).Should().BeInRange(1, 5);
        await ShouldBe(recoded);

        await Api.DeleteReversalEntries([.. entries.Take(100).Select(e => e.Id)]);
        (await CommitsOf(() => ReversalEntrySync.Sync([], new HashSet<Guid>(), Api))).Should().BeInRange(1, 5);
        await ShouldBe([]);

        async Task<int> CommitsOf(Func<Task> action)
        {
            var before = await ((ICrdtDbContext)_fixture.DbContext).Commits.CountAsync();
            await action();
            return await ((ICrdtDbContext)_fixture.DbContext).Commits.CountAsync() - before;
        }

        async Task ShouldBe(ReversalEntry[] expected)
        {
            (await Api.GetReversalEntries().ToArrayAsync()).Should().BeEquivalentTo(expected);
            await _fixture.DataModel.RegenerateSnapshots();
            (await Api.GetReversalEntries().ToArrayAsync()).Should().BeEquivalentTo(expected);
        }
    }

    /// <summary>A copied text would go stale, and grow every later snapshot of the sense</summary>
    [Fact]
    public async Task NoTextOfAReversalEntryIsStoredAnywhereElse()
    {
        const string form = "the-form-of-the-reversal-entry";
        var entry = await CreateEntry(2);
        var before = NewEntry(form, senseIds: [entry.Senses[0].Id]);
        var parent = NewEntry("fruta");
        await Api.CreateReversalEntries([parent, before]);
        var after = before.Copy();
        after.SenseIds = [entry.Senses[1].Id];
        after.ParentId = parent.Id;
        after.Order = 1;
        await Api.UpdateReversalEntries([(before, after)]);
        await Api.UpdateSense(entry.Id, entry.Senses[1].Id, new UpdateObjectInput<Sense>().Set(s => s.Gloss["en"], "edited"));

        JsonSerializer.Serialize(await Api.GetEntry(entry.Id)).Should().NotContain(form).And.NotContain(before.Id.ToString());
        var changes = await _fixture.DbContext.Database.SqlQuery<string>($"""SELECT "Change" AS "Value" FROM "ChangeEntities" """).ToArrayAsync();
        changes.Should().ContainSingle(c => c.Contains(form)).Which.Should().Contain(nameof(CreateReversalEntryChange));
        changes.Should().NotContain(c => c.Contains("gloss1") && c.Contains("Reversal"));
        var snapshots = await _fixture.DbContext.Database
            .SqlQuery<string>($"""SELECT "Entity" AS "Value" FROM "Snapshots" WHERE "TypeName" <> 'ReversalEntry'""").ToArrayAsync();
        snapshots.Should().NotBeEmpty().And.NotContain(s => s.Contains(form));
        snapshots.Should().NotContain(s => s.Contains(before.Id.ToString()));
    }

    /// <summary>EF can rebuild a table in a later migration, and that drops its triggers</summary>
    [Fact]
    public async Task TheMigratedDatabaseHasTheTriggers()
    {
        var triggers = await _fixture.DbContext.Database
            .SqlQuery<string>($"""SELECT "name" AS "Value" FROM "sqlite_master" WHERE "type" = 'trigger' AND "tbl_name" = 'ReversalEntry'""").ToArrayAsync();
        triggers.Should().BeEquivalentTo("ReversalEntry_Insert", "ReversalEntry_Update", "ReversalEntry_Delete");
    }
}
