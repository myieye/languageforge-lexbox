using FwLiteProjectSync.Tests.Fixtures;
using LcmCrdt;
using LcmCrdt.Changes;
using LcmCrdt.Tests.Lab;
using Microsoft.Extensions.DependencyInjection;
using MiniLcm;
using MiniLcm.Models;
using SIL.Harmony;

namespace FwLiteProjectSync.Tests;

/// <summary>Lab, never to be merged. What a real FieldWorks sync does to a marked word</summary>
public class LabReviewMarkSyncTests : IClassFixture<SyncFixture>
{
    private readonly SyncFixture _fixture;
    public LabReviewMarkSyncTests(SyncFixture fixture) => _fixture = fixture;

    private string Connection => $"Data Source={_fixture.Services.GetRequiredService<CurrentProjectService>().Project.DbPath}";

    private async Task Sync()
    {
        var snapshot = await _fixture.Services.GetRequiredService<ProjectSnapshotService>().GetProjectSnapshot(_fixture.FwDataApi.Project);
        if (snapshot is null) await _fixture.SyncService.Import(_fixture.CrdtApi, _fixture.FwDataApi);
        else await _fixture.SyncService.Sync(_fixture.CrdtApi, _fixture.FwDataApi, snapshot);
        await _fixture.RegenerateAndGetSnapshot();
    }

    private async Task Mark(Guid id)
    {
        var seen = (await LabTouches.Of(Connection, id)).Select(t => t.CommitId).ToArray();
        seen.Should().NotBeEmpty();
        await _fixture.Services.GetRequiredService<DataModel>().AddChanges(_fixture.Services.GetRequiredService<CurrentProjectService>().ProjectData.ClientId,
            [new SetReviewMarkChange(ReviewMark.IdFor(id), id, seen)]);
    }

    private async Task<bool> IsStale(Guid id) => (await LabTouches.ChangedSinceMarked(Connection)).Contains(id);

    [Fact]
    public async Task OnlyWhatFieldWorksReallyChanges_MakesAMarkStale()
    {
        var word = await _fixture.FwDataApi.CreateEntry(new Entry
        {
            LexemeForm = { ["en"] = "apple" },
            Senses = [new Sense { Gloss = { ["en"] = "apple" }, ExampleSentences = [new ExampleSentence { Sentence = { ["en"] = new RichString("An apple.", "en") } }] }]
        });
        await Sync();

        // an edit made in FW Lite, marked, then sent to FieldWorks and back
        await _fixture.CrdtApi.UpdateSense(word.Id, word.Senses[0].Id, new UpdateObjectInput<Sense>().Set(s => s.Gloss["en"], "a fruit"));
        await Mark(word.Id);
        await Sync();
        await Sync();
        (await IsStale(word.Id)).Should().BeFalse("nothing came from FieldWorks");
        (await _fixture.FwDataApi.GetEntry(word.Id))!.Senses[0].Gloss["en"].Should().Be("a fruit");

        // a homograph made in FieldWorks renumbers the word
        await _fixture.FwDataApi.CreateEntry(new Entry { LexemeForm = { ["en"] = "apple" } });
        await Sync();
        (await _fixture.CrdtApi.GetEntry(word.Id))!.HomographNumber.Should().Be(1);
        (await IsStale(word.Id)).Should().BeFalse("only its number changed");

        await _fixture.FwDataApi.UpdateSense(word.Id, word.Senses[0].Id, new UpdateObjectInput<Sense>().Set(s => s.Gloss["en"], "a round fruit"));
        await Sync();
        (await IsStale(word.Id)).Should().BeTrue("FieldWorks changed the gloss");
        await Mark(word.Id);
        (await IsStale(word.Id)).Should().BeFalse();
    }
}
