using FluentAssertions.Execution;
using FwDataMiniLcmBridge.Api;
using FwDataMiniLcmBridge.Tests.Fixtures;
using MiniLcm.Models;
using SIL.LCModel;
using SIL.LCModel.DomainServices;
using SIL.LCModel.Infrastructure;

namespace FwDataMiniLcmBridge.Tests.MiniLcmTests;

/// <summary>
/// Changing a part of speech must not take more grammatical info from words in texts than FieldWorks' own way of doing it, which is the control.
/// </summary>
[Collection(ProjectLoaderFixture.Name)]
public class GrammaticalInfoOfWordsTests(ProjectLoaderFixture fixture) : IAsyncLifetime
{
    /// <summary>Who has the same info as the meaning that changes</summary>
    [Flags]
    public enum SharedWith { Nobody = 0, MeaningOfTheEntry = 1, MeaningOfAnotherEntry = 2 }
    public enum NewPartOfSpeech { New, ThatOfAnotherMeaning, ThatOfTheWords, None }
    /// <summary>The meanings of the words that name info that no meaning uses</summary>
    [Flags]
    public enum Words { None = 0, TheMeaning = 1, MeaningOfTheEntry = 2, MeaningOfAnotherEntry = 4, NoMeaning = 8, All = 15 }

    private FwDataMiniLcmApi _api = null!;
    private PartOfSpeech[] _partsOfSpeech = null!;
    private T Get<T>() where T : class => _api.Cache.ServiceLocator.GetInstance<T>();
    private void Do(Action action) => NonUndoableUnitOfWorkHelper.Do(_api.Cache.ActionHandlerAccessor, action);
    private IPartOfSpeech Pos(int index) => Get<IPartOfSpeechRepository>().GetObject(_partsOfSpeech[index].Id);

    public async Task InitializeAsync()
    {
        _api = fixture.NewProjectApi("grammatical-info-of-words", "en", "en");
        _partsOfSpeech = [await Create("shared"), await Create("of another meaning"), await Create("of words"), await Create("new")];

        Task<PartOfSpeech> Create(string name) => _api.CreatePartOfSpeech(new() { Id = Guid.NewGuid(), Name = { { "en", name } } });
    }

    public Task DisposeAsync()
    {
        _api.Dispose();
        return Task.CompletedTask;
    }

    [Theory]
    [InlineData(SharedWith.Nobody, NewPartOfSpeech.New)]
    [InlineData(SharedWith.Nobody, NewPartOfSpeech.ThatOfAnotherMeaning)]
    [InlineData(SharedWith.Nobody, NewPartOfSpeech.ThatOfTheWords)]
    [InlineData(SharedWith.Nobody, NewPartOfSpeech.None)]
    [InlineData(SharedWith.MeaningOfTheEntry, NewPartOfSpeech.New)]
    [InlineData(SharedWith.MeaningOfTheEntry, NewPartOfSpeech.ThatOfAnotherMeaning)]
    [InlineData(SharedWith.MeaningOfTheEntry, NewPartOfSpeech.ThatOfTheWords)]
    [InlineData(SharedWith.MeaningOfTheEntry, NewPartOfSpeech.None)]
    [InlineData(SharedWith.MeaningOfAnotherEntry, NewPartOfSpeech.New)]
    [InlineData(SharedWith.MeaningOfAnotherEntry, NewPartOfSpeech.ThatOfAnotherMeaning)]
    [InlineData(SharedWith.MeaningOfAnotherEntry, NewPartOfSpeech.ThatOfTheWords)]
    [InlineData(SharedWith.MeaningOfAnotherEntry, NewPartOfSpeech.None)]
    [InlineData(SharedWith.MeaningOfTheEntry | SharedWith.MeaningOfAnotherEntry, NewPartOfSpeech.New)]
    [InlineData(SharedWith.MeaningOfTheEntry | SharedWith.MeaningOfAnotherEntry, NewPartOfSpeech.ThatOfAnotherMeaning)]
    [InlineData(SharedWith.MeaningOfTheEntry | SharedWith.MeaningOfAnotherEntry, NewPartOfSpeech.ThatOfTheWords)]
    [InlineData(SharedWith.MeaningOfTheEntry | SharedWith.MeaningOfAnotherEntry, NewPartOfSpeech.None)]
    public async Task WordsLoseNoMoreThanInFieldWorks(SharedWith sharedWith, NewPartOfSpeech newPos)
    {
        var pos = newPos switch { NewPartOfSpeech.New => 3, NewPartOfSpeech.ThatOfAnotherMeaning => 1, NewPartOfSpeech.ThatOfTheWords => 2, _ => (int?)null };
        using var scope = new AssertionScope();
        for (var words = Words.None; words <= Words.All; words++)
        {
            var data = await Data.Create(this, sharedWith, words);
            var control = await Data.Create(this, sharedWith, words);

            await _api.SetSensePartOfSpeech(data.Changed.Guid, pos is { } index ? _partsOfSpeech[index].Id : null);
            Do(() => control.Changed.SandboxMSA = SandboxGenericMSA.Create(control.Changed.GetDesiredMsaType(), pos is { } i ? Pos(i) : null));

            var ofControl = control.Problems().Select(p => p.Name).ToHashSet();
            foreach (var (name, problem) in data.Problems().Distinct().Where(p => !ofControl.Contains(p.Name))) scope.AddPreFormattedFailure($"words: {words}: {name} {problem}, not in FieldWorks");
        }
    }

    private sealed class Data
    {
        public required ILexSense Changed;
        private readonly List<(IWfiMorphBundle Word, ILexSense? Sense, string Info, string Name)> _words = [];
        private readonly List<(ILexSense Sense, string Info, string Name)> _others = [];

        public static async Task<Data> Create(GrammaticalInfoOfWordsTests test, SharedWith sharedWith, Words words)
        {
            var (entry, anotherEntry) = (await Entry(3), await Entry(1));
            Data data = null!;
            test.Do(() =>
            {
                var senses = test._api.EntriesRepository.GetObject(entry.Id).SensesOS;
                var foreign = test._api.EntriesRepository.GetObject(anotherEntry.Id).SensesOS[0];
                foreach (var sense in senses.Append(foreign)) sense.MorphoSyntaxAnalysisRA = null;
                var (shared, ofAnother, ofWords) = (Info(0), Info(1), Info(2));
                data = new() { Changed = senses[0] };
                senses[0].MorphoSyntaxAnalysisRA = shared;
                senses[1].MorphoSyntaxAnalysisRA = sharedWith.HasFlag(SharedWith.MeaningOfTheEntry) ? shared : ofAnother;
                senses[2].MorphoSyntaxAnalysisRA = ofAnother;
                // LibLCM leaves the info there when a subsense moves
                if (sharedWith.HasFlag(SharedWith.MeaningOfAnotherEntry)) foreign.MorphoSyntaxAnalysisRA = shared;
                foreach (var (sense, name) in new[] { (senses[1], "a meaning of the entry"), (foreign, "a meaning of another entry") })
                    data._others.Add((sense, Describe(sense.MorphoSyntaxAnalysisRA), name));

                // Two of each, because LibLCM can delete the info when the first one gets another
                for (var i = 0; i < 2; i++)
                {
                    foreach (var (kind, sense) in new[] { (Words.TheMeaning, senses[0]), (Words.MeaningOfTheEntry, senses[1]), (Words.MeaningOfAnotherEntry, foreign), (Words.NoMeaning, null) })
                    {
                        data.AddWord(test, shared, sense, $"a word with {kind} and the shared info");
                        if (words.HasFlag(kind)) data.AddWord(test, ofWords, sense, $"a word with {kind} and its own info");
                    }
                }

                IMoStemMsa Info(int partOfSpeech)
                {
                    var created = test.Get<IMoStemMsaFactory>().Create();
                    senses[0].Entry.MorphoSyntaxAnalysesOC.Add(created);
                    created.PartOfSpeechRA = test.Pos(partOfSpeech);
                    return created;
                }
            });
            return data;

            Task<Entry> Entry(int senses) => test._api.CreateEntry(new()
            {
                Id = Guid.NewGuid(), LexemeForm = { { "en", $"entry {Guid.NewGuid()}" } },
                Senses = [.. Enumerable.Range(0, senses).Select(_ => new Sense { Id = Guid.NewGuid(), Gloss = { { "en", "gloss" } } })],
            });
        }

        private void AddWord(GrammaticalInfoOfWordsTests test, IMoStemMsa info, ILexSense? sense, string name)
        {
            var word = test.Get<IWfiWordformFactory>().Create();
            var analysis = test.Get<IWfiAnalysisFactory>().Create();
            word.AnalysesOC.Add(analysis);
            var bundle = test.Get<IWfiMorphBundleFactory>().Create();
            analysis.MorphBundlesOS.Add(bundle);
            (bundle.MsaRA, bundle.SenseRA) = (info, sense);
            _words.Add((bundle, sense, Describe(info), name));
        }

        private static string Describe(IMoMorphSynAnalysis? info) =>
            info is null ? "none" : info.GetPartOfSpeech()?.Name.get_String(info.Cache.DefaultAnalWs).Text ?? "empty";

        public IEnumerable<(string Name, string Problem)> Problems()
        {
            foreach (var (sense, info, name) in _others)
                if (Describe(sense.MorphoSyntaxAnalysisRA) != info) yield return (name, "has another part of speech");
            foreach (var (word, sense, info, name) in _words)
            {
                if (word.SenseRA != sense) yield return ($"the meaning of {name}", "changed");
                if (word.MsaRA is null) yield return (name, "lost it");
                // LibLCM gives all words with a meaning the info that the meaning gets
                else if (Describe(word.MsaRA) != info && !(word.SenseRA == Changed && word.MsaRA == Changed.MorphoSyntaxAnalysisRA)) yield return (name, $"has {Describe(word.MsaRA)}");
            }
        }
    }
}
