using SyncChecks.Checks;

namespace SyncChecks.Simulator.RandomRuns;

/// <summary>Made-up histories, to check the rules that random plans are judged by. No product code runs.</summary>
public class ExpectedProjectTests
{
    private const string Entry1 = "LexEntry e1";
    private const string Entry2 = "LexEntry e2";
    private const string Sense1 = "LexSense s1";
    private const string Sense2 = "LexSense s2";
    private const string Example1 = "LexExampleSentence x1";
    private const string Noun = "PartOfSpeech p1";
    private static readonly Field Gloss = new(Sense1, FinalState.Gloss, "en");
    private static readonly Field PartOfSpeech = new(Sense1, FinalState.PartOfSpeech);

    private static readonly PlaceState Start = ExpectedProject.State(new HashSet<string> { Entry1, Entry2, Sense1, Sense2, Example1, Noun }, new Dictionary<Field, string?>
    {
        [Gloss] = "start",
        [PartOfSpeech] = Noun,
        [new(Sense1, Field.Owner)] = Entry1,
        [new(Sense1, ExpectedProject.Order)] = "1",
        [new(Sense2, Field.Owner)] = Entry1,
        [new(Sense2, ExpectedProject.Order)] = "2",
        [new(Example1, Field.Owner)] = Sense1,
        [new(Example1, ExpectedProject.Order)] = "1",
    });

    private readonly EditLog _log = new();
    private readonly Dictionary<int, HistoryPosition> _positions = [];

    [Fact]
    public void TheLaterEditWins_WhoeverMadeItFirst()
    {
        At(2, () => _log.SetValue("a", App.FwLite, Gloss, "later"));
        At(1, () => _log.SetValue("b", App.FwLite, Gloss, "earlier"));

        Result().Values[Gloss].Should().Be("later");
    }

    [Fact]
    public void ADelete_TakesTheContentsAndReferencesWithIt()
    {
        At(1, () => _log.Delete("a", App.FwLite, Noun));
        At(3, () => _log.SetValue("b", App.FwLite, Gloss, "too late"));
        Result().Values.Should().NotContainKey(PartOfSpeech);

        At(2, () => _log.Delete("a", App.FwLite, Entry1));
        Result().Objects.Should().Equal(Entry2);
    }

    [Theory]
    [InlineData(1, true)]
    [InlineData(3, false)]
    public void AMovedSense_OnlySurvivesIfItMovedBeforeTheDelete(int time, bool survives)
    {
        At(2, () => _log.Delete("a", App.FwLite, Entry1));
        At(time, () => _log.SetValue("b", App.FwLite, new(Sense1, Field.Owner), Entry2));

        Result().Objects.Contains(Sense1).Should().Be(survives);
        Result().Objects.Contains(Example1).Should().Be(survives);
    }

    [Fact]
    public void ARestoredObject_HasWhatItWasRestoredWith_AndTheSecondRestoreDoesNothing()
    {
        At(1, () => _log.Delete("a", App.FwLite, Sense1));
        At(2, () => _log.SetValue("b", App.FwLite, Gloss, "while it is deleted"));
        Restore(3, "restored");
        Restore(4, "restored again");

        Result().Values[Gloss].Should().Be("restored");
        Result().Values.Should().NotContainKey(PartOfSpeech, "it was restored without one");
        Result().Objects.Should().NotContain(Example1, "nobody restored that");

        void Restore(int time, string text) => At(time, () =>
        {
            _log.Create("a", App.FwLite, Sense1);
            _log.SetValue("a", App.FwLite, new(Sense1, Field.Owner), Entry1);
            _log.SetValue("a", App.FwLite, new(Sense1, ExpectedProject.Order), "1");
            _log.SetValue("a", App.FwLite, Gloss, text);
        });
    }

    [Fact]
    public void AnEntry_CantBePartOfItself()
    {
        Link(1, whole: Entry1, part: Entry2);
        Link(2, whole: Entry2, part: Entry1);
        Link(3, whole: Entry1, part: Entry2);

        Result().Objects.Where(name => name.StartsWith("LexEntryRef")).Should().Equal(LinkName(1));

        static string LinkName(int number) => $"LexEntryRef {new Guid(number, 0, 0, new byte[8])}";

        void Link(int time, string whole, string part) => At(time, () =>
        {
            var name = LinkName(time);
            _log.Create("a", App.FwLite, name);
            _log.SetValue("a", App.FwLite, new(name, Field.Owner), whole);
            _log.SetValue("a", App.FwLite, new(name, ExpectedProject.ComponentEntry), part);
            _log.SetValue("a", App.FwLite, new(name, ExpectedProject.Order), "1");
        });
    }

    [Fact]
    public void EveryDifferenceIsFound()
    {
        At(1, () => _log.SetValue("a", App.FwLite, Gloss, "first"));
        At(2, () => _log.SetValue("a", App.FwLite, Gloss, "second"));
        var expected = Result();

        Compare(expected).Should().BeEmpty();
        Compare(expected with { Values = new Dictionary<Field, string?>(expected.Values) { [Gloss] = "first" } }).Should().Equal(new Finding(FindingKind.Reverted, "LexSense.Gloss"));
        Compare(expected with { Values = new Dictionary<Field, string?>(expected.Values) { [Gloss] = "start" } }).Should().Equal(new Finding(FindingKind.LostEdit, "LexSense.Gloss"));
        Compare(expected with { Objects = expected.Objects.Except([Example1]).ToHashSet() }).Should().Equal(new Finding(FindingKind.LostEdit, "LexExampleSentence"));
        Compare(expected with { Objects = expected.Objects.Append("LexEntry e3").ToHashSet() }).Should().Equal(new Finding(FindingKind.CameBack, "LexEntry"));
        Compare(expected with { Lists = new Dictionary<string, string[]>(expected.Lists) { [$"LexSense of {Entry1}"] = [Sense2, Sense1] } })
            .Should().Equal(new Finding(FindingKind.WrongOrder, "LexSense.(order)"));

        IReadOnlyList<Finding> Compare(PlaceState found) => ExpectedProject.Compare(expected, found, _log);
    }

    private void At(int second, Action edit)
    {
        var first = _log.Edits.Count + 1;
        edit();
        for (var number = first; number <= _log.Edits.Count; number++) _positions[number] = new(DateTimeOffset.UnixEpoch.AddSeconds(second), 0, Guid.Empty);
    }

    private PlaceState Result() => ExpectedProject.After(Start, _log, _positions);
}
