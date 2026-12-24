using System.Text.Json;
using LcmCrdt.Changes;
using Microsoft.EntityFrameworkCore;
using MiniLcm.Media;
using MiniLcm.SyncHelpers;
using SIL.Harmony;
using SIL.Harmony.Changes;
using SIL.Harmony.Db;
using SystemTextJsonPatch;
using Xunit.Abstractions;

namespace LcmCrdt.Tests.Lab;

/// <summary>
/// Experiment, never to be merged. Metadata as fields on the entity. The review state is a new field on the entry.
/// The multi-string is the entry's note and the attachment is a picture on the sense: both exist today and are
/// stored in just this way, so they stand in for a new note on the source and a new attachment list.
/// </summary>
public class FieldMetadataTests(ITestOutputHelper output)
{
    private static IChange Note(Guid entryId, string ws, string text) =>
        new JsonPatchChange<Entry>(entryId, new JsonPatchDocument<Entry>().Replace(e => e.Note[ws], new RichString(text, ws)));

    private static IChange Picture(Guid senseId, Guid pictureId) =>
        new CreateSensePictureChange(new Picture { Id = pictureId, MediaUri = new MediaUri(pictureId, "lab") }, senseId);

    /// <summary>Reads the stored objects, so a deleted entry shows too</summary>
    private static async Task<string> Read(MiniLcmApiFixture device, Entry seeded)
    {
        var entry = await device.DataModel.GetLatest<Entry>(seeded.Id);
        var sense = await device.DataModel.GetLatest<Sense>(seeded.Senses[0].Id);
        if (entry is null || sense is null) return "none";
        var note = string.Join(",", entry.Note.OrderBy(t => t.Key.Code).Select(t => $"{t.Key.Code}={t.Value.GetPlainText()}"));
        var content = $"{entry.ReviewState} / {note} / {sense.Pictures.Count} pictures";
        return entry.DeletedAt is null ? content : $"deleted({content})";
    }

    [Theory, InlineData(true), InlineData(false)]
    public async Task TwoPeopleOffline(bool order)
    {
        await using var devices = await LabDevices.Create();
        var entry = await devices.First.SeedEntry();
        var senseId = entry.Senses[0].Id;
        await devices.Sync();

        await devices.First.Add(new SetReviewStateChange(entry.Id, "Reviewed"), Note(entry.Id, "en", "field notes"), Picture(senseId, Guid.NewGuid()));
        await devices.Second.Add(new SetReviewStateChange(entry.Id, "NeedsWork"), Note(entry.Id, "fr", "carnet"), Picture(senseId, Guid.NewGuid()));
        await devices.Sync(order);
        await devices.ShouldBothHave(d => Read(d, entry), "NeedsWork / en=field notes,fr=carnet / 2 pictures");

        await devices.First.Add(Note(entry.Id, "en", "earlier"));
        await devices.Second.Add(Note(entry.Id, "en", "later"), new SetReviewStateChange(entry.Id, null));
        await devices.Sync(order);
        await devices.ShouldBothHave(d => Read(d, entry), " / en=later,fr=carnet / 2 pictures");
    }

    [Theory, InlineData(true), InlineData(false)]
    public async Task DeleteAndRestoreTheEntry(bool order)
    {
        await using var devices = await LabDevices.Create();
        var entry = await devices.First.SeedEntry();
        var senseId = entry.Senses[0].Id;
        await devices.First.Add(new SetReviewStateChange(entry.Id, "Reviewed"), Note(entry.Id, "en", "old"), Picture(senseId, Guid.NewGuid()));
        await devices.Sync();

        await devices.Second.Add(Note(entry.Id, "fr", "before the delete"));
        await devices.First.Api.DeleteEntry(entry.Id);
        await devices.Second.Add(Note(entry.Id, "pt", "after the delete"), new SetReviewStateChange(entry.Id, "NeedsWork"), Picture(senseId, Guid.NewGuid()));
        await devices.Sync(order);
        const string content = "NeedsWork / en=old,fr=before the delete,pt=after the delete / 2 pictures";
        await devices.ShouldBothHave(d => Read(d, entry), $"deleted({content})");
        (await devices.First.Api.GetEntry(entry.Id)).Should().BeNull();

        await devices.First.RestoreEntry(entry);
        await devices.Sync(order);
        await devices.ShouldBothHave(d => Read(d, entry), content);
        (await devices.Second.Api.GetEntry(entry.Id))!.ReviewState.Should().Be("NeedsWork");
    }

    /// <summary>
    /// What the FieldWorks sync does on the Lite side: it compares the entry as FieldWorks has it now with the entry
    /// as it was at the last sync, and sends the difference to Lite. FieldWorks has no review state.
    /// </summary>
    [Fact]
    public async Task TheFieldWorksSync_LeavesAFieldItDoesNotCompareAlone()
    {
        await using var device = MiniLcmApiFixture.Create();
        await device.InitializeAsync();
        var entry = await device.SeedEntry();
        await device.Add(new SetReviewStateChange(entry.Id, "Reviewed"));
        var atLastSync = (await device.Api.GetEntry(entry.Id))!;
        atLastSync.ReviewState.Should().Be("Reviewed");

        var inFieldWorks = atLastSync.Copy();
        inFieldWorks.ReviewState = null;
        inFieldWorks.CitationForm["en"] = "edited in FieldWorks";
        await EntrySync.SyncFull(atLastSync, inFieldWorks, device.Api);

        var after = (await device.Api.GetEntry(entry.Id))!;
        after.CitationForm["en"].Should().Be("edited in FieldWorks");
        after.ReviewState.Should().Be("Reviewed");
    }

    /// <summary>An app from before the field existed gets the change under a type name it doesn't know</summary>
    [Fact]
    public async Task AnOlderApp_KeepsTheChangeUnread_AndPassesItOn()
    {
        await using var devices = await LabDevices.Create();
        var entry = await devices.First.SeedEntry();
        await devices.Sync();
        var options = devices.First.HarmonyConfig.JsonSerializerOptions;
        var commit = await devices.First.DataModel.AddChanges(devices.First.ClientId(), [new SetReviewStateChange(entry.Id, "Reviewed")]);
        var json = JsonSerializer.Serialize(commit, options);
        json.Should().Contain("\"$type\":\"SetReviewStateChange\"");
        var asOlderAppSeesIt = JsonSerializer.Deserialize<Commit>(json.Replace("\"$type\":\"SetReviewStateChange\"", "\"$type\":\"NotKnownYet\""), options)!;
        asOlderAppSeesIt.ChangeEntities.Single().Change.Should().BeOfType<OpaqueChange>();

        var olderApp = devices.Second;
        await ((ISyncable)olderApp.DataModel).AddRangeFromSync([asOlderAppSeesIt]);

        var before = (await olderApp.Api.GetEntry(entry.Id))!;
        before.ReviewState.Should().BeNull();
        var after = before.Copy();
        after.CitationForm["en"] = "edited by the older app";
        await olderApp.Api.UpdateEntry(before, after);
        (await olderApp.Api.GetEntry(entry.Id))!.CitationForm["en"].Should().Be("edited by the older app");

        await using var db = await olderApp.GetService<IDbContextFactory<LcmCrdtDbContext>>().CreateDbContextAsync();
        var stored = await ((ICrdtDbContext)db).Commits.AsNoTracking().Include(c => c.ChangeEntities).SingleAsync(c => c.Id == commit.Id);
        var passedOn = JsonSerializer.Serialize(stored, options);
        passedOn.Should().Contain("\"$type\":\"NotKnownYet\"").And.Contain("\"ReviewState\":\"Reviewed\"");
    }

    /// <summary>Set LAB_ENTRIES for a large project (20000 was used for the write-up), and LAB_OUT for a file to append the numbers to</summary>
    [Fact]
    [Trait("Category", "Lab")]
    public async Task Speed()
    {
        var count = int.TryParse(Environment.GetEnvironmentVariable("LAB_ENTRIES"), out var n) ? n : 300;
        await using var device = MiniLcmApiFixture.Create(fileBacked: true);
        await device.InitializeAsync();
        var ids = Enumerable.Range(0, count).Select(_ => Guid.NewGuid()).ToArray();
        var senseIds = ids.Select(_ => Guid.NewGuid()).ToArray();
        var lab = new LabTimer(output, "fields", count);
        await lab.Time("create entries", () => device.Api.BulkCreateEntries(LabTimer.Entries(ids, senseIds)));
        await lab.Time("count all entries (baseline)", async () => await device.DbContext.Set<Entry>().CountAsync());

        const int single = 20;
        await lab.Time("set one review state, as a user does", async () =>
        {
            foreach (var id in ids.Take(single)) await device.Add(new SetReviewStateChange(id, "Reviewed"));
        }, single);
        // half of the entries are reviewed, every entry gets a note and an attachment
        await lab.Time("add a review state to half, a note and an attachment to all, in commits of 100 changes", () =>
            device.DataModel.AddManyChanges(device.ClientId(), ids.Skip(single).SelectMany((id, i) => new[]
            {
                new SetReviewStateChange(id, i % 2 == 0 ? "Reviewed" : "NeedsWork"), Note(id, "en", $"notebook {i}, page {i % 90}"), Picture(senseIds[i + single], Guid.NewGuid())
            }), () => null));

        var db = device.DbContext;
        var notReviewed = db.Set<Entry>().AsNoTracking().Where(e => e.ReviewState != "Reviewed");
        var found = 0;
        await lab.Time("count entries that are not reviewed", async () => found = await notReviewed.CountAsync());
        found.Should().Be((count - single) / 2);
        await lab.Time("first 50 entries that are not reviewed", async () => await notReviewed.OrderBy(e => e.Id).Take(50).ToListAsync());
        await lab.Time("read one entry through the API (metadata in it)", async () =>
        {
            foreach (var id in ids.TakeLast(100)) (await device.Api.GetEntry(id))!.Senses[0].Pictures.Should().HaveCount(1);
        }, 100);
        await lab.Time("delete one entry", async () =>
        {
            foreach (var id in ids.TakeLast(10)) await device.Api.DeleteEntry(id);
        }, 10);
        await lab.Time("replay the whole history", () => device.DataModel.RegenerateSnapshots());
        lab.Size(device.DbPath!);
    }
}
