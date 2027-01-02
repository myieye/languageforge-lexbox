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

    /// <summary>LibLCM clears those: the form isn't in the entry that the sense leaves</summary>
    [Theory]
    [InlineData(Target.WithoutSenses)]
    [InlineData(Target.AfterItsSense)]
    [InlineData(Target.AmongItsSubsenses)]
    public async Task AWordAnalysedWithAVariant_KeepsItsAnalysis(Target where)
    {
        var (sense, targetId, position) = await MovableSense("go", "walk", where);
        var partOfSpeech = await Api.CreatePartOfSpeech(new PartOfSpeech { Id = Guid.NewGuid(), Name = { { "en", "verb" } } });
        await Api.SetSensePartOfSpeech(sense.Guid, partOfSpeech.Id);
        var variant = await Api.CreateEntry(new Entry { LexemeForm = { { "en", "went" } } });
        var variantForm = Cache.ServiceLocator.GetInstance<ILexEntryRepository>().GetObject(variant.Id).LexemeFormOA;
        var words = new[] { AnalyseWordAs(sense, variantForm), AnalyseWordAs(sense, variantForm) };

        await Api.MoveSense(targetId, sense.Guid, position, MoveKind.Reparent);

        foreach (var word in words)
        {
            word.MorphRA.Should().BeSameAs(variantForm);
            word.SenseRA.Should().BeSameAs(sense);
            word.MsaRA.Should().BeSameAs(sense.MorphoSyntaxAnalysisRA);
            word.MsaRA.Owner.Guid.Should().Be(targetId);
        }
    }

    /// <summary>The sense has no grammatical info, but the word does. LibLCM would delete that during the move if nothing else uses it.</summary>
    [Theory]
    [InlineData(Target.WithoutSenses, false)]
    [InlineData(Target.WithoutSenses, true)]
    [InlineData(Target.AmongItsSubsenses, false)]
    [InlineData(Target.AmongItsSubsenses, true)]
    public async Task AWordAnalysedWithAVariant_AndGrammaticalInfoThatItsSenseLacks(Target where, bool anotherSenseUsesIt)
    {
        var (sense, targetId, position) = await MovableSense("go", "walk", where);
        var partOfSpeech = await Api.CreatePartOfSpeech(new PartOfSpeech { Id = Guid.NewGuid(), Name = { { "en", "verb" } } });
        var other = await Api.CreateSense(sense.Entry.Guid, new Sense { Gloss = { { "en", "other" } }, PartOfSpeechId = partOfSpeech.Id });
        var msa = Senses.GetObject(other.Id).MorphoSyntaxAnalysisRA;
        var oldEntry = sense.Entry;
        var variant = await Api.CreateEntry(new Entry { LexemeForm = { { "en", "went" } } });
        var variantForm = Cache.ServiceLocator.GetInstance<ILexEntryRepository>().GetObject(variant.Id).LexemeFormOA;
        var word = AnalyseWordAs(sense, variantForm);
        Edit(() =>
        {
            if (!anotherSenseUsesIt)
            {
                msa = Cache.ServiceLocator.GetInstance<IMoStemMsaFactory>().Create();
                oldEntry.MorphoSyntaxAnalysesOC.Add(msa);
            }
            sense.MorphoSyntaxAnalysisRA = null;
            word.MsaRA = msa;
        });

        await Api.MoveSense(targetId, sense.Guid, position, MoveKind.Reparent);

        word.MorphRA.Should().BeSameAs(variantForm);
        word.SenseRA.Should().BeSameAs(sense);
        msa.IsValidObject.Should().BeTrue();
        word.MsaRA.Should().BeSameAs(msa);
        oldEntry.MorphoSyntaxAnalysesOC.Should().OnlyContain(m => m.IsValidObject);
    }

    /// <summary>Earlier versions left the form behind when they moved a sense</summary>
    [Fact]
    public async Task ASenseThatReturnsToTheEntryOfItsWordsForm_KeepsIt()
    {
        var (sense, targetId, _) = await MovableSense("old", "new", Target.AfterItsSense);
        var (oldEntry, form) = (sense.Entry, sense.Entry.LexemeFormOA);
        var wordInText = AnalyseWordAs(sense);
        Edit(() => Cache.ServiceLocator.GetInstance<ILexEntryRepository>().GetObject(targetId).SensesOS[0].SensesOS.Insert(0, sense));
        // after the move, because later versions of liblcm give the word a form of the new entry
        Edit(() => wordInText.MorphRA = form);

        await Api.MoveSense(oldEntry.Guid, sense.Guid, new BetweenPosition(null, null), MoveKind.Reparent);

        wordInText.MorphRA.Should().BeSameAs(form);
        wordInText.SenseRA.Should().BeSameAs(sense);
        oldEntry.AlternateFormsOS.Should().BeEmpty();
    }

    /// <summary>
    /// Earlier versions left the grammatical info behind too. LibLCM deletes that through the entry of the sense that used it last,
    /// which leaves a deleted object in the entry that owns it.
    /// </summary>
    [Theory]
    [InlineData(Target.WithoutSenses)]
    [InlineData(Target.AfterItsSense)]
    [InlineData(Target.AmongItsSubsenses)]
    public async Task SensesWhoseGrammaticalInfoIsInAnotherEntry_TakeItAlong(Target where)
    {
        var (sense, targetId, position) = await MovableSense("old", "new", where);
        var partOfSpeech = await Api.CreatePartOfSpeech(new PartOfSpeech { Id = Guid.NewGuid(), Name = { { "en", "verb" } } });
        AddSubsense(sense.Guid);
        var subsense = sense.SensesOS[0];
        var firstEntry = Cache.ServiceLocator.GetInstance<ILexEntryRepository>().GetObject((await Api.CreateEntry(new Entry { LexemeForm = { { "en", "first" } } })).Id);
        Edit(() =>
        {
            var msa = Cache.ServiceLocator.GetInstance<IMoStemMsaFactory>().Create();
            firstEntry.MorphoSyntaxAnalysesOC.Add(msa);
            msa.PartOfSpeechRA = Cache.ServiceLocator.GetInstance<IPartOfSpeechRepository>().GetObject(partOfSpeech.Id);
            sense.MorphoSyntaxAnalysisRA = msa;
            subsense.MorphoSyntaxAnalysisRA = msa;
        });
        sense.MorphoSyntaxAnalysisRA.Owner.Should().BeSameAs(firstEntry);
        var words = new[] { AnalyseWordAs(sense), AnalyseWordAs(subsense) };

        foreach (var moved in new[] { sense, subsense })
        {
            await Api.MoveSense(targetId, moved.Guid, position, MoveKind.Reparent);

            moved.Entry.Guid.Should().Be(targetId);
            foreach (var user in new[] { sense, subsense }) user.MorphoSyntaxAnalysisRA.GetPartOfSpeechId().Should().Be(partOfSpeech.Id);
            moved.MorphoSyntaxAnalysisRA.Owner.Should().BeSameAs(moved.Entry);
            words.Select(w => w.MsaRA).Should().Equal(sense.MorphoSyntaxAnalysisRA, subsense.MorphoSyntaxAnalysisRA);
            firstEntry.MorphoSyntaxAnalysesOC.Should().OnlyContain(msa => msa.IsValidObject);
        }
    }

    /// <summary>LibLCM takes grammatical info for equal that differs in what FW Lite doesn't show</summary>
    [Theory]
    [InlineData(Target.BeforeItsSense, false)]
    [InlineData(Target.BeforeItsSense, true)]
    [InlineData(Target.AfterItsSense, true)]
    [InlineData(Target.AmongItsSubsenses, false)]
    [InlineData(Target.AmongItsSubsenses, true)]
    public async Task GrammaticalInfoWithAnotherStratum_IsKept(Target where, bool isSubsense)
    {
        var (sense, targetId, position) = await MovableSense("old", "new", where);
        var partOfSpeech = await Api.CreatePartOfSpeech(new PartOfSpeech { Id = Guid.NewGuid(), Name = { { "en", "verb" } } });
        var present = Senses.GetObject((position.Previous ?? position.Next)!.Value);
        if (isSubsense)
        {
            var parent = await Api.CreateSense(sense.Entry.Guid, new Sense { Gloss = { { "en", "parent" } } });
            Edit(() => Senses.GetObject(parent.Id).SensesOS.Add(sense));
        }
        foreach (var user in new[] { sense, present }) await Api.SetSensePartOfSpeech(user.Guid, partOfSpeech.Id);
        IMoStratum stratum = null!;
        Edit(() =>
        {
            stratum = Cache.ServiceLocator.GetInstance<IMoStratumFactory>().Create();
            Cache.LangProject.MorphologicalDataOA.StrataOS.Add(stratum);
            ((IMoStemMsa)sense.MorphoSyntaxAnalysisRA).StratumRA = stratum;
        });
        var presentMsa = present.MorphoSyntaxAnalysisRA;
        var word = AnalyseWordAs(sense);

        await Api.MoveSense(targetId, sense.Guid, position, MoveKind.Reparent);

        ((IMoStemMsa)sense.MorphoSyntaxAnalysisRA).StratumRA.Should().BeSameAs(stratum);
        word.MsaRA.Should().BeSameAs(sense.MorphoSyntaxAnalysisRA);
        present.MorphoSyntaxAnalysisRA.Should().BeSameAs(presentMsa);
        ((IMoStemMsa)presentMsa).StratumRA.Should().BeNull();
        sense.Entry.MorphoSyntaxAnalysesOC.Should().HaveCount(2).And.Contain([presentMsa, sense.MorphoSyntaxAnalysisRA]);
    }

    /// <summary>LibLCM gives the sense the grammatical info of that word, and deletes it when the sense gets its own back</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AWordOfTheNewEntryWithSimilarGrammaticalInfo_KeepsThat(bool isEqual)
    {
        var (sense, targetId, position) = await MovableSense("old", "new", Target.AfterItsSense);
        var partOfSpeech = await Api.CreatePartOfSpeech(new PartOfSpeech { Id = Guid.NewGuid(), Name = { { "en", "verb" } } });
        await Api.SetSensePartOfSpeech(sense.Guid, partOfSpeech.Id);
        var target = Cache.ServiceLocator.GetInstance<ILexEntryRepository>().GetObject(targetId);
        Edit(() => target.SensesOS[0].MorphoSyntaxAnalysisRA = null);
        var word = AnalyseWordAs(target.SensesOS[0]);
        IMoStratum stratum = null!;
        Edit(() =>
        {
            stratum = Cache.ServiceLocator.GetInstance<IMoStratumFactory>().Create();
            Cache.LangProject.MorphologicalDataOA.StrataOS.Add(stratum);
            var msa = Cache.ServiceLocator.GetInstance<IMoStemMsaFactory>().Create();
            target.MorphoSyntaxAnalysesOC.Add(msa);
            msa.PartOfSpeechRA = ((IMoStemMsa)sense.MorphoSyntaxAnalysisRA).PartOfSpeechRA;
            msa.StratumRA = stratum;
            if (isEqual) ((IMoStemMsa)sense.MorphoSyntaxAnalysisRA).StratumRA = stratum;
            word.SenseRA = null;
            word.MsaRA = msa;
        });

        await Api.MoveSense(targetId, sense.Guid, position, MoveKind.Reparent);

        word.MsaRA.Should().NotBeNull();
        word.MsaRA.Owner.Should().BeSameAs(target);
        word.MsaRA.GetPartOfSpeechId().Should().Be(partOfSpeech.Id);
        ((IMoStemMsa)word.MsaRA).StratumRA.Should().BeSameAs(stratum);
        ((IMoStemMsa)sense.MorphoSyntaxAnalysisRA).StratumRA.Should().BeSameAs(isEqual ? stratum : null);
        target.MorphoSyntaxAnalysesOC.Should().HaveCount(isEqual ? 1 : 2);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public async Task RandomMoves(int seed)
    {
        var random = new Random(seed);
        var entries = new List<ILexEntry>();
        var order = new Dictionary<Guid, List<Guid>>();
        var parents = new Dictionary<Guid, Guid>();
        var words = new List<(IWfiMorphBundle Word, ILexSense Sense, IMoForm? Variant)>();
        var grammaticalInfo = new Dictionary<ILexSense, string>();
        // Earlier versions left the grammatical info of a moved subsense in the old entry
        var hasInfoElsewhere = new HashSet<ILexSense>();
        var verb = await Api.CreatePartOfSpeech(new PartOfSpeech { Id = Guid.NewGuid(), Name = { { "en", "verb" } } });
        var variant = await Api.CreateEntry(new Entry { LexemeForm = { { "en", "variant" } } });
        var variantForm = Cache.ServiceLocator.GetInstance<ILexEntryRepository>().GetObject(variant.Id).LexemeFormOA;
        foreach (var form in new[] { "a", "b", "b", "c" })
        {
            var entry = await Api.CreateEntry(new Entry { LexemeForm = { { "en", form } }, Senses = [.. Enumerable.Range(0, 5).Select(i => new Sense { Id = Guid.NewGuid(), Gloss = { { "en", form + i } } })] });
            entries.Add(Cache.ServiceLocator.GetInstance<ILexEntryRepository>().GetObject(entry.Id));
            // 0 (1 (2) 3) 4
            Edit(() =>
            {
                Senses.GetObject(entry.Senses[1].Id).SensesOS.Add(Senses.GetObject(entry.Senses[2].Id));
                Senses.GetObject(entry.Senses[0].Id).SensesOS.Add(Senses.GetObject(entry.Senses[1].Id));
                Senses.GetObject(entry.Senses[0].Id).SensesOS.Add(Senses.GetObject(entry.Senses[3].Id));
            });
            order[entry.Id] = [.. entry.Senses.Select(s => s.Id)];
            foreach (var (sense, parent) in new[] { (1, 0), (2, 1), (3, 0) }) parents[entry.Senses[sense].Id] = entry.Senses[parent].Id;
            foreach (var sense in entry.Senses.Select(s => Senses.GetObject(s.Id)))
            {
                if (random.Next(2) == 0) Edit(() => sense.MorphoSyntaxAnalysisRA = CreateGrammaticalInfo(sense.Entry, verb.Id, random));
                // As in FieldWorks, where equal ones are shared
                var shared = sense.Entry.SensesOS[0].MorphoSyntaxAnalysisRA;
                if (random.Next(2) == 0 && shared is not null) Edit(() => sense.MorphoSyntaxAnalysisRA = shared);
                if (random.Next(8) == 0 && entries[0].SensesOS[0].MorphoSyntaxAnalysisRA is { } elsewhere && sense.Entry != entries[0])
                    Edit(() => sense.MorphoSyntaxAnalysisRA = elsewhere);
                if (sense.MorphoSyntaxAnalysisRA is { } info && info.Owner != sense.Entry) hasInfoElsewhere.Add(sense);
                grammaticalInfo[sense] = Describe(sense.MorphoSyntaxAnalysisRA);
                words.Add((AnalyseWordAs(sense), sense, null));
                if (random.Next(3) == 0) words.Add((AnalyseWordAs(sense, variantForm), sense, variantForm));
            }
        }

        for (var i = 0; i < 60; i++)
        {
            var from = order.Values.Where(o => o.Count > 0).ElementAt(random.Next(order.Values.Count(o => o.Count > 0)));
            var senseId = from[random.Next(from.Count)];
            var target = entries[random.Next(entries.Count)].Guid;
            var to = order[target];
            if (from == to) continue;
            from.Remove(senseId);
            var index = random.Next(to.Count + 1);
            var position = new BetweenPosition(index > 0 ? to[index - 1] : null, index < to.Count ? to[index] : null);
            to.Insert(index, senseId);

            await Api.MoveSense(target, senseId, position, MoveKind.Reparent);

            hasInfoElsewhere.Remove(Senses.GetObject(senseId));
            // The place among a list without a tree only orders siblings (#308): the moved one goes past the subsenses of the one it is put behind
            var placed = entries.Single(e => e.Guid == target).AllSenses.Select(s => s.Guid).ToList();
            placed.Should().Contain(senseId).And.HaveCount(to.Count);
            // Its subsenses that moved here before go back under it
            var moved = Senses.GetObject(senseId).AllSenses.Select(s => s.Guid).ToHashSet();
            foreach (var id in moved.Where(id => id != senseId)) Senses.GetObject(id).Owner.Guid.Should().Be(parents[id]);
            placed.Where(id => !moved.Contains(id)).Should().Equal(to.Where(id => !moved.Contains(id)), "the others stay where they are");
            if (position.Previous is { } previous && Senses.GetObject(senseId).Owner is ILexEntry) placed.IndexOf(previous).Should().BeLessThan(placed.IndexOf(senseId));
            order[target] = placed;
            foreach (var entry in entries) entry.AllSenses.Select(s => s.Guid).Should().Equal(order[entry.Guid]);
            foreach (var (word, sense, form) in words)
            {
                word.SenseRA.Should().BeSameAs(sense);
                word.MorphRA.Should().NotBeNull();
                if (form is not null) word.MorphRA.Should().BeSameAs(form);
                else word.MorphRA.Owner.Should().BeSameAs(sense.Entry);
                word.MsaRA.Should().BeSameAs(sense.MorphoSyntaxAnalysisRA);
            }
            foreach (var (sense, expected) in grammaticalInfo)
            {
                Describe(sense.MorphoSyntaxAnalysisRA).Should().Be(expected);
                if (sense.MorphoSyntaxAnalysisRA is { } msa && !hasInfoElsewhere.Contains(sense)) msa.Owner.Should().BeSameAs(sense.Entry);
            }
            foreach (var entry in entries) entry.MorphoSyntaxAnalysesOC.Should().OnlyContain(msa => msa.IsValidObject && msa.ReferringObjects.Count > 0);
            foreach (var entry in entries) entry.AllAllomorphs.Select(f => f.Form.VernacularDefaultWritingSystem.Text).Should().OnlyHaveUniqueItems();
        }
    }

    /// <summary>One of the five kinds, with something besides the part of speech that FW Lite doesn't show</summary>
    private IMoMorphSynAnalysis CreateGrammaticalInfo(ILexEntry entry, Guid partOfSpeechId, Random random)
    {
        var services = Cache.ServiceLocator;
        var partOfSpeech = services.GetInstance<IPartOfSpeechRepository>().GetObject(partOfSpeechId);
        var strata = Cache.LangProject.MorphologicalDataOA.StrataOS;
        if (strata.Count == 0) strata.Add(services.GetInstance<IMoStratumFactory>().Create());
        if (partOfSpeech.AffixSlotsOC.Count == 0) partOfSpeech.AffixSlotsOC.Add(services.GetInstance<IMoInflAffixSlotFactory>().Create());
        IMoMorphSynAnalysis msa = random.Next(5) switch
        {
            0 => services.GetInstance<IMoStemMsaFactory>().Create(),
            1 => services.GetInstance<IMoInflAffMsaFactory>().Create(),
            2 => services.GetInstance<IMoDerivAffMsaFactory>().Create(),
            // liblcm can't compare these
            3 => services.GetInstance<IMoDerivStepMsaFactory>().Create(),
            _ => services.GetInstance<IMoUnclassifiedAffixMsaFactory>().Create(),
        };
        entry.MorphoSyntaxAnalysesOC.Add(msa);
        var more = random.Next(2) == 0;
        switch (msa)
        {
            case IMoStemMsa stem:
                stem.PartOfSpeechRA = partOfSpeech;
                if (more) stem.StratumRA = strata[0];
                break;
            case IMoInflAffMsa inflectional:
                inflectional.PartOfSpeechRA = partOfSpeech;
                if (more) inflectional.SlotsRC.Add(partOfSpeech.AffixSlotsOC.First());
                break;
            case IMoDerivAffMsa derivational:
                derivational.FromPartOfSpeechRA = partOfSpeech;
                if (more) derivational.ToPartOfSpeechRA = partOfSpeech;
                break;
            case IMoDerivStepMsa step:
                if (more) step.PartOfSpeechRA = partOfSpeech;
                break;
            case IMoUnclassifiedAffixMsa unclassified:
                if (more) unclassified.PartOfSpeechRA = partOfSpeech;
                break;
        }
        return msa;
    }

    private static string Describe(IMoMorphSynAnalysis? msa) => msa switch
    {
        null => "none",
        IMoStemMsa stem => $"stem {stem.PartOfSpeechRA?.Guid} {stem.StratumRA?.Guid}",
        IMoInflAffMsa inflectional => $"inflectional {inflectional.PartOfSpeechRA?.Guid} {inflectional.SlotsRC.Count}",
        IMoDerivAffMsa derivational => $"derivational {derivational.FromPartOfSpeechRA?.Guid} {derivational.ToPartOfSpeechRA?.Guid}",
        IMoDerivStepMsa step => $"step {step.PartOfSpeechRA?.Guid}",
        IMoUnclassifiedAffixMsa unclassified => $"unclassified {unclassified.PartOfSpeechRA?.Guid}",
        _ => throw new NotSupportedException(msa.ClassName),
    };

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

    private IWfiMorphBundle AnalyseWordAs(ILexSense sense, IMoForm? form = null)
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
            bundle.MorphRA = form ?? sense.Entry.LexemeFormOA;
            bundle.SenseRA = sense;
            bundle.MsaRA = sense.MorphoSyntaxAnalysisRA;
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
