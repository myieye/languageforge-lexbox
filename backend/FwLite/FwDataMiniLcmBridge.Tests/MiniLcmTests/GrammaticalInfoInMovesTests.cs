using FluentAssertions.Execution;
using FwDataMiniLcmBridge.Api;
using FwDataMiniLcmBridge.Tests.Fixtures;
using MiniLcm.Models;
using MiniLcm.SyncHelpers;
using SIL.LCModel;
using SIL.LCModel.Infrastructure;

namespace FwDataMiniLcmBridge.Tests.MiniLcmTests;

/// <summary>
/// Every small case of the grammatical info of a meaning that moves to another word. LibLCM's own move of the same data is the control.
/// </summary>
[Collection(ProjectLoaderFixture.Name)]
public class GrammaticalInfoInMovesTests(ProjectLoaderFixture fixture) : IAsyncLifetime
{
    /// <summary>What the meaning that moves has, and who else in its old word has the same</summary>
    public enum Users { OnlyTheMeaning, AnotherMeaningToo, OnlyAnotherMeaning, NoMeaning, TheMeaningHasNone }
    /// <summary>What the other word has already</summary>
    public enum Existing { Nothing, EqualUsed, EqualUnused, EqualNamedByWords, OtherStratumUsed, OtherStratumUnused, Different }
    /// <summary>The meaning of the words in texts that name the info</summary>
    public enum Words { None, WithoutAMeaning, WithTheMeaning, WithAnotherMeaning, WithTheMeaningAndWithoutOne, WithTheMeaningAndAnother, All }

    private FwDataMiniLcmApi _api = null!;
    private PartOfSpeech[] _partsOfSpeech = null!;
    private IMoStratum _stratum = null!;
    private T Create<T>() where T : class => _api.Cache.ServiceLocator.GetInstance<T>();
    private void Do(Action action) => NonUndoableUnitOfWorkHelper.Do(_api.Cache.ActionHandlerAccessor, action);

    public async Task InitializeAsync()
    {
        _api = fixture.NewProjectApi("grammatical-info-in-moves", "en", "en");
        _partsOfSpeech = [await PartOfSpeech("noun"), await PartOfSpeech("verb"), await PartOfSpeech("adjective")];
        Do(() => _api.Cache.LangProject.MorphologicalDataOA.StrataOS.Add(_stratum = Create<IMoStratumFactory>().Create()));

        Task<PartOfSpeech> PartOfSpeech(string name) => _api.CreatePartOfSpeech(new() { Id = Guid.NewGuid(), Name = { { "en", name } } });
    }

    public Task DisposeAsync() => Task.CompletedTask;

    [Theory]
    [InlineData(Users.OnlyTheMeaning, false)]
    [InlineData(Users.OnlyTheMeaning, true)]
    [InlineData(Users.AnotherMeaningToo, false)]
    [InlineData(Users.AnotherMeaningToo, true)]
    [InlineData(Users.OnlyAnotherMeaning, false)]
    [InlineData(Users.OnlyAnotherMeaning, true)]
    [InlineData(Users.NoMeaning, false)]
    [InlineData(Users.NoMeaning, true)]
    [InlineData(Users.TheMeaningHasNone, false)]
    [InlineData(Users.TheMeaningHasNone, true)]
    public async Task NoInfoIsLost(Users users, bool isSubsense)
    {
        using var scope = new AssertionScope();
        // LibLCM takes unused info with another stratum for equal, and that one is lost. Another branch no longer lets it compare them (#292)
        foreach (var existing in Enum.GetValues<Existing>().Where(e => e is not Existing.OtherStratumUnused))
        foreach (var words in Enum.GetValues<Words>())
        foreach (var hasStratum in new[] { false, true })
        // LibLCM clears words that use a form of another word
        foreach (var inVariant in new[] { false, true })
        {
            var name = $"{existing}, words: {words}{(hasStratum ? ", with a stratum" : "")}{(inVariant ? ", in a variant" : "")}";
            var data = await Data.Create(this, users, existing, words, hasStratum, isSubsense, inVariant);
            var control = await Data.Create(this, users, existing, words, hasStratum, isSubsense, inVariant);
            await _api.MoveSense(data.Target.Guid, data.Moved.Guid, new BetweenPosition(null, null), MoveKind.Reparent);
            Do(() =>
            {
                if (isSubsense) control.Source.SensesOS.Add(control.Moved);
                control.Target.SensesOS.Insert(control.Target.SensesOS.Count, control.Moved);
            });

            var problems = data.Problems().ToArray();
            var ofControl = control.Problems().ToArray();
            foreach (var problem in problems) scope.AddPreFormattedFailure($"{name}: {problem}{(ofControl.Contains(problem) ? " (LibLCM too)" : "")}");
        }
    }

    /// <summary>LibLCM leaves the info of a subsense that moves in the old word. When it deletes info, it doesn't look for meanings of other words that use it.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AMeaningOfAnotherWordKeepsItsInfo(bool isOfTheNewWord)
    {
        var data = await Data.Create(this, Users.OnlyTheMeaning, Existing.Different, Words.None, false, false, false);
        IMoMorphSynAnalysis info = null!;
        Do(() =>
        {
            info = Create<IMoStemMsaFactory>().Create();
            (isOfTheNewWord ? data.Target : data.Source).MorphoSyntaxAnalysesOC.Add(info);
            ((IMoStemMsa)info).PartOfSpeechRA = Create<IPartOfSpeechRepository>().GetObject(_partsOfSpeech[2].Id);
            (isOfTheNewWord ? data.Third : data.OfTarget).MorphoSyntaxAnalysisRA = info;
            data.AddWord(this, (IMoStemMsa)info, data.Moved, true);
        });

        await _api.MoveSense(data.Target.Guid, data.Moved.Guid, new BetweenPosition(null, null), MoveKind.Reparent);

        var other = isOfTheNewWord ? data.Third : data.OfTarget;
        other.MorphoSyntaxAnalysisRA.Should().BeSameAs(info);
        info.Owner.Should().BeSameAs(other.Entry);
    }

    private sealed class Data
    {
        public required ILexEntry Source, Target;
        public required ILexSense Moved, Third, OfTarget;
        public required IMoForm? VariantForm;
        private readonly List<(IWfiMorphBundle Word, ILexSense? Sense, string Info, bool OfSource, IMoForm? Form)> _words = [];
        private (ILexSense Sense, string Info)[] _senses = [];
        private string[] _ofSource = [], _ofTarget = [];

        public static async Task<Data> Create(GrammaticalInfoInMovesTests test, Users users, Existing existing, Words words, bool hasStratum, bool isSubsense, bool inVariant)
        {
            var (source, target, variant) = (await Word("source", 2), await Word("target", 1), inVariant ? await Word("variant", 0) : null);
            Data data = null!;
            test.Do(() =>
            {
                var (s, t) = (test._api.EntriesRepository.GetObject(source.Id), test._api.EntriesRepository.GetObject(target.Id));
                data = new() { Source = s, Target = t, VariantForm = variant is null ? null : test._api.EntriesRepository.GetObject(variant.Id).LexemeFormOA, Moved = s.SensesOS[0], Third = s.SensesOS[1], OfTarget = t.SensesOS[0] };
                if (isSubsense) data.Third.SensesOS.Add(data.Moved);
                foreach (var sense in new[] { data.Moved, data.Third, data.OfTarget }) sense.MorphoSyntaxAnalysisRA = null;
                var info = Info(s, 0, hasStratum);
                var other = Info(s, 2, false);
                data.Moved.MorphoSyntaxAnalysisRA = users is Users.TheMeaningHasNone ? null : users is Users.OnlyTheMeaning or Users.AnotherMeaningToo ? info : other;
                data.Third.MorphoSyntaxAnalysisRA = users is Users.OnlyAnotherMeaning or Users.AnotherMeaningToo ? info : users is Users.NoMeaning or Users.TheMeaningHasNone ? other : Info(s, 1, false);
                var there = existing is Existing.Nothing ? null : Info(t, existing is Existing.Different ? 1 : 0, existing is Existing.OtherStratumUsed or Existing.OtherStratumUnused ? !hasStratum : hasStratum);
                if (existing is Existing.EqualUsed or Existing.OtherStratumUsed or Existing.Different) data.OfTarget.MorphoSyntaxAnalysisRA = there;
                if (existing is Existing.EqualNamedByWords) data.AddWord(test, there!, null, false);
                // Two of each, because LibLCM can delete the info when the first one gets another
                for (var i = 0; i < 2; i++)
                {
                    if (words is Words.WithTheMeaning or Words.WithTheMeaningAndWithoutOne or Words.WithTheMeaningAndAnother or Words.All) data.AddWord(test, info, data.Moved, true);
                    if (words is Words.WithoutAMeaning or Words.WithTheMeaningAndWithoutOne or Words.All) data.AddWord(test, info, null, true);
                    if (words is Words.WithAnotherMeaning or Words.WithTheMeaningAndAnother or Words.All) data.AddWord(test, info, data.Third, true);
                }
                data._senses = [.. s.AllSenses.Concat(t.AllSenses).Select(sense => (sense, Describe(sense.MorphoSyntaxAnalysisRA)))];
                (data._ofSource, data._ofTarget) = (InfosOf(s), InfosOf(t));
            });
            return data;

            Task<Entry> Word(string form, int senses) => test._api.CreateEntry(new()
            {
                Id = Guid.NewGuid(), LexemeForm = { { "en", $"{form} {Guid.NewGuid()}" } },
                Senses = [.. Enumerable.Range(0, senses).Select(_ => new Sense { Id = Guid.NewGuid(), Gloss = { { "en", "gloss" } } })],
            });

            IMoStemMsa Info(ILexEntry entry, int partOfSpeech, bool withStratum)
            {
                var created = test.Create<IMoStemMsaFactory>().Create();
                entry.MorphoSyntaxAnalysesOC.Add(created);
                created.PartOfSpeechRA = test.Create<IPartOfSpeechRepository>().GetObject(test._partsOfSpeech[partOfSpeech].Id);
                if (withStratum) created.StratumRA = test._stratum;
                return created;
            }
        }

        public void AddWord(GrammaticalInfoInMovesTests test, IMoStemMsa info, ILexSense? sense, bool ofSource)
        {
            var word = test.Create<IWfiWordformFactory>().Create();
            var analysis = test.Create<IWfiAnalysisFactory>().Create();
            word.AnalysesOC.Add(analysis);
            var bundle = test.Create<IWfiMorphBundleFactory>().Create();
            analysis.MorphBundlesOS.Add(bundle);
            bundle.MorphRA = VariantForm ?? (ofSource ? Source : Target).LexemeFormOA;
            bundle.MsaRA = info;
            bundle.SenseRA = sense;
            _words.Add((bundle, sense, Describe(info), ofSource, bundle.MorphRA));
        }

        private static string Describe(IMoMorphSynAnalysis? info) => info is null
            ? "none"
            : (info.GetPartOfSpeech()?.Name.get_String(info.Cache.DefaultAnalWs).Text ?? "empty") + ((info as IMoStemMsa)?.StratumRA is null ? "" : " with a stratum");

        private static string[] InfosOf(ILexEntry entry) => [.. entry.MorphoSyntaxAnalysesOC.Select(Describe).Order()];

        public IEnumerable<string> Problems()
        {
            if (Moved.Entry != Target) yield return "it didn't move";
            foreach (var (sense, info) in _senses)
            {
                var now = sense.MorphoSyntaxAnalysisRA;
                var which = sense == Moved ? "the meaning" : sense == Third ? "the other meaning" : "the meaning of the other word";
                if (Describe(now) != info) yield return $"{which} has {Describe(now)} instead of {info}";
                if (now is not null && now.Owner != sense.Entry) yield return $"{which} has info of another word";
            }
            foreach (var (word, sense, info, ofSource, form) in _words)
            {
                var which = $"a word of the {(ofSource ? "old" : "other")} word, with {(sense is null ? "no meaning" : sense == Moved ? "the meaning" : "another meaning")},";
                if (word.SenseRA != sense) yield return $"{which} lost its meaning";
                if (word.MsaRA is null) yield return $"{which} lost its info";
                // LibLCM gives all words with a meaning that moves the info of it
                else if (Describe(word.MsaRA) != info && !(sense == Moved && word.MsaRA == Moved.MorphoSyntaxAnalysisRA)) yield return $"{which} has {Describe(word.MsaRA)} instead of {info}";
                if (sense == Moved && VariantForm is null ? word.MorphRA?.Owner != Target : word.MorphRA != form) yield return $"{which} has the wrong form";
                if (sense == Moved && Moved.MorphoSyntaxAnalysisRA is not null && word.MsaRA != Moved.MorphoSyntaxAnalysisRA) yield return $"{which} doesn't follow it";
            }
            foreach (var gone in InfosOf(Target).Aggregate(_ofTarget.ToList(), (left, info) => { left.Remove(info); return left; })) yield return $"the other word lost {gone}";
            var all = InfosOf(Source).Concat(InfosOf(Target)).ToHashSet();
            // A word follows its meaning, also to other info, so nothing may name its old one any more
            foreach (var gone in _ofSource.Except(all).Where(info => !_words.Any(w => w.Info == info) || _words.Any(w => w.Info == info && (w.Sense != Moved || Moved.MorphoSyntaxAnalysisRA is null)))) yield return $"{gone} is gone";
            foreach (var entry in new[] { Source, Target })
            foreach (var same in entry.MorphoSyntaxAnalysesOC.GroupBy(Describe).Where(g => g.Count() > 1)) yield return $"{same.Key} is there {same.Count()} times";
        }
    }
}
