using FluentAssertions.Execution;
using FwDataMiniLcmBridge.Tests.MiniLcmTests;
using FwLiteProjectSync.Tests.Fixtures;
using MiniLcm.Models;
using SIL.LCModel;

namespace FwLiteProjectSync.Tests;

/// <summary>
/// Words in texts name grammatical info that FW Lite doesn't know of. A(a1) and B(b1) have the same, that of C(c1) is different.
/// </summary>
[Trait("Category", "Integration")]
public class MergeSyncGrammaticalInfoTests(SyncFixture fixture) : MergeSyncTestsBase(fixture)
{
    private readonly List<(IWfiMorphBundle Word, string Name)> _words = [];
    private PartOfSpeech _noun = null!, _verb = null!;

    public override async Task InitializeAsync()
    {
        await base.InitializeAsync();
        (_noun, _verb) = (await PartOfSpeech("noun"), await PartOfSpeech("verb"));
        await CreateEntry(FwData, "A", SenseWith("a1", _noun), Sense("a2"));
        await CreateEntry(FwData, "B", SenseWith("b1", _noun), Sense("b2"));
        await CreateEntry(FwData, "C", SenseWith("c1", _verb), Sense("c2"));
        await Import();
        FwData.Do(() =>
        {
            foreach (var sense in new[] { "a1", "b1", "c1" })
            {
                AddWord(sense, null);
                AddWord(sense, null);
                AddWord(sense, sense);
                AddWord(sense, sense[0] + "2");
            }
        });

        Task<PartOfSpeech> PartOfSpeech(string name) => FwData.CreatePartOfSpeech(new() { Id = Guid.NewGuid(), Name = { { "en", name } } });
    }

    private Sense SenseWith(string name, PartOfSpeech partOfSpeech)
    {
        var sense = Sense(name);
        sense.PartOfSpeechId = partOfSpeech.Id;
        return sense;
    }

    private void AddWord(string infoOf, string? sense)
    {
        var word = Create<IWfiWordformFactory>().Create();
        var analysis = Create<IWfiAnalysisFactory>().Create();
        word.AnalysesOC.Add(analysis);
        var bundle = Create<IWfiMorphBundleFactory>().Create();
        analysis.MorphBundlesOS.Add(bundle);
        bundle.MsaRA = LexSense(infoOf).MorphoSyntaxAnalysisRA;
        bundle.SenseRA = sense is null ? null : LexSense(sense);
        _words.Add((bundle, $"info of {infoOf}, meaning {sense ?? "none"}"));
    }

    public enum InFieldWorks { Nothing, AnotherPartOfSpeech, SharesInfo, NewInfoWithoutAMeaning, MovesTheMeaning }

    public static TheoryData<bool, InFieldWorks> Cases
    {
        get
        {
            var data = new TheoryData<bool, InFieldWorks>();
            foreach (var edit in Enum.GetValues<InFieldWorks>()) { data.Add(false, edit); data.Add(true, edit); }
            return data;
        }
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public async Task AChainOfMerges_KeepsTheInfoOfEveryWord(bool combine, InFieldWorks edit)
    {
        // A into B into C, before FieldWorks has seen the first one
        await MergeInLite("A", "B", combine ? [("a1", "b1")] : []);
        await MergeInLite("B", "C", combine ? [("b1", "c1")] : []);
        FwData.Do(() => EditInFieldWorks(edit));
        // LibLCM clears some itself when a meaning moves
        _words.RemoveAll(w => w.Word.MsaRA is null);

        await SyncTwice();
        Check();
        FwData.EntriesRepository.TryGetObject(Id("A"), out _).Should().BeFalse("the merge was made in FieldWorks");
        FwData.EntriesRepository.TryGetObject(Id("B"), out _).Should().BeFalse("the merge was made in FieldWorks");
    }

    private void EditInFieldWorks(InFieldWorks edit)
    {
        switch (edit)
        {
            case InFieldWorks.AnotherPartOfSpeech:
                LexSense("b1").SandboxMSA = new() { MsaType = MsaType.kStem, MainPOS = Create<IPartOfSpeechRepository>().GetObject(_verb.Id) };
                foreach (var (word, _) in _words.Where(w => w.Word.MsaRA is null).ToArray()) word.MsaRA = LexSense("b1").MorphoSyntaxAnalysisRA;
                break;
            case InFieldWorks.SharesInfo:
                LexSense("a2").MorphoSyntaxAnalysisRA = LexSense("a1").MorphoSyntaxAnalysisRA;
                LexSense("c2").MorphoSyntaxAnalysisRA = LexSense("c1").MorphoSyntaxAnalysisRA;
                break;
            case InFieldWorks.NewInfoWithoutAMeaning:
                foreach (var entry in new[] { "A", "C" })
                {
                    var info = Create<IMoStemMsaFactory>().Create();
                    LexEntry(entry).MorphoSyntaxAnalysesOC.Add(info);
                    info.PartOfSpeechRA = Create<IPartOfSpeechRepository>().GetObject(_noun.Id);
                    foreach (var (word, _) in _words.Where(w => w.Name.StartsWith($"info of {char.ToLower(entry[0])}1, meaning none", StringComparison.Ordinal))) word.MsaRA = info;
                }
                break;
            case InFieldWorks.MovesTheMeaning:
                LexEntry("C").SensesOS.Insert(0, LexSense("a1"));
                break;
        }
    }

    private void Check()
    {
        using var scope = new AssertionScope();
        foreach (var (word, name) in _words) word.MsaRA.Should().NotBeNull(name);
        foreach (var info in FwData.EntriesRepository.AllInstances().SelectMany(e => e.MorphoSyntaxAnalysesOC))
            info.ReferringObjects.Should().NotBeEmpty($"info of {Names[info.Owner.Guid]} is used");
        foreach (var entry in FwData.EntriesRepository.AllInstances())
            entry.AllSenses.Where(s => s.MorphoSyntaxAnalysisRA != null).Should().OnlyContain(s => s.MorphoSyntaxAnalysisRA.Owner == entry);
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public async Task UndoingAChainOfMerges_KeepsTheInfoOfEveryWord(bool combine, InFieldWorks edit)
    {
        await AChainOfMerges_KeepsTheInfoOfEveryWord(combine, edit);

        await Crdt.UndoMergeEntries(Id("B"));
        await SyncTwice();
        Check();

        await Crdt.UndoMergeEntries(Id("A"));
        await SyncTwice();
        Check();
    }
}
