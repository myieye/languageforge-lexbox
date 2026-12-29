using FwDataMiniLcmBridge.Api;
using FwDataMiniLcmBridge.Tests.Fixtures;
using MiniLcm.Models;
using SIL.LCModel;
using SIL.LCModel.Core.Cellar;
using SIL.LCModel.Core.Text;
using SIL.LCModel.DomainServices;
using SIL.LCModel.Infrastructure;

namespace FwDataMiniLcmBridge.Tests.MiniLcmTests;

[Collection(ProjectLoaderFixture.Name)]
public class MergeEntriesTests(ProjectLoaderFixture fixture) : MergeEntriesTestsBase
{
    protected override Task<IMiniLcmApi> NewApi()
    {
        return Task.FromResult<IMiniLcmApi>(fixture.NewProjectApi("merge-entries-test", "en", "en"));
    }

    private FwDataMiniLcmApi FwDataApi => (FwDataMiniLcmApi)BaseApi;
    private LcmCache Cache => FwDataApi.Cache;
    private ILexEntry Lex(Entry entry) => FwDataApi.EntriesRepository.GetObject(entry.Id);
    private ILexSense Lex(Sense sense) => FwDataApi.SenseRepository.GetObject(sense.Id);
    private static string FormOf(ILexEntry entry) => entry.LexemeFormOA.Form.VernacularDefaultWritingSystem.Text;
    private static string[] Allomorphs(ILexEntry entry) => [.. entry.AlternateFormsOS.Select(f => f.Form.VernacularDefaultWritingSystem.Text)];
    private T Create<T>() where T : class => Cache.ServiceLocator.GetInstance<T>();

    /// <summary>What MiniLcm doesn't know is why this isn't a delete</summary>
    [Fact]
    public async Task WhatOnlyFieldWorksKnows_GoesAlong()
    {
        var other = await CreateEntry("other", Sense("o1"));
        FwDataApi.Do(() =>
        {
            var source = Lex(Source);
            var allomorph = Create<IMoStemAllomorphFactory>().Create();
            source.AlternateFormsOS.Add(allomorph);
            allomorph.Form.SetVernacularDefaultWritingSystem("allomorph");
            source.PronunciationsOS.Add(Create<ILexPronunciationFactory>().Create());
            source.EtymologyOS.Add(Create<ILexEtymologyFactory>().Create());
            Cache.LangProject.LexDbOA.ReferencesOA ??= Create<ICmPossibilityListFactory>().Create();
            var type = Create<ILexRefTypeFactory>().Create();
            Cache.LangProject.LexDbOA.ReferencesOA.PossibilitiesOS.Add(type);
            type.MappingType = (int)LexRefTypeTags.MappingTypes.kmtSensePair;
            var relation = Create<ILexReferenceFactory>().Create();
            type.MembersOC.Add(relation);
            relation.TargetsRS.Add(Lex(Source.Senses[0]));
            relation.TargetsRS.Add(Lex(other.Senses[0]));
        });

        await Merge(null, (Source.Senses[0], Target.Senses[0]));

        var target = Lex(Target);
        FormOf(target).Should().Be("target");
        Allomorphs(target).Should().BeEquivalentTo("source", "allomorph");
        target.PronunciationsOS.Should().ContainSingle();
        target.EtymologyOS.Should().ContainSingle();
        Lex(other.Senses[0]).LexSenseReferences.Single().TargetsRS.Should().BeEquivalentTo([Lex(Target.Senses[0]), Lex(other.Senses[0])]);
    }

    [Fact]
    public async Task ChoosingTheOtherHeadword_KeepsBothForms()
    {
        var form = Lex(Source).LexemeFormOA;

        await Merge(result => result.LexemeForm["en"] = "source");

        FormOf(Lex(Target)).Should().Be("source");
        Lex(Target).LexemeFormOA.Should().Be(form, "texts point to it");
        Allomorphs(Lex(Target)).Should().Equal("target");
    }

    /// <summary>It can have text in another language only. FLEx fills that form then, and a replay of a real project showed that we made another one</summary>
    [Fact]
    public async Task ATargetWithoutAHeadword_KeepsItsFormObject()
    {
        var form = Lex(Target).LexemeFormOA;
        FwDataApi.Do(() => form.Form.SetVernacularDefaultWritingSystem(""));

        await Merge(result => result.LexemeForm["en"] = "source");

        Lex(Target).LexemeFormOA.Should().Be(form);
        FormOf(Lex(Target)).Should().Be("source");
        Lex(Target).AlternateFormsOS.Should().BeEmpty();
    }

    /// <summary>MergeObject throws when the entry that goes has such a field</summary>
    [Theory]
    [InlineData(true, false, true)]
    [InlineData(false, true, true)]
    [InlineData(true, true, true)]
    [InlineData(true, true, false)]
    public async Task ACustomFieldWithSeveralParagraphs_IsKept(bool sourceHasIt, bool targetHasIt, bool sameForm)
    {
        var fields = new[] { "LexEntry", "LexSense", "MoForm" }.ToDictionary(name => name, name =>
            Create<IFwMetaDataCacheManaged>().AddCustomField(name, "Long text", CellarPropertyType.OwningAtomic, StTextTags.kClassId));
        // The same form or allomorph, so that these are merged too
        if (sameForm) await Api.UpdateEntry(Source.Id, new UpdateObjectInput<Entry>().Set(e => e.LexemeForm["en"], "target"));
        else FwDataApi.Do(() =>
        {
            var allomorph = Create<IMoStemAllomorphFactory>().Create();
            Lex(Target).AlternateFormsOS.Add(allomorph);
            allomorph.Form.SetVernacularDefaultWritingSystem("source");
            allomorph.MorphTypeRA = Lex(Source).LexemeFormOA.MorphTypeRA;
        });
        IMoForm FormThatStays() => sameForm ? Lex(Target).LexemeFormOA : Lex(Target).AlternateFormsOS.Single();
        FwDataApi.Do(() =>
        {
            foreach (var (entry, name) in new[] { (sourceHasIt ? Source : null, "source"), (targetHasIt ? Target : null, "target") })
            {
                if (entry is null) continue;
                AddText(Lex(entry), fields["LexEntry"], name);
                AddText(Lex(entry.Senses[0]), fields["LexSense"], name);
                AddText(entry == Source ? Lex(entry).LexemeFormOA : FormThatStays(), fields["MoForm"], name);
            }
        });

        await Merge(null, (Source.Senses[0], Target.Senses[0]));

        string[] expected = [.. targetHasIt ? ["target 1", "target 2"] : Array.Empty<string>(), .. sourceHasIt ? ["source 1", "source 2"] : Array.Empty<string>()];
        Paragraphs(Lex(Target), fields["LexEntry"]).Should().Equal(expected);
        Paragraphs(Lex(Target.Senses[0]), fields["LexSense"]).Should().Equal(expected);
        Paragraphs(FormThatStays(), fields["MoForm"]).Should().Equal(expected);

        void AddText(ICmObject owner, int field, string name)
        {
            var text = (IStText)Cache.ServiceLocator.GetObject(Cache.DomainDataByFlid.MakeNewObject(StTextTags.kClassId, owner.Hvo, field, -2));
            foreach (var i in new[] { 1, 2 }) text.AddNewTextPara(null).Contents = TsStringUtils.MakeString($"{name} {i}", Cache.DefaultAnalWs);
        }

        IEnumerable<string> Paragraphs(ICmObject owner, int field) =>
            ((IStText)Cache.ServiceLocator.GetObject(Cache.DomainDataByFlid.get_ObjectProp(owner.Hvo, field))).ParagraphsOS.OfType<IStTxtPara>().Select(p => p.Contents.Text);
    }

    /// <summary>
    /// MergeObject refuses this kind of field, after the texts were moved. Taking that back leaves an empty mark for the text that the target had got,
    /// and with it liblcm can't delete the target
    /// </summary>
    [Fact]
    public async Task ARefusedMerge_LeavesBothAsTheyWere()
    {
        var metaData = Create<IFwMetaDataCacheManaged>();
        var longText = metaData.AddCustomField("LexEntry", "Long text", CellarPropertyType.OwningAtomic, StTextTags.kClassId);
        var refused = metaData.AddCustomField("LexEntry", "Refused", CellarPropertyType.OwningAtomic, LexPronunciationTags.kClassId);
        var data = Cache.DomainDataByFlid;
        FwDataApi.Do(() =>
        {
            var text = (IStText)Cache.ServiceLocator.GetObject(data.MakeNewObject(StTextTags.kClassId, Lex(Source).Hvo, longText, -2));
            text.AddNewTextPara(null).Contents = TsStringUtils.MakeString("source", Cache.DefaultAnalWs);
            data.MakeNewObject(LexPronunciationTags.kClassId, Lex(Source).Hvo, refused, -2);
        });

        await FluentActions.Awaiting(() => Merge()).Should().ThrowAsync<Exception>();

        (await Api.GetEntry(Source.Id)).Should().BeEquivalentTo(Source);
        (await Api.GetEntry(Target.Id)).Should().BeEquivalentTo(Target);
        ((IStText)Cache.ServiceLocator.GetObject(data.get_ObjectProp(Lex(Source).Hvo, longText))).ParagraphsOS.Should().ContainSingle();
        await Api.DeleteEntry(Target.Id);
        await Api.DeleteEntry(Source.Id);
    }

    [Fact]
    public async Task ASenseCanBecomePartOfItsOwnSubsense()
    {
        FwDataApi.Do(() => Lex(Target.Senses[0]).SensesOS.Add(Lex(Target.Senses[1])));

        await Merge(null, (Target.Senses[0], Target.Senses[1]));

        Lex(Target).SensesOS.Select(s => s.Guid).Should().Equal(Target.Senses[1].Id, Source.Senses[0].Id, Source.Senses[1].Id);
        Lex(Target.Senses[1]).SensesOS.Should().BeEmpty();
        Lex(Target.Senses[1]).ExamplesOS.Should().HaveCount(2);
    }

    /// <summary>FieldWorks can hold two links of a variant in one, and they share its types</summary>
    [Fact]
    public async Task TypesOfARepeatedVariant_DontGoToAnotherLinkOfTheSameRef()
    {
        var (variant, other) = (await CreateEntry("variant"), await CreateEntry("other"));
        FwDataApi.AddVariantRef(variant.Id, [LexEntryTypeTags.kguidLexTypSpellingVar], Target.Id, other.Id);
        FwDataApi.AddVariantRef(variant.Id, [LexEntryTypeTags.kguidLexTypDialectalVar], Source.Id);
        await Reload();

        await Merge();

        var links = (await Api.GetEntry(variant.Id))!.VariantOf;
        links.Single(v => v.MainEntryId == Target.Id).Types.Should().HaveCount(2);
        links.Single(v => v.MainEntryId == other.Id).Types.Should().ContainSingle().Which.Id.Should().Be(LexEntryTypeTags.kguidLexTypSpellingVar);
    }

    /// <summary>Texts point to a form, a sense and its grammatical info</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task LinksFromTexts_GoAlong(bool otherClassOfForm)
    {
        await Api.UpdateEntry(Source.Id, new UpdateObjectInput<Entry>().Set(e => e.LexemeForm["en"], "target"));
        IWfiMorphBundle bundle = null!;
        FwDataApi.Do(() =>
        {
            if (otherClassOfForm)
            {
                var suffix = Create<IMoAffixAllomorphFactory>().Create();
                Lex(Source).LexemeFormOA = suffix;
                suffix.Form.SetVernacularDefaultWritingSystem("target");
                suffix.MorphTypeRA = Create<IMoMorphTypeRepository>().GetObject(MoMorphTypeTags.kguidMorphSuffix);
            }
            var word = Create<IWfiWordformFactory>().Create(TsStringUtils.MakeString("target", Cache.DefaultVernWs));
            var analysis = Create<IWfiAnalysisFactory>().Create();
            word.AnalysesOC.Add(analysis);
            bundle = Create<IWfiMorphBundleFactory>().Create();
            analysis.MorphBundlesOS.Add(bundle);
            bundle.MorphRA = Lex(Source).LexemeFormOA;
            bundle.SenseRA = Lex(Source.Senses[1]);
            bundle.MsaRA = Lex(Source.Senses[1]).MorphoSyntaxAnalysisRA;
        });

        await FwDataApi.MergeEntries(Source, Target, Target, new Dictionary<Guid, Guid> { [Source.Senses[1].Id] = Target.Senses[0].Id });

        bundle.SenseRA.Should().Be(Lex(Target.Senses[0]));
        bundle.MsaRA.Should().NotBeNull().And.Be(Lex(Target.Senses[0]).MorphoSyntaxAnalysisRA);
        bundle.MorphRA.Should().NotBeNull();
        bundle.MorphRA!.Owner.Should().Be(Lex(Target));
    }

    /// <summary>
    /// LibLCM joins grammatical info that differs only in its stratum, also when both belong to the entry that stays.
    /// Which of the two it deletes depends on their random ids, so this has several pairs.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task LinksFromTextsWithoutASense_KeepTheirGrammaticalInfo(bool bothInTheTarget)
    {
        const int pairs = 8;
        var senses = new List<Sense>();
        for (var i = 0; i < pairs; i++)
        {
            senses.Add(await Api.CreateSense(Target.Id, Sense($"kept {i}")));
            senses.Add(await Api.CreateSense(bothInTheTarget ? Target.Id : Source.Id, Sense($"other {i}")));
        }
        var bundles = new List<(IWfiMorphBundle Bundle, Sense Sense)>();
        FwDataApi.Do(() =>
        {
            var stratum = Create<IMoStratumFactory>().Create();
            Cache.LangProject.MorphologicalDataOA.StrataOS.Add(stratum);
            foreach (var pair in senses.Chunk(2))
            {
                var partOfSpeech = Create<IPartOfSpeechFactory>().Create();
                Cache.LangProject.PartsOfSpeechOA.PossibilitiesOS.Add(partOfSpeech);
                foreach (var sense in pair)
                {
                    var info = Create<IMoStemMsaFactory>().Create();
                    Lex(sense).Entry.MorphoSyntaxAnalysesOC.Add(info);
                    info.PartOfSpeechRA = partOfSpeech;
                    if (sense == pair[0]) info.StratumRA = stratum;
                    Lex(sense).MorphoSyntaxAnalysisRA = info;
                    var word = Create<IWfiWordformFactory>().Create();
                    var analysis = Create<IWfiAnalysisFactory>().Create();
                    word.AnalysesOC.Add(analysis);
                    var bundle = Create<IWfiMorphBundleFactory>().Create();
                    analysis.MorphBundlesOS.Add(bundle);
                    bundle.MsaRA = info;
                    bundles.Add((bundle, sense));
                }
            }
        });

        await Merge();

        bundles.Should().AllSatisfy(b => b.Bundle.MsaRA.Should().NotBeNull().And.Be(Lex(b.Sense).MorphoSyntaxAnalysisRA));
    }

    [Fact]
    public async Task HomographNumbers_AreRightAfterTheHeadwordIsSwapped()
    {
        var (before, after) = (await CreateEntry("target"), await CreateEntry("source"));

        await Merge(result => result.LexemeForm["en"] = "source");

        Lex(before).HomographNumber.Should().Be(0);
        new[] { Lex(Target).HomographNumber, Lex(after).HomographNumber }.Should().BeEquivalentTo([1, 2]);
    }

    [Fact]
    public async Task Undo_IsntSupported()
    {
        await Merge();
        await FluentActions.Awaiting(() => Api.UndoMergeEntries(Source.Id)).Should().ThrowAsync<NotSupportedException>();
    }
}
