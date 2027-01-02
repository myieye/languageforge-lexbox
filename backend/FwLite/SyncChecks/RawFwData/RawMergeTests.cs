namespace SyncChecks.RawFwData;

/// <summary>The rules of <see cref="RawMerge"/>, on projects small enough to see the right answer</summary>
public class RawMergeTests
{
    private const string Entry = "e1000000-0000-0000-0000-000000000000";
    private const string One = "a1000000-0000-0000-0000-000000000000";
    private const string Two = "a2000000-0000-0000-0000-000000000000";
    private const string FlexNew = "b1000000-0000-0000-0000-000000000000";
    private const string FwLiteNew = "b2000000-0000-0000-0000-000000000000";

    private static readonly RawProject Ancestor = Project((One, "one", "um"), (Two, "two", "dois"));

    private static RawProject Project(params (string Id, string English, string Portuguese)[] senses) => RawProject.Parse($"""
        <languageproject version="7000072">
        <rt class="LexEntry" guid="{Entry}"><Senses>{string.Concat(senses.Select(s => $"""<objsur guid="{s.Id}" t="o" />"""))}</Senses></rt>
        {string.Concat(senses.Select(s => $"""<rt class="LexSense" guid="{s.Id}" ownerguid="{Entry}"><Gloss><AUni ws="en">{s.English}</AUni><AUni ws="pt">{s.Portuguese}</AUni></Gloss></rt>"""))}
        </languageproject>
        """);

    private static void Check(RawProject flex, RawProject fwLite, RawProject expected, params string[] conflicts)
    {
        var (merged, found) = RawMerge.Join(Ancestor, flex, fwLite);
        RawComparison.FindDamage(expected, merged).Should().BeEmpty();
        found.Select(c => c.ToString()).Should().BeEquivalentTo(conflicts);
    }

    [Fact]
    public void DifferentTexts_BothStay() =>
        Check(Project((One, "flex", "um"), (Two, "two", "dois")), Project((One, "one", "lite"), (Two, "lite", "dois")), Project((One, "flex", "lite"), (Two, "lite", "dois")));

    [Fact]
    public void TheSameText_FlexWins() =>
        Check(Project((One, "flex", "um"), (Two, "two", "dois")), Project((One, "lite", "um"), (Two, "two", "dois")), Project((One, "flex", "um"), (Two, "two", "dois")),
            "LexSense.Gloss of FwLite gave way to the other");

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void DeleteAndEdit_TheDeleteWins(bool flexDeletes)
    {
        var (deleted, edited) = (Project((Two, "two", "dois")), Project((One, "edited", "um"), (Two, "two", "dois")));
        Check(flexDeletes ? deleted : edited, flexDeletes ? edited : deleted, deleted, $"LexSense.Gloss of {(flexDeletes ? "FwLite" : "FLEx")} gave way to a delete");
    }

    [Fact]
    public void AReorderAndNewOnes_AllStay() =>
        Check(Project((One, "one", "um"), (FlexNew, "x", "x"), (Two, "two", "dois")), Project((Two, "two", "dois"), (One, "one", "um"), (FwLiteNew, "y", "y")),
            Project((Two, "two", "dois"), (One, "one", "um"), (FlexNew, "x", "x"), (FwLiteNew, "y", "y")));

    [Fact]
    public void ListsOfWritingSystems_AreJoined()
    {
        var merged = RawMerge.Join(WithWritingSystems("en th"), WithWritingSystems("en th fr"), WithWritingSystems("pt en")).Merged;
        RawComparison.FindDamage(WithWritingSystems("pt en fr"), merged).Should().BeEmpty();

        static RawProject WithWritingSystems(string codes) => RawProject.Parse(
            $"""<languageproject version="7000072"><rt class="LangProject" guid="{Entry}"><CurVernWss><Uni>{codes}</Uni></CurVernWss></rt></languageproject>""");
    }
}
