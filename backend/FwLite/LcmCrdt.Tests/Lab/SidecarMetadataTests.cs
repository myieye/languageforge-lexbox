using System.Diagnostics;
using System.Text.Json;
using LcmCrdt.Changes;
using Microsoft.EntityFrameworkCore;
using SIL.Harmony;
using SIL.Harmony.Changes;
using SIL.Harmony.Db;
using Xunit.Abstractions;

namespace LcmCrdt.Tests.Lab;

/// <summary>
/// Experiment, never to be merged. Metadata as one generic side-car record that points at an entity:
/// a review state, a multi-string note on the source, and attachments.
/// </summary>
public class SidecarMetadataTests(ITestOutputHelper output)
{
    private const string Review = "review", Source = "source", Attachment = "attachment";

    private static SetAnnotationChange Change(Guid subject, string kind, string? key, bool cascade, SubjectType type = SubjectType.Entry) =>
        new(Annotation.MakeId(subject, kind, key), subject, type, kind, key, cascade);

    private static SetAnnotationChange Value(Guid subject, string kind, string? value, bool cascade = false)
    {
        var change = Change(subject, kind, null, cascade);
        change.SetsValue = true;
        change.Value = value;
        return change;
    }

    private static SetAnnotationChange Text(Guid subject, string ws, string? text, bool cascade = false, SubjectType type = SubjectType.Entry)
    {
        var change = Change(subject, Source, null, cascade, type);
        change.Ws = ws;
        change.Text = text is null ? null : new RichString(text, ws);
        return change;
    }

    private static SetAnnotationChange Media(Guid subject, string key, string? uri, bool cascade = false)
    {
        var change = Change(subject, Attachment, key, cascade);
        change.SetsMedia = true;
        change.MediaUri = uri;
        return change;
    }

    private static string Describe(Annotation? annotation)
    {
        if (annotation is null) return "none";
        var texts = string.Join(",", annotation.Text.OrderBy(t => t.Key.Code).Select(t => $"{t.Key.Code}={t.Value.GetPlainText()}"));
        var content = string.Join("|", new[] { annotation.Value, texts, annotation.MediaUri }.Where(p => !string.IsNullOrEmpty(p)));
        return annotation.DeletedAt is null ? content : $"deleted({content})";
    }

    private static async Task<string> Read(MiniLcmApiFixture device, Guid subject, string kind, string? key = null) =>
        Describe(await device.DataModel.GetLatest<Annotation>(Annotation.MakeId(subject, kind, key)));

    /// <summary>The rows a screen would read: the table holds no deleted records</summary>
    private static async Task<string> Rows(MiniLcmApiFixture device, Guid subject)
    {
        var rows = await device.DbContext.Set<Annotation>().AsNoTracking().Where(a => a.SubjectId == subject).ToListAsync();
        return string.Join(" ; ", rows.OrderBy(a => a.Kind).ThenBy(a => a.Key).ThenBy(a => a.Id).Select(a => $"{a.Kind}{a.Key}:{Describe(a)}"));
    }

    [Theory, InlineData(true), InlineData(false)]
    public async Task TwoPeopleOffline_WriteOneRecordPerSlot(bool order)
    {
        await using var devices = await LabDevices.Create();
        var entry = await devices.First.SeedEntry();
        await devices.Sync();

        await devices.First.Add(Value(entry.Id, Review, "Reviewed"), Text(entry.Id, "en", "field notes"), Media(entry.Id, "a1", "sil-media://one"));
        await devices.Second.Add(Value(entry.Id, Review, "NeedsWork"), Text(entry.Id, "fr", "carnet"), Media(entry.Id, "a2", "sil-media://two"));
        await devices.Sync(order);
        await devices.ShouldBothHave(d => Rows(d, entry.Id),
            "attachmenta1:sil-media://one ; attachmenta2:sil-media://two ; review:NeedsWork ; source:en=field notes,fr=carnet");

        await devices.First.Add(Text(entry.Id, "en", "earlier"), Media(entry.Id, "a1", null));
        await devices.Second.Add(Text(entry.Id, "en", "later"));
        await devices.Sync(order);
        await devices.ShouldBothHave(d => Rows(d, entry.Id),
            "attachmenta1: ; attachmenta2:sil-media://two ; review:NeedsWork ; source:en=later,fr=carnet");
    }

    [Fact]
    public async Task TwoPeopleOffline_WithRandomIds_LeaveTwoReviewStates()
    {
        await using var devices = await LabDevices.Create();
        var entry = await devices.First.SeedEntry();
        await devices.Sync();

        foreach (var (device, state) in new[] { (devices.First, "Reviewed"), (devices.Second, "NeedsWork") })
        {
            await device.Add(new SetAnnotationChange(Guid.NewGuid(), entry.Id, SubjectType.Entry, Review, null, false) { SetsValue = true, Value = state });
        }
        await devices.Sync();

        // The reason the id is made from subject, kind and key
        (await devices.First.DbContext.Set<Annotation>().CountAsync(a => a.SubjectId == entry.Id && a.Kind == Review)).Should().Be(2);
    }

    /// <summary>
    /// The device that is offline edits the note before and after the other one deletes the entry.
    /// The entry is then restored as claude/restore-entry does it, which knows nothing about annotations.
    /// </summary>
    [Theory]
    [InlineData(false, false, true), InlineData(false, false, false)]
    [InlineData(true, false, true), InlineData(true, false, false)]
    [InlineData(true, true, true), InlineData(true, true, false)]
    public async Task DeleteAndRestoreTheEntry(bool cascade, bool revives, bool order)
    {
        await using var devices = await LabDevices.Create();
        var entry = await devices.First.SeedEntry();
        var sense = entry.Senses[0];
        await devices.First.Add(Value(entry.Id, Review, "Reviewed", cascade), Text(entry.Id, "en", "old", cascade),
            Text(sense.Id, "en", "on the sense", cascade, SubjectType.Sense));
        await devices.Sync();

        SetAnnotationChange Offline(string ws, string text)
        {
            var change = Text(entry.Id, ws, text, cascade);
            change.Revives = revives;
            return change;
        }
        await devices.Second.Add(Offline("fr", "before the delete"));
        await devices.First.Api.DeleteEntry(entry.Id);
        await devices.Second.Add(Offline("pt", "after the delete"));
        await devices.Sync(order);

        Task<string> All(MiniLcmApiFixture d) => Task.Run(async () =>
            $"{await Read(d, entry.Id, Review)} / {await Read(d, entry.Id, Source)} / {await Read(d, sense.Id, Source)}");
        var whileDeleted = (cascade, revives) switch
        {
            (false, _) => "Reviewed / en=old,fr=before the delete,pt=after the delete / en=on the sense",
            (true, false) => "deleted(Reviewed) / deleted(en=old,fr=before the delete,pt=after the delete) / deleted(en=on the sense)",
            // made again from the last change alone: the two other languages are gone
            (true, true) => "deleted(Reviewed) / deleted(pt=after the delete) / deleted(en=on the sense)",
        };
        await devices.ShouldBothHave(All, whileDeleted);
        (await devices.First.Api.GetEntry(entry.Id)).Should().BeNull();

        await devices.First.RestoreEntry(entry);
        await devices.Sync(order);
        (await devices.Second.Api.GetEntry(entry.Id)).Should().NotBeNull();
        // Without cascade everything is back at no cost. With it, the restore would have to undelete each annotation too
        await devices.ShouldBothHave(All, whileDeleted);
        await devices.ShouldBothHave(d => Rows(d, entry.Id),
            cascade ? "" : "review:Reviewed ; source:en=old,fr=before the delete,pt=after the delete");
    }

    /// <summary>An app from before the side-car existed gets the change under a type name it doesn't know</summary>
    [Fact]
    public async Task AnOlderApp_KeepsTheChangeUnread_AndPassesItOn()
    {
        await using var devices = await LabDevices.Create();
        var entry = await devices.First.SeedEntry();
        await devices.Sync();
        var options = devices.First.HarmonyConfig.JsonSerializerOptions;
        var commit = await devices.First.DataModel.AddChanges(devices.First.ClientId(), [Value(entry.Id, Review, "Reviewed")]);
        var json = JsonSerializer.Serialize(commit, options);
        json.Should().Contain("\"$type\":\"SetAnnotationChange\"");
        var asOlderAppSeesIt = JsonSerializer.Deserialize<Commit>(json.Replace("\"$type\":\"SetAnnotationChange\"", "\"$type\":\"NotKnownYet\""), options)!;
        asOlderAppSeesIt.ChangeEntities.Single().Change.Should().BeOfType<OpaqueChange>();

        var olderApp = devices.Second;
        await ((ISyncable)olderApp.DataModel).AddRangeFromSync([asOlderAppSeesIt]);

        (await Rows(olderApp, entry.Id)).Should().Be("");
        var before = (await olderApp.Api.GetEntry(entry.Id))!;
        var after = before.Copy();
        after.CitationForm["en"] = "edited by the older app";
        await olderApp.Api.UpdateEntry(before, after);
        (await olderApp.Api.GetEntry(entry.Id))!.CitationForm["en"].Should().Be("edited by the older app");

        await using var db = await olderApp.GetService<IDbContextFactory<LcmCrdtDbContext>>().CreateDbContextAsync();
        var stored = await ((ICrdtDbContext)db).Commits.AsNoTracking().Include(c => c.ChangeEntities).SingleAsync(c => c.Id == commit.Id);
        var passedOn = JsonSerializer.Serialize(stored, options);
        passedOn.Should().Contain("\"$type\":\"NotKnownYet\"").And.Contain("\"Value\":\"Reviewed\"");
    }

    /// <summary>An app that has the side-car stores a kind it has never heard of like any other</summary>
    [Fact]
    public async Task AnAppThatKnowsAnnotations_StoresAKindItDoesNotKnow()
    {
        await using var devices = await LabDevices.Create();
        var entry = await devices.First.SeedEntry();
        await devices.First.Add(Value(entry.Id, "kind-from-a-newer-app", "42"));
        await devices.Sync();
        (await Rows(devices.Second, entry.Id)).Should().Be("kind-from-a-newer-app:42");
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
        var lab = new LabTimer(output, "sidecar", count);
        await lab.Time("create entries", () => device.Api.BulkCreateEntries(LabTimer.Entries(ids)));
        await lab.Time("count all entries (baseline)", async () => await device.DbContext.Set<Entry>().CountAsync());

        const int single = 20;
        await lab.Time("set one review state, as a user does", async () =>
        {
            foreach (var id in ids.Take(single)) await device.Add(Value(id, Review, "Reviewed"));
        }, single);
        // half of the entries are reviewed, every entry gets a note and an attachment
        await lab.Time("add a review state to half, a note and an attachment to all, in commits of 100 changes", () =>
            device.DataModel.AddManyChanges(device.ClientId(), ids.Skip(single).SelectMany((id, i) => new IChange[]
            {
                Value(id, Review, i % 2 == 0 ? "Reviewed" : "NeedsWork"), Text(id, "en", $"notebook {i}, page {i % 90}"), Media(id, "a1", $"sil-media://lab/{id:N}")
            }), () => null));

        var db = device.DbContext;
        var notReviewed = db.Set<Entry>().AsNoTracking().Where(e => !db.Set<Annotation>().Any(a => a.SubjectId == e.Id && a.Kind == Review && a.Value == "Reviewed"));
        var found = 0;
        await lab.Time("count entries that are not reviewed", async () => found = await notReviewed.CountAsync());
        found.Should().Be((count - single) / 2);
        await lab.Time("first 50 entries that are not reviewed", async () => await notReviewed.OrderBy(e => e.Id).Take(50).ToListAsync());
        await lab.Time("read one entry's annotations", async () =>
        {
            foreach (var id in ids.TakeLast(100)) (await db.Set<Annotation>().AsNoTracking().Where(a => a.SubjectId == id).ToListAsync()).Should().HaveCount(3);
        }, 100);
        await lab.Time("read one entry through the API (no annotations in it)", async () =>
        {
            foreach (var id in ids.TakeLast(100)) (await device.Api.GetEntry(id)).Should().NotBeNull();
        }, 100);
        await lab.Time("delete one entry", async () =>
        {
            foreach (var id in ids.TakeLast(10)) await device.Api.DeleteEntry(id);
        }, 10);
        await lab.Time("replay the whole history", () => device.DataModel.RegenerateSnapshots());
        lab.Size(device.DbPath!);
    }
}
