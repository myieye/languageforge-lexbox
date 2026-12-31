using System.Text;
using SyncChecks.Checks;

namespace SyncChecks.RawFwData;

/// <summary>A comparison that misses something makes every check built on it pass, so each of its verdicts is tested here.</summary>
public class RawComparisonTests
{
    private const string EntryId = "10000000-0000-0000-0000-000000000001";
    private const string OtherEntryId = "10000000-0000-0000-0000-000000000002";
    private const string SenseId = "20000000-0000-0000-0000-000000000001";
    private const string NewSenseId = "20000000-0000-0000-0000-000000000002";
    private const string MsaA = "30000000-0000-0000-0000-00000000000a";
    private const string MsaB = "30000000-0000-0000-0000-00000000000b";
    private const string MsaC = "30000000-0000-0000-0000-00000000000c";
    private const string MsaD = "30000000-0000-0000-0000-00000000000d";
    private const string Noun = "40000000-0000-0000-0000-00000000000a";
    private const string Verb = "40000000-0000-0000-0000-00000000000b";

    private static string Entry(string properties, string id = EntryId) => $"""<rt class="LexEntry" guid="{id}">{properties}</rt>""";
    private static string Sense(string properties, string id = SenseId, string owner = EntryId) =>
        $"""<rt class="LexSense" guid="{id}" ownerguid="{owner}">{properties}</rt>""";
    private static string Msa(string id, string partOfSpeech) =>
        $"""<rt class="MoStemMsa" guid="{id}" ownerguid="{EntryId}"><PartOfSpeech><objsur guid="{partOfSpeech}" t="r" /></PartOfSpeech></rt>""";
    private static string Gloss(string text, string ws = "en") => $"""<Gloss><AUni ws="{ws}">{text}</AUni></Gloss>""";
    private static string Definition(string runs) => $"""<Definition><AStr ws="en">{runs}</AStr></Definition>""";
    private static string Owned(string property, params string[] ids) =>
        $"<{property}>{string.Concat(ids.Select(id => $"""<objsur guid="{id}" t="o" />"""))}</{property}>";

    private static RawProject Project(params string[] objects) => RawProject.Parse(Xml(objects));
    private static string Xml(params string[] objects) =>
        $"""<?xml version="1.0" encoding="utf-8"?><languageproject version="7000072">{string.Concat(objects)}</languageproject>""";

    private static RawComparison Compare(string before, string target, string result) =>
        RawComparison.Compare(Project(before), Project(target), Project(result));

    [Fact]
    public void SameProjects_HaveNothingToReport()
    {
        var comparison = Compare(Sense(Gloss("a")), Sense(Gloss("a")), Sense(Gloss("a")));
        comparison.Findings.Should().BeEmpty();
        comparison.Applied.Should().BeEmpty();
        comparison.LeftBehind.Should().BeEmpty();
    }

    [Theory]
    [InlineData("true", "True", false)]
    [InlineData("True", "False", true)]
    [InlineData("false", "True", true)]
    public void ABooleanCanBeSpelledInTwoWays(string before, string after, bool isDifferent)
    {
        PropertyValue.Compare(Value(before), Value(after)).Should().Be(isDifferent ? Difference.Value : Difference.None);

        static System.Xml.Linq.XElement Value(string text) => System.Xml.Linq.XElement.Parse($"""<IsProtected val="{text}" />""");
    }

    [Fact]
    public void ResultMatchesTarget_IsApplied()
    {
        var comparison = Compare(Sense(Gloss("a")), Sense(Gloss("b")), Sense(Gloss("b")));
        comparison.Findings.Should().BeEmpty();
        comparison.Applied.Should().Equal(new Dictionary<string, int> { ["LexSense.Gloss"] = 1 });
    }

    [Fact]
    public void SupportedPropertyLeftBehind_IsNotApplied()
    {
        var comparison = Compare(Sense(Gloss("a")), Sense(Gloss("b")), Sense(Gloss("a")));
        comparison.Findings.Should().Equal(new Finding(FindingKind.NotApplied, "LexSense.Gloss"));
    }

    [Fact]
    public void BacklogPropertyLeftBehind_IsCountedButNoFinding()
    {
        var comparison = Compare(Entry(Bibliography("a")), Entry(Bibliography("b")), Entry(Bibliography("a")));
        comparison.Findings.Should().BeEmpty();
        comparison.LeftBehind.Should().Equal(new Dictionary<string, int> { ["LexEntry.Bibliography"] = 1 });
    }

    [Fact]
    public void BacklogPropertyLost_IsDamaged()
    {
        Compare(Entry(Bibliography("a")), Entry(Bibliography("a")), Entry("")).Findings
            .Should().Equal(new Finding(FindingKind.Damaged, "LexEntry.Bibliography"));
    }

    [Fact]
    public void BacklogPropertyOfANewObject_MayGetAnotherValue()
    {
        const string created = "LexEntry.DateCreated";
        var comparison = Compare("", Entry("""<DateCreated val="2020-1-2 3:04:05.0" />"""), Entry("""<DateCreated val="2026-1-2 3:04:05.0" />"""));
        comparison.Findings.Should().BeEmpty();
        comparison.LeftBehind.Should().ContainKey(created);
    }

    [Fact]
    public void BacklogPropertyOfANewObject_MayNotGetAWrongValue()
    {
        const string example = "20000000-0000-0000-0000-000000000003";
        static string Translation(string type) =>
            $"""<rt class="LexExampleSentence" guid="{example}"><Translations><objsur guid="{MsaA}" t="o" /></Translations></rt>"""
            + $"""<rt class="CmTranslation" guid="{MsaA}" ownerguid="{example}">{type}</rt>""";
        const string type = $"""<Type><objsur guid="{Noun}" t="r" /></Type>""";
        const string otherType = $"""<Type><objsur guid="{Verb}" t="r" /></Type>""";
        Compare("", Translation(type), Translation("")).Findings.Should().BeEmpty();
        Compare("", Translation(type), Translation(otherType)).Findings.Should().Equal(new Finding(FindingKind.WrongValue, "CmTranslation.Type"));
        Compare("", Translation(""), Translation(otherType)).Findings.Should().Equal(new Finding(FindingKind.WrongValue, "CmTranslation.Type"));
    }

    [Fact]
    public void ExtraObjectOfABacklogClass_IsDamaged()
    {
        const string allomorph = $"""<rt class="MoStemAllomorph" guid="{MsaA}" ownerguid="{EntryId}" />""";
        var extra = Entry(Owned("AlternateForms", MsaA)) + allomorph;
        Compare("", Entry(""), extra).Findings.Should().BeEquivalentTo(
        [
            new Finding(FindingKind.Damaged, "MoForm(not the lexeme form).(created)"),
            new Finding(FindingKind.WrongValue, "LexEntry.AlternateForms"),
        ]);
    }

    [Fact]
    public void ExtraGrammaticalInfo_IsDamagedUnlessASenseUsesIt()
    {
        var before = Entry(Owned("Senses", SenseId)) + Sense(MsaReference(MsaA)) + Entry(Owned("MorphoSyntaxAnalyses", MsaA), OtherEntryId) + Msa(MsaA, Noun).Replace(EntryId, OtherEntryId);
        var unused = before.Replace(Owned("Senses", SenseId), Owned("Senses", SenseId) + Owned("MorphoSyntaxAnalyses", MsaB)) + Msa(MsaB, Noun);
        var used = unused.Replace(MsaReference(MsaA), MsaReference(MsaB));
        Compare(before, before, unused).Findings.Should().Contain(new Finding(FindingKind.Damaged, "MoStemMsa.(created)"));
        Compare(before, before, used).Findings.Should().NotContain(f => f.Subject == "MoStemMsa.(created)");
    }

    private static string Bibliography(string text) => $"""<Bibliography><AUni ws="en">{text}</AUni></Bibliography>""";

    [Fact]
    public void ResultMatchesNeither_IsWrongValue()
    {
        Compare(Sense(Gloss("a")), Sense(Gloss("b")), Sense(Gloss("c"))).Findings
            .Should().Equal(new Finding(FindingKind.WrongValue, "LexSense.Gloss"));
    }

    [Fact]
    public void OnlyResultChanged_IsDamaged()
    {
        Compare(Sense(Gloss("a")), Sense(Gloss("a")), Sense(Gloss("b"))).Findings
            .Should().Equal(new Finding(FindingKind.Damaged, "LexSense.Gloss"));
    }

    [Fact]
    public void PropertyThatIsNotListed_IsAFindingEvenWhenItWasApplied()
    {
        const string property = "<Invented val=\"1\" />";
        Compare(Sense(""), Sense(property), Sense(property)).Findings
            .Should().Equal(new Finding(FindingKind.UnlistedProperty, "LexSense.Invented"));
    }

    [Fact]
    public void LostObject_IsDamaged()
    {
        var entries = Entry("") + Entry("", OtherEntryId);
        Compare(entries, entries, Entry("")).Findings.Should().Equal(new Finding(FindingKind.Damaged, "LexEntry.(deleted)"));
    }

    [Fact]
    public void ExtraObject_IsDamaged()
    {
        Compare(Entry(""), Entry(""), Entry("") + Entry("", OtherEntryId)).Findings
            .Should().Equal(new Finding(FindingKind.Damaged, "LexEntry.(created)"));
    }

    [Fact]
    public void ObjectThatWasNotCreated_IsNotApplied()
    {
        Compare(Entry(""), Entry(Owned("Senses", SenseId)) + Sense(Gloss("a")), Entry("")).Findings.Should().BeEquivalentTo(
        [
            new Finding(FindingKind.NotApplied, "LexSense.(created)"),
            new Finding(FindingKind.NotApplied, "LexEntry.Senses"),
        ]);
    }

    [Fact]
    public void ObjectThatWasNotDeleted_IsNotApplied()
    {
        Compare(Sense("") + Entry(""), Entry(""), Sense("") + Entry("")).Findings
            .Should().Equal(new Finding(FindingKind.NotApplied, "LexSense.(deleted)"));
    }

    [Fact]
    public void ObjectUnderAnotherOwner_IsDamaged()
    {
        var entries = Entry("") + Entry("", OtherEntryId);
        Compare(entries + Sense(""), entries + Sense(""), entries + Sense("", owner: OtherEntryId)).Findings
            .Should().Equal(new Finding(FindingKind.Damaged, "LexSense.(owner)"));
    }

    [Fact]
    public void OneWritingSystemLost_IsDamagedEvenWhenAnotherOneWasApplied()
    {
        const string before = """<Gloss><AUni ws="en">a</AUni><AUni ws="fr">x</AUni></Gloss>""";
        const string target = """<Gloss><AUni ws="en">b</AUni><AUni ws="fr">x</AUni></Gloss>""";
        var comparison = Compare(Sense(before), Sense(target), Sense(Gloss("b")));
        comparison.Applied["LexSense.Gloss"].Should().Be(1);
        comparison.Findings.Should().Equal(new Finding(FindingKind.Damaged, "LexSense.Gloss"));
    }

    [Fact]
    public void SequenceInAnotherOrder_IsDamaged()
    {
        Compare(Entry(Owned("Senses", SenseId, NewSenseId)), Entry(Owned("Senses", SenseId, NewSenseId)), Entry(Owned("Senses", NewSenseId, SenseId)))
            .Findings.Should().Equal(new Finding(FindingKind.Damaged, "LexEntry.Senses"));
    }

    [Fact]
    public void CollectionInAnotherOrder_IsTheSame()
    {
        Compare(Entry(Owned("MorphoSyntaxAnalyses", MsaA, MsaB)), Entry(Owned("MorphoSyntaxAnalyses", MsaA, MsaB)), Entry(Owned("MorphoSyntaxAnalyses", MsaB, MsaA)))
            .Findings.Should().BeEmpty();
    }

    [Theory]
    [InlineData("""<Run ws="en">a  b</Run>""", """<Run ws="en">a b</Run>""", Difference.WhitespaceOnly)]
    [InlineData("""<Run ws="en"> </Run>""", """<Run ws="en"></Run>""", Difference.WhitespaceOnly)]
    [InlineData("""<Run ws="en">é</Run>""", "<Run ws=\"en\">e\u0301</Run>", Difference.NormalFormOnly)]
    [InlineData("""<Run ws="en" bold="on">a</Run>""", """<Run ws="en">a</Run>""", Difference.StyleOnly)]
    [InlineData("""<Run ws="en">a</Run>""", """<Run ws="fr">a</Run>""", Difference.StyleOnly)]
    public void SubtleTextDifference_IsReportedAsWhatItIs(string before, string after, Difference expected)
    {
        Compare(Sense(Definition(before)), Sense(Definition(before)), Sense(Definition(after))).Findings
            .Should().Equal(new Finding(FindingKind.Damaged, $"LexSense.Definition ({expected})"));
    }

    [Theory]
    [InlineData("""<Run ws="en">a</Run><Run ws="en" moveableObj="1" />""", """<Run ws="en">a</Run><Run ws="en" moveableObj="2" />""")]
    [InlineData("""<Run ws="en">a</Run><Run ws="en" moveableObj="1" />""", """<Run ws="en">a</Run>""")]
    [InlineData("""<Run ws="en" moveableObj="1" />""", """<Run ws="en" />""")]
    public void ObjectEmbeddedInText_IsNotAnEmptyRun(string before, string after) =>
        Compare(Sense(Definition(before)), Sense(Definition(before)), Sense(Definition(after))).Findings
            .Should().Equal(new Finding(FindingKind.Damaged, "LexSense.Definition (StyleOnly)"));

    [Theory]
    [InlineData("""<Run ws="en">ab</Run>""", """<Run ws="en">a</Run><Run ws="en">b</Run>""")]
    [InlineData("""<Run ws="en">ab</Run>""", """<Run ws="en">ab</Run><Run ws="fr" />""")]
    public void TextSplitIntoOtherRuns_IsIgnoredOnlyWhereListed(string before, string after)
    {
        Compare(Sense(Definition(before)), Sense(Definition(before)), Sense(Definition(after))).Findings.Should().BeEmpty();
        static string Note(string runs) => Entry($"""<Comment><AStr ws="en">{runs}</AStr></Comment>""");
        Compare(Note(before), Note(before), Note(after)).Findings
            .Should().Equal(new Finding(FindingKind.Damaged, "LexEntry.Comment (RunSplitOnly)"));
    }

    [Fact]
    public void EmptyTextInsteadOfNone_IsReportedAsThat()
    {
        Compare(Sense(""), Sense(""), Sense(Gloss(""))).Findings
            .Should().Equal(new Finding(FindingKind.Damaged, "LexSense.Gloss (EmptyVsMissing)"));
    }

    [Theory]
    [InlineData("""<Run ws="en" />""", "LexSense.Definition (EmptyVsMissing)")]
    [InlineData("""<Run space="preserve" ws="en" />""", "LexSense.Definition (EmptyVsMissing)")]
    [InlineData("""<Run xml:space="preserve" ws="en"></Run>""", "LexSense.Definition (EmptyVsMissing)")]
    [InlineData("""<Run ws="en" moveableObj="1" />""", "LexSense.Definition")]
    public void TextWithoutCharactersRemoved_IsEmptyUnlessItHasAnObject(string run, string expected) =>
        Compare(Sense(Definition(run)), Sense(Definition(run)), Sense("")).Findings
            .Should().Equal(new Finding(FindingKind.Damaged, expected));

    [Fact]
    public void DateInAnotherFormat_IsTheSame()
    {
        Compare(Entry("""<DateCreated val="2020-1-2 3:04:05.0" />"""), Entry("""<DateCreated val="2020-1-2 3:04:05.0" />"""), Entry("""<DateCreated val="2020-01-02 03:04:05.000" />"""))
            .Findings.Should().BeEmpty();
    }

    [Fact]
    public void DateCreatedChanged_IsDamaged()
    {
        Compare(Entry("""<DateCreated val="2020-1-2 3:04:05.0" />"""), Entry("""<DateCreated val="2020-1-2 3:04:05.0" />"""), Entry("""<DateCreated val="2020-1-2 4:04:05.0" />"""))
            .Findings.Should().Equal(new Finding(FindingKind.Damaged, "LexEntry.DateCreated"));
    }

    [Fact]
    public void DateModified_MayChangeWhenAnOwnedObjectChanged()
    {
        const string oldDate = """<DateModified val="2020-1-2 3:04:05.0" />""";
        const string newDate = """<DateModified val="2026-1-2 3:04:05.0" />""";
        Compare(Entry(oldDate) + Sense(Gloss("a")), Entry(oldDate) + Sense(Gloss("b")), Entry(newDate) + Sense(Gloss("b")))
            .Findings.Should().BeEmpty();
        Compare(Entry(oldDate) + Sense(Gloss("a")), Entry(oldDate) + Sense(Gloss("a")), Entry(newDate) + Sense(Gloss("a")))
            .Findings.Should().Equal(new Finding(FindingKind.Damaged, "LexEntry.DateModified (nothing else changed)"));
    }

    [Fact]
    public void DateModified_MayChangeWhenAnOwnedObjectLostSomethingThatWasDeleted()
    {
        const string index = "50000000-0000-0000-0000-000000000001";
        static string Reversal(string date, string senses) =>
            $"""<rt class="ReversalIndex" guid="{index}"><DateModified val="{date}" /></rt>"""
            + $"""<rt class="ReversalIndexEntry" guid="50000000-0000-0000-0000-000000000002" ownerguid="{index}">{senses}</rt>""";
        const string oldDate = "2020-1-2 3:04:05.0";
        const string newDate = "2026-1-2 3:04:05.0";
        const string reference = $"""<Senses><objsur guid="{SenseId}" t="r" /></Senses>""";
        Compare(Reversal(oldDate, reference) + Sense(""), Reversal(oldDate, ""), Reversal(newDate, "")).Findings.Should().BeEmpty();
        Compare(Reversal(oldDate, reference) + Sense(""), Reversal(oldDate, reference) + Sense(""), Reversal(newDate, reference) + Sense(""))
            .Findings.Should().Equal(new Finding(FindingKind.Damaged, "ReversalIndex.DateModified (nothing else changed)"));

        // Another entry that lost nothing
        Compare(Reversal(oldDate, "") + Entry("") + Sense(""), Reversal(oldDate, "") + Entry(""), Reversal(newDate, "") + Entry(""))
            .Findings.Should().Equal(new Finding(FindingKind.Damaged, "ReversalIndex.DateModified (nothing else changed)"));
    }

    [Fact]
    public void DateModified_MayChangeWhenAVariantLinkOfTheEntryWasDeleted()
    {
        const string oldDate = """<DateModified val="2020-1-2 3:04:05.0" />""";
        const string newDate = """<DateModified val="2026-1-2 3:04:05.0" />""";
        const string reference = $"""<rt class="LexEntryRef" guid="{MsaD}" ownerguid="{EntryId}"><RefType val="0" /></rt>""";
        Compare(Entry(oldDate + Owned("EntryRefs", MsaD)) + reference, Entry(oldDate), Entry(newDate)).Findings.Should().BeEmpty();
    }

    [Fact]
    public void DateModified_MayChangeWhenTheOtherWordOfARelationWasDeleted()
    {
        const string other = "50000000-0000-0000-0000-000000000001";
        const string otherSense = "50000000-0000-0000-0000-000000000002";
        const string relation = "50000000-0000-0000-0000-000000000003";
        const string oldDate = """<DateModified val="2020-1-2 3:04:05.0" />""";
        const string newDate = """<DateModified val="2026-1-2 3:04:05.0" />""";
        static string Other(string date) => $"""<rt class="LexEntry" guid="{other}">{date}</rt><rt class="LexSense" guid="{otherSense}" ownerguid="{other}" />""";
        static string Relation(params string[] targets) =>
            $"""<rt class="LexReference" guid="{relation}"><Targets>{string.Concat(targets.Select(t => $"""<objsur guid="{t}" t="r" />"""))}</Targets></rt>""";
        var dated = new Finding(FindingKind.Damaged, "LexEntry.DateModified (nothing else changed)");
        var word = Entry(oldDate) + Sense("");
        var datedWord = Entry(newDate) + Sense("");

        Compare(word + Other(oldDate) + Relation(SenseId, otherSense), word, datedWord).Findings.Should().BeEmpty();

        // No relation, one between other words, and one that is still there
        Compare(word + Other(oldDate), word, datedWord).Findings.Should().Equal(dated);
        Compare(word + Other(oldDate) + Relation(MsaA, otherSense), word, datedWord).Findings.Should().Equal(dated);
        var related = word + Other(oldDate) + Relation(SenseId, otherSense);
        Compare(related, related, datedWord + Other(oldDate) + Relation(SenseId, otherSense)).Findings.Should().Equal(dated);
        // Nobody deleted a word, so the missing relation doesn't excuse the date
        Compare(related, word + Other(oldDate), datedWord + Other(oldDate)).Findings.Should().Contain(dated);
    }

    [Fact]
    public void DateOfTheProject_IsDamagedOnlyIfNothingElseIsDated()
    {
        const string oldDate = """<DateModified val="2020-1-2 3:04:05.0" />""";
        const string newDate = """<DateModified val="2026-1-2 3:04:05.0" />""";
        static string Dated(string projectDate, string entryDate) => $"""<rt class="LangProject" guid="{MsaD}">{projectDate}</rt>""" + Entry(entryDate);
        var before = Dated(oldDate, oldDate);
        Compare(before, before, Dated(newDate, newDate)).Findings.Should().Equal(new Finding(FindingKind.Damaged, "LexEntry.DateModified (nothing else changed)"));
        Compare(before, before, Dated(oldDate, newDate)).Findings.Should().Equal(new Finding(FindingKind.Damaged, "LexEntry.DateModified (nothing else changed)"));
        Compare(before, before, Dated(newDate, oldDate)).Findings.Should().Equal(new Finding(FindingKind.Damaged, "LangProject.DateModified (nothing else changed)"));
    }

    [Fact]
    public void NewObjectWithAnotherId_IsMatchedByContent()
    {
        // The result has the same two objects under other ids, and in another order
        var target = Entry(Owned("MorphoSyntaxAnalyses", MsaA, MsaB)) + Msa(MsaA, Noun) + Msa(MsaB, Verb) + Sense(MsaReference(MsaA));
        var result = Entry(Owned("MorphoSyntaxAnalyses", MsaC, MsaD)) + Msa(MsaC, Verb) + Msa(MsaD, Noun) + Sense(MsaReference(MsaD));
        var comparison = Compare(Entry("") + Sense(""), target, result);
        comparison.Findings.Should().BeEmpty();
        comparison.Applied["MoStemMsa.(created)"].Should().Be(2);

        // The sense now has the wrong one of them
        var swapped = result.Replace(MsaReference(MsaD), MsaReference(MsaC));
        Compare(Entry("") + Sense(""), target, swapped).Findings.Should().BeEquivalentTo(
        [
            new Finding(FindingKind.WrongValue, "LexSense.MorphoSyntaxAnalysis"),
            new Finding(FindingKind.WrongValue, "LexSense.(part of speech)"),
        ]);
    }

    [Fact]
    public void PartOfSpeechLeftBehind_IsNotAppliedThoughItIsInAnotherObject()
    {
        var senseAndEntry = Entry(Owned("MorphoSyntaxAnalyses", MsaA)) + Sense(MsaReference(MsaA));
        var comparison = Compare(senseAndEntry + Msa(MsaA, Noun), senseAndEntry + Msa(MsaA, Verb), senseAndEntry + Msa(MsaA, Noun));
        comparison.Findings.Should().Equal(new Finding(FindingKind.NotApplied, "LexSense.(part of speech)"));
    }

    [Fact]
    public void BacklogReferenceToADeletedObject_MayBeCleared()
    {
        static string Bundle(string sense) => $"""<rt class="WfiMorphBundle" guid="{NewSenseId}">{sense}</rt>""";
        const string reference = $"""<Sense><objsur guid="{SenseId}" t="r" /></Sense>""";
        const string otherReference = $"""<Sense><objsur guid="{EntryId}" t="r" /></Sense>""";
        var before = Entry("") + Sense("") + Bundle(reference);
        Compare(before, Entry("") + Bundle(otherReference), Entry("") + Bundle("")).Findings.Should().BeEmpty();
        Compare(before, Entry("") + Sense("") + Bundle(otherReference), Entry("") + Sense("") + Bundle("")).Findings
            .Should().Equal(new Finding(FindingKind.WrongValue, "WfiMorphBundle.Sense"));
    }

    [Fact]
    public void OwnerAndOwnedObjectThatNoLongerAgree_AreReported()
    {
        var broken = new Finding(FindingKind.BrokenOwnership, "MoStemMsa");
        var entries = Entry("") + Entry("", OtherEntryId);
        var whole = Project(Entry(Owned("MorphoSyntaxAnalyses", MsaA)), Entry("", OtherEntryId), Msa(MsaA, Noun));
        var notListed = Project(entries, Msa(MsaA, Noun));
        var listedTwice = Project(Entry(Owned("MorphoSyntaxAnalyses", MsaA, MsaA)), Entry("", OtherEntryId), Msa(MsaA, Noun));
        var listedByAnother = Project(Entry(""), Entry(Owned("MorphoSyntaxAnalyses", MsaA), OtherEntryId), Msa(MsaA, Noun));
        var missing = Project(Entry(Owned("MorphoSyntaxAnalyses", MsaA)), Entry("", OtherEntryId));

        RawComparison.FindDamage(whole, notListed).Should().Contain(broken);
        RawComparison.FindDamage(whole, listedTwice).Should().Contain(broken);
        RawComparison.FindDamage(whole, listedByAnother).Should().Contain(broken);
        RawComparison.FindDamage(whole, missing).Should().Contain(new Finding(FindingKind.BrokenOwnership, "(missing object)"));
        // It was broken before the sync
        RawComparison.FindDamage(notListed, Project(entries, Msa(MsaA, Noun))).Should().BeEmpty();
    }

    [Fact]
    public void SenseWithGrammaticalInfoOfAnotherEntry_IsReported()
    {
        const string info = $"""<MorphoSyntaxAnalysis><objsur guid="{MsaA}" t="r" /></MorphoSyntaxAnalysis>""";
        var entries = Entry(Owned("MorphoSyntaxAnalyses", MsaA) + Owned("Senses", SenseId));
        var own = Project(entries, Entry("", OtherEntryId), Sense(Owned("Senses", NewSenseId)), Sense(info, NewSenseId, SenseId), Msa(MsaA, Noun));
        var moved = Project(entries, Entry(Owned("Senses", NewSenseId), OtherEntryId), Sense(""), Sense(info, NewSenseId, OtherEntryId), Msa(MsaA, Noun));

        RawComparison.FindDamage(Project(entries, Sense("")), own).Should().NotContain(f => f.Kind == FindingKind.BrokenOwnership, "a subsense uses the info of its entry");
        // Even if FLEx did the same, because sync has to leave a sense with info that survives the repair tool
        RawComparison.Compare(own, moved, moved).Findings.Should().Equal(new Finding(FindingKind.BrokenOwnership, Ownership.InfoOfAnotherEntry));
        RawComparison.FindDamage(moved, Project(entries, Entry(Owned("Senses", NewSenseId), OtherEntryId), Sense(""), Sense(info + Gloss("a"), NewSenseId, OtherEntryId), Msa(MsaA, Noun)))
            .Should().NotContain(f => f.Kind == FindingKind.BrokenOwnership, "it was like that before the sync");
    }

    [Fact]
    public void SequenceThatNoLongerListsItsObject_IsReported()
    {
        RawComparison.FindDamage(Project(Entry(Owned("Senses", SenseId)), Sense("")), Project(Entry(""), Sense("")))
            .Should().Contain(new Finding(FindingKind.BrokenOwnership, "LexSense"));
    }

    [Fact]
    public void EmptiedCollection_IsDamaged()
    {
        const string domains = $"""<SemanticDomains><objsur guid="{Noun}" t="r" /></SemanticDomains>""";
        Compare(Sense(domains), Sense(domains), Sense("<SemanticDomains />")).Findings
            .Should().Equal(new Finding(FindingKind.Damaged, "LexSense.SemanticDomains"));
    }

    [Fact]
    public void Publications_AreSupportedUnlikeTheItemsOfOtherLists()
    {
        const string lexDb = "50000000-0000-0000-0000-000000000001";
        const string list = "50000000-0000-0000-0000-000000000002";
        static string Project(string listProperty, string name) =>
            $"""<rt class="LexDb" guid="{lexDb}">{Owned(listProperty, list)}</rt>"""
            + $"""<rt class="CmPossibilityList" guid="{list}" ownerguid="{lexDb}">{Owned("Possibilities", Noun)}</rt>"""
            + $"""<rt class="CmPossibility" guid="{Noun}" ownerguid="{list}"><Name><AUni ws="en">{name}</AUni></Name></rt>""";
        Compare(Project("PublicationTypes", "a"), Project("PublicationTypes", "b"), Project("PublicationTypes", "a")).Findings
            .Should().Equal(new Finding(FindingKind.NotApplied, "CmPossibility(publication).Name"));
        Compare(Project("UsageTypes", "a"), Project("UsageTypes", "b"), Project("UsageTypes", "a")).Findings.Should().BeEmpty();
    }

    [Fact]
    public void AllomorphThatIsNotTheLexemeForm_IsBacklog()
    {
        const string allomorph = $"""<rt class="MoStemAllomorph" guid="{MsaA}" ownerguid="{EntryId}" />""";
        Compare(Entry(""), Entry(Owned("LexemeForm", MsaA)) + allomorph, Entry("")).Findings
            .Should().Contain(new Finding(FindingKind.NotApplied, "MoStemAllomorph.(created)"));
        Compare(Entry(""), Entry(Owned("AlternateForms", MsaA)) + allomorph, Entry("")).Findings.Should().BeEmpty();
    }

    private static string MsaReference(string id) => $"""<MorphoSyntaxAnalysis><objsur guid="{id}" t="r" /></MorphoSyntaxAnalysis>""";

    [Fact]
    public void NewObjectWithAnotherIdThatIsMissing_DoesNotShiftTheOthers()
    {
        var target = Entry(Owned("MorphoSyntaxAnalyses", MsaA, MsaB)) + Msa(MsaA, Noun) + Msa(MsaB, Verb);
        var result = Entry(Owned("MorphoSyntaxAnalyses", MsaC)) + Msa(MsaC, Verb);
        var comparison = Compare(Entry(""), target, result);
        comparison.Findings.Should().BeEmpty();
        comparison.Applied["MoStemMsa.(created)"].Should().Be(1);
        comparison.LeftBehind["MoStemMsa.(created)"].Should().Be(1);
    }

    [Fact]
    public void NewObjectsThatCannotBeToldApart_AreReported()
    {
        const string adjective = "40000000-0000-0000-0000-00000000000c";
        var target = Entry(Owned("MorphoSyntaxAnalyses", MsaA, MsaB)) + Msa(MsaA, Noun) + Msa(MsaB, Verb);
        var result = Entry(Owned("MorphoSyntaxAnalyses", MsaC)) + Msa(MsaC, adjective);
        Compare(Entry(""), target, result).Findings
            .Should().Contain(new Finding(FindingKind.AmbiguousMatch, "MoStemMsa.(created)"));
    }

    [Fact]
    public void CustomFieldDefinitionAndModelVersion_AreCompared()
    {
        const string field = """<AdditionalFields><CustomField name="Secret" class="LexEntry" type="MultiUnicode" /></AdditionalFields>""";
        var damaged = RawProject.Parse(Xml(Entry("")).Replace("7000072", "7000073"));
        RawComparison.FindDamage(Project(field, Entry("")), damaged).Should().BeEquivalentTo(
        [
            new Finding(FindingKind.Damaged, "(custom field definition).(deleted)"),
            new Finding(FindingKind.Damaged, "(project).ModelVersion"),
        ]);
    }

    [Fact]
    public void CustomFieldValue_IsComparedWithoutNamingTheField()
    {
        const string value = """<Custom name="Secret"><AUni ws="en">a</AUni></Custom>""";
        RawComparison.FindDamage(Project(Entry(value)), Project(Entry("")))
            .Should().Equal(new Finding(FindingKind.Damaged, "LexEntry.(custom field)"));
    }

    [Fact]
    public void UnknownElement_IsRefused()
    {
        var read = () => Project("<Surprise />");
        read.Should().Throw<InvalidDataException>();
    }

    [Theory]
    [InlineData("a", "a*", false)]
    [InlineData("a", "b*", true)]
    [InlineData("a b*", "a* b*", true)]
    [InlineData("a b", "a* b", true)]
    public async Task TheOnlyFont_IsTheDefaultWithoutAMarkToo(string before, string after, bool isFinding)
    {
        var folder = Directory.CreateTempSubdirectory("SyncChecks").FullName;
        try
        {
            var project = new FwDataMiniLcmBridge.FwDataProject("p", folder);
            Directory.CreateDirectory(Path.Combine(project.ProjectFolder, "WritingSystemStore"));
            await File.WriteAllTextAsync(project.FilePath, Xml(Entry("")), Encoding.UTF8);
            var (x, y) = (await Load(before), await Load(after));
            RawComparison.FindDamage(x, y).Count.Should().Be(isFinding ? 1 : 0);

            async Task<RawProject> Load(string fonts)
            {
                var elements = fonts.Split(' ').Select(f => $"""<font name="{f[0]}"{(f.EndsWith('*') ? " types=\"default\"" : "")} />""");
                await File.WriteAllTextAsync(Path.Combine(project.ProjectFolder, "WritingSystemStore", "en.ldml"),
                    $"<ldml><special><external-resources>{string.Concat(elements)}</external-resources></special></ldml>");
                return RawProject.Load(project);
            }
        }
        finally
        {
            Directory.Delete(folder, true);
        }
    }

    [Fact]
    public async Task OtherFiles_AreCompared()
    {
        var folder = Directory.CreateTempSubdirectory("SyncChecks").FullName;
        try
        {
            var project = new FwDataMiniLcmBridge.FwDataProject("p", folder);
            Directory.CreateDirectory(Path.Combine(project.ProjectFolder, "WritingSystemStore"));
            await File.WriteAllTextAsync(project.FilePath, Xml(Entry("")), Encoding.UTF8);
            var shared = Path.Combine(project.ProjectFolder, "LexiconSettings.plsx");
            await File.WriteAllTextAsync(shared, SharedSettings("en", "fr"));
            var ldml = Path.Combine(project.ProjectFolder, "WritingSystemStore", "en.ldml");
            var settings = Path.Combine(project.ProjectFolder, "settings.xml");
            await File.WriteAllTextAsync(ldml, """<ldml><identity><language type="en" /></identity></ldml>""");
            await File.WriteAllTextAsync(settings, "a");
            var before = RawProject.Load(project);
            await File.WriteAllTextAsync(ldml, """<ldml><identity><language type="fr" /></identity></ldml>""");
            await File.WriteAllTextAsync(settings, "b");
            await File.WriteAllTextAsync(shared, SharedSettings("fr", "en").Replace("name of fr", "changed"));
            RawComparison.FindDamage(before, RawProject.Load(project)).Should().BeEquivalentTo(
            [
                new Finding(FindingKind.Damaged, "(writing system file).identity/language"),
                new Finding(FindingKind.Damaged, "(other file).Content"),
                new Finding(FindingKind.Damaged, "(shared settings).LanguageName"),
            ]);
        }
        finally
        {
            Directory.Delete(folder, true);
        }
    }

    [Theory]
    [InlineData("en", true)]
    [InlineData("fr", false)]
    public async Task AbbreviationThatDoesNotArrive_IsAFindingUnlessTheWritingSystemIsHidden(string current, bool isFinding)
    {
        var folder = Directory.CreateTempSubdirectory("SyncChecks").FullName;
        try
        {
            var project = new FwDataMiniLcmBridge.FwDataProject("p", folder);
            Directory.CreateDirectory(project.ProjectFolder);
            await File.WriteAllTextAsync(project.FilePath, Xml($"""<rt class="LangProject" guid="1"><CurVernWss><Uni>{current}</Uni></CurVernWss></rt>"""), Encoding.UTF8);
            var before = await LoadWithAbbreviation("a");
            var target = await LoadWithAbbreviation("b");
            RawComparison.Compare(before, target, before).Findings
                .Should().Equal(isFinding ? [new Finding(FindingKind.NotApplied, "(shared settings).Abbreviation")] : []);
            RawComparison.FindDamage(before, target).Should().Equal(new Finding(FindingKind.Damaged, "(shared settings).Abbreviation"));

            async Task<RawProject> LoadWithAbbreviation(string abbreviation)
            {
                await File.WriteAllTextAsync(Path.Combine(project.ProjectFolder, "LexiconSettings.plsx"),
                    $"""<Settings><WritingSystems><WritingSystem id="en"><Abbreviation>{abbreviation}</Abbreviation></WritingSystem></WritingSystems></Settings>""");
                return RawProject.Load(project);
            }
        }
        finally
        {
            Directory.Delete(folder, true);
        }
    }

    private static string SharedSettings(params string[] codes) =>
        $"<Settings><WritingSystems>{string.Concat(codes.Select(c => $"""<WritingSystem id="{c}"><LanguageName>name of {c}</LanguageName></WritingSystem>"""))}</WritingSystems></Settings>";

    private static string Word(string id, string headword, int number) =>
        $"""<rt class="LexEntry" guid="{id}"><HomographNumber val="{number}" /><CitationForm><AUni ws="seh">{headword}</AUni></CitationForm></rt>""";

    private static (string[] Findings, bool OnlyCorrections) Numbered((string Headword, int Number)[] before, int[] after, string? added = null)
    {
        const string project = """<rt class="LangProject" guid="50000000-0000-0000-0000-000000000001"><CurVernWss><Uni>seh en</Uni></CurVernWss></rt>""";
        var words = before.Select((word, i) => (word.Headword, word.Number, After: after[i], Id: $"10000000-0000-0000-0000-00000000000{i}")).ToArray();
        var findings = RawComparison.FindDamage(
            Project([project, .. words.Select(w => Word(w.Id, w.Headword, w.Number))]),
            Project([project, .. words.Select(w => Word(w.Id, w.Headword, w.After)), added ?? ""]), null, out var onlyCorrections);
        return ([.. findings.Select(f => f.ToString())], onlyCorrections);
    }

    private const string Corrected = "Damaged: LexEntry.HomographNumber (corrected) x";
    private const string WrongNumber = "Damaged: LexEntry.HomographNumber x";

    [Fact]
    public void AWrongHomographNumberPutRight_IsCorrected()
    {
        Numbered([("a", 0), ("a", 2)], [1, 2]).Should().BeEquivalentTo((new[] { Corrected + 1 }, true));
        Numbered([("a", 0), ("a", 0)], [2, 1]).Should().BeEquivalentTo((new[] { Corrected + 2 }, true));
        Numbered([("", 3), ("a", 0)], [0, 0]).Should().BeEquivalentTo((new[] { Corrected + 1 }, true));
    }

    [Fact]
    public void AnyOtherNewHomographNumber_IsDamaged()
    {
        // It was right
        Numbered([("a", 1), ("a", 2)], [2, 1]).Should().BeEquivalentTo((new[] { WrongNumber + 2 }, false));
        // It isn't right now
        Numbered([("a", 0), ("a", 2)], [3, 2]).Should().BeEquivalentTo((new[] { WrongNumber + 1 }, false));
        Numbered([("", 3), ("a", 0)], [1, 0]).Should().BeEquivalentTo((new[] { WrongNumber + 1 }, false));
        Numbered([("", 0), ("a", 0)], [1, 0]).Should().BeEquivalentTo((new[] { WrongNumber + 1 }, false));
        // The homographs have changed places
        Numbered([("a", 0), ("a", 2)], [2, 1]).Should().BeEquivalentTo((new[] { WrongNumber + 2 }, false));
    }

    [Fact]
    public void ACorrectedHomographNumber_DoesNotExcuseAnythingElse()
    {
        var (findings, onlyCorrections) = Numbered([("a", 0), ("a", 2)], [1, 2], added: Sense(Gloss("new"), owner: "10000000-0000-0000-0000-000000000000"));
        findings.Should().Contain(Corrected + 1).And.HaveCountGreaterThan(1);
        onlyCorrections.Should().BeFalse();
        // Another word's right number changed too
        Numbered([("a", 0), ("a", 2), ("b", 0)], [1, 2, 1]).Should().BeEquivalentTo((new[] { Corrected + 1, WrongNumber + 1 }, false));
    }

    private static string EntryRef(int refType, string content) =>
        $"""<rt class="LexEntryRef" guid="{MsaA}" ownerguid="{EntryId}"><RefType val="{refType}" />{content}</rt>""";
    private static string Refers(string property, string id) => $"""<{property}><objsur guid="{id}" t="r" /></{property}>""";

    [Fact]
    public void AReferenceThatLinksNothing_MayStayAsItWas()
    {
        foreach (var reference in new[] { EntryRef(1, ""), EntryRef(0, Refers("VariantEntryTypes", Noun)) })
        {
            Compare(reference, "", reference).Findings.Should().BeEmpty();
            Compare("", reference, "").Findings.Should().BeEmpty();
            // Nobody asked for these
            Compare(reference, reference, "").Findings.Should().ContainSingle();
            Compare("", "", reference).Findings.Should().Contain(f => f.Kind == FindingKind.Damaged && f.Subject.EndsWith(RawComparison.Created));
        }
    }

    [Fact]
    public void AReferenceThatLinksNothing_KeepsWhatIsInIt() =>
        Compare(EntryRef(0, Refers("VariantEntryTypes", Noun)), "", EntryRef(0, "")).Findings
            .Should().ContainSingle().Which.Subject.Should().StartWith("LexEntryRef(variant).VariantEntryTypes");

    [Fact]
    public void AReferenceThatLinksSomething_HasToArrive()
    {
        foreach (var reference in new[]
        {
            EntryRef(1, Refers("ComponentLexemes", OtherEntryId)), EntryRef(1, Refers("ComplexEntryTypes", Noun)), EntryRef(1, """<Summary><AStr ws="en"><Run ws="en">a</Run></AStr></Summary>"""),
            EntryRef(0, Refers("ComponentLexemes", OtherEntryId)),
        })
        {
            Compare(reference, "", reference).Findings.Should().ContainSingle().Which.Subject.Should().EndWith(RawComparison.Deleted);
            Compare("", reference, "").Findings.Should().ContainSingle().Which.Subject.Should().EndWith(RawComparison.Created);
        }
        Compare(EntryRef(1, Refers("ComplexEntryTypes", Noun)), "", EntryRef(1, "")).Findings
            .Should().Equal(new Finding(FindingKind.NotApplied, $"LexEntryRef.{RawComparison.Emptied}"));
    }
}
