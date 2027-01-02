namespace SyncChecks.RawFwData;

public class ObjectChangeTests
{
    private const string Entry = "00000000-0000-0000-0000-000000000001";
    private const string Sense = "00000000-0000-0000-0000-000000000002";
    private const string Added = "00000000-0000-0000-0000-000000000003";

    private static readonly RawProject Before = Project(EntryWith($"""<Senses><objsur guid="{Sense}" t="o" /></Senses>"""), SenseWith(Sense, """<AUni ws="en">a</AUni>"""));

    [Fact]
    public void SameFiles_HaveNoChanges() => Changes(Before).Should().BeEmpty();

    [Fact]
    public void ChangedText_NamesObjectWritingSystemAndValue() =>
        Changes(Project(EntryWith($"""<Senses><objsur guid="{Sense}" t="o" /></Senses>"""), SenseWith(Sense, """<AUni ws="en">b</AUni><AUni ws="fr">c</AUni>""")))
            .Should().BeEquivalentTo([new ObjectChange(Sense, "LexSense.Gloss[en]", "b"), new ObjectChange(Sense, "LexSense.Gloss[fr]", "c")]);

    [Fact]
    public void ObjectWithARandomId_IsNamedByItsClass() =>
        Changes(WithAddedSense).Should().BeEquivalentTo(
        [
            new ObjectChange(Entry, "LexEntry.Senses", $"{Sense} new LexSense"),
            new ObjectChange("new LexSense", "LexSense.(created)", Entry),
            new ObjectChange("new LexSense", "LexSense.Gloss[en]", "b"),
        ]);

    [Fact]
    public void ObjectWithAChosenId_KeepsIt() =>
        Changes(WithAddedSense, Added).Should().Contain(new ObjectChange(Added, "LexSense.(created)", Entry));

    [Fact]
    public void DeletedObject_IsNamedOnceAndItsOwnerChanges() =>
        Changes(Project(EntryWith(""))).Should().BeEquivalentTo(
            [new ObjectChange(Sense, "LexSense.(deleted)", Entry), new ObjectChange(Entry, "LexEntry.Senses", "")]);

    [Fact]
    public void DateOfAnEntry_IsAChangeOnlyIfNothingInTheEntryChanged()
    {
        var sense = SenseWith(Sense, """<AUni ws="en">a</AUni>""");
        var senses = $"""<Senses><objsur guid="{Sense}" t="o" /></Senses>""";
        var before = Project(EntryWith($"""<DateModified val="2020-1-1 0:0:0.0" />{senses}"""), sense);
        const string later = """<DateModified val="2021-1-1 0:0:0.0" />""";
        RawChanges.Between(before, Project(EntryWith(later + senses), sense), new HashSet<string>())
            .Should().Equal(new ObjectChange(Entry, "LexEntry.DateModified (nothing else changed)", ""));
        RawChanges.Between(before, Project(EntryWith(later + senses), SenseWith(Sense, """<AUni ws="en">b</AUni>""")), new HashSet<string>())
            .Should().Equal(new ObjectChange(Sense, "LexSense.Gloss[en]", "b"));
    }

    [Fact]
    public void Formatting_StandsInFrontOfTheText()
    {
        static RawProject Note(string runs) => Project(EntryWith($"""<Comment><AStr ws="en">{runs}</AStr></Comment>"""));
        RawChanges.Between(Note("""<Run ws="en">a</Run>"""), Note("""<Run ws="en">a</Run><Run ws="fr">b</Run>"""), new HashSet<string>())
            .Should().Equal(new ObjectChange(Entry, "LexEntry.Comment[en]", "a<ws=fr>b"));
    }

    private static RawProject WithAddedSense => Project(
        EntryWith($"""<Senses><objsur guid="{Sense}" t="o" /><objsur guid="{Added}" t="o" /></Senses>"""),
        SenseWith(Sense, """<AUni ws="en">a</AUni>"""), SenseWith(Added, """<AUni ws="en">b</AUni>"""));

    private static IReadOnlyList<ObjectChange> Changes(RawProject after, params string[] chosenIds) => RawChanges.Between(Before, after, chosenIds.ToHashSet());

    private static string EntryWith(string properties) => $"""<rt class="LexEntry" guid="{Entry}">{properties}</rt>""";

    private static string SenseWith(string id, string gloss) => $"""<rt class="LexSense" guid="{id}" ownerguid="{Entry}"><Gloss>{gloss}</Gloss></rt>""";

    private static RawProject Project(params string[] objects) => RawProject.Parse($"""<languageproject version="7000072">{string.Concat(objects)}</languageproject>""");
}
