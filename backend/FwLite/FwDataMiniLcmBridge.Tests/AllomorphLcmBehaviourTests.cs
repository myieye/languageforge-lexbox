using FwDataMiniLcmBridge.Api;
using FwDataMiniLcmBridge.Tests.Fixtures;
using SIL.LCModel;
using SIL.LCModel.Core.Text;
using SIL.LCModel.Infrastructure;

namespace FwDataMiniLcmBridge.Tests;

/// <summary>What LibLCM does by itself. Copying or adding allomorphs would rely on it.</summary>
[Collection(ProjectLoaderFixture.Name)]
public class AllomorphLcmBehaviourTests : IDisposable
{
    private readonly FwDataMiniLcmApi _api;
    private LcmCache Cache => _api.Cache;

    public AllomorphLcmBehaviourTests(ProjectLoaderFixture fixture)
    {
        _api = fixture.NewProjectApi("allomorph-lcm-behaviour-test", "en", "en");
    }

    public void Dispose() => _api.Dispose();

    private T Service<T>() => Cache.ServiceLocator.GetInstance<T>();

    private void Edit(Action action)
    {
        UndoableUnitOfWorkHelper.DoUsingNewOrCurrentUOW("test", "undo test", Cache.ActionHandlerAccessor, action);
    }

    private ILexEntry NewEntry(string? lexemeForm, Guid morphType)
    {
        ILexEntry entry = null!;
        Edit(() =>
        {
            entry = Service<ILexEntryFactory>().Create();
            entry.LexemeFormOA = Service<IMoStemAllomorphFactory>().Create();
            entry.LexemeFormOA.MorphTypeRA = MorphType(morphType);
            if (lexemeForm is not null) SetText(entry.LexemeFormOA, lexemeForm);
        });
        return entry;
    }

    private ILexEntry NewEntry(string? lexemeForm) => NewEntry(lexemeForm, MoMorphTypeTags.kguidMorphStem);

    private IMoStemAllomorph AddStem(ILexEntry entry, string text, Guid? id = null)
    {
        IMoStemAllomorph allomorph = null!;
        Edit(() =>
        {
            var factory = Service<IMoStemAllomorphFactory>();
            allomorph = id is null ? factory.Create() : factory.Create(id.Value);
            entry.AlternateFormsOS.Add(allomorph);
            SetText(allomorph, text);
        });
        return allomorph;
    }

    private ILexSense AddSense(ILexEntry entry)
    {
        ILexSense sense = null!;
        Edit(() =>
        {
            sense = Service<ILexSenseFactory>().Create();
            entry.SensesOS.Add(sense);
        });
        return sense;
    }

    /// <summary>A word of a text that is analysed as this form.</summary>
    private IWfiMorphBundle AnalyseWordAs(IMoForm form, ILexSense? sense = null)
    {
        IWfiMorphBundle bundle = null!;
        Edit(() =>
        {
            var word = Service<IWfiWordformFactory>().Create(TsStringUtils.MakeString(Text(form), Cache.DefaultVernWs));
            var analysis = Service<IWfiAnalysisFactory>().Create();
            word.AnalysesOC.Add(analysis);
            bundle = Service<IWfiMorphBundleFactory>().Create();
            analysis.MorphBundlesOS.Add(bundle);
            bundle.MorphRA = form;
            bundle.SenseRA = sense;
        });
        return bundle;
    }

    private IMoMorphType MorphType(Guid id) => Service<IMoMorphTypeRepository>().GetObject(id);
    private void SetText(IMoForm form, string text) => form.Form.set_String(Cache.DefaultVernWs, text);
    private static string Text(IMoForm form) => form.Form.VernacularDefaultWritingSystem.Text;
    private static string[] Texts(ILexEntry entry) => [.. entry.AllAllomorphs.Select(Text)];

    [Fact]
    public void AFormKeepsTheIdItIsCreatedWith()
    {
        var id = Guid.NewGuid();
        AddStem(NewEntry("word"), "form", id).Guid.Should().Be(id);
    }

    [Fact]
    public void ASecondFormWithTheSameIdIsRefused()
    {
        var id = Guid.NewGuid();
        AddStem(NewEntry("word"), "form", id);

        FluentActions.Invoking(() => AddStem(NewEntry("other"), "form", id)).Should().Throw<Exception>();
    }

    [Fact]
    public void ANewFormGetsTheLexemeFormsMorphType()
    {
        var entry = NewEntry("word", MoMorphTypeTags.kguidMorphBoundStem);
        AddStem(entry, "form").MorphTypeRA?.Guid.Should().Be(MoMorphTypeTags.kguidMorphBoundStem);
    }

    [Fact]
    public void ChangingBetweenStemAndAffix_PointsTextsToTheNewForm()
    {
        var entry = NewEntry("word");
        var stem = AddStem(entry, "form");
        var bundle = AnalyseWordAs(stem);

        IMoAffixAllomorph affix = null!;
        Edit(() =>
        {
            affix = Service<IMoAffixAllomorphFactory>().Create();
            entry.ReplaceMoForm(stem, affix);
        });

        bundle.MorphRA.Should().BeSameAs(affix);
        stem.IsValidObject.Should().BeFalse();
    }

    [Fact]
    public void DeletingAForm_LeavesTextsWithoutOne()
    {
        var entry = NewEntry("word");
        var bundle = AnalyseWordAs(AddStem(entry, "form"));

        Edit(() => entry.AlternateFormsOS.RemoveAt(0));

        bundle.IsValidObject.Should().BeTrue();
        bundle.MorphRA.Should().BeNull();
    }

    [Fact]
    public void MergingEntries_MovesFormsAndJoinsEqualOnes()
    {
        var survivor = NewEntry("sing");
        var kept = AddStem(survivor, "sang");
        var merged = NewEntry("chant");
        var equal = AddStem(merged, "sang");
        var moved = AddStem(merged, "sung");
        var lexemeForm = merged.LexemeFormOA;

        Edit(() => survivor.MergeObject(merged, true));

        Texts(survivor)[0].Should().Be("sing");
        Texts(survivor)[1..].Should().BeEquivalentTo("sang", "sung", "chant");
        survivor.AlternateFormsOS.Should().Contain([moved, lexemeForm]);
        new[] { kept, equal }.Count(form => form.IsValidObject).Should().Be(1);
    }

    [Fact]
    public void MovingASenseToANewEntry_CopiesEveryFormWithNewIds()
    {
        var entry = NewEntry("word");
        AddStem(entry, "form");
        AddSense(entry);
        var sense = AddSense(entry);

        entry.MoveSenseToCopy(sense);

        var copy = sense.Entry;
        copy.Should().NotBeSameAs(entry);
        Texts(copy).Should().Equal("word", "form");
        copy.AllAllomorphs.Select(a => a.Guid).Should().NotIntersectWith(entry.AllAllomorphs.Select(a => a.Guid));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void MovingAUsedSenseToAnotherEntry_CopiesTheFormThereUnlessTheSenseIsAppended(bool insert)
    {
        var source = NewEntry("word");
        var sense = AddSense(source);
        var form = AddStem(source, "form");
        var bundle = AnalyseWordAs(form, sense);
        var target = NewEntry("other");

        Edit(() =>
        {
            if (insert) target.SensesOS.Insert(0, sense);
            else target.SensesOS.Add(sense);
        });

        Texts(source).Should().Equal("word", "form");
        if (insert)
        {
            Texts(target).Should().Equal("other", "form");
            bundle.MorphRA.Should().BeSameAs(target.AlternateFormsOS[0]).And.NotBeSameAs(form);
        }
        else
        {
            Texts(target).Should().Equal("other");
            bundle.MorphRA.Should().BeSameAs(form, "the text still points into the entry that the sense has left");
        }
    }

    [Fact]
    public void AnEntryWithoutLexemeFormText_IsNamedAfterItsFirstAllomorph()
    {
        var entry = NewEntry(null);
        AddStem(entry, "first");
        AddStem(entry, "second");

        entry.HomographForm.Should().Be("first");
    }
}
