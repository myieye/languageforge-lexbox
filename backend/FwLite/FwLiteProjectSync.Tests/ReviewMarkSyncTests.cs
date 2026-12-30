using FwLiteProjectSync.Tests.Fixtures;
using LcmCrdt;
using LexCore.Sync;
using Microsoft.Extensions.DependencyInjection;
using MiniLcm;
using MiniLcm.Models;

namespace FwLiteProjectSync.Tests;

/// <summary>FieldWorks doesn't know that a word is reviewed. A sync with it leaves the marks alone</summary>
public class ReviewMarkSyncTests(SyncFixture fixture) : IClassFixture<SyncFixture>
{
    private async Task<SyncResult?> Sync()
    {
        var snapshots = fixture.Services.GetRequiredService<ProjectSnapshotService>();
        var snapshot = await snapshots.GetProjectSnapshot(fixture.FwDataApi.Project);
        SyncResult? result = null;
        if (snapshot is null) await fixture.SyncService.Import(fixture.CrdtApi, fixture.FwDataApi);
        else result = await fixture.SyncService.Sync(fixture.CrdtApi, fixture.FwDataApi, snapshot);
        await fixture.RegenerateAndGetSnapshot();
        return result;
    }

    private async Task Mark(Guid id)
    {
        var loaded = (await fixture.CrdtApi.GetEntryWithReview(id))!;
        (await fixture.CrdtApi.MarkReviewed([new(id, loaded.Review.Seen)])).Should().Be(1);
    }

    private async Task<ReviewState> State(Guid id) => (await fixture.CrdtApi.GetEntryReviews([id])).Single().State;

    [Fact]
    public async Task OnlyWhatFieldWorksReallyChanges_AsksForAnotherCheck()
    {
        var word = await fixture.FwDataApi.CreateEntry(new Entry
        {
            LexemeForm = { ["en"] = "apple" },
            Senses = [new Sense { Gloss = { ["en"] = "apple" }, ExampleSentences = [new ExampleSentence { Sentence = { ["en"] = new RichString("An apple.", "en") } }] }]
        });
        await Sync();

        // an edit made in FW Lite, reviewed, then sent to FieldWorks and back
        await fixture.CrdtApi.UpdateSense(word.Id, word.Senses[0].Id, new UpdateObjectInput<Sense>().Set(s => s.Gloss["en"], "a fruit"));
        await Mark(word.Id);
        await Sync();
        (await Sync()).Should().BeEquivalentTo(new SyncResult(0, 0), "the mark is no difference between the two");
        (await State(word.Id)).Should().Be(ReviewState.Reviewed, "nothing came from FieldWorks");
        (await fixture.FwDataApi.GetEntry(word.Id))!.Senses[0].Gloss["en"].Should().Be("a fruit");

        // a homograph made in FieldWorks renumbers the word
        await fixture.FwDataApi.CreateEntry(new Entry { LexemeForm = { ["en"] = "apple" } });
        await Sync();
        (await fixture.CrdtApi.GetEntry(word.Id))!.HomographNumber.Should().Be(1);
        (await State(word.Id)).Should().Be(ReviewState.Reviewed, "only its number changed");

        await fixture.FwDataApi.UpdateSense(word.Id, word.Senses[0].Id, new UpdateObjectInput<Sense>().Set(s => s.Gloss["en"], "a round fruit"));
        await Sync();
        (await State(word.Id)).Should().Be(ReviewState.ChangedSince);
        await Mark(word.Id);
        (await State(word.Id)).Should().Be(ReviewState.Reviewed);
    }

    [Fact]
    public async Task AProjectOpenedFromFieldWorks_HasNoReviews()
    {
        IMiniLcmApi fieldWorks = fixture.FwDataApi;
        var filter = async () => await fieldWorks.GetEntries(new QueryOptions(NeedsReview: true)).ToArrayAsync();
        await filter.Should().ThrowAsync<NotSupportedException>();
        await fieldWorks.Invoking(api => api.CountEntries(null, new FilterQueryOptions(NeedsReview: true))).Should().ThrowAsync<NotSupportedException>();
        await fieldWorks.Invoking(api => api.MarkReviewed([])).Should().ThrowAsync<NotSupportedException>();
    }
}
