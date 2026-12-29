using System.Text.Json;
using LcmCrdt.Changes;
using Microsoft.EntityFrameworkCore;
using SIL.Harmony;
using SIL.Harmony.Changes;
using SIL.Harmony.Db;
using Xunit.Abstractions;

namespace LcmCrdt.Tests.Lab;

/// <summary>Lab, never to be merged. The stored mark: two reviewers, taking it away, delete and restore, older apps, speed</summary>
public class ReviewMarkTests(ITestOutputHelper output)
{
    private static async Task<Guid[]> Seen(MiniLcmApiFixture d, Guid id) => [.. (await LabTouches.Of(d, id)).Select(t => t.CommitId)];

    private static async Task Mark(MiniLcmApiFixture d, Guid id) =>
        await d.Add(new SetReviewMarkChange(ReviewMark.IdFor(id), id, await Seen(d, id)));

    private static Task Unmark(MiniLcmApiFixture d, Guid id) => d.Add(new SetReviewMarkChange(ReviewMark.IdFor(id), id, null));

    private static Task Edit(MiniLcmApiFixture d, Guid senseId, string gloss) =>
        d.Add(new JsonPatchChange<Sense>(senseId, new() { Operations = { new("replace", "/Gloss/en", null, gloss) } }));

    private static async Task<string> State(MiniLcmApiFixture d, Guid id)
    {
        var marks = await d.DbContext.Set<ReviewMark>().AsNoTracking().Where(m => m.EntryId == id).ToListAsync();
        marks.Count.Should().BeLessThanOrEqualTo(1);
        if (marks is not [{ Seen: { } }]) return "not marked";
        return (await LabTouches.ChangedSinceMarked(d)).Contains(id) ? "changed since" : "reviewed";
    }

    [Theory, InlineData(true), InlineData(false)]
    public async Task ALateOfflineEdit_MakesItStale_AndMarkingAgainClearsThat(bool order)
    {
        await using var devices = await LabDevices.Create();
        var entry = await devices.First.SeedEntry();
        await devices.Sync();
        await Edit(devices.Second, entry.Senses[0].Id, "offline");
        await Mark(devices.First, entry.Id);
        await devices.First.Add(new JsonPatchChange<Entry>(entry.Id, new() { Operations = { new("replace", "/HomographNumber", null, 1) } }));
        (await State(devices.First, entry.Id)).Should().Be("reviewed");
        await devices.Sync(order);
        await devices.ShouldBothHave(d => State(d, entry.Id), "changed since");
        await Mark(devices.Second, entry.Id);
        await devices.Sync(order);
        await devices.ShouldBothHave(d => State(d, entry.Id), "reviewed");
    }

    /// <summary>Each reviewer saw an edit that the other didn't: nobody saw the word as it is now</summary>
    [Theory, InlineData(true), InlineData(false)]
    public async Task TwoReviewersOffline_WhoSawDifferentEdits_LeaveOneStaleMark(bool order)
    {
        await using var devices = await LabDevices.Create();
        var entry = await devices.First.SeedEntry();
        await devices.Sync();
        foreach (var d in new[] { devices.First, devices.Second })
        {
            await Edit(d, entry.Senses[0].Id, "edit of this device");
            await Mark(d, entry.Id);
        }
        await devices.Sync(order);
        await devices.ShouldBothHave(d => State(d, entry.Id), "changed since");
    }

    [Theory, InlineData(true), InlineData(false)]
    public async Task TwoReviewersOffline_WhoSawTheSame_LeaveOneMark(bool order)
    {
        await using var devices = await LabDevices.Create();
        var entry = await devices.First.SeedEntry();
        await devices.Sync();
        await Mark(devices.First, entry.Id);
        await Mark(devices.Second, entry.Id);
        await devices.Sync(order);
        await devices.ShouldBothHave(d => State(d, entry.Id), "reviewed");
    }

    [Theory]
    [InlineData(true, "not marked")]
    [InlineData(false, "reviewed")]
    public async Task MarkAndUnmarkOffline_TheLaterWins(bool unmarkIsLater, string expected)
    {
        await using var devices = await LabDevices.Create();
        var entry = await devices.First.SeedEntry();
        await Mark(devices.First, entry.Id);
        await devices.Sync();
        if (!unmarkIsLater) await Unmark(devices.First, entry.Id);
        await Mark(devices.Second, entry.Id);
        if (unmarkIsLater) await Unmark(devices.First, entry.Id);
        await devices.Sync();
        await devices.ShouldBothHave(d => State(d, entry.Id), expected);
    }

    [Fact]
    public async Task ADeletedWord_ComesBackWithItsMark_AndAsksForAnotherLook()
    {
        await using var devices = await LabDevices.Create();
        var entry = await devices.First.SeedEntry();
        await devices.Sync();
        await devices.First.Api.DeleteEntry(entry.Id);
        await Mark(devices.Second, entry.Id);
        await devices.Sync();
        (await devices.Second.Api.GetEntry(entry.Id)).Should().BeNull();
        await devices.First.RestoreEntry(entry);
        await devices.Sync();
        await devices.ShouldBothHave(d => State(d, entry.Id), "changed since");
    }

    [Theory, InlineData(true), InlineData(false)]
    public async Task MergeAndUndo(bool order)
    {
        await using var devices = await LabDevices.Create();
        var (first, second) = (devices.First, devices.Second);
        var gone = await first.SeedEntry("gone");
        var stays = await first.SeedEntry("stays");
        await Mark(first, gone.Id);
        await Mark(first, stays.Id);
        await devices.Sync();

        var result = (await first.Api.GetEntry(stays.Id))!;
        await first.Api.MergeEntries((await first.Api.GetEntry(gone.Id))!, (await first.Api.GetEntry(stays.Id))!, result);
        (await State(first, stays.Id)).Should().Be("changed since", "it got a meaning");
        await Mark(first, stays.Id);
        (await State(first, stays.Id)).Should().Be("reviewed");
        await Edit(second, gone.Senses[0].Id, "offline, before the merge was known");
        await devices.Sync(order);
        await devices.ShouldBothHave(d => State(d, stays.Id), "changed since");
        await Mark(second, stays.Id);
        await devices.Sync(order);
        await devices.ShouldBothHave(d => State(d, stays.Id), "reviewed");

        await first.Api.UndoMergeEntries(gone.Id);
        await devices.Sync(order);
        (await first.Api.GetEntry(gone.Id))!.Senses.Should().HaveCount(1);
        await devices.ShouldBothHave(d => State(d, stays.Id), "changed since");
        await devices.ShouldBothHave(d => State(d, gone.Id), "changed since");
    }

    [Fact]
    public async Task TheStoredFormat()
    {
        await using var devices = await LabDevices.Create();
        var id = new Guid("11111111-2222-3333-4444-555555555555");
        ReviewMark.IdFor(id).ToString().Should().Be(StoredId);
        var options = devices.First.HarmonyConfig.JsonSerializerOptions;
        JsonSerializer.Serialize<IChange>(new SetReviewMarkChange(ReviewMark.IdFor(id), id, [new("aaaaaaaa-0000-0000-0000-000000000001")]), options)
            .Should().Be($$"""{"$type":"SetReviewMarkChange","EntryId":"{{id}}","Seen":["aaaaaaaa-0000-0000-0000-000000000001"],"EntityId":"{{StoredId}}"}""");
        JsonSerializer.Serialize<IChange>(new SetReviewMarkChange(ReviewMark.IdFor(id), id, null), options)
            .Should().Be($$"""{"$type":"SetReviewMarkChange","EntryId":"{{id}}","Seen":null,"EntityId":"{{StoredId}}"}""");
    }

    private const string StoredId = "0515230a-911e-586e-16e8-152a8597f83d";

    /// <summary>An app without the mark, and one with it that gets a mark with something newer inside</summary>
    [Theory]
    [InlineData("\"$type\":\"SetReviewMarkChange\"", "\"$type\":\"NotKnownYet\"", "not marked")]
    [InlineData("\"Seen\":", "\"FromANewerApp\":7,\"Seen\":", "reviewed")]
    public async Task AnOlderApp_StillEdits_AndPassesTheMarkOnUnchanged(string known, string sent, string state)
    {
        await using var devices = await LabDevices.Create();
        var entry = await devices.First.SeedEntry();
        await devices.Sync();
        var options = devices.First.HarmonyConfig.JsonSerializerOptions;
        var commit = await devices.First.DataModel.AddChanges(devices.First.ClientId(),
            [new SetReviewMarkChange(ReviewMark.IdFor(entry.Id), entry.Id, await Seen(devices.First, entry.Id))]);
        var json = JsonSerializer.Serialize(commit, options).Replace(known, sent);
        json.Should().Contain(sent);
        var older = devices.Second;
        await ((ISyncable)older.DataModel).AddRangeFromSync([JsonSerializer.Deserialize<Commit>(json, options)!]);
        (await State(older, entry.Id)).Should().Be(state);
        await Edit(older, entry.Senses[0].Id, "edited by the older app");
        (await older.Api.GetEntry(entry.Id))!.Senses[0].Gloss["en"].Should().Be("edited by the older app");
        await using var db = await older.GetService<IDbContextFactory<LcmCrdtDbContext>>().CreateDbContextAsync();
        var stored = await ((ICrdtDbContext)db).Commits.AsNoTracking().Include(c => c.ChangeEntities).SingleAsync(c => c.Id == commit.Id);
        foreach (var part in new[] { sent.Split(',')[0], (await Seen(devices.First, entry.Id))[0].ToString() })
            JsonSerializer.Serialize(stored, options).Should().Contain(part);
    }

    /// <summary>LAB_ENTRIES sets the size, LAB_OUT a file for the numbers</summary>
    [Fact, Trait("Category", "Lab")]
    public async Task Speed()
    {
        var count = int.TryParse(Environment.GetEnvironmentVariable("LAB_ENTRIES"), out var n) ? n : 300;
        await using var device = MiniLcmApiFixture.Create(fileBacked: true);
        await device.InitializeAsync();
        var ids = Enumerable.Range(0, count).Select(_ => Guid.NewGuid()).ToArray();
        var senses = ids.Select(_ => Guid.NewGuid()).ToArray();
        var lab = new LabTimer(output, "marks", count);
        await lab.Time("create entries", () => device.Api.BulkCreateEntries(LabTimer.Entries(ids, senses)));
        // five edits to every fourth word, each its own commit, as typing makes them
        await lab.Time("edit", async () =>
        {
            for (var i = 0; i < Math.Min(count, 2000); i += 4)
                for (var e = 0; e < 5; e++) await Edit(device, senses[i], $"edit {e}");
        });
        lab.Size(device.DbPath!);
        await lab.Time("find the words changed since their mark, before any mark", () => LabTouches.ChangedSinceMarked(device));
        await lab.Time("the changes of one word", () => LabTouches.Of(device, ids[0]));
        var seen = await LabTouches.OfAll(device);
        await lab.Time("mark all, in commits of 100", () => device.DataModel.AddManyChanges(device.ClientId(),
            ids.Select(IChange (id) => new SetReviewMarkChange(ReviewMark.IdFor(id), id, seen[id])), () => null));
        lab.Size(device.DbPath!);
        await lab.Time("mark one", () => device.Add(new SetReviewMarkChange(ReviewMark.IdFor(ids[0]), ids[0], seen[ids[0]])));
        foreach (var s in senses.TakeLast(10)) await Edit(device, s, "after the mark");
        for (var i = 0; i < 3; i++)
            await lab.Time("find the words changed since their mark", async () => (await LabTouches.ChangedSinceMarked(device)).Should().BeEquivalentTo(ids.TakeLast(10)));
        await lab.Time("load all words, as a hash would need", async () => (await device.Api.GetAllEntries().CountAsync()).Should().Be(count));
        await lab.Time("replay the whole history", () => device.DataModel.RegenerateSnapshots());
        (await LabTouches.ChangedSinceMarked(device)).Should().HaveCount(10);
    }
}
