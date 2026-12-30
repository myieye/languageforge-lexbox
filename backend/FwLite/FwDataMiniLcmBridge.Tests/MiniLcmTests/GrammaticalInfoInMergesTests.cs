using FluentAssertions.Execution;
using FwDataMiniLcmBridge.Api;
using FwDataMiniLcmBridge.Tests.Fixtures;
using MiniLcm.Models;
using SIL.LCModel;
using SIL.LCModel.Infrastructure;

namespace FwDataMiniLcmBridge.Tests.MiniLcmTests;

/// <summary>
/// Every small case of the grammatical info of two meanings that merge, or whose words do. FieldWorks' own merge of the same data is the control.
/// </summary>
[Collection(ProjectLoaderFixture.Name)]
public class GrammaticalInfoInMergesTests(ProjectLoaderFixture fixture) : IAsyncLifetime
{
    public enum Merge { Words, WordsAndMeanings, MeaningsOfOneWord, MeaningsOfTwoWords }
    /// <summary>LibLCM takes two that differ only in their stratum for the same</summary>
    public enum Infos { Equal, OtherStratum, Different, OnlyOfSource, OnlyOfTarget, None }
    /// <summary>Without a meaning, only words in texts name the info</summary>
    public enum UsedBy { BothMeanings, OnlyTheSource, OnlyTheTarget, NoMeaning, AThirdMeaningToo }
    public enum Words { None, WithoutAMeaning, WithTheMeaning, WithTheOtherMeaning, WithAThirdMeaning, All }

    private FwDataMiniLcmApi _api = null!;
    private PartOfSpeech[] _partsOfSpeech = null!;
    private IMoStratum _stratum = null!;
    private T Create<T>() where T : class => _api.Cache.ServiceLocator.GetInstance<T>();

    public async Task InitializeAsync()
    {
        _api = fixture.NewProjectApi("grammatical-info-in-merges", "en", "en");
        _partsOfSpeech = [await PartOfSpeech("noun"), await PartOfSpeech("verb"), await PartOfSpeech("adjective")];
        _api.Do(() =>
        {
            var morphology = _api.Cache.LangProject.MorphologicalDataOA;
            morphology.StrataOS.Add(_stratum = Create<IMoStratumFactory>().Create());
        });

        Task<PartOfSpeech> PartOfSpeech(string name) => _api.CreatePartOfSpeech(new() { Id = Guid.NewGuid(), Name = { { "en", name } } });
    }

    public Task DisposeAsync() => Task.CompletedTask;

    /// <summary>A meaning without a part of speech has no info when it is old, and empty info when it was made here or in FieldWorks</summary>
    public static TheoryData<Merge, bool, bool> Merges
    {
        get
        {
            var data = new TheoryData<Merge, bool, bool>();
            foreach (var hasEmptyInfo in new[] { false, true })
            foreach (var merge in Enum.GetValues<Merge>())
            {
                data.Add(merge, false, hasEmptyInfo);
                if (merge is not Merge.Words) data.Add(merge, true, hasEmptyInfo);
            }
            return data;
        }
    }

    [Theory]
    [MemberData(nameof(Merges))]
    public async Task NoInfoIsLostRepeatedOrLeftBehind(Merge merge, bool chooseThatOfTheSource, bool hasEmptyInfo)
    {
        using var scope = new AssertionScope();
        foreach (var infos in Enum.GetValues<Infos>())
        foreach (var usedBy in Enum.GetValues<UsedBy>())
        foreach (var words in Enum.GetValues<Words>())
        // Which of two equal ones LibLCM deletes depends on their random ids
        for (var i = 0; i < 3; i++)
        {
            var name = $"{infos}, {usedBy}, words: {words}";
            var data = await Data.Create(this, infos, usedBy, words, hasEmptyInfo);
            var control = await Data.Create(this, infos, usedBy, words, hasEmptyInfo);
            var (ofSource, ofTarget) = (data.Source.MorphoSyntaxAnalysisRA?.GetPartOfSpeechId(), data.Target.MorphoSyntaxAnalysisRA?.GetPartOfSpeechId());
            var chosen = chooseThatOfTheSource ? ofSource ?? ofTarget : ofTarget ?? ofSource;
            string? controlFailure = null;
            if (merge is Merge.MeaningsOfOneWord) foreach (var each in new[] { data, control }) each.MoveSourceToTarget();
            try
            {
                await Run(merge, data, chosen);
            }
            catch (Exception e)
            {
                scope.AddPreFormattedFailure($"{name}: {e.GetType().Name} {e.Message}");
                continue;
            }
            try
            {
                _api.Do(() => FlexMerge(merge, control, chosen));
            }
            catch (Exception e)
            {
                controlFailure = e.Message;
            }

            data.Check(name, merge, chosen, scope);
            if (controlFailure is not null) continue;
            var expected = control.State();
            // LibLCM gives a meaning that moves unused info with another stratum, and its own stratum is lost. We keep both
            if (merge is Merge.MeaningsOfTwoWords && infos is Infos.OtherStratum && usedBy is UsedBy.OnlyTheSource && words is Words.None)
                expected = "adjective x1, noun x0, noun x1";
            if (data.State() != expected) scope.AddPreFormattedFailure($"{name}: {data.State()} instead of {expected}");
        }
    }

    private async Task Run(Merge merge, Data data, Guid? chosen)
    {
        var (source, target) = ((await _api.GetEntry(data.SourceWord.Guid))!, (await _api.GetEntry(data.TargetWord.Guid))!);
        var result = target.Copy();
        var sense = result.Senses.Single(s => s.Id == data.Target.Guid);
        sense.PartOfSpeechId = chosen;
        if (merge is Merge.Words) await _api.MergeEntries(source, target, target.Copy());
        else if (merge is Merge.WordsAndMeanings) await _api.MergeEntries(source, target, result, new Dictionary<Guid, Guid> { [data.Source.Guid] = data.Target.Guid });
        else await _api.CombineSenses(data.Source.Guid, data.Target.Guid, sense);
    }

    private static void FlexMerge(Merge merge, Data data, Guid? chosen)
    {
        if (merge is Merge.Words or Merge.WordsAndMeanings) data.TargetWord.MergeObject(data.SourceWord, true);
        // LibLCM only takes the info along with Insert: Add leaves it in the old word
        if (merge is Merge.MeaningsOfTwoWords) data.TargetWord.SensesOS.Insert(data.TargetWord.SensesOS.Count, data.Source);
        if (merge is Merge.Words) return;
        // MergeObject keeps the info of the target, also when it is empty, so the choice is made before
        if (data.Target.MorphoSyntaxAnalysisRA?.GetPartOfSpeechId() != chosen) data.Target.MorphoSyntaxAnalysisRA = data.Source.MorphoSyntaxAnalysisRA;
        data.Target.MergeObject(data.Source, true);
    }

    private sealed class Data
    {
        public required ILexEntry SourceWord, TargetWord;
        public required ILexSense Source, Target, SourceThird, TargetThird;
        private readonly List<(IWfiMorphBundle Word, ILexSense? Sense, string Info, bool OfSource, bool IsThatOfItsSense)> _words = [];
        private IMoMorphSynAnalysis[] _unused = [];
        private bool _sourceHadInfo;

        public static async Task<Data> Create(GrammaticalInfoInMergesTests test, Infos infos, UsedBy usedBy, Words words, bool hasEmptyInfo)
        {
            var (source, target) = (await Word("source"), await Word("target"));
            Data data = null!;
            test._api.Do(() =>
            {
                data = new()
                {
                    SourceWord = Lex(source), TargetWord = Lex(target),
                    Source = Lex(source).SensesOS[0], SourceThird = Lex(source).SensesOS[1],
                    Target = Lex(target).SensesOS[0], TargetThird = Lex(target).SensesOS[1],
                };
                if (!hasEmptyInfo) foreach (var sense in new[] { data.Source, data.Target }) sense.MorphoSyntaxAnalysisRA = null;
                data.SourceThird.MorphoSyntaxAnalysisRA = Info(data.SourceWord, 2, false);
                data.TargetThird.MorphoSyntaxAnalysisRA = Info(data.TargetWord, 2, false);
                var ofSource = infos is Infos.OnlyOfTarget or Infos.None ? null : Info(data.SourceWord, infos is Infos.Different ? 1 : 0, infos is Infos.OtherStratum);
                var ofTarget = infos is Infos.OnlyOfSource or Infos.None ? null : Info(data.TargetWord, 0, false);
                if (usedBy is UsedBy.BothMeanings or UsedBy.OnlyTheSource or UsedBy.AThirdMeaningToo) data.Source.MorphoSyntaxAnalysisRA = ofSource;
                if (usedBy is UsedBy.BothMeanings or UsedBy.OnlyTheTarget or UsedBy.AThirdMeaningToo) data.Target.MorphoSyntaxAnalysisRA = ofTarget;
                if (usedBy is UsedBy.AThirdMeaningToo && ofSource is not null) data.SourceThird.MorphoSyntaxAnalysisRA = ofSource;
                if (usedBy is UsedBy.AThirdMeaningToo && ofTarget is not null) data.TargetThird.MorphoSyntaxAnalysisRA = ofTarget;
                foreach (var info in new[] { ofSource, ofTarget }.OfType<IMoStemMsa>())
                {
                    var isSource = info == ofSource;
                    // Two of each: LibLCM takes the first one along
                    for (var i = 0; i < 2; i++)
                    {
                        if (words is Words.WithoutAMeaning or Words.All) data.AddWord(test, info, null, isSource);
                        if (words is Words.WithTheMeaning or Words.All) data.AddWord(test, info, isSource ? data.Source : data.Target, isSource);
                        if (words is Words.WithTheOtherMeaning or Words.All) data.AddWord(test, info, isSource ? data.Target : data.Source, isSource);
                        if (words is Words.WithAThirdMeaning or Words.All) data.AddWord(test, info, isSource ? data.SourceThird : data.TargetThird, isSource);
                    }
                }
            });
            data._unused = [.. data.SourceWord.MorphoSyntaxAnalysesOC.Concat(data.TargetWord.MorphoSyntaxAnalysesOC).Where(i => !i.ReferringObjects.Any())];
            data._sourceHadInfo = data.Source.MorphoSyntaxAnalysisRA is not null;
            return data;

            Task<Entry> Word(string form) => test._api.CreateEntry(new() { Id = Guid.NewGuid(), LexemeForm = { { "en", $"{form} {Guid.NewGuid()}" } }, Senses = [Sense(), Sense()] });
            Sense Sense() => new() { Id = Guid.NewGuid(), Gloss = { { "en", "gloss" } } };
            ILexEntry Lex(Entry entry) => test._api.EntriesRepository.GetObject(entry.Id);

            IMoStemMsa Info(ILexEntry entry, int partOfSpeech, bool hasStratum)
            {
                var info = test.Create<IMoStemMsaFactory>().Create();
                entry.MorphoSyntaxAnalysesOC.Add(info);
                info.PartOfSpeechRA = test.Create<IPartOfSpeechRepository>().GetObject(test._partsOfSpeech[partOfSpeech].Id);
                if (hasStratum) info.StratumRA = test._stratum;
                return info;
            }
        }

        private void AddWord(GrammaticalInfoInMergesTests test, IMoStemMsa info, ILexSense? sense, bool isSource)
        {
            var word = test.Create<IWfiWordformFactory>().Create();
            var analysis = test.Create<IWfiAnalysisFactory>().Create();
            word.AnalysesOC.Add(analysis);
            var bundle = test.Create<IWfiMorphBundleFactory>().Create();
            analysis.MorphBundlesOS.Add(bundle);
            bundle.MorphRA = (isSource ? SourceWord : TargetWord).LexemeFormOA;
            bundle.MsaRA = info;
            bundle.SenseRA = sense;
            _words.Add((bundle, sense, Describe(info), isSource, sense?.MorphoSyntaxAnalysisRA == info));
        }

        /// <summary>As if the two meanings had always been in one word</summary>
        public void MoveSourceToTarget()
        {
            var cache = TargetWord.Cache;
            NonUndoableUnitOfWorkHelper.Do(cache.ActionHandlerAccessor, () =>
            {
                foreach (var info in SourceWord.MorphoSyntaxAnalysesOC.ToArray()) TargetWord.MorphoSyntaxAnalysesOC.Add(info);
                foreach (var sense in new[] { Source, SourceThird }) TargetWord.SensesOS.Add(sense);
            });
        }

        /// <summary>Without the stratum, which LibLCM doesn't compare</summary>
        private static string Describe(IMoMorphSynAnalysis? info) =>
            info?.GetPartOfSpeech()?.Name.get_String(info.Cache.DefaultAnalWs).Text ?? "none";

        /// <summary>
        /// All info of the word that stays, with how many meanings have it. Not what only words name: LibLCM gives some of them that of their
        /// meaning, depending on which of two equal ones it deletes, and then deletes theirs. We keep it.
        /// </summary>
        public string State() => string.Join(", ", TargetWord.MorphoSyntaxAnalysesOC.Where(info => _unused.Contains(info) || info.ReferringObjects.OfType<ILexSense>().Any())
            .Select(info => $"{Describe(info)} x{TargetWord.AllSenses.Count(s => s.MorphoSyntaxAnalysisRA == info)}").Order());

        public void Check(string name, Merge merge, Guid? chosen, AssertionScope scope)
        {
            var isCombined = merge is not Merge.Words;
            var ofMeaning = Target.MorphoSyntaxAnalysisRA;
            if (isCombined && ofMeaning?.GetPartOfSpeechId() != (chosen ?? ofMeaning?.GetPartOfSpeechId())) Fail("the meaning has another part of speech");
            foreach (var (word, sense, info, ofSource, isThatOfItsSense) in _words)
            {
                var now = word.MsaRA;
                var kind = $"a word with info of the {(ofSource ? "source" : "target")} and {(sense is null ? "no meaning" : sense == Source ? "the source" : sense == Target ? "the target" : "a third meaning")}";
                if (now is null) Fail($"{kind} lost it");
                else if (isThatOfItsSense && now != word.SenseRA?.MorphoSyntaxAnalysisRA) Fail($"{kind} doesn't follow its meaning");
                else if (Describe(now) != info && !(isCombined && (now == ofMeaning || now == word.SenseRA?.MorphoSyntaxAnalysisRA))) Fail($"{kind} has {Describe(now)} instead of {info}");
                if (word.SenseRA != (isCombined && sense == Source ? Target : sense)) Fail($"{kind} has another meaning");
                if (merge is Merge.MeaningsOfTwoWords && ofSource && sense == Source)
                {
                    if (_sourceHadInfo && now?.Owner != TargetWord) Fail($"{kind} has info of the old word");
                    if (word.MorphRA?.Owner != TargetWord) Fail($"{kind} has a form of the old word");
                }
            }
            var remaining = TargetWord.MorphoSyntaxAnalysesOC.ToArray();
            foreach (var info in remaining.Where(i => !_unused.Contains(i) && !i.ReferringObjects.Any(o => o is ILexSense or IWfiMorphBundle))) Fail($"nothing uses {Describe(info)}");
            if (merge is Merge.Words or Merge.WordsAndMeanings)
                foreach (var same in remaining.GroupBy(Describe).Where(g => g.Count() > 1)) Fail($"{same.Key} is there {same.Count()} times");
            foreach (var sense in TargetWord.AllSenses.Where(s => s.MorphoSyntaxAnalysisRA is { } info && info.Owner != TargetWord)) Fail("a meaning has info of another word");

            void Fail(string what) => scope.AddPreFormattedFailure($"{name}: {what}");
        }
    }
}
