using FwDataMiniLcmBridge.Api;
using FwLiteProjectSync.Tests.Fixtures;
using LcmCrdt;
using MiniLcm;
using MiniLcm.Models;
using MiniLcm.SyncHelpers;
using SIL.LCModel;
using SIL.LCModel.Core.Text;
using SIL.LCModel.Infrastructure;

namespace FwLiteProjectSync.Tests;

public class MoveSenseInTextSyncTests : IAsyncLifetime
{
    private readonly SyncFixture _fixture = new();
    private FwDataMiniLcmApi FwDataApi => _fixture.FwDataApi;
    private CrdtMiniLcmApi CrdtApi => _fixture.CrdtApi;

    public Task InitializeAsync() => _fixture.InitializeAsync();
    public Task DisposeAsync() => _fixture.DisposeAsync();

    [Theory]
    [Trait("Category", "Integration")]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ASenseMovedInCrdt_KeepsTheFormOfItsWordInAText(bool deleteOldEntry)
    {
        var source = await FwDataApi.CreateEntry(new() { LexemeForm = { ["en"] = "old" }, Senses = [new() { Gloss = { ["en"] = "moved" } }] });
        var target = await FwDataApi.CreateEntry(new() { LexemeForm = { ["en"] = "new" }, Senses = [new() { Gloss = { ["en"] = "parent" } }, new() { Gloss = { ["en"] = "subsense" } }] });
        Edit(() => Sense(target.Senses[0].Id).SensesOS.Add(Sense(target.Senses[1].Id)));
        var senseId = source.Senses[0].Id;
        var wordInText = AnalyseWordAs(senseId);
        await _fixture.SyncService.Import(CrdtApi, FwDataApi);
        var snapshot = await _fixture.RegenerateAndGetSnapshot();

        await CrdtApi.MoveSense(target.Id, senseId, new BetweenPosition(target.Senses[0].Id, target.Senses[1].Id), MoveKind.Reparent);
        if (deleteOldEntry) await CrdtApi.DeleteEntry(source.Id);
        await _fixture.SyncService.Sync(CrdtApi, FwDataApi, snapshot);

        wordInText.SenseRA.Guid.Should().Be(senseId);
        wordInText.MorphRA.Should().NotBeNull();
        wordInText.MorphRA.Owner.Guid.Should().Be(target.Id);
        wordInText.MorphRA.Form.VernacularDefaultWritingSystem.Text.Should().Be("old");

        var second = await _fixture.SyncService.Sync(CrdtApi, FwDataApi, await _fixture.RegenerateAndGetSnapshot());
        second.CrdtChanges.Should().Be(0);
        second.FwdataChanges.Should().Be(0);
        FwDataApi.EntriesRepository.GetObject(target.Id).AlternateFormsOS.Should().ContainSingle();
    }

    private ILexSense Sense(Guid id) => FwDataApi.Cache.ServiceLocator.GetInstance<ILexSenseRepository>().GetObject(id);

    private void Edit(Action edit)
    {
        UndoableUnitOfWorkHelper.DoUsingNewOrCurrentUOW("test", "undo test", FwDataApi.Cache.ActionHandlerAccessor, edit);
    }

    private IWfiMorphBundle AnalyseWordAs(Guid senseId)
    {
        IWfiMorphBundle bundle = null!;
        var cache = FwDataApi.Cache;
        Edit(() =>
        {
            var services = cache.ServiceLocator;
            var sense = Sense(senseId);
            var word = services.GetInstance<IWfiWordformFactory>().Create(TsStringUtils.MakeString("old", cache.DefaultVernWs));
            var analysis = services.GetInstance<IWfiAnalysisFactory>().Create();
            word.AnalysesOC.Add(analysis);
            bundle = services.GetInstance<IWfiMorphBundleFactory>().Create();
            analysis.MorphBundlesOS.Add(bundle);
            bundle.MorphRA = sense.Entry.LexemeFormOA;
            bundle.SenseRA = sense;
        });
        return bundle;
    }
}
