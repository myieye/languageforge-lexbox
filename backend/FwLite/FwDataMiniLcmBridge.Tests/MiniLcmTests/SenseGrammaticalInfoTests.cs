using FwDataMiniLcmBridge.Api;
using FwDataMiniLcmBridge.Tests.Fixtures;
using MiniLcm.Models;
using MiniLcm.SyncHelpers;
using SIL.LCModel;
using SIL.LCModel.DomainServices;
using SIL.LCModel.Infrastructure;

namespace FwDataMiniLcmBridge.Tests.MiniLcmTests;

/// <summary>
/// MiniLcm only sees a sense's part of speech. FLEx keeps more on the same object (the MSA),
/// so changing the part of speech must not lose any of that, here or on other senses.
/// </summary>
[Collection(ProjectLoaderFixture.Name)]
public class SenseGrammaticalInfoTests(ProjectLoaderFixture fixture) : IDisposable
{
    private readonly FwDataMiniLcmApi _api = fixture.NewProjectApi("sense-grammatical-info-test", "en", "en");
    private LcmCache Cache => _api.Cache;

    public void Dispose()
    {
        _api.Dispose();
    }

    private T Edit<T>(Func<T> edit)
    {
        var result = default(T);
        UndoableUnitOfWorkHelper.DoUsingNewOrCurrentUOW("Edit", "Undo edit", Cache.ActionHandlerAccessor, () => result = edit());
        return result!;
    }

    private void Edit(Action edit) => Edit(() => { edit(); return 0; });

    private T Create<T>(Action<T> add) where T : ICmObject
    {
        var factoryType = typeof(T).Assembly.GetType($"{typeof(T).FullName}Factory", throwOnError: true);
        var created = ((ILcmFactory<T>)Cache.ServiceLocator.GetInstance(factoryType)).Create();
        add(created);
        return created;
    }

    private IPartOfSpeech CreatePartOfSpeech(string name, IPartOfSpeech? parent = null) => Edit(() =>
    {
        var factory = Cache.ServiceLocator.GetInstance<IPartOfSpeechFactory>();
        var pos = parent is null
            ? factory.Create(Guid.NewGuid(), Cache.LangProject.PartsOfSpeechOA)
            : factory.Create(Guid.NewGuid(), parent);
        pos.Name.set_String(Cache.DefaultAnalWs, name);
        return pos;
    });

    private IFsClosedFeature CreateFeature(IPartOfSpeech pos) => Edit(() =>
    {
        var feature = Create<IFsClosedFeature>(Cache.LangProject.MsFeatureSystemOA.FeaturesOC.Add);
        Create<IFsSymFeatVal>(feature.ValuesOC.Add);
        pos.InflectableFeatsRC.Add(feature);
        return feature;
    });

    private IFsFeatStruc AddFeature(Action<IFsFeatStruc> set, IFsClosedFeature feature)
    {
        var features = Create(set);
        var value = Create<IFsClosedValue>(features.FeatureSpecsOC.Add);
        value.FeatureRA = feature;
        value.ValueRA = feature.ValuesOC.Single();
        // FLEx sets a type, and liblcm doesn't count a typed structure without features as empty
        features.TypeRA = Create<IFsFeatStrucType>(Cache.LangProject.MsFeatureSystemOA.TypesOC.Add);
        return features;
    }

    private ICmPossibility CreateExceptionFeature() => Edit(() =>
    {
        Cache.LangProject.MorphologicalDataOA.ProdRestrictOA ??= Cache.ServiceLocator.GetInstance<ICmPossibilityListFactory>().Create();
        return Create<ICmPossibility>(Cache.LangProject.MorphologicalDataOA.ProdRestrictOA.PossibilitiesOS.Add);
    });

    private IMoStratum CreateStratum() =>
        Edit(() => Create<IMoStratum>(Cache.LangProject.MorphologicalDataOA.StrataOS.Add));

    private IMoInflClass CreateInflectionClass(IPartOfSpeech pos) =>
        Edit(() => Create<IMoInflClass>(pos.InflectionClassesOC.Add));

    private IMoInflAffixSlot CreateSlot(IPartOfSpeech pos) =>
        Edit(() => Create<IMoInflAffixSlot>(pos.AffixSlotsOC.Add));

    private async Task<ILexEntry> CreateEntry(MorphTypeKind morphType, int senses)
    {
        var entry = await _api.CreateEntry(new Entry
        {
            LexemeForm = { { "en", "test" } },
            MorphType = morphType,
            Senses = [.. Enumerable.Range(0, senses).Select(i => new Sense { Gloss = { { "en", $"gloss {i}" } } })]
        });
        return _api.EntriesRepository.GetObject(entry.Id);
    }

    /// <summary>Gives the senses one shared MSA</summary>
    private T SetMsa<T>(ILexEntry entry, Action<T> init, params int[] senseIndexes) where T : IMoMorphSynAnalysis => Edit(() =>
    {
        var msa = Create<T>(m => entry.MorphoSyntaxAnalysesOC.Add(m));
        init(msa);
        foreach (var i in senseIndexes) entry.SensesOS[i].MorphoSyntaxAnalysisRA = msa;
        return msa;
    });

    private Task SetPartOfSpeech(ILexEntry entry, int senseIndex, IPartOfSpeech? pos) =>
        _api.SetSensePartOfSpeech(entry.SensesOS[senseIndex].Guid, pos?.Guid);

    private static T Msa<T>(ILexEntry entry, int senseIndex) where T : IMoMorphSynAnalysis =>
        entry.SensesOS[senseIndex].MorphoSyntaxAnalysisRA.Should().BeAssignableTo<T>().Subject;

    private IWfiMorphBundle CreateMorphBundle(IMoMorphSynAnalysis msa, ILexSense? sense) => Edit(() =>
    {
        var wordform = Cache.ServiceLocator.GetInstance<IWfiWordformFactory>().Create();
        var analysis = Create<IWfiAnalysis>(wordform.AnalysesOC.Add);
        var bundle = Create<IWfiMorphBundle>(analysis.MorphBundlesOS.Add);
        bundle.SenseRA = sense;
        bundle.MsaRA = msa;
        return bundle;
    });

    private IMoMorphAdhocProhib CreateAdhocRule(IMoMorphSynAnalysis first, params IMoMorphSynAnalysis[] rest) => Edit(() =>
    {
        var rule = Create<IMoMorphAdhocProhib>(Cache.LangProject.MorphologicalDataOA.AdhocCoProhibitionsOC.Add);
        rule.FirstMorphemeRA = first;
        foreach (var msa in rest) rule.RestOfMorphsRS.Add(msa);
        return rule;
    });

    [Theory]
    [InlineData(true, true)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(false, false)]
    public async Task StemKeepsWhatDoesNotDependOnThePartOfSpeech(bool shared, bool clear)
    {
        var noun = CreatePartOfSpeech("noun");
        var verb = CreatePartOfSpeech("verb");
        var exception = CreateExceptionFeature();
        var stratum = CreateStratum();
        var slot = CreateSlot(verb);
        var entry = await CreateEntry(MorphTypeKind.Enclitic, 2);
        SetMsa<IMoStemMsa>(entry, msa =>
        {
            msa.PartOfSpeechRA = noun;
            msa.ProdRestrictRC.Add(exception);
            msa.FromPartsOfSpeechRC.Add(verb);
            msa.SlotsRC.Add(slot);
            msa.StratumRA = stratum;
            msa.GlossString = "gloss string";
        }, shared ? [0, 1] : [0]);

        await SetPartOfSpeech(entry, 0, clear ? null : verb);

        var msa = Msa<IMoStemMsa>(entry, 0);
        msa.PartOfSpeechRA.Should().Be(clear ? null : verb);
        msa.ProdRestrictRC.Should().Equal(exception);
        msa.FromPartsOfSpeechRC.Should().Equal(verb);
        msa.SlotsRC.Should().Equal(slot);
        msa.StratumRA.Should().Be(stratum);
        msa.GlossString.Should().Be("gloss string");
    }

    [Theory]
    [InlineData(true, true)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(false, false)]
    public async Task InflectionalAffixKeepsWhatDoesNotDependOnThePartOfSpeech(bool shared, bool clear)
    {
        var noun = CreatePartOfSpeech("noun");
        var verb = CreatePartOfSpeech("verb");
        var exception = CreateExceptionFeature();
        var entry = await CreateEntry(MorphTypeKind.Suffix, 2);
        SetMsa<IMoInflAffMsa>(entry, msa =>
        {
            msa.PartOfSpeechRA = noun;
            msa.FromProdRestrictRC.Add(exception);
            msa.AffixCategoryRA = exception;
        }, shared ? [0, 1] : [0]);

        await SetPartOfSpeech(entry, 0, clear ? null : verb);

        var msa = Msa<IMoInflAffMsa>(entry, 0);
        msa.PartOfSpeechRA.Should().Be(clear ? null : verb);
        msa.FromProdRestrictRC.Should().Equal(exception);
        msa.AffixCategoryRA.Should().Be(exception);
    }

    [Theory]
    [InlineData(true, true)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(false, false)]
    public async Task DerivationalAffixKeepsWhatDoesNotDependOnThePartOfSpeech(bool shared, bool clear)
    {
        var noun = CreatePartOfSpeech("noun");
        var verb = CreatePartOfSpeech("verb");
        var adjective = CreatePartOfSpeech("adjective");
        var from = CreateExceptionFeature();
        var to = CreateExceptionFeature();
        var stratum = CreateStratum();
        var verbClass = CreateInflectionClass(verb);
        var verbFeature = CreateFeature(verb);
        var entry = await CreateEntry(MorphTypeKind.Suffix, 2);
        SetMsa<IMoDerivAffMsa>(entry, msa =>
        {
            msa.FromPartOfSpeechRA = noun;
            msa.ToPartOfSpeechRA = verb;
            msa.FromProdRestrictRC.Add(from);
            msa.ToProdRestrictRC.Add(to);
            msa.ToInflectionClassRA = verbClass;
            AddFeature(f => msa.ToMsFeaturesOA = f, verbFeature);
            msa.AffixCategoryRA = from;
            msa.StratumRA = stratum;
        }, shared ? [0, 1] : [0]);

        await SetPartOfSpeech(entry, 0, clear ? null : adjective);

        var msa = Msa<IMoDerivAffMsa>(entry, 0);
        msa.FromPartOfSpeechRA.Should().Be(clear ? null : adjective);
        msa.ToPartOfSpeechRA.Should().Be(verb);
        msa.FromProdRestrictRC.Should().Equal(from);
        msa.ToProdRestrictRC.Should().Equal(to);
        msa.ToInflectionClassRA.Should().Be(verbClass);
        msa.ToMsFeaturesOA.GetValue(verbFeature).ValueRA.Should().Be(verbFeature.ValuesOC.Single());
        msa.AffixCategoryRA.Should().Be(from);
        msa.StratumRA.Should().Be(stratum);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task InheritedInflectionInfoSurvivesNextToAPlainSibling(bool shared)
    {
        var noun = CreatePartOfSpeech("noun");
        var commonNoun = CreatePartOfSpeech("common noun", noun);
        var feature = CreateFeature(noun);
        var inflectionClass = CreateInflectionClass(noun);
        var entry = await CreateEntry(MorphTypeKind.Stem, 3);
        SetMsa<IMoStemMsa>(entry, msa =>
        {
            msa.PartOfSpeechRA = noun;
            msa.InflectionClassRA = inflectionClass;
            AddFeature(f => msa.MsFeaturesOA = f, feature);
        }, shared ? [0, 2] : [0]);
        var plain = SetMsa<IMoStemMsa>(entry, msa => msa.PartOfSpeechRA = commonNoun, 1);

        await SetPartOfSpeech(entry, 0, commonNoun);

        var msa = Msa<IMoStemMsa>(entry, 0);
        msa.PartOfSpeechRA.Should().Be(commonNoun);
        msa.InflectionClassRA.Should().Be(inflectionClass);
        msa.MsFeaturesOA.GetValue(feature).ValueRA.Should().Be(feature.ValuesOC.Single());
        Msa<IMoStemMsa>(entry, 1).Should().Be(plain);
        plain.InflectionClassRA.Should().BeNull();
        plain.MsFeaturesOA.Should().BeNull();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task OnlySlotsOfTheNewPartOfSpeechAreKept(bool shared)
    {
        var noun = CreatePartOfSpeech("noun");
        var commonNoun = CreatePartOfSpeech("common noun", noun);
        var properNoun = CreatePartOfSpeech("proper noun", noun);
        var inherited = CreateSlot(noun);
        var invalid = CreateSlot(properNoun);
        var entry = await CreateEntry(MorphTypeKind.Suffix, 2);
        var original = SetMsa<IMoInflAffMsa>(entry, msa =>
        {
            msa.PartOfSpeechRA = properNoun;
            msa.SlotsRC.Add(inherited);
            msa.SlotsRC.Add(invalid);
        }, shared ? [0, 1] : [0]);

        await SetPartOfSpeech(entry, 0, commonNoun);

        Msa<IMoInflAffMsa>(entry, 0).SlotsRC.Should().Equal(inherited);
        if (shared) original.SlotsRC.Should().BeEquivalentTo([inherited, invalid]);

        await SetPartOfSpeech(entry, 0, null);
        Msa<IMoInflAffMsa>(entry, 0).SlotsRC.Should().BeEmpty();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task InflectionInfoOfTheOldPartOfSpeechIsDropped(bool clearFirst)
    {
        var noun = CreatePartOfSpeech("noun");
        var verb = CreatePartOfSpeech("verb");
        var nounFeature = CreateFeature(noun);
        var nounClass = CreateInflectionClass(noun);
        var entry = await CreateEntry(MorphTypeKind.Stem, 1);
        SetMsa<IMoStemMsa>(entry, msa =>
        {
            msa.PartOfSpeechRA = noun;
            msa.InflectionClassRA = nounClass;
            AddFeature(f => msa.MsFeaturesOA = f, nounFeature);
        }, 0);

        if (clearFirst) await SetPartOfSpeech(entry, 0, null);
        await SetPartOfSpeech(entry, 0, verb);

        var msa = Msa<IMoStemMsa>(entry, 0);
        msa.InflectionClassRA.Should().BeNull();
        msa.MsFeaturesOA.Should().BeNull();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task OtherSensesKeepTheirSharedMsa(bool clear)
    {
        var noun = CreatePartOfSpeech("noun");
        var verb = CreatePartOfSpeech("verb");
        var feature = CreateFeature(noun);
        var inflectionClass = CreateInflectionClass(noun);
        var exception = CreateExceptionFeature();
        var entry = await CreateEntry(MorphTypeKind.Stem, 2);
        var original = SetMsa<IMoStemMsa>(entry, msa =>
        {
            msa.PartOfSpeechRA = noun;
            msa.InflectionClassRA = inflectionClass;
            msa.ProdRestrictRC.Add(exception);
            AddFeature(f => msa.MsFeaturesOA = f, feature);
        }, 0, 1);

        await SetPartOfSpeech(entry, 0, clear ? null : verb);

        Msa<IMoStemMsa>(entry, 0).Should().NotBe(original);
        Msa<IMoStemMsa>(entry, 1).Should().Be(original);
        original.PartOfSpeechRA.Should().Be(noun);
        original.InflectionClassRA.Should().Be(inflectionClass);
        original.ProdRestrictRC.Should().Equal(exception);
        original.MsFeaturesOA.GetValue(feature).ValueRA.Should().Be(feature.ValuesOC.Single());
    }

    [Fact]
    public async Task DerivationalStepIsSplitFromOtherSensesToo()
    {
        var noun = CreatePartOfSpeech("noun");
        var verb = CreatePartOfSpeech("verb");
        var exception = CreateExceptionFeature();
        var entry = await CreateEntry(MorphTypeKind.Suffix, 2);
        var original = SetMsa<IMoDerivStepMsa>(entry, msa =>
        {
            msa.PartOfSpeechRA = noun;
            msa.ProdRestrictRC.Add(exception);
        }, 0, 1);

        await SetPartOfSpeech(entry, 0, verb);

        var msa = Msa<IMoDerivStepMsa>(entry, 0);
        msa.PartOfSpeechRA.Should().Be(verb);
        msa.ProdRestrictRC.Should().Equal(exception);
        Msa<IMoDerivStepMsa>(entry, 1).Should().Be(original);
        original.PartOfSpeechRA.Should().Be(noun);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task EqualMsasAreSharedAndUnusedOnesRemoved(bool shared)
    {
        var noun = CreatePartOfSpeech("noun");
        var verb = CreatePartOfSpeech("verb");
        var exception = CreateExceptionFeature();
        var entry = await CreateEntry(MorphTypeKind.Stem, 3);
        var nounMsa = SetMsa<IMoStemMsa>(entry, msa =>
        {
            msa.PartOfSpeechRA = noun;
            msa.ProdRestrictRC.Add(exception);
        }, shared ? [0, 2] : [0]);
        var verbMsa = SetMsa<IMoStemMsa>(entry, msa =>
        {
            msa.PartOfSpeechRA = verb;
            msa.ProdRestrictRC.Add(exception);
        }, shared ? [1] : [1, 2]);

        await SetPartOfSpeech(entry, 0, verb);

        Msa<IMoStemMsa>(entry, 0).Should().Be(verbMsa);
        entry.MorphoSyntaxAnalysesOC.Should().BeEquivalentTo(shared ? [nounMsa, verbMsa] : new[] { verbMsa });
        verbMsa.ProdRestrictRC.Should().Equal(exception);
    }

    [Fact]
    public async Task AnMsaThatDiffersOnlyInItsStratumIsNotReused()
    {
        var noun = CreatePartOfSpeech("noun");
        var verb = CreatePartOfSpeech("verb");
        var stratum = CreateStratum();
        var entry = await CreateEntry(MorphTypeKind.Stem, 2);
        SetMsa<IMoStemMsa>(entry, msa =>
        {
            msa.PartOfSpeechRA = noun;
            msa.StratumRA = stratum;
        }, 0);
        SetMsa<IMoStemMsa>(entry, msa => msa.PartOfSpeechRA = verb, 1);

        await SetPartOfSpeech(entry, 0, verb);

        Msa<IMoStemMsa>(entry, 0).StratumRA.Should().Be(stratum);
        Msa<IMoStemMsa>(entry, 1).StratumRA.Should().BeNull();
    }

    [Fact]
    public async Task TextAnalysesAndAdhocRulesFollowTheOnlySenseOfAnMsa()
    {
        var noun = CreatePartOfSpeech("noun");
        var verb = CreatePartOfSpeech("verb");
        var entry = await CreateEntry(MorphTypeKind.Stem, 2);
        var nounMsa = SetMsa<IMoStemMsa>(entry, msa => msa.PartOfSpeechRA = noun, 0);
        var otherMsa = SetMsa<IMoStemMsa>(entry, _ => { }, 1);
        var bundle = CreateMorphBundle(nounMsa, entry.SensesOS[0]);
        var bundleWithoutSense = CreateMorphBundle(nounMsa, null);
        var firstInRule = CreateAdhocRule(nounMsa, otherMsa);
        var restOfRule = CreateAdhocRule(otherMsa, nounMsa);

        await SetPartOfSpeech(entry, 0, verb);

        var msa = Msa<IMoStemMsa>(entry, 0);
        msa.PartOfSpeechRA.Should().Be(verb);
        bundle.MsaRA.Should().Be(msa);
        bundle.SenseRA.Should().Be(entry.SensesOS[0]);
        bundleWithoutSense.MsaRA.Should().Be(msa);
        firstInRule.FirstMorphemeRA.Should().Be(msa);
        restOfRule.RestOfMorphsRS.Should().Equal(msa);
        entry.MorphoSyntaxAnalysesOC.Should().BeEquivalentTo([msa, otherMsa]);
    }

    /// <summary>A rule names specific MSAs: merging would make it apply to more senses, or to one MSA twice</summary>
    [Theory]
    [InlineData(true, true)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public async Task EqualMsasInAnAdhocRuleAreNotMerged(bool changedMsaInRule, bool equalMsaInRule)
    {
        var noun = CreatePartOfSpeech("noun");
        var verb = CreatePartOfSpeech("verb");
        var entry = await CreateEntry(MorphTypeKind.Stem, 3);
        var nounMsa = SetMsa<IMoStemMsa>(entry, msa => msa.PartOfSpeechRA = noun, 0);
        var verbMsa = SetMsa<IMoStemMsa>(entry, msa => msa.PartOfSpeechRA = verb, 1);
        var otherMsa = SetMsa<IMoStemMsa>(entry, _ => { }, 2);
        var first = changedMsaInRule ? nounMsa : otherMsa;
        var second = equalMsaInRule ? verbMsa : otherMsa;
        var rule = CreateAdhocRule(first, second);

        await SetPartOfSpeech(entry, 0, verb);

        Msa<IMoStemMsa>(entry, 0).Should().Be(nounMsa);
        Msa<IMoStemMsa>(entry, 1).Should().Be(verbMsa);
        nounMsa.PartOfSpeechRA.Should().Be(verb);
        rule.FirstMorphemeRA.Should().Be(first);
        rule.RestOfMorphsRS.Should().Equal(second);
    }

    [Fact]
    public async Task TextAnalysisWithoutSenseKeepsItsLinkWhenMsasAreMerged()
    {
        var noun = CreatePartOfSpeech("noun");
        var verb = CreatePartOfSpeech("verb");
        var entry = await CreateEntry(MorphTypeKind.Stem, 2);
        var nounMsa = SetMsa<IMoStemMsa>(entry, msa => msa.PartOfSpeechRA = noun);
        var verbMsa = SetMsa<IMoStemMsa>(entry, msa => msa.PartOfSpeechRA = verb, 1);
        // liblcm deletes the MSA when the sense lets go of it, so some links are added before the sense and some after
        var before = CreateMorphBundle(nounMsa, null);
        Edit(() => entry.SensesOS[0].MorphoSyntaxAnalysisRA = nounMsa);
        var after = CreateMorphBundle(nounMsa, null);

        await SetPartOfSpeech(entry, 0, verb);

        before.MsaRA.Should().Be(verbMsa);
        after.MsaRA.Should().Be(verbMsa);
        entry.MorphoSyntaxAnalysesOC.Should().Equal(verbMsa);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task OnlyTheSensesOwnTextAnalysesLeaveASharedMsa(bool equalMsaExists)
    {
        var noun = CreatePartOfSpeech("noun");
        var verb = CreatePartOfSpeech("verb");
        var entry = await CreateEntry(MorphTypeKind.Stem, 3);
        var nounMsa = SetMsa<IMoStemMsa>(entry, msa => msa.PartOfSpeechRA = noun, 0, 1);
        if (equalMsaExists) SetMsa<IMoStemMsa>(entry, msa => msa.PartOfSpeechRA = verb, 2);
        var bundle = CreateMorphBundle(nounMsa, entry.SensesOS[0]);
        var otherSensesBundle = CreateMorphBundle(nounMsa, entry.SensesOS[1]);
        var bundleWithoutSense = CreateMorphBundle(nounMsa, null);
        var rule = CreateAdhocRule(nounMsa, nounMsa);

        await SetPartOfSpeech(entry, 0, verb);

        bundle.MsaRA.Should().Be(Msa<IMoStemMsa>(entry, 0));
        otherSensesBundle.MsaRA.Should().Be(nounMsa);
        bundleWithoutSense.MsaRA.Should().Be(nounMsa);
        rule.FirstMorphemeRA.Should().Be(nounMsa);
        rule.RestOfMorphsRS.Should().Equal(nounMsa);
    }

    [Fact]
    public async Task SubsenseSharingTheMsaIsLeftAlone()
    {
        var noun = CreatePartOfSpeech("noun");
        var verb = CreatePartOfSpeech("verb");
        var entry = await CreateEntry(MorphTypeKind.Stem, 1);
        var nounMsa = SetMsa<IMoStemMsa>(entry, msa => msa.PartOfSpeechRA = noun, 0);
        var subsense = Edit(() =>
        {
            var created = Create<ILexSense>(entry.SensesOS[0].SensesOS.Add);
            created.MorphoSyntaxAnalysisRA = nounMsa;
            return created;
        });

        await SetPartOfSpeech(entry, 0, verb);

        Msa<IMoStemMsa>(entry, 0).PartOfSpeechRA.Should().Be(verb);
        subsense.MorphoSyntaxAnalysisRA.Should().Be(nounMsa);
        nounMsa.PartOfSpeechRA.Should().Be(noun);
    }

    /// <summary>
    /// liblcm only gave a moved sense an MSA of its new entry if it was, and still is, a top level sense.
    /// Our MoveSense handles the rest too, but projects can still have such senses.
    /// </summary>
    private ILexSense MoveSubsenseSharingTheMsa(ILexEntry oldEntry, ILexEntry newEntry)
    {
        var msa = oldEntry.SensesOS[0].MorphoSyntaxAnalysisRA;
        var subsense = Edit(() => Create<ILexSense>(oldEntry.SensesOS[0].SensesOS.Add));
        Edit(() => newEntry.SensesOS.Add(subsense));
        subsense.Entry.Should().Be(newEntry);
        // after the move, because later versions of liblcm always give it one
        Edit(() => subsense.MorphoSyntaxAnalysisRA = msa);
        msa.Owner.Should().Be(oldEntry);
        return subsense;
    }

    [Theory]
    [InlineData(true, true)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(false, false)]
    public async Task SensesOfDifferentEntriesSharingAnMsaDoNotAffectEachOther(bool changeMovedSense, bool clear)
    {
        var noun = CreatePartOfSpeech("noun");
        var verb = CreatePartOfSpeech("verb");
        var oldEntry = await CreateEntry(MorphTypeKind.Stem, 1);
        var newEntry = await CreateEntry(MorphTypeKind.Stem, 1);
        var nounMsa = SetMsa<IMoStemMsa>(oldEntry, msa => msa.PartOfSpeechRA = noun, 0);
        var subsense = MoveSubsenseSharingTheMsa(oldEntry, newEntry);
        var (changed, other) = changeMovedSense ? (subsense, oldEntry.SensesOS[0]) : (oldEntry.SensesOS[0], subsense);

        // these belong to the old entry, wherever its other senses go
        var bundleWithoutSense = CreateMorphBundle(nounMsa, null);
        var movedSenseBundle = CreateMorphBundle(nounMsa, subsense);
        var rule = CreateAdhocRule(nounMsa);

        await _api.SetSensePartOfSpeech(changed.Guid, clear ? null : verb.Guid);

        changed.MorphoSyntaxAnalysisRA.GetPartOfSpeech().Should().Be(clear ? null : verb);
        other.MorphoSyntaxAnalysisRA.GetPartOfSpeech().Should().Be(noun);
        oldEntry.SensesOS[0].MorphoSyntaxAnalysisRA.Should().Be(nounMsa);
        subsense.MorphoSyntaxAnalysisRA.Owner.Should().Be(newEntry);
        oldEntry.MorphoSyntaxAnalysesOC.Should().Equal(nounMsa);
        bundleWithoutSense.MsaRA.Should().Be(nounMsa);
        rule.FirstMorphemeRA.Should().Be(nounMsa);
        movedSenseBundle.MsaRA.Should().Be(subsense.MorphoSyntaxAnalysisRA);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task OnlySenseOfAnotherEntrysMsaGetsItsOwn(bool usedByRule)
    {
        var noun = CreatePartOfSpeech("noun");
        var verb = CreatePartOfSpeech("verb");
        var stratum = CreateStratum();
        var oldEntry = await CreateEntry(MorphTypeKind.Stem, 1);
        var newEntry = await CreateEntry(MorphTypeKind.Stem, 1);
        var nounMsa = SetMsa<IMoStemMsa>(oldEntry, msa =>
        {
            msa.PartOfSpeechRA = noun;
            msa.StratumRA = stratum;
        });
        Edit(() =>
        {
            oldEntry.SensesOS[0].MorphoSyntaxAnalysisRA = null;
            newEntry.SensesOS[0].MorphoSyntaxAnalysisRA = nounMsa;
        });
        var bundle = CreateMorphBundle(nounMsa, null);
        var rule = usedByRule ? CreateAdhocRule(nounMsa) : null;

        await SetPartOfSpeech(newEntry, 0, verb);

        var msa = Msa<IMoStemMsa>(newEntry, 0);
        msa.Owner.Should().Be(newEntry);
        msa.PartOfSpeechRA.Should().Be(verb);
        msa.StratumRA.Should().Be(stratum);
        bundle.MsaRA.Should().Be(nounMsa);
        rule?.FirstMorphemeRA.Should().Be(nounMsa);
        // without a rule nothing in the old entry needs the MSA, so the sense takes it along
        if (usedByRule) nounMsa.PartOfSpeechRA.Should().Be(noun);
        oldEntry.MorphoSyntaxAnalysesOC.Should().BeEquivalentTo(usedByRule ? [nounMsa] : Array.Empty<IMoMorphSynAnalysis>());
    }

    /// <summary>liblcm deletes grammatical info that only texts and a stem name use as soon as one text gets another, and clears it in all others</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task MovingASense_LeavesOtherTextsTheirGrammaticalInfo(bool usedByStemName)
    {
        var noun = CreatePartOfSpeech("noun");
        var verb = CreatePartOfSpeech("verb");
        var oldEntry = await CreateEntry(MorphTypeKind.Suffix, 2);
        var newEntry = await CreateEntry(MorphTypeKind.Suffix, 1);
        SetMsa<IMoInflAffMsa>(oldEntry, msa => msa.PartOfSpeechRA = verb);
        var nounMsa = Edit(() => Create<IMoInflAffMsa>(oldEntry.MorphoSyntaxAnalysesOC.Add));
        Edit(() => nounMsa.PartOfSpeechRA = noun);
        var moved = oldEntry.SensesOS[0];
        var textOfMoved = CreateMorphBundle(nounMsa, moved);
        var textOfOther = CreateMorphBundle(nounMsa, oldEntry.SensesOS[1]);
        if (usedByStemName) Edit(() => Create<IMoStemName>(noun.StemNamesOC.Add).DefaultAffixRA = nounMsa);

        await _api.MoveSense(newEntry.Guid, moved.Guid, new BetweenPosition(null, null), MoveKind.Reparent);

        textOfMoved.MsaRA.Owner.Should().Be(newEntry);
        textOfOther.MsaRA.Should().BeAssignableTo<IMoInflAffMsa>().Which.PartOfSpeechRA.Should().Be(noun);
    }

    /// <summary>liblcm deletes an MSA that only a stem name uses. Through the wrong entry, so that its own entry still listed it in the file</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AStemNameDoesNotStopASenseFromTakingAnotherEntrysMsaAlong(bool change)
    {
        var noun = CreatePartOfSpeech("noun");
        var verb = CreatePartOfSpeech("verb");
        var oldEntry = await CreateEntry(MorphTypeKind.Suffix, 1);
        var newEntry = await CreateEntry(MorphTypeKind.Suffix, 2);
        var nounMsa = SetMsa<IMoInflAffMsa>(oldEntry, msa => msa.PartOfSpeechRA = noun);
        var stemName = Edit(() => Create<IMoStemName>(noun.StemNamesOC.Add));
        Edit(() =>
        {
            stemName.DefaultAffixRA = nounMsa;
            oldEntry.SensesOS[0].MorphoSyntaxAnalysisRA = null;
            newEntry.SensesOS[0].MorphoSyntaxAnalysisRA = nounMsa;
        });

        if (change) await SetPartOfSpeech(newEntry, 0, verb);
        else await _api.DeleteSense(newEntry.Guid, newEntry.SensesOS[1].Guid);

        Msa<IMoInflAffMsa>(newEntry, 0).Should().Be(nounMsa);
        nounMsa.Owner.Should().Be(newEntry);
        nounMsa.PartOfSpeechRA.Should().Be(change ? verb : noun);
        stemName.DefaultAffixRA.Should().Be(nounMsa);
        oldEntry.MorphoSyntaxAnalysesOC.Should().BeEmpty();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task SensesSharingAnotherEntrysMsaGoOnSharingOne(bool usedByRule)
    {
        var noun = CreatePartOfSpeech("noun");
        var stratum = CreateStratum();
        var oldEntry = await CreateEntry(MorphTypeKind.Stem, 0);
        var newEntry = await CreateEntry(MorphTypeKind.Stem, 3);
        var nounMsa = SetMsa<IMoStemMsa>(oldEntry, msa =>
        {
            msa.PartOfSpeechRA = noun;
            msa.StratumRA = stratum;
        });
        Edit(() =>
        {
            foreach (var sense in newEntry.SensesOS) sense.MorphoSyntaxAnalysisRA = nounMsa;
        });
        var bundle = CreateMorphBundle(nounMsa, null);
        if (usedByRule) CreateAdhocRule(nounMsa);

        await SetPartOfSpeech(newEntry, 0, CreatePartOfSpeech("verb"));

        var shared = Msa<IMoStemMsa>(newEntry, 1);
        Msa<IMoStemMsa>(newEntry, 2).Should().Be(shared);
        shared.PartOfSpeechRA.Should().Be(noun);
        shared.StratumRA.Should().Be(stratum);
        newEntry.MorphoSyntaxAnalysesOC.Should().BeEquivalentTo([shared, Msa<IMoStemMsa>(newEntry, 0)]);
        bundle.MsaRA.Should().Be(nounMsa);
        oldEntry.MorphoSyntaxAnalysesOC.Should().BeEquivalentTo(usedByRule ? [nounMsa] : Array.Empty<IMoMorphSynAnalysis>());
    }

    [Theory]
    [InlineData("import residue")]
    [InlineData("component order")]
    [InlineData("gloss string")]
    [InlineData("exception feature")]
    [InlineData("inflection feature")]
    public async Task MsasWithADifferenceAreNotMerged(string difference)
    {
        var noun = CreatePartOfSpeech("noun");
        var verb = CreatePartOfSpeech("verb");
        var entry = await CreateEntry(MorphTypeKind.Stem, 2);
        var exceptions = new[] { CreateExceptionFeature(), CreateExceptionFeature() };
        var feature = CreateFeature(verb);
        var a = SetMsa<IMoStemMsa>(entry, _ => { });
        var b = SetMsa<IMoStemMsa>(entry, msa => msa.GlossString = "b");
        IMoStemMsa CreateMsa(IPartOfSpeech pos, bool first, int sense) => SetMsa<IMoStemMsa>(entry, msa =>
        {
            msa.PartOfSpeechRA = pos;
            if (difference == "import residue") msa.LiftResidue = $"residue {sense}";
            if (difference == "gloss string") msa.GlossString = $"gloss {sense}";
            if (difference == "exception feature") msa.ProdRestrictRC.Add(exceptions[sense]);
            if (difference == "inflection feature" && sense == 1) AddFeature(f => msa.MsFeaturesOA = f, feature);
            if (difference == "component order")
                foreach (var component in first ? [a, b] : new[] { b, a }) msa.ComponentsRS.Add(component);
        }, sense);
        var nounMsa = CreateMsa(noun, true, 0);
        var verbMsa = CreateMsa(verb, false, 1);

        await SetPartOfSpeech(entry, 0, verb);

        Msa<IMoStemMsa>(entry, 0).Should().Be(nounMsa);
        Msa<IMoStemMsa>(entry, 1).Should().Be(verbMsa);
        nounMsa.PartOfSpeechRA.Should().Be(verb);
    }

    [Fact]
    public async Task MsasOfDifferentTypesAreNotMerged()
    {
        var noun = CreatePartOfSpeech("noun");
        var verb = CreatePartOfSpeech("verb");
        var entry = await CreateEntry(MorphTypeKind.Suffix, 2);
        var unclassified = SetMsa<IMoUnclassifiedAffixMsa>(entry, msa => msa.PartOfSpeechRA = noun, 0);
        var inflectional = SetMsa<IMoInflAffMsa>(entry, msa => msa.PartOfSpeechRA = verb, 1);

        await SetPartOfSpeech(entry, 0, verb);

        Msa<IMoUnclassifiedAffixMsa>(entry, 0).Should().Be(unclassified);
        Msa<IMoInflAffMsa>(entry, 1).Should().Be(inflectional);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AffixFeaturesAreCheckedOnceThereIsAPartOfSpeechAgain(bool derivational)
    {
        var noun = CreatePartOfSpeech("noun");
        var verb = CreatePartOfSpeech("verb");
        var nounFeature = CreateFeature(noun);
        var entry = await CreateEntry(MorphTypeKind.Suffix, 1);
        if (derivational)
        {
            SetMsa<IMoDerivAffMsa>(entry, msa =>
            {
                msa.FromPartOfSpeechRA = noun;
                AddFeature(f => msa.FromMsFeaturesOA = f, nounFeature);
            }, 0);
        }
        else
        {
            SetMsa<IMoInflAffMsa>(entry, msa =>
            {
                msa.PartOfSpeechRA = noun;
                AddFeature(f => msa.InflFeatsOA = f, nounFeature);
            }, 0);
        }
        IFsFeatStruc? Features() => derivational ? Msa<IMoDerivAffMsa>(entry, 0).FromMsFeaturesOA : Msa<IMoInflAffMsa>(entry, 0).InflFeatsOA;

        await SetPartOfSpeech(entry, 0, null);
        Features()!.FeatureSpecsOC.Should().ContainSingle("without a part of speech there is nothing to check them against");

        await SetPartOfSpeech(entry, 0, verb);
        Features().Should().BeNull();
    }

    [Theory]
    [InlineData(MorphTypeKind.Stem, false)]
    [InlineData(MorphTypeKind.Root, false)]
    [InlineData(MorphTypeKind.Enclitic, false)]
    [InlineData(MorphTypeKind.Unknown, false)]
    [InlineData(MorphTypeKind.Suffix, true)]
    [InlineData(MorphTypeKind.Circumfix, true)]
    public async Task NewSensesWithoutPartOfSpeechShareEmptyGrammaticalInfo(MorphTypeKind morphType, bool isAffix)
    {
        var entry = await CreateEntry(morphType, 2);
        await _api.CreateSense(entry.Guid, new Sense { Gloss = { { "en", "added" } } });

        var msa = entry.MorphoSyntaxAnalysesOC.Should().ContainSingle().Subject;
        msa.ClassID.Should().Be(isAffix ? MoUnclassifiedAffixMsaTags.kClassId : MoStemMsaTags.kClassId);
        msa.GetPartOfSpeech().Should().BeNull();
        entry.SensesOS.Should().HaveCount(3).And.OnlyContain(s => s.MorphoSyntaxAnalysisRA == msa);

        Cache.ActionHandlerAccessor.Undo();
        entry.SensesOS.Should().HaveCount(2);
        entry.MorphoSyntaxAnalysesOC.Should().ContainSingle().Which.Should().Be(msa);
    }

    [Fact]
    public async Task NewSenseWithoutPartOfSpeechLeavesOtherGrammaticalInfoAlone()
    {
        var noun = CreatePartOfSpeech("noun");
        var slot = CreateSlot(noun);
        var entry = await CreateEntry(MorphTypeKind.Suffix, 1);
        var msa = SetMsa<IMoInflAffMsa>(entry, m =>
        {
            m.PartOfSpeechRA = noun;
            m.SlotsRC.Add(slot);
        }, 0);

        var sense = await _api.CreateSense(entry.Guid, new Sense { Gloss = { { "en", "added" } } });
        sense.PartOfSpeechId.Should().BeNull();
        Msa<IMoInflAffMsa>(entry, 0).Should().Be(msa);
        msa.PartOfSpeechRA.Should().Be(noun);
        msa.SlotsRC.Should().Equal(slot);
        // like FLEx's "<Not Sure>", which also forgets the kind of affix
        Msa<IMoUnclassifiedAffixMsa>(entry, 1).PartOfSpeechRA.Should().BeNull();

        await _api.DeleteSense(entry.Guid, sense.Id);
        entry.MorphoSyntaxAnalysesOC.Should().Equal(msa);
    }

    [Fact]
    public async Task SettingThePartOfSpeechLeavesOtherSensesWithoutOne()
    {
        var noun = CreatePartOfSpeech("noun");
        var entry = await CreateEntry(MorphTypeKind.Stem, 2);

        await SetPartOfSpeech(entry, 0, noun);
        Msa<IMoStemMsa>(entry, 0).PartOfSpeechRA.Should().Be(noun);
        Msa<IMoStemMsa>(entry, 1).PartOfSpeechRA.Should().BeNull();

        await SetPartOfSpeech(entry, 1, noun);
        entry.MorphoSyntaxAnalysesOC.Should().ContainSingle("equal grammatical info is shared")
            .Which.Should().Be(Msa<IMoStemMsa>(entry, 1));
    }

    /// <summary>FLEx's calls also reuse such an MSA, but then the word loses it</summary>
    [Fact]
    public async Task NewSenseThatTakesOverTheMsaOfAWordWithoutSenseSharesItsPartOfSpeech()
    {
        var verb = CreatePartOfSpeech("verb");
        var (entry, inFLEx) = (await CreateEntry(MorphTypeKind.Stem, 0), await CreateEntry(MorphTypeKind.Stem, 0));
        var word = CreateMorphBundle(SetMsa<IMoStemMsa>(entry, _ => { }), null);
        var wordInFLEx = CreateMorphBundle(SetMsa<IMoStemMsa>(inFLEx, _ => { }), null);

        await _api.CreateSense(entry.Guid, new Sense());
        await SetPartOfSpeech(entry, 0, verb);
        Edit(() =>
        {
            var sense = Create<ILexSense>(inFLEx.SensesOS.Add);
            sense.SandboxMSA = new SandboxGenericMSA { MsaType = MsaType.kStem };
            sense.SandboxMSA = SandboxGenericMSA.Create(MsaType.kStem, verb);
        });

        entry.MorphoSyntaxAnalysesOC.Should().ContainSingle();
        word.MsaRA.Should().Be(entry.SensesOS[0].MorphoSyntaxAnalysisRA);
        word.MsaRA.GetPartOfSpeech().Should().Be(verb);
        wordInFLEx.MsaRA.Should().BeNull();
    }

    [Fact]
    public async Task OldSensesWithoutGrammaticalInfoStayAsTheyAre()
    {
        var entry = await CreateEntry(MorphTypeKind.Stem, 1);
        Edit(() => entry.SensesOS[0].MorphoSyntaxAnalysisRA = null);
        var old = (await _api.GetSense(entry.Guid, entry.SensesOS[0].Guid))!;

        var changed = old.Copy();
        changed.Gloss["en"] = "changed";
        await _api.UpdateSense(entry.Guid, old, changed);
        await _api.SetSensePartOfSpeech(old.Id, null);
        await _api.CreateSense(entry.Guid, new Sense { Gloss = { { "en", "added" } } });

        entry.SensesOS[0].MorphoSyntaxAnalysisRA.Should().BeNull("only new senses get grammatical info");
        entry.SensesOS[1].MorphoSyntaxAnalysisRA.Should().NotBeNull();
    }

    /// <summary>liblcm can't compare these, which only imports create</summary>
    [Fact]
    public async Task SenseWithoutPartOfSpeechCanBeAddedNextToADerivationStep()
    {
        var entry = await CreateEntry(MorphTypeKind.Stem, 1);
        var step = SetMsa<IMoDerivStepMsa>(entry, _ => { }, 0);

        await _api.CreateSense(entry.Guid, new Sense { Gloss = { { "en", "added" } } });

        entry.SensesOS.Should().HaveCount(2);
        entry.SensesOS[0].MorphoSyntaxAnalysisRA.Should().Be(step);
        Msa<IMoStemMsa>(entry, 1).PartOfSpeechRA.Should().BeNull();
    }

    [Theory]
    [InlineData(MorphTypeKind.Stem)]
    [InlineData(MorphTypeKind.Suffix)]
    public async Task SensesWithPartOfSpeechCanBeAddedNextToADerivationStep(MorphTypeKind morphType)
    {
        var verb = CreatePartOfSpeech("verb");
        var entry = await CreateEntry(morphType, 1);
        var step = SetMsa<IMoDerivStepMsa>(entry, _ => { }, 0);

        for (var i = 0; i < 2; i++)
            await _api.CreateSense(entry.Guid, new Sense { Gloss = { { "en", "added" } }, PartOfSpeechId = verb.Guid });

        entry.SensesOS[0].MorphoSyntaxAnalysisRA.Should().Be(step);
        var added = entry.SensesOS[1].MorphoSyntaxAnalysisRA;
        added.GetPartOfSpeech().Should().Be(verb);
        added.ClassID.Should().Be(morphType == MorphTypeKind.Stem ? MoStemMsaTags.kClassId : MoUnclassifiedAffixMsaTags.kClassId);
        entry.SensesOS[2].MorphoSyntaxAnalysisRA.Should().Be(added, "FLEx reuses an equal one");
        entry.MorphoSyntaxAnalysesOC.Should().HaveCount(2);
    }

    [Fact]
    public async Task OldSenseWithoutGrammaticalInfoCanGetAPartOfSpeechNextToADerivationStep()
    {
        var verb = CreatePartOfSpeech("verb");
        var entry = await CreateEntry(MorphTypeKind.Stem, 2);
        SetMsa<IMoDerivStepMsa>(entry, _ => { }, 0);
        Edit(() => entry.SensesOS[1].MorphoSyntaxAnalysisRA = null);

        await SetPartOfSpeech(entry, 1, verb);

        Msa<IMoStemMsa>(entry, 1).PartOfSpeechRA.Should().Be(verb);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task SenseCanMoveNextToADerivationStep(bool sharesItsMsa)
    {
        var verb = CreatePartOfSpeech("verb");
        var entry = await CreateEntry(MorphTypeKind.Stem, 0);
        SetMsa<IMoDerivStepMsa>(entry, _ => { });
        var source = await CreateEntry(MorphTypeKind.Stem, 2);
        await SetPartOfSpeech(source, 1, verb);
        if (sharesItsMsa) await SetPartOfSpeech(source, 0, verb);
        var (staying, moving) = (source.SensesOS[0], source.SensesOS[1]);
        var word = CreateMorphBundle(moving.MorphoSyntaxAnalysisRA, moving);
        var stayingWord = CreateMorphBundle(staying.MorphoSyntaxAnalysisRA, staying);

        await _api.MoveSense(entry.Guid, moving.Guid, new BetweenPosition(null, null), MoveKind.Reparent);

        word.MsaRA.Should().Be(moving.MorphoSyntaxAnalysisRA);
        stayingWord.MsaRA.Should().Be(staying.MorphoSyntaxAnalysisRA);
        staying.MorphoSyntaxAnalysisRA.GetPartOfSpeech().Should().Be(sharesItsMsa ? verb : null);
        source.MorphoSyntaxAnalysesOC.Should().ContainSingle();

        Msa<IMoStemMsa>(entry, 0).PartOfSpeechRA.Should().Be(verb);
        entry.SensesOS[0].MorphoSyntaxAnalysisRA.Owner.Should().Be(entry);
        entry.MorphoSyntaxAnalysesOC.Should().HaveCount(2);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task SenseWithADerivationStepCanMove(bool hasSibling)
    {
        var entry = await CreateEntry(MorphTypeKind.Stem, 1);
        var source = await CreateEntry(MorphTypeKind.Stem, 2);
        SetMsa<IMoDerivStepMsa>(source, _ => { }, hasSibling ? [0, 1] : [1]);
        var moving = source.SensesOS[1];
        var word = CreateMorphBundle(moving.MorphoSyntaxAnalysisRA, moving);

        await _api.MoveSense(entry.Guid, moving.Guid, new BetweenPosition(entry.SensesOS[0].Guid, null), MoveKind.Reparent);

        var step = Msa<IMoDerivStepMsa>(entry, 1);
        step.Owner.Should().Be(entry);
        word.MsaRA.Should().Be(step);
        entry.MorphoSyntaxAnalysesOC.Should().HaveCount(2);
        source.MorphoSyntaxAnalysesOC.Should().ContainSingle();
    }
}
