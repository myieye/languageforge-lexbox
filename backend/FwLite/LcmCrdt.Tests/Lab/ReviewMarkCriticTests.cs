using System.Text.Json;
using LcmCrdt.Changes;
using Microsoft.EntityFrameworkCore;
using SIL.Harmony;
using SIL.Harmony.Changes;
using SIL.Harmony.Core;
using SIL.Harmony.Db;
using Xunit.Abstractions;

namespace LcmCrdt.Tests.Lab;

/// <summary>Lab, never to be merged. Attacks on the stored format of the reviewed mark, before it is permanent</summary>
public class ReviewMarkCriticTests(ITestOutputHelper output)
{
    private const int NewerApp = 99;

    private static async Task<Guid[]> Seen(MiniLcmApiFixture d, Guid id) => [.. (await LabTouches.Of(d, id)).Select(t => t.CommitId)];
    private static async Task Mark(MiniLcmApiFixture d, Guid id) => await d.Add(new SetReviewMarkChange(ReviewMark.IdFor(id), id, await Seen(d, id)));
    private static JsonPatchChange<Sense> Gloss(Guid senseId, string gloss) => new(senseId, new() { Operations = { new("replace", "/Gloss/en", null, gloss) } });

    private static async Task<string> State(MiniLcmApiFixture d, Guid id)
    {
        var mark = await d.DbContext.Set<ReviewMark>().AsNoTracking().SingleOrDefaultAsync(m => m.EntryId == id);
        if (mark?.Seen is null) return "not marked";
        return (await LabTouches.ChangedSinceMarked(d)).Contains(id) ? "changed since" : "reviewed";
    }

    private static async Task<(LabDevices, Entry)> Start()
    {
        var devices = await LabDevices.Create();
        var entry = await devices.First.SeedEntry();
        await devices.Sync();
        return (devices, entry);
    }

    private static async Task Receive(MiniLcmApiFixture d, Commit commit, Func<string, string> asANewerAppWroteIt)
    {
        var options = d.HarmonyConfig.JsonSerializerOptions;
        var received = JsonSerializer.Deserialize<Commit>(asANewerAppWroteIt(JsonSerializer.Serialize(commit, options)), options)!;
        foreach (var change in received.ChangeEntities) change.AuthoredModelVersion = NewerApp;
        await ((ISyncable)d.DataModel).AddRangeFromSync([received]);
    }

    private static async Task<List<ChangeEntity<IChange>>> Changes(MiniLcmApiFixture d, Guid commitId)
    {
        await using var db = await d.GetService<IDbContextFactory<LcmCrdtDbContext>>().CreateDbContextAsync();
        return (await ((ICrdtDbContext)db).Commits.AsNoTracking().Include(c => c.ChangeEntities).SingleAsync(c => c.Id == commitId)).ChangeEntities;
    }

    /// <summary>
    /// A newer app writes a gloss and something unknown in one commit, as the FieldWorks sync does with 100 changes per commit.
    /// Leaving such commits out of the mark means the old app can't ever clear the word, or misses the gloss.
    /// So the mark names every commit the device had, and its model version says what that app could read.
    /// </summary>
    [Fact]
    public async Task ACommitThatIsOnlyPartlyReadable()
    {
        var (devices, entry) = await Start();
        await using var _ = devices;
        var old = devices.Second;
        var before = await Seen(old, entry.Id);
        var sense = entry.Senses[0].Id;
        var commit = await devices.First.DataModel.AddChanges(devices.First.ClientId(), [Gloss(sense, "readable"), new LabUndeleteSenseChange(sense)]);
        await Receive(old, commit, json => json.Replace("LabUndeleteSenseChange", "NotKnownYet"));
        (await old.Api.GetEntry(entry.Id))!.Senses[0].Gloss["en"].Should().Be("readable");
        (await Changes(old, commit.Id)).Select(c => c.Change is OpaqueChange).Should().BeEquivalentTo([false, true]);

        await old.Add(new SetReviewMarkChange(ReviewMark.IdFor(entry.Id), entry.Id, before));
        (await State(old, entry.Id)).Should().Be("changed since", "a mark without the commit doesn't clear the word");

        await Mark(old, entry.Id);
        (await State(old, entry.Id)).Should().Be("reviewed");
        await devices.Sync();
        var markCommit = (await devices.First.DbContext.Set<Commit>().AsNoTracking().ToArrayAsync()).Order().Last();
        var mark = (await Changes(devices.First, markCommit.Id)).Single();
        mark.Change.Should().BeOfType<SetReviewMarkChange>();
        mark.AuthoredModelVersion.Should().Be(old.HarmonyConfig.CurrentModelVersion).And.BeLessThan(NewerApp, "so a newer app knows what this one couldn't read");
    }

    /// <summary>A value for a field this app doesn't have is no OpaqueChange. Only its model version gives it away</summary>
    [Fact]
    public async Task ANewFieldInAKnownChange_IsSkippedWithoutATrace()
    {
        var (devices, entry) = await Start();
        await using var _ = devices;
        var commit = await devices.First.DataModel.AddChange(devices.First.ClientId(), Gloss(entry.Senses[0].Id, "x"));
        await Receive(devices.Second, commit, json => json.Replace("/Gloss/en", "/NewField"));
        var stored = (await Changes(devices.Second, commit.Id)).Single();
        stored.Change.Should().BeOfType<JsonPatchChange<Sense>>();
        stored.AuthoredModelVersion.Should().Be(NewerApp);
        (await devices.Second.Api.GetEntry(entry.Id))!.Senses[0].Gloss["en"].Should().Be("gloss");
    }

    /// <summary>An approval writes the text and the mark together. Nobody knows the commit's id before it is made</summary>
    [Fact]
    public async Task AMarkInTheSameCommitAsAnEdit()
    {
        var (devices, entry) = await Start();
        await using var _ = devices;
        await devices.First.Add(Gloss(entry.Senses[0].Id, "approved"),
            new SetReviewMarkChange(ReviewMark.IdFor(entry.Id), entry.Id, await Seen(devices.First, entry.Id)));
        await devices.Sync();
        await devices.ShouldBothHave(d => State(d, entry.Id), "reviewed");
        await devices.Second.Add(Gloss(entry.Senses[0].Id, "later"));
        await devices.Sync();
        await devices.ShouldBothHave(d => State(d, entry.Id), "changed since");
    }

    /// <summary>Somebody who was offline marks all words. The words that others had edited and checked meanwhile stay checked</summary>
    [Theory, InlineData(true), InlineData(false)]
    public async Task ALaterMarkThatSawLess_DoesNotReplaceOneThatSawMore(bool order)
    {
        var (devices, entry) = await Start();
        await using var _ = devices;
        await devices.First.Add(Gloss(entry.Senses[0].Id, "edited and checked"));
        await Mark(devices.First, entry.Id);
        await Mark(devices.Second, entry.Id);
        await devices.Sync(order);
        await devices.ShouldBothHave(d => State(d, entry.Id), "reviewed");
        await Mark(devices.Second, entry.Id);
        var marks = await devices.Second.DbContext.Set<ReviewMark>().AsNoTracking().ToArrayAsync();
        var last = (await devices.Second.DbContext.Set<Commit>().AsNoTracking().ToArrayAsync()).Order().Last();
        marks.Single().ReviewedAt.Should().Be(last.DateTime, "the same list again is a new mark");
    }

    /// <summary>
    /// One takes the mark away because something is wrong. The other, who doesn't know that, marks the word later and wins.
    /// An app can only tell if marks also name the commits that took a mark away. What it then shows can be decided later
    /// </summary>
    [Theory, InlineData(true), InlineData(false)]
    public async Task AMarkByAPersonWhoDidNotKnowItWasTakenAway(bool order)
    {
        var (devices, entry) = await Start();
        await using var _ = devices;
        var id = ReviewMark.IdFor(entry.Id);
        async Task MarkWide(MiniLcmApiFixture d) =>
            await d.Add(new SetReviewMarkChange(id, entry.Id, [.. await Seen(d, entry.Id), .. await TakenAway(d, id)]));
        async Task<string> KnewAll(MiniLcmApiFixture d) =>
            (await TakenAway(d, id)).Except((await d.DbContext.Set<ReviewMark>().AsNoTracking().SingleAsync()).Seen!).Any() ? "taken away unseen" : "knew all";
        await MarkWide(devices.First);
        await devices.Sync();
        await devices.First.Add(new SetReviewMarkChange(id, entry.Id, null));
        await MarkWide(devices.Second);
        await devices.Sync(order);
        await devices.ShouldBothHave(KnewAll, "taken away unseen");
        await MarkWide(devices.Second);
        await devices.Sync(order);
        await devices.ShouldBothHave(KnewAll, "knew all");
        await devices.ShouldBothHave(d => State(d, entry.Id), "reviewed");
    }

    private static async Task<Guid[]> TakenAway(MiniLcmApiFixture d, Guid markId)
    {
        await using var db = await d.GetService<IDbContextFactory<LcmCrdtDbContext>>().CreateDbContextAsync();
        var commits = await ((ICrdtDbContext)db).Commits.AsNoTracking().Include(c => c.ChangeEntities).ToArrayAsync();
        return [.. commits.Where(c => c.ChangeEntities.Any(e => e.EntityId == markId && e.Change is SetReviewMarkChange { Seen: null })).Select(c => c.Id)];
    }

    /// <summary>Two app versions side by side, one counts homograph numbers and one doesn't: a hash of the ids never agrees, the list does</summary>
    [Fact]
    public async Task AHashOfTheIds_NeedsTheSameRuleInEveryApp()
    {
        var (devices, entry) = await Start();
        await using var _ = devices;
        var d = devices.First;
        await d.Add(new JsonPatchChange<Entry>(entry.Id, new() { Operations = { new("replace", "/HomographNumber", null, 1) } }));
        var narrow = await Seen(d, entry.Id);
        await using var db = await d.GetService<IDbContextFactory<LcmCrdtDbContext>>().CreateDbContextAsync();
        var parts = new[] { entry.Id, entry.Senses[0].Id };
        var wide = (await ((ICrdtDbContext)db).Commits.AsNoTracking().Include(c => c.ChangeEntities).ToArrayAsync())
            .Where(c => c.ChangeEntities.Any(e => parts.Contains(e.EntityId))).Select(c => c.Id).ToArray();
        Hash(narrow).Should().NotBe(Hash(wide));
        narrow.Except(wide).Should().BeEmpty();

        static string Hash(Guid[] ids) =>
            Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(ids.Order())));
    }

    /// <summary>The next change on a device that got it is later still: Harmony's clock never goes back</summary>
    [Fact]
    public async Task AMarkFromAWrongClock_DoesNotWinForGood()
    {
        var (devices, entry) = await Start();
        await using var _ = devices;
        var commit = await devices.First.DataModel.AddChange(devices.First.ClientId(), new SetReviewMarkChange(ReviewMark.IdFor(entry.Id), entry.Id, []));
        var options = devices.First.HarmonyConfig.JsonSerializerOptions;
        var future = JsonSerializer.Serialize(commit, options).Replace($"\"DateTime\":{JsonSerializer.Serialize(commit.HybridDateTime.DateTime)}", "\"DateTime\":\"2100-01-01T00:00:00+00:00\"");
        future.Should().Contain("2100-");
        await ((ISyncable)devices.Second.DataModel).AddRangeFromSync([JsonSerializer.Deserialize<Commit>(future, options)!]);
        (await State(devices.Second, entry.Id)).Should().Be("changed since");
        await Mark(devices.Second, entry.Id);
        (await State(devices.Second, entry.Id)).Should().Be("reviewed");
    }

    [Fact, Trait("Category", "Lab")]
    public async Task Size()
    {
        await using var device = MiniLcmApiFixture.Create();
        await device.InitializeAsync();
        foreach (var edits in new[] { 0, 4, 19, 299 })
        {
            var entry = await device.SeedEntry($"word{edits}");
            for (var i = 0; i < edits; i++) await device.Add(Gloss(entry.Senses[0].Id, $"edit {i}"));
            var commit = await device.DataModel.AddChange(device.ClientId(), new SetReviewMarkChange(ReviewMark.IdFor(entry.Id), entry.Id, await Seen(device, entry.Id)));
            var id = ReviewMark.IdFor(entry.Id).ToString().ToUpperInvariant();
            var onDisk = await device.DbContext.Database.SqlQuery<long>(
                $"""
                SELECT (SELECT sum(length(json(Change))) FROM ChangeEntities WHERE EntityId = {id})
                    + (SELECT sum(length(json(Entity))) FROM Snapshots WHERE EntityId = {id})
                    + (SELECT sum(length(json(Seen))) FROM ReviewMark WHERE Id = {id}) AS Value
                """).SingleAsync();
            output.WriteLine($"{(await Seen(device, entry.Id)).Length} commits: sent {JsonSerializer.Serialize(commit, device.HarmonyConfig.JsonSerializerOptions).Length} bytes, stored {onDisk} bytes");
        }
    }
}
