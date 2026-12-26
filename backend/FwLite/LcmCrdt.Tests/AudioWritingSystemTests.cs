using LcmCrdt.Changes;
using MiniLcm;

namespace LcmCrdt.Tests;

public class AudioWritingSystemTests(MiniLcmApiFixture fixture) : IClassFixture<MiniLcmApiFixture>
{
    [Fact]
    public async Task TurnedOnOnTwoDevicesOffline_LeavesOneAndBothRecordings()
    {
        var entry1 = await fixture.Api.CreateEntry(new() { LexemeForm = { ["en"] = "one" } });
        var entry2 = await fixture.Api.CreateEntry(new() { LexemeForm = { ["en"] = "two" } });
        // each device picks its own guid for the row
        var here = AudioWritingSystems.FindMissing(await fixture.Api.GetWritingSystems()).Single(ws => ws.WsId == "en-Zxxx-x-audio");
        var there = AudioWritingSystems.FindMissing(await fixture.Api.GetWritingSystems()).Single(ws => ws.WsId == "en-Zxxx-x-audio");
        here.Id.Should().NotBe(there.Id);

        foreach (var (audio, entry) in new[] { (here, entry1), (there, entry2) })
        {
            await fixture.DataModel.AddChange(Guid.NewGuid(), new CreateWritingSystemChange(audio, audio.Id, 5));
            var recorded = entry.Copy();
            recorded.LexemeForm["en-Zxxx-x-audio"] = $"sil-media://test/{Guid.NewGuid()}";
            await fixture.Api.UpdateEntry(entry, recorded);
        }

        (await fixture.Api.GetWritingSystems()).Vernacular.Count(ws => ws.IsAudio).Should().Be(1);
        await fixture.DataModel.RegenerateSnapshots();
        (await fixture.Api.GetWritingSystems()).Vernacular.Count(ws => ws.IsAudio).Should().Be(1);
        (await fixture.Api.GetEntry(entry1.Id))!.LexemeForm.Values.Should().HaveCount(2);
        (await fixture.Api.GetEntry(entry2.Id))!.LexemeForm.Values.Should().HaveCount(2);
    }
}
