using FwDataMiniLcmBridge.Api;
using FwDataMiniLcmBridge.Tests.Fixtures;
using MiniLcm;
using MiniLcm.Models;
using MiniLcm.SyncHelpers;
using SIL.LCModel;
using SIL.LCModel.Infrastructure;

namespace FwDataMiniLcmBridge.Tests.MiniLcmTests;

/// <summary>
/// A sense's grammatical info (MSA) is owned by its entry, so a sense that moves to another entry needs one there.
/// </summary>
[Collection(ProjectLoaderFixture.Name)]
public class MoveSenseGrammaticalInfoTests(ProjectLoaderFixture fixture) : IDisposable
{
    private readonly FwDataMiniLcmApi _api = fixture.NewProjectApi("move-sense-grammatical-info-test", "en", "en");

    public void Dispose()
    {
        _api.Dispose();
    }

    private T Edit<T>(Func<T> edit)
    {
        var result = default(T);
        UndoableUnitOfWorkHelper.DoUsingNewOrCurrentUOW("Edit", "Undo edit", _api.Cache.ActionHandlerAccessor, () => result = edit());
        return result!;
    }

    private async Task<ILexEntry> CreateEntry(PartOfSpeech partOfSpeech)
    {
        var entry = await _api.CreateEntry(new Entry
        {
            LexemeForm = { { "en", "test" } },
            Senses = [new Sense { Gloss = { { "en", "gloss" } }, PartOfSpeechId = partOfSpeech.Id }]
        });
        return _api.EntriesRepository.GetObject(entry.Id);
    }

    private ILexSense AddSubsense(ILexSense parent) => Edit(() =>
    {
        var subsense = _api.Cache.ServiceLocator.GetInstance<ILexSenseFactory>().Create();
        parent.SensesOS.Add(subsense);
        subsense.MorphoSyntaxAnalysisRA = parent.MorphoSyntaxAnalysisRA;
        return subsense;
    });

    private IWfiMorphBundle AddTextAnalysis(ILexSense sense) => Edit(() =>
    {
        var services = _api.Cache.ServiceLocator;
        var wordform = services.GetInstance<IWfiWordformFactory>().Create();
        var analysis = services.GetInstance<IWfiAnalysisFactory>().Create();
        wordform.AnalysesOC.Add(analysis);
        var bundle = services.GetInstance<IWfiMorphBundleFactory>().Create();
        analysis.MorphBundlesOS.Add(bundle);
        bundle.SenseRA = sense;
        bundle.MsaRA = sense.MorphoSyntaxAnalysisRA;
        return bundle;
    });

    private async Task<PartOfSpeech> CreatePartOfSpeech(string name) =>
        await _api.CreatePartOfSpeech(new PartOfSpeech { Id = Guid.NewGuid(), Name = { { "en", name } } });

    [Theory]
    [InlineData(false, false, false)]
    [InlineData(false, false, true)]
    [InlineData(false, true, false)]
    [InlineData(false, true, true)]
    [InlineData(true, false, false)]
    [InlineData(true, false, true)]
    [InlineData(true, true, false)]
    [InlineData(true, true, true)]
    public async Task MovedSenseKeepsItsPartOfSpeechWithoutTheOldEntry(bool isSubsense, bool becomesSubsense, bool hasSubsense)
    {
        var noun = await CreatePartOfSpeech("noun");
        var verb = await CreatePartOfSpeech("verb");
        var oldEntry = await CreateEntry(noun);
        var newEntry = await CreateEntry(verb);
        var moved = isSubsense ? AddSubsense(oldEntry.SensesOS[0]) : oldEntry.SensesOS[0];
        var subsense = hasSubsense ? AddSubsense(moved) : null;
        var after = newEntry.SensesOS[0];
        // Its place doesn't make it a subsense any more (#308). The sync says so for one that FieldWorks has below that sense
        if (becomesSubsense)
        {
            AddSubsense(after);
            _api.PrepareSenseTree([], new Dictionary<Guid, Guid> { [moved.Guid] = after.Guid });
        }

        await _api.MoveSense(newEntry.Guid, moved.Guid, new BetweenPosition(after.Guid, null), MoveKind.Reparent);

        if (becomesSubsense) after.SensesOS.Should().HaveCount(2).And.Contain(moved);
        else newEntry.SensesOS.Should().Equal(after, moved);
        moved.MorphoSyntaxAnalysisRA.GetPartOfSpeechId().Should().Be(noun.Id);
        moved.MorphoSyntaxAnalysisRA.Owner.Should().Be(newEntry);
        if (subsense is not null)
        {
            // FW Lite shows a flat list, so only the moved sense goes
            subsense.Entry.Should().Be(oldEntry);
            subsense.MorphoSyntaxAnalysisRA.GetPartOfSpeechId().Should().Be(noun.Id);
            subsense.MorphoSyntaxAnalysisRA.Owner.Should().Be(oldEntry);
        }

        await _api.DeleteEntry(oldEntry.Guid);

        moved.MorphoSyntaxAnalysisRA.GetPartOfSpeechId().Should().Be(noun.Id);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task TextAnalysesKeepTheirGrammaticalInfo(bool isSubsense)
    {
        var noun = await CreatePartOfSpeech("noun");
        var oldEntry = await CreateEntry(noun);
        var newEntry = await CreateEntry(await CreatePartOfSpeech("verb"));
        var moved = isSubsense ? AddSubsense(oldEntry.SensesOS[0]) : oldEntry.SensesOS[0];
        var msa = moved.MorphoSyntaxAnalysisRA;
        if (isSubsense) Edit(() => oldEntry.SensesOS[0].MorphoSyntaxAnalysisRA = null);
        var bundles = Edit(() =>
        {
            var services = _api.Cache.ServiceLocator;
            var wordform = services.GetInstance<IWfiWordformFactory>().Create();
            var analysis = services.GetInstance<IWfiAnalysisFactory>().Create();
            wordform.AnalysesOC.Add(analysis);
            return new[] { moved, null }.Select(sense =>
            {
                var bundle = services.GetInstance<IWfiMorphBundleFactory>().Create();
                analysis.MorphBundlesOS.Add(bundle);
                bundle.SenseRA = sense;
                bundle.MsaRA = msa;
                return bundle;
            }).ToArray();
        });

        await _api.MoveSense(newEntry.Guid, moved.Guid, new BetweenPosition(newEntry.SensesOS[0].Guid, null), MoveKind.Reparent);

        moved.MorphoSyntaxAnalysisRA.GetPartOfSpeechId().Should().Be(noun.Id);
        bundles.Should().AllSatisfy(bundle => bundle.MsaRA.Should().Be(moved.MorphoSyntaxAnalysisRA));
        oldEntry.MorphoSyntaxAnalysesOC.Should().BeEmpty();
    }

    [Fact]
    public async Task TextAnalysisWithTheFormOfAVariantKeepsItsFormAndGetsTheMovedMsa()
    {
        var oldEntry = await CreateEntry(await CreatePartOfSpeech("noun"));
        var newEntry = await CreateEntry(await CreatePartOfSpeech("verb"));
        var variant = await CreateEntry(await CreatePartOfSpeech("adverb"));
        var moved = oldEntry.SensesOS[0];
        var bundle = AddTextAnalysis(moved);
        Edit(() => bundle.MorphRA = variant.LexemeFormOA);

        await _api.MoveSense(newEntry.Guid, moved.Guid, new BetweenPosition(newEntry.SensesOS[0].Guid, null), MoveKind.Reparent);

        // liblcm clears all three when the word form is a variant of the old entry
        bundle.MorphRA.Should().BeSameAs(variant.LexemeFormOA);
        bundle.SenseRA.Should().BeSameAs(moved);
        bundle.MsaRA.Should().BeSameAs(moved.MorphoSyntaxAnalysisRA);
        moved.MorphoSyntaxAnalysisRA.Owner.Should().BeSameAs(newEntry);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task UndoAndRedoOfAMoveRestoreTheMsa(bool isSubsense)
    {
        var noun = await CreatePartOfSpeech("noun");
        var oldEntry = await CreateEntry(noun);
        var newEntry = await CreateEntry(await CreatePartOfSpeech("verb"));
        var moved = isSubsense ? AddSubsense(oldEntry.SensesOS[0]) : oldEntry.SensesOS[0];
        var bundle = AddTextAnalysis(moved);
        var oldMsa = moved.MorphoSyntaxAnalysisRA;
        var stratum = Edit(() =>
        {
            var created = _api.Cache.ServiceLocator.GetInstance<IMoStratumFactory>().Create();
            _api.Cache.LangProject.MorphologicalDataOA.StrataOS.Add(created);
            return ((IMoStemMsa)oldMsa).StratumRA = created;
        });
        var msasOfNewEntry = newEntry.MorphoSyntaxAnalysesOC.ToArray();

        await _api.MoveSense(newEntry.Guid, moved.Guid, new BetweenPosition(newEntry.SensesOS[0].Guid, null), MoveKind.Reparent);
        AssertMoved();

        _api.Cache.ActionHandlerAccessor.Undo();
        moved.Entry.Should().Be(oldEntry);
        moved.MorphoSyntaxAnalysisRA.Should().Be(oldMsa);
        bundle.MsaRA.Should().Be(oldMsa);
        ((IMoStemMsa)oldMsa).StratumRA.Should().Be(stratum);
        oldMsa.GetPartOfSpeechId().Should().Be(noun.Id);
        oldEntry.MorphoSyntaxAnalysesOC.Should().Equal(oldMsa);
        newEntry.MorphoSyntaxAnalysesOC.Should().Equal(msasOfNewEntry);

        _api.Cache.ActionHandlerAccessor.Redo();
        AssertMoved();

        void AssertMoved()
        {
            var msa = moved.MorphoSyntaxAnalysisRA.Should().BeAssignableTo<IMoStemMsa>().Subject;
            msa.Owner.Should().Be(newEntry);
            msa.PartOfSpeechRA.Guid.Should().Be(noun.Id);
            msa.StratumRA.Should().Be(stratum);
            bundle.MsaRA.Should().Be(msa);
            oldEntry.MorphoSyntaxAnalysesOC.Should().OnlyContain(m => m.IsValidObject);
        }
    }

    [Fact]
    public async Task TextAnalysesOfOtherSensesKeepTheirMsa()
    {
        var noun = await CreatePartOfSpeech("noun");
        var oldEntry = await CreateEntry(noun);
        var newEntry = await CreateEntry(noun);
        // each with an MSA of its own, although they are equal
        var others = Edit(() =>
        {
            var services = _api.Cache.ServiceLocator;
            var second = services.GetInstance<ILexSenseFactory>().Create();
            newEntry.SensesOS.Add(second);
            var msa = services.GetInstance<IMoStemMsaFactory>().Create();
            newEntry.MorphoSyntaxAnalysesOC.Add(msa);
            msa.PartOfSpeechRA = ((IMoStemMsa)newEntry.SensesOS[0].MorphoSyntaxAnalysisRA).PartOfSpeechRA;
            second.MorphoSyntaxAnalysisRA = msa;
            return newEntry.SensesOS.ToArray();
        });
        var bundles = others.Select(AddTextAnalysis).ToArray();

        await _api.MoveSense(newEntry.Guid, oldEntry.SensesOS[0].Guid, new BetweenPosition(others[1].Guid, null), MoveKind.Reparent);

        others[0].MorphoSyntaxAnalysisRA.Should().NotBe(others[1].MorphoSyntaxAnalysisRA);
        bundles.Should().AllSatisfy(bundle => bundle.MsaRA.Should().Be(bundle.SenseRA.MorphoSyntaxAnalysisRA));
    }

    [Fact]
    public async Task MovedSubsenseUsesTheEqualMsaOfItsNewEntry()
    {
        var noun = await CreatePartOfSpeech("noun");
        var newEntry = await CreateEntry(noun);
        var subsense = AddSubsense((await CreateEntry(noun)).SensesOS[0]);

        await _api.MoveSense(newEntry.Guid, subsense.Guid, new BetweenPosition(null, null), MoveKind.Reparent);

        newEntry.MorphoSyntaxAnalysesOC.Should().ContainSingle().Which.Should().Be(subsense.MorphoSyntaxAnalysisRA);
    }

    [Fact]
    public async Task MsaThatTheOldEntryStillUsesIsLeftAlone()
    {
        var oldEntry = await CreateEntry(await CreatePartOfSpeech("noun"));
        var newEntry = await CreateEntry(await CreatePartOfSpeech("verb"));
        var staying = oldEntry.SensesOS[0];
        var msa = staying.MorphoSyntaxAnalysisRA;
        var subsense = AddSubsense(staying);
        var bundle = AddTextAnalysis(staying);
        Edit(() => bundle.SenseRA = null);

        await _api.MoveSense(newEntry.Guid, subsense.Guid, new BetweenPosition(null, null), MoveKind.Reparent);

        staying.MorphoSyntaxAnalysisRA.Should().Be(msa);
        bundle.MsaRA.Should().Be(msa);
    }

    [Fact]
    public async Task ReorderedSenseKeepsItsMsa()
    {
        var entry = await CreateEntry(await CreatePartOfSpeech("noun"));
        var sense = entry.SensesOS[0];
        var msa = sense.MorphoSyntaxAnalysisRA;
        await _api.CreateSense(entry.Guid, new Sense { Gloss = { { "en", "second" } } });

        await _api.MoveSense(entry.Guid, sense.Guid, new BetweenPosition(entry.SensesOS[1].Guid, null));

        entry.SensesOS[1].Should().Be(sense);
        sense.MorphoSyntaxAnalysisRA.Should().Be(msa);
    }

    [Fact]
    public async Task SenseWithAnMsaOfAThirdEntryCanBeMoved()
    {
        var noun = await CreatePartOfSpeech("noun");
        var thirdEntry = await CreateEntry(noun);
        var oldEntry = await CreateEntry(await CreatePartOfSpeech("verb"));
        var newEntry = await CreateEntry(await CreatePartOfSpeech("adverb"));
        var moved = oldEntry.SensesOS[0];
        Edit(() =>
        {
            moved.MorphoSyntaxAnalysisRA = thirdEntry.SensesOS[0].MorphoSyntaxAnalysisRA;
            // no sense of the third entry uses its MSA anymore, so liblcm would delete it through the wrong entry
            moved.SensesOS.Add(thirdEntry.SensesOS[0]);
            return moved;
        });

        await _api.MoveSense(newEntry.Guid, moved.Guid, new BetweenPosition(null, null), MoveKind.Reparent);

        moved.AllSenses.Should().AllSatisfy(sense =>
        {
            sense.MorphoSyntaxAnalysisRA.GetPartOfSpeechId().Should().Be(noun.Id);
            sense.MorphoSyntaxAnalysisRA.Owner.Should().Be(newEntry);
        });
        thirdEntry.MorphoSyntaxAnalysesOC.Should().OnlyContain(msa => msa.IsValidObject);
    }

    [Fact]
    public async Task SenseOfAThirdEntryKeepsTheMsaOfTheMovedSense()
    {
        var noun = await CreatePartOfSpeech("noun");
        var verb = await CreatePartOfSpeech("verb");
        var oldEntry = await CreateEntry(noun);
        var newEntry = await CreateEntry(verb);
        var thirdEntry = await CreateEntry(verb);
        var moved = oldEntry.SensesOS[0];
        Edit(() => thirdEntry.SensesOS[0].MorphoSyntaxAnalysisRA = moved.MorphoSyntaxAnalysisRA);

        await _api.MoveSense(newEntry.Guid, moved.Guid, new BetweenPosition(null, null), MoveKind.Reparent);

        moved.MorphoSyntaxAnalysisRA.GetPartOfSpeechId().Should().Be(noun.Id);
        thirdEntry.SensesOS[0].MorphoSyntaxAnalysisRA.GetPartOfSpeechId().Should().Be(noun.Id);
    }

    /// <summary>Earlier versions left the MSA of a moved subsense in the old entry</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task DeletingAnMsasEntryOrSense_KeepsTheMsaOfASenseElsewhere(bool deleteEntry)
    {
        var noun = await CreatePartOfSpeech("noun");
        var oldEntry = await CreateEntry(noun);
        var newEntry = await CreateEntry(await CreatePartOfSpeech("verb"));
        var moved = newEntry.SensesOS[0];
        Edit(() => moved.MorphoSyntaxAnalysisRA = oldEntry.SensesOS[0].MorphoSyntaxAnalysisRA);
        var word = AddTextAnalysis(moved);

        if (deleteEntry) await _api.DeleteEntry(oldEntry.Guid);
        else await _api.DeleteSense(oldEntry.Guid, oldEntry.SensesOS[0].Guid);

        moved.MorphoSyntaxAnalysisRA.Should().NotBeNull();
        moved.MorphoSyntaxAnalysisRA.GetPartOfSpeechId().Should().Be(noun.Id);
        moved.MorphoSyntaxAnalysisRA.Owner.Should().Be(newEntry);
        word.MsaRA.Should().Be(moved.MorphoSyntaxAnalysisRA);
    }

    /// <summary>liblcm deletes the MSA through the wrong entry, so its own entry would be saved with an MSA that doesn't exist</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task DeletingTheOnlySenseWithAnMsaElsewhere_LeavesNoDeletedMsa(bool deleteEntry)
    {
        var oldEntry = await CreateEntry(await CreatePartOfSpeech("noun"));
        var newEntry = await CreateEntry(await CreatePartOfSpeech("verb"));
        Edit(() =>
        {
            var msa = _api.Cache.ServiceLocator.GetInstance<IMoStemMsaFactory>().Create();
            oldEntry.MorphoSyntaxAnalysesOC.Add(msa);
            return newEntry.SensesOS[0].MorphoSyntaxAnalysisRA = msa;
        });

        if (deleteEntry) await _api.DeleteEntry(newEntry.Guid);
        else await _api.DeleteSense(newEntry.Guid, newEntry.SensesOS[0].Guid);

        oldEntry.MorphoSyntaxAnalysesOC.Should().OnlyContain(m => m.IsValidObject);
    }
}
