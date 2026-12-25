using FwDataMiniLcmBridge.Api;
using FwLiteProjectSync.Tests.Fixtures;
using LcmCrdt;
using Microsoft.Extensions.DependencyInjection;
using MiniLcm;
using MiniLcm.Models;

namespace FwLiteProjectSync.Tests;

public class UndoSyncTests : IAsyncLifetime
{
    private readonly SyncFixture _fixture = new();
    private IMiniLcmApi Crdt => _fixture.CrdtApi;
    private FwDataMiniLcmApi FwData => _fixture.FwDataApi;
    private EditUndoService Undo => _fixture.Services.GetRequiredService<EditUndoService>();

    public Task InitializeAsync() => _fixture.InitializeAsync();
    public Task DisposeAsync() => _fixture.DisposeAsync();

    private async Task Edit(Guid id, Action<Entry> change)
    {
        var before = (await Crdt.GetEntry(id))!;
        var after = before.Copy();
        change(after);
        await Undo.Edit(() => Crdt.UpdateEntry(before, after));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task FieldWorksEndsUpWithWhatWasThere(bool fieldWorksSyncInBetween)
    {
        var id = Guid.NewGuid();
        await FwData.CreateEntry(new Entry
        {
            Id = id,
            LexemeForm = { ["en"] = "pineapple" },
            Senses =
            [
                new Sense { Gloss = { ["en"] = "fruit" }, ExampleSentences = [new ExampleSentence { Sentence = { ["en"] = new RichString("example", "en") } }] },
                new Sense { Gloss = { ["en"] = "second" } },
            ],
        });
        await _fixture.SyncService.Import(Crdt, FwData);
        var before = (await FwData.GetEntry(id))!;
        var snapshot = await _fixture.RegenerateAndGetSnapshot();

        await Edit(id, e => { e.LexemeForm["en"] = "typo"; e.Senses.RemoveAt(0); e.Senses[0].Gloss["en"] = "changed"; });
        if (fieldWorksSyncInBetween)
        {
            await _fixture.SyncService.Sync(Crdt, FwData, snapshot);
            (await FwData.GetEntry(id))!.Senses.Should().ContainSingle();
            snapshot = await _fixture.RegenerateAndGetSnapshot();
        }
        (await Undo.Undo()).Outcome.Should().Be(UndoOutcome.Done);
        var result = await _fixture.SyncService.Sync(Crdt, FwData, snapshot);

        if (!fieldWorksSyncInBetween) (result.CrdtChanges, result.FwdataChanges).Should().Be((0, 0));
        (await Crdt.GetEntry(id)).Should().BeEquivalentTo(before, SyncTests.SyncExclusions);
        (await FwData.GetEntry(id)).Should().BeEquivalentTo(before, SyncTests.SyncExclusions);
        result = await _fixture.SyncService.Sync(Crdt, FwData, await _fixture.RegenerateAndGetSnapshot());
        (result.CrdtChanges, result.FwdataChanges).Should().Be((0, 0));
    }
}
