using FwDataMiniLcmBridge.Api;
using FwDataMiniLcmBridge.Tests.Fixtures;
using MiniLcm.Models;
using MiniLcm.SyncHelpers;
using SIL.LCModel;
using SIL.LCModel.Core.Text;
using SIL.LCModel.Infrastructure;

namespace FwDataMiniLcmBridge.Tests.MiniLcmTests;

/// <summary>
/// A word of a text points to a sense and to a form, which FieldWorks keeps in the same entry:
/// LibLCM finds or copies the form when a sense moves.
/// </summary>
[Collection(ProjectLoaderFixture.Name)]
public class MoveSenseInTextTests(ProjectLoaderFixture fixture) : MiniLcmTestBase
{
    private LcmCache Cache => ((FwDataMiniLcmApi)BaseApi).Cache;

    protected override Task<IMiniLcmApi> NewApi()
    {
        return Task.FromResult<IMiniLcmApi>(fixture.NewProjectApi("move-sense-in-text-test", "en", "en"));
    }

    public enum Target { WithoutSenses, BeforeItsSense, AfterItsSense, AmongItsSubsenses }

    [Theory]
    [InlineData(Target.WithoutSenses)]
    [InlineData(Target.BeforeItsSense)]
    [InlineData(Target.AfterItsSense)]
    [InlineData(Target.AmongItsSubsenses)]
    public async Task TheTextPointsToAFormOfTheEntryTheSenseIsIn(Target where)
    {
        var source = await Api.CreateEntry(new Entry { LexemeForm = { { "en", "old" } }, Senses = [new Sense { Gloss = { { "en", "moved" } } }] });
        var senses = where == Target.WithoutSenses ? new List<Sense>() : [new Sense { Id = Guid.NewGuid(), Gloss = { { "en", "present" } } }];
        var target = await Api.CreateEntry(new Entry { LexemeForm = { { "en", "new" } }, Senses = senses });
        var sense = Cache.ServiceLocator.GetInstance<ILexSenseRepository>().GetObject(source.Senses[0].Id);
        var wordInText = AnalyseWordAs(sense);
        var present = senses.FirstOrDefault()?.Id;
        if (where == Target.AmongItsSubsenses) AddSubsense(present!.Value);

        await Api.MoveSense(target.Id, sense.Guid, where switch
        {
            Target.BeforeItsSense => new BetweenPosition(null, present),
            Target.WithoutSenses => new BetweenPosition(null, null),
            _ => new BetweenPosition(present, null),
        }, MoveKind.Reparent);

        sense.Entry.Guid.Should().Be(target.Id);
        wordInText.SenseRA.Should().BeSameAs(sense);
        wordInText.MorphRA.Should().NotBeNull();
        wordInText.MorphRA.Owner.Guid.Should().Be(target.Id);
    }

    private IWfiMorphBundle AnalyseWordAs(ILexSense sense)
    {
        IWfiMorphBundle bundle = null!;
        Edit(() =>
        {
            var services = Cache.ServiceLocator;
            var word = services.GetInstance<IWfiWordformFactory>().Create(TsStringUtils.MakeString("old", Cache.DefaultVernWs));
            var analysis = services.GetInstance<IWfiAnalysisFactory>().Create();
            word.AnalysesOC.Add(analysis);
            bundle = services.GetInstance<IWfiMorphBundleFactory>().Create();
            analysis.MorphBundlesOS.Add(bundle);
            bundle.MorphRA = sense.Entry.LexemeFormOA;
            bundle.SenseRA = sense;
        });
        return bundle;
    }

    private void AddSubsense(Guid parentId)
    {
        Edit(() =>
        {
            var subsense = Cache.ServiceLocator.GetInstance<ILexSenseFactory>().Create();
            Cache.ServiceLocator.GetInstance<ILexSenseRepository>().GetObject(parentId).SensesOS.Add(subsense);
        });
    }

    private void Edit(Action action)
    {
        UndoableUnitOfWorkHelper.DoUsingNewOrCurrentUOW("test", "undo test", Cache.ActionHandlerAccessor, action);
    }
}
