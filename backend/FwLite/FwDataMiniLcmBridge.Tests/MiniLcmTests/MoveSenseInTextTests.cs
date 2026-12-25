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
        var (sense, targetId, position) = await MovableSense("old", "new", where);
        var wordInText = AnalyseWordAs(sense);

        await Api.MoveSense(targetId, sense.Guid, position, MoveKind.Reparent);

        sense.Entry.Guid.Should().Be(targetId);
        wordInText.SenseRA.Should().BeSameAs(sense);
        wordInText.MorphRA.Should().NotBeNull();
        wordInText.MorphRA.Owner.Guid.Should().Be(targetId);
    }

    [Theory]
    [InlineData(Target.WithoutSenses)]
    [InlineData(Target.AfterItsSense)]
    [InlineData(Target.AmongItsSubsenses)]
    public async Task ASubsenseOfTheOldEntry(Target where)
    {
        var (sense, targetId, position) = await MovableSense("old", "new", where);
        var parent = await Api.CreateSense(sense.Entry.Guid, new Sense { Gloss = { { "en", "parent" } } });
        Edit(() => Senses.GetObject(parent.Id).SensesOS.Add(sense));
        var wordInText = AnalyseWordAs(sense);

        await Api.MoveSense(targetId, sense.Guid, position, MoveKind.Reparent);

        wordInText.SenseRA.Should().BeSameAs(sense);
        wordInText.MorphRA.Owner.Guid.Should().Be(targetId);
    }

    [Theory]
    [InlineData(Target.WithoutSenses)]
    [InlineData(Target.BeforeItsSense)]
    [InlineData(Target.AfterItsSense)]
    [InlineData(Target.AmongItsSubsenses)]
    public async Task UsesTheFormThatTheNewEntryAlreadyHas(Target where)
    {
        var (sense, targetId, position) = await MovableSense("same", "same", where);
        var wordInText = AnalyseWordAs(sense);

        await Api.MoveSense(targetId, sense.Guid, position, MoveKind.Reparent);

        sense.Entry.AlternateFormsOS.Should().BeEmpty();
        wordInText.MorphRA.Should().BeSameAs(sense.Entry.LexemeFormOA);
    }

    [Theory]
    [InlineData(Target.WithoutSenses)]
    [InlineData(Target.BeforeItsSense)]
    [InlineData(Target.AfterItsSense)]
    [InlineData(Target.AmongItsSubsenses)]
    public async Task ASenseThatNoTextUsesBringsNoForm(Target where)
    {
        var (sense, targetId, position) = await MovableSense("old", "new", where);

        await Api.MoveSense(targetId, sense.Guid, position, MoveKind.Reparent);

        sense.Entry.Guid.Should().Be(targetId);
        sense.Entry.AlternateFormsOS.Should().BeEmpty();
    }

    [Fact]
    public async Task TwoWordsOfTheSameFormGetOneCopy()
    {
        var (sense, targetId, position) = await MovableSense("old", "new", Target.WithoutSenses);
        var words = new[] { AnalyseWordAs(sense), AnalyseWordAs(sense) };

        await Api.MoveSense(targetId, sense.Guid, position, MoveKind.Reparent);

        var copy = sense.Entry.AlternateFormsOS.Should().ContainSingle().Subject;
        words.Should().OnlyContain(word => word.MorphRA == copy);
    }

    private ILexSenseRepository Senses => Cache.ServiceLocator.GetInstance<ILexSenseRepository>();

    private async Task<(ILexSense Sense, Guid TargetId, BetweenPosition Position)> MovableSense(string from, string to, Target where)
    {
        var source = await Api.CreateEntry(new Entry { LexemeForm = { { "en", from } }, Senses = [new Sense { Gloss = { { "en", "moved" } } }] });
        List<Sense> senses = where == Target.WithoutSenses ? [] : [new Sense { Id = Guid.NewGuid(), Gloss = { { "en", "present" } } }];
        var target = await Api.CreateEntry(new Entry { LexemeForm = { { "en", to } }, Senses = senses });
        var present = senses.FirstOrDefault()?.Id;
        if (where == Target.AmongItsSubsenses) AddSubsense(present!.Value);
        return (Senses.GetObject(source.Senses[0].Id), target.Id, where switch
        {
            Target.BeforeItsSense => new BetweenPosition(null, present),
            Target.WithoutSenses => new BetweenPosition(null, null),
            _ => new BetweenPosition(present, null),
        });
    }

    private IWfiMorphBundle AnalyseWordAs(ILexSense sense)
    {
        IWfiMorphBundle bundle = null!;
        Edit(() =>
        {
            var services = Cache.ServiceLocator;
            var word = services.GetInstance<IWfiWordformFactory>().Create(TsStringUtils.MakeString(sense.Entry.LexemeFormOA.Form.VernacularDefaultWritingSystem.Text, Cache.DefaultVernWs));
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
