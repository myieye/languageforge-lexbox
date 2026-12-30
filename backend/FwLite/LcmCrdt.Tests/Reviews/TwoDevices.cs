using LcmCrdt.Changes;
using LcmCrdt.Harmony;
using LcmCrdt.Tests.LocalSync;
using Microsoft.Extensions.DependencyInjection;
using SIL.Harmony.Changes;

namespace LcmCrdt.Tests.Reviews;

/// <summary>Two copies of one project that are edited offline and then synced</summary>
public sealed class TwoDevices(MiniLcmApiFixture first, MiniLcmApiFixture second) : IAsyncDisposable
{
    public MiniLcmApiFixture First { get; } = first;
    public MiniLcmApiFixture Second { get; } = second;

    /// <returns>both devices, with one word that both have</returns>
    public static async Task<(TwoDevices Devices, Entry Entry)> CreateWithEntry(Action<IServiceCollection>? configureFirst = null)
    {
        var first = MiniLcmApiFixture.Create(configureServices: configureFirst);
        await first.InitializeAsync();
        var second = MiniLcmApiFixture.Create(seedWs: false, projectId: first.Api.ProjectData.Id);
        await second.InitializeAsync();
        await first.GetService<CurrentProjectService>().UpdateLastUser("First", "first");
        await second.GetService<CurrentProjectService>().UpdateLastUser("Second", "second");
        var devices = new TwoDevices(first, second);
        var entry = await first.SeedEntry();
        await devices.Sync();
        return (devices, entry);
    }

    public async Task Sync(bool firstDeviceSyncsFirst = true)
    {
        var (from, to) = firstDeviceSyncsFirst ? (First, Second) : (Second, First);
        await from.SyncWith(to);
    }

    /// <summary>Checks both devices, and again after each has replayed its whole history</summary>
    public async Task BothShouldSay(Guid entryId, ReviewState state)
    {
        foreach (var device in new[] { First, Second })
        {
            (await device.Review(entryId)).State.Should().Be(state);
            await device.DataModel.RegenerateSnapshots();
            (await device.Review(entryId)).State.Should().Be(state, "replaying everything changes nothing");
        }
    }

    public async ValueTask DisposeAsync()
    {
        await First.DisposeAsync();
        await Second.DisposeAsync();
    }
}

public static class ReviewTestExtensions
{
    public static async Task<Entry> SeedEntry(this MiniLcmApiFixture device, string word = "word") =>
        await device.Api.CreateEntry(new Entry
        {
            LexemeForm = { ["en"] = word },
            Senses = [new Sense { Id = Guid.NewGuid(), Gloss = { ["en"] = "gloss" } }]
        });

    /// <summary>The commits go over JSON, as they do on their way through the server</summary>
    public static Task<SyncResults> SyncWith(this MiniLcmApiFixture device, MiniLcmApiFixture other) =>
        device.DataModel.SyncWith(new OverJson(other.DataModel, LocalSyncTestHelpers.JsonOptions(other)));

    /// <summary>Also checks that the list of words to review agrees</summary>
    public static async Task<EntryReview> Review(this MiniLcmApiFixture device, Guid entryId)
    {
        var review = (await device.Api.GetEntryReviews([entryId])).Single();
        if (await device.Api.GetEntry(entryId) is not null)
            (await device.ToReview()).Contains(entryId).Should().Be(review.State != ReviewState.Reviewed);
        return review;
    }

    public static async Task<Guid[]> ToReview(this MiniLcmApiFixture device)
    {
        var ids = await device.Api.GetEntries(new QueryOptions(NeedsReview: true)).Select(e => e.Id).ToArrayAsync();
        (await device.Api.CountEntries(null, new FilterQueryOptions(NeedsReview: true))).Should().Be(ids.Length);
        return ids;
    }

    public static async Task<int> Mark(this MiniLcmApiFixture device, params Guid[] entryIds) =>
        await device.Api.MarkReviewed([.. (await device.Api.GetEntryReviews(entryIds)).Select(r => new CheckedEntry(r.EntryId, r.Seen))]);

    public static Task Add(this MiniLcmApiFixture device, params IChange[] changes) =>
        device.GetService<HarmonyChangeWriter>().AddChanges(changes);

    public static JsonPatchChange<Sense> Gloss(this Entry entry, string gloss) =>
        new(entry.Senses[0].Id, new() { Operations = { new("replace", "/Gloss/en", null, gloss) } });
}
