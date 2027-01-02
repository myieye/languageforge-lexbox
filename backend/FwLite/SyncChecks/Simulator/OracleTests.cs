using SyncChecks.Checks;
using static SyncChecks.Checks.FindingKind;

namespace SyncChecks.Simulator;

/// <summary>Made-up histories. The most important ones have a loss planted in them, which the oracle has to find.</summary>
public class OracleTests
{
    private const string Entry = "LexEntry 1";
    private const string OtherEntry = "LexEntry 2";
    private const string Sense = "LexSense 1";
    private static readonly Field Gloss = new(Sense, "Gloss", "en");
    private static readonly Field Definition = new(Sense, "Definition", "en");
    private static readonly Field Owner = new(Sense, Field.Owner);

    private readonly EditLog _log = new();
    private readonly PlaceState _start = new(
        new HashSet<string> { Entry, OtherEntry, Sense },
        new Dictionary<Field, string?> { [Gloss] = "original", [Owner] = Entry },
        new Dictionary<string, string[]> { [Entry] = ["1", "2", "3", "4"] });

    [Fact]
    public void NothingHappened() => Judge(_start).Should().BeEmpty();

    [Fact]
    public void AnEditThatArrived()
    {
        var text = _log.EnterText("a", App.FwLite, Gloss);
        Judge(With(Gloss, text)).Should().BeEmpty();
    }

    [Fact]
    public void AnEditThatDidNotArrive()
    {
        _log.EnterText("a", App.FwLite, Gloss);
        Judge(_start).Should().Equal(new Finding(LostEdit, "LexSense.Gloss"));
    }

    [Fact]
    public void AnEditThatArrivedInOnePlaceOnly()
    {
        var text = _log.EnterText("a", App.FwLite, Gloss);
        Judge(With(Gloss, text), _start).Should().BeEquivalentTo([new Finding(LostEdit, "LexSense.Gloss"), new Finding(Diverged, "LexSense.Gloss")]);
    }

    [Fact]
    public void AnEditOfAnEmptyFieldThatDidNotArrive()
    {
        _log.EnterText("a", App.FwLite, Definition);
        Judge(_start).Should().Equal(new Finding(LostEdit, "LexSense.Definition"));
    }

    [Fact]
    public void AClearedFieldThatIsBack()
    {
        _log.SetValue("a", App.FwLite, Gloss, null);
        Judge(With(Gloss, "")).Should().BeEmpty();
        Judge(_start).Should().Equal(new Finding(LostEdit, "LexSense.Gloss"));
    }

    [Fact]
    public void AValueNobodyEntered()
    {
        Judge(With(Gloss, "?")).Should().Equal(new Finding(UnexplainedValue, "LexSense.Gloss"));
        _log.EnterText("a", App.FwLite, Gloss);
        Judge(With(Gloss, "?")).Should().Equal(new Finding(UnexplainedValue, "LexSense.Gloss"));
    }

    [Fact]
    public void AReplacedValueThatIsBack_IsNoConflict_BecauseTheSecondAuthorKnewOfIt()
    {
        var first = _log.EnterText("a", App.FwLite, Gloss);
        _log.Synced("a", "hub");
        _log.Synced("b", "hub");
        var second = _log.EnterText("b", App.Flex, Gloss);
        Judge(With(Gloss, second)).Should().BeEmpty();
        Judge(With(Gloss, first)).Should().Equal(new Finding(Reverted, "LexSense.Gloss"));
    }

    [Fact]
    public void TwoEditsAtTheSameTime_OneLoses()
    {
        var first = _log.EnterText("a", App.FwLite, Gloss);
        var second = _log.EnterText("b", App.Flex, Gloss);
        Judge(With(Gloss, first)).Should().Equal(new Finding(OverwrittenByConflict, "LexSense.Gloss"));
        Judge(With(Gloss, second)).Should().Equal(new Finding(OverwrittenByConflict, "LexSense.Gloss"));
        Judge(_start).Should().Equal(new Finding(LostEdit, "LexSense.Gloss"));
    }

    [Fact]
    public void TwoEditsAtTheSameTime_TheWrongOneWins()
    {
        var fromFwLite = _log.EnterText("a", App.FwLite, Gloss);
        var fromFlex = _log.EnterText("b", App.Flex, Gloss);
        var oracle = new Oracle(_log, _start, mayWin: (winner, _) => winner.App == App.Flex);
        oracle.Judge(With(Gloss, fromFlex)).Should().Equal(new Finding(OverwrittenByConflict, "LexSense.Gloss"));
        oracle.Judge(With(Gloss, fromFwLite)).Should().BeEquivalentTo([new Finding(WrongWinner, "LexSense.Gloss"), new Finding(OverwrittenByConflict, "LexSense.Gloss")]);
    }

    [Fact]
    public void AnEditThatSettlesAConflict_ReplacesBothSides()
    {
        var first = _log.EnterText("a", App.FwLite, Gloss);
        _log.EnterText("b", App.FwLite, Gloss);
        _log.Synced("a", "hub");
        _log.Synced("b", "hub");
        var settled = _log.EnterText("b", App.FwLite, Gloss);
        Judge(With(Gloss, settled)).Should().BeEmpty();
        Judge(With(Gloss, first)).Should().Equal(new Finding(Reverted, "LexSense.Gloss"));
    }

    [Fact]
    public void WhatReachedTheHubLater_WasNotKnownToThoseWhoSyncedEarlier()
    {
        _log.Synced("b", "hub");
        _log.EnterText("a", App.FwLite, Gloss);
        _log.Synced("a", "hub");
        var second = _log.EnterText("b", App.FwLite, Gloss);
        Judge(With(Gloss, second)).Should().Equal(new Finding(OverwrittenByConflict, "LexSense.Gloss"));
    }

    [Fact]
    public void ADeletedObject()
    {
        _log.Delete("a", App.FwLite, Sense);
        Judge(Without(Sense)).Should().BeEmpty();
        Judge(_start).Should().Equal(new Finding(CameBack, "LexSense"));
    }

    [Fact]
    public void AnObjectNobodyDeletedThatIsGone() => Judge(Without(Sense)).Should().Equal(new Finding(LostEdit, "LexSense"));

    [Fact]
    public void AnObjectNobodyCreated() =>
        Judge(_start with { Objects = new HashSet<string>(_start.Objects) { "LexSense copy" } }).Should().Equal(new Finding(UnexplainedValue, "LexSense"));

    [Fact]
    public void ACreatedObject()
    {
        _log.Create("a", App.FwLite, "LexSense 2");
        Judge(_start with { Objects = new HashSet<string>(_start.Objects) { "LexSense 2" } }).Should().BeEmpty();
        Judge(_start).Should().Equal(new Finding(LostEdit, "LexSense"));
    }

    [Fact]
    public void ADeleteAndAnEditAtTheSameTime()
    {
        var text = _log.EnterText("a", App.FwLite, Gloss);
        _log.Delete("b", App.Flex, Sense);
        Judge(Without(Sense)).Should().Equal(new Finding(OverwrittenByDelete, "LexSense"));
        Judge(With(Gloss, text)).Should().BeEmpty();
        Judge(_start).Should().Equal(new Finding(LostEdit, "LexSense.Gloss"));
    }

    [Fact]
    public void ADeleteByOneWhoKnewOfTheEdit()
    {
        var text = _log.EnterText("a", App.FwLite, Gloss);
        _log.Synced("a", "hub");
        _log.Synced("b", "hub");
        _log.Delete("b", App.Flex, Sense);
        Judge(Without(Sense)).Should().BeEmpty();
        Judge(With(Gloss, text)).Should().Equal(new Finding(CameBack, "LexSense"));
    }

    [Fact]
    public void ADelete_ThatFlexUndoes_ForSomeoneWhoDidNotKnowOfTheEditFromFwLite()
    {
        _log.EnterText("a", App.FwLite, Definition);
        _log.Delete("b", App.FwLite, Sense);
        Judge(_start).Should().Equal(new Finding(LostEdit, "LexSense.Definition"));

        var inFlex = _log.EnterText("x", App.Flex, Gloss);
        Judge(With(Gloss, inFlex)).Should().Equal(new Finding(OverwrittenByDelete, "LexSense.Definition"));
        Judge(_start).Should().Contain(new Finding(LostEdit, "LexSense.Gloss"));
    }

    [Fact]
    public void ADelete_AndSomethingNewInTheObjectAtTheSameTime()
    {
        const string created = "LexExampleSentence new";
        var text = _log.EnterText("a", App.Flex, new(created, "Example"));
        _log.Create("a", App.Flex, created);
        _log.SetValue("a", App.Flex, new(created, Field.Owner), Sense);
        _log.Delete("b", App.Flex, Sense);
        var both = _start with
        {
            Objects = new HashSet<string>(_start.Objects) { created },
            Values = new Dictionary<Field, string?>(_start.Values) { [new(created, "Example")] = text, [new(created, Field.Owner)] = Sense },
        };

        Judge(both).Should().BeEmpty();
        // The text and where it was put
        Judge(Without(Sense)).Should().Equal(new Finding(OverwrittenByDelete, "LexSense", 2));
        Judge(_start).Should().Equal(new Finding(LostEdit, "LexExampleSentence"));
    }

    [Fact]
    public void ADeletedEntry_TakesItsSensesAlong()
    {
        _log.Delete("a", App.Flex, Entry, Sense);
        Judge(Without(Entry, Sense)).Should().BeEmpty();
        Judge(Without(Entry)).Should().Equal(new Finding(CameBack, "LexSense"));
        Judge(_start).Should().BeEquivalentTo([new Finding(CameBack, "LexEntry"), new Finding(CameBack, "LexSense")]);
    }

    [Fact]
    public void ADeletedEntry_WithAnEditInItsSense()
    {
        var text = _log.EnterText("a", App.Flex, Gloss);
        _log.Delete("b", App.Flex, Entry, Sense);
        Judge(With(Gloss, text)).Should().BeEmpty();
        Judge(_start).Should().Equal(new Finding(LostEdit, "LexSense.Gloss"));
        Judge(Without(Entry, Sense)).Should().Equal(new Finding(OverwrittenByDelete, "LexEntry"));
        Judge(Without(Sense)).Should().Equal(new Finding(LostEdit, "LexSense"));
    }

    [Fact]
    public void ADeletedEntry_AfterItsSenseWasMovedOut()
    {
        _log.SetValue("a", App.FwLite, Owner, OtherEntry);
        _log.Delete("b", App.FwLite, Entry, Sense);
        Judge(With(Owner, OtherEntry) with { Objects = _start.Objects.Except([Entry]).ToHashSet() }).Should().BeEmpty();
        Judge(Without(Entry, Sense)).Should().Equal(new Finding(OverwrittenByDelete, "LexEntry"));
    }

    [Fact]
    public void WhatAPlaceKnows_IsJudgedByWhatHasReachedIt()
    {
        var first = _log.EnterText("a", App.FwLite, Gloss);
        _log.Synced("a", "hub");
        var second = _log.EnterText("a", App.FwLite, Gloss);
        new Oracle(_log.KnownTo("hub"), _start).Judge(With(Gloss, first)).Should().BeEmpty();
        new Oracle(_log.KnownTo("hub"), _start).Judge(_start).Should().Equal(new Finding(LostEdit, "LexSense.Gloss"));
        Judge(With(Gloss, first)).Should().Equal(new Finding(Reverted, "LexSense.Gloss"));
        new Oracle(_log.KnownTo("a"), _start).Judge(With(Gloss, second)).Should().BeEmpty();
    }

    [Fact]
    public void AMove()
    {
        _log.SetValue("a", App.FwLite, Owner, OtherEntry);
        Judge(With(Owner, OtherEntry)).Should().BeEmpty();
        Judge(_start).Should().Equal(new Finding(LostEdit, "LexSense.(owner)"));
    }

    [Fact]
    public void OneReorder_HasOneRightResult()
    {
        _log.Reorder("a", App.FwLite, Entry, "1", ["2", "3", "4", "1"]);
        Judge(WithOrder("2", "3", "4", "1")).Should().BeEmpty();
        Judge(WithOrder("2", "1", "3", "4")).Should().Equal(new Finding(WrongOrder, "LexEntry.(order)"));
        Judge(_start).Should().Equal(new Finding(WrongOrder, "LexEntry.(order)"));
    }

    [Fact]
    public void TwoReordersAtTheSameTime_LeaveTheOtherItemsInOrder()
    {
        _log.Reorder("a", App.FwLite, Entry, "1", ["2", "3", "4", "1"]);
        _log.Reorder("b", App.FwLite, Entry, "4", ["4", "1", "2", "3"]);
        Judge(WithOrder("4", "2", "3", "1")).Should().BeEmpty();
        Judge(WithOrder("4", "3", "2", "1")).Should().Equal(new Finding(WrongOrder, "LexEntry.(order)"));
        Judge(WithOrder("4", "2", "3", "1"), WithOrder("2", "3", "1", "4")).Should().Equal(new Finding(Diverged, "LexEntry.(order)"));
    }

    [Fact]
    public void AnItemThatIsInAListTwice() =>
        Judge(WithOrder("1", "2", "2", "3", "4")).Should().Equal(new Finding(UnexplainedValue, "LexEntry.(order)"));

    private const string Copy = "LexSense new";

    /// <param name="edited">The gloss of the one in the old entry</param>
    /// <param name="moved">The gloss of the one in the new entry</param>
    private PlaceState Doubled(string? edited, string? moved, bool copyIsInOldEntry = true)
    {
        var (old, other) = copyIsInOldEntry ? (Copy, Sense) : (Sense, Copy);
        return new PlaceState(new HashSet<string> { Entry, OtherEntry, Sense, Copy },
            new Dictionary<Field, string?> { [new(old, Field.Owner)] = Entry, [new(old, "Gloss", "en")] = edited, [new(other, Field.Owner)] = OtherEntry, [new(other, "Gloss", "en")] = moved },
            new Dictionary<string, string[]> { [Entry] = ["1", "2", "3", "4", old], [OtherEntry] = [other] });
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ASenseThatIsMovedAndEditedInFlexAtTheSameTime_MayBeInBothEntries_WithTheEditInOne(bool copyIsInOldEntry)
    {
        _log.SetValue("a", App.FwLite, Owner, OtherEntry);
        var text = _log.EnterText("x", App.Flex, Gloss);
        Judge(Doubled(text, "original", copyIsInOldEntry)).Should().BeEmpty();
        Judge(Doubled("original", "original", copyIsInOldEntry)).Should().Equal(new Finding(LostEdit, "LexSense.Gloss"));
        Judge(Doubled("?", "original", copyIsInOldEntry)).Should().Contain(new Finding(UnexplainedValue, "LexSense"));
        Judge(Doubled(text, "?", copyIsInOldEntry)).Should().NotBeEmpty();
        Judge(Doubled(text, "original", copyIsInOldEntry), With(Owner, OtherEntry)).Should().Contain(new Finding(Diverged, "LexSense"));
    }

    [Fact]
    public void ADoubledSense_IsWrong_WhenNobodyEditedItInFlexAtTheSameTime()
    {
        var text = _log.EnterText("x", App.Flex, Gloss);
        _log.Synced("a", "x");
        _log.SetValue("a", App.FwLite, Owner, OtherEntry);
        _log.EnterText("b", App.FwLite, Definition);
        Judge(Doubled(text, text)).Should().Contain(new Finding(UnexplainedValue, "LexSense"));
    }

    [Fact]
    public void ADeleteInFwLite_ThatFlexUndoes_ForSomeoneWhoDidNotKnowOfTheEditFromFlex()
    {
        _log.EnterText("x", App.Flex, Gloss);
        _log.Delete("a", App.FwLite, Sense);
        Judge(_start).Should().Contain(new Finding(LostEdit, "LexSense.Gloss"), "only an edit brings it back");
        var text = _log.EnterText("y", App.Flex, Definition);
        Judge(With(Definition, text)).Should().Equal(new Finding(OverwrittenByDelete, "LexSense.Gloss"));
        Judge(With(Gloss, "")).Should().Contain(finding => finding.Kind == UnexplainedValue && finding.Subject == "LexSense.Gloss");
    }

    [Theory]
    [InlineData(App.FwLite)]
    [InlineData(App.Flex)]
    public void ADelete_ThatFlexUndoes_TakesWhatItsAuthorKnewAlong(App app)
    {
        _log.EnterText("x", app, Gloss);
        _log.Synced("z", "x");
        _log.Delete("z", app, Sense);
        var text = _log.EnterText("y", App.Flex, Definition);
        Judge(With(Definition, text)).Should().Equal(new Finding(OverwrittenByDelete, "LexSense.Gloss"));
        Judge(With(Definition, text), With(Gloss, "?")).Should().Contain(new Finding(UnexplainedValue, "LexSense.Gloss"));
    }

    [Fact]
    public void ADeleteInFlex_ThatFlexUndoes_LosesNoEditFromFlex()
    {
        _log.EnterText("x", App.Flex, Gloss);
        _log.Delete("z", App.Flex, Sense);
        var text = _log.EnterText("y", App.Flex, Definition);
        Judge(With(Definition, text)).Should().Contain(new Finding(LostEdit, "LexSense.Gloss"));
    }

    private IReadOnlyList<Finding> Judge(params PlaceState[] places) => new Oracle(_log, _start).Judge(places);

    private PlaceState With(Field field, string? value) => _start with { Values = new Dictionary<Field, string?>(_start.Values) { [field] = value } };

    private PlaceState WithOrder(params string[] order) => _start with { Lists = new Dictionary<string, string[]> { [Entry] = order } };

    private PlaceState Without(params string[] names) => _start with
    {
        Objects = _start.Objects.Except(names).ToHashSet(),
        Values = _start.Values.Where(value => !names.Contains(value.Key.Object)).ToDictionary(),
    };
}
