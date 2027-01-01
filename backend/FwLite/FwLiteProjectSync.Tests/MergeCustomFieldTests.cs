using FwDataMiniLcmBridge.Tests.MiniLcmTests;
using FwLiteProjectSync.Tests.Fixtures;
using MiniLcm;
using MiniLcm.Models;
using SIL.LCModel;
using SIL.LCModel.Core.Cellar;
using SIL.LCModel.Core.Text;
using SIL.LCModel.Infrastructure;

namespace FwLiteProjectSync.Tests;

/// <summary>
/// Texts in custom fields and links from reversal entries, when A(a1) is merged into B(b1) and the meanings are combined.
/// FieldWorks joins the texts of both. No text may be lost, and what somebody edited meanwhile takes the place of the old one.
/// </summary>
[Trait("Category", "Integration")]
public class MergeCustomFieldTests(SyncFixture fixture) : MergeSyncTestsBase(fixture)
{
    private static readonly CellarPropertyType[] Types = [CellarPropertyType.String, CellarPropertyType.MultiUnicode, CellarPropertyType.MultiString];

    public static TheoryData<bool, CellarPropertyType, bool> Cases
    {
        get
        {
            var cases = new TheoryData<bool, CellarPropertyType, bool>();
            foreach (var type in Types)
            foreach (var ofASense in new[] { false, true })
            foreach (var inLite in new[] { false, true }) cases.Add(inLite, type, ofASense);
            return cases;
        }
    }

    public override async Task InitializeAsync()
    {
        await base.InitializeAsync();
        CreateCustomFields(Types);

        if ((await FwData.GetWritingSystems()).Analysis.All(ws => ws.WsId.Code != "fr"))
            await FwData.CreateWritingSystem(new WritingSystem { Id = Guid.NewGuid(), WsId = "fr", Name = "fr", Abbreviation = "fr", Font = "Arial", Type = WritingSystemType.Analysis });

        await CreateEntry(FwData, "A", Sense("a1", "ea"));
        await CreateEntry(FwData, "B", Sense("b1", "eb"));
    }

    private async Task Set(IMiniLcmApi api, string name, CellarPropertyType type, string? text, string ws = "en")
    {
        var ofASense = char.IsLower(name[0]);
        CustomFieldText[] texts = [new(Field(type, ofASense), ws, text is null ? null : new RichString(text, ws))];
        if (ofASense) await api.SetCustomFieldTexts<Sense>(await EntryOf(api, name), Id(name), texts);
        else await api.SetCustomFieldTexts<Entry>(Id(name), Id(name), texts);
    }

    /// <returns>the text of B, or b1</returns>
    private async Task<string> Text(IMiniLcmApi api, CellarPropertyType type, bool ofASense)
    {
        var entry = await Entry(api, "B");
        var values = (ofASense ? entry.Senses.Single(s => s.Id == Id("b1")).CustomFields : entry.CustomFields)!;
        return values.Texts.TryGetValue(Field(type, ofASense), out var texts) ? texts.Single().Value.GetPlainText() : "";
    }

    private async Task Merge(bool inLite)
    {
        if (inLite) await MergeInLite("A", "B", ("a1", "b1"));
        else MergeInFieldWorks("A", "B", ("a1", "b1"));
    }

    private async Task<string> SyncedText(CellarPropertyType type, bool ofASense)
    {
        await SyncTwice();
        var text = await Text(Crdt, type, ofASense);
        (await Text(FwData, type, ofASense)).Should().Be(text);
        return text;
    }

    /// <summary>
    /// FLEx itself loses these: its merge leaves out formatted texts in several languages, and says nothing. LexEntryMerge moves them, for merges made in Lite.
    /// If this changes in liblcm, that workaround can go.
    /// </summary>
    private static bool FieldWorksDropsIt(bool inLite, CellarPropertyType type) => !inLite && type == CellarPropertyType.MultiString;

    private static (string A, string B) Pair(bool ofASense) => ofASense ? ("a1", "b1") : ("A", "B");

    /// <summary>Reading them takes time, so FieldWorks projects are opened without</summary>
    [Fact]
    public async Task TheSyncReadsThem_WithoutBeingAsked()
    {
        await Set(FwData, "B", CellarPropertyType.String, "one");
        FwData.ReadCustomFieldValues = false;
        await Fixture.SyncService.Import(Crdt, FwData);

        (await Text(Crdt, CellarPropertyType.String, false)).Should().Be("one");
    }

    [Theory, MemberData(nameof(Cases))]
    public async Task TheTextsOfBoth_AreKept(bool inLite, CellarPropertyType type, bool ofASense)
    {
        var (a, b) = Pair(ofASense);
        await Set(FwData, a, type, "one");
        await Set(FwData, b, type, "two");
        await Import();

        await Merge(inLite);

        (await SyncedText(type, ofASense)).Should().MatchRegex(FieldWorksDropsIt(inLite, type) ? "^two$" : "^two;? one$");
    }

    [Theory, MemberData(nameof(Cases))]
    public async Task OnlyTheMergedOneHadAText(bool inLite, CellarPropertyType type, bool ofASense)
    {
        await Set(FwData, Pair(ofASense).A, type, "one");
        await Import();

        await Merge(inLite);

        (await SyncedText(type, ofASense)).Should().Be(FieldWorksDropsIt(inLite, type) ? "" : "one");
    }

    [Theory, MemberData(nameof(Cases))]
    public async Task TextsThatWereChangedInLite_TakeThePlaceOfTheOldOnes(bool inLite, CellarPropertyType type, bool ofASense)
    {
        var (a, b) = Pair(ofASense);
        await Set(FwData, a, type, "one");
        await Set(FwData, b, type, "two");
        await Import();

        await Set(Crdt, a, type, "uno");
        await Set(Crdt, b, type, "due");
        await Merge(inLite);

        (await SyncedText(type, ofASense)).Should().MatchRegex("^due;? uno$");
    }

    [Theory, MemberData(nameof(Cases))]
    public async Task ATextThatIsNewInLite_IsKept(bool inLite, CellarPropertyType type, bool ofASense)
    {
        var (a, b) = Pair(ofASense);
        await Set(FwData, b, type, "two");
        await Import();

        await Set(Crdt, a, type, "uno");
        await Merge(inLite);

        (await SyncedText(type, ofASense)).Should().Be("two; uno");
    }

    /// <summary>When FieldWorks merged, it is the usual conflict: both changed the text of B, and FieldWorks wins</summary>
    /// <summary>Lite's merge of A into C says nothing about the text of B, also when FieldWorks merged both into B</summary>
    [Theory, InlineData(false), InlineData(true)]
    public async Task MergedIntoAThirdWord_AnEditDoesntReplaceTheTextsThatFieldWorksJoined(bool ofASense)
    {
        const CellarPropertyType type = CellarPropertyType.MultiUnicode;
        await CreateEntry(FwData, "C", Sense("c1", "ec"));
        await Set(FwData, ofASense ? "b1" : "B", type, "dog");
        await Set(FwData, ofASense ? "c1" : "C", type, "cat");
        await Import();

        await MergeInLite("A", "C", ("a1", "c1"));
        await Set(Crdt, ofASense ? "b1" : "B", type, "dog, not cat");
        MergeInFieldWorks("C", "B", ("c1", "b1"));
        MergeInFieldWorks("A", "B", ("a1", "b1"));

        (await SyncedText(type, ofASense)).Should().Be("dog, not cat cat");
    }

    [Theory]
    [InlineData(CellarPropertyType.String, false), InlineData(CellarPropertyType.String, true)]
    [InlineData(CellarPropertyType.MultiUnicode, false), InlineData(CellarPropertyType.MultiUnicode, true)]
    [InlineData(CellarPropertyType.MultiString, false), InlineData(CellarPropertyType.MultiString, true)]
    public async Task ATextThatIsNewInTheRemainingOne_IsKeptWhenLiteMerged(CellarPropertyType type, bool ofASense)
    {
        var (a, b) = Pair(ofASense);
        await Set(FwData, a, type, "one");
        await Import();

        await Set(Crdt, b, type, "due");
        await Merge(inLite: true);

        (await SyncedText(type, ofASense)).Should().ContainAll("one", "due");
    }

    [Theory, MemberData(nameof(Cases))]
    public async Task TextsThatWereChangedInFieldWorks_AreKept(bool inLite, CellarPropertyType type, bool ofASense)
    {
        var (a, b) = Pair(ofASense);
        await Set(FwData, a, type, "one");
        await Set(FwData, b, type, "two");
        await Import();

        await Set(FwData, a, type, "uno");
        await Set(FwData, b, type, "due");
        await Merge(inLite);

        (await SyncedText(type, ofASense)).Should().MatchRegex(FieldWorksDropsIt(inLite, type) ? "^due$" : "^due;? uno$");
    }

    [Theory]
    [InlineData(CellarPropertyType.String, false), InlineData(CellarPropertyType.String, true)]
    [InlineData(CellarPropertyType.MultiUnicode, false), InlineData(CellarPropertyType.MultiUnicode, true)]
    [InlineData(CellarPropertyType.MultiString, false), InlineData(CellarPropertyType.MultiString, true)]
    public async Task OnlyTheRemainingOneWasChangedInFieldWorks_WhenLiteMerged(CellarPropertyType type, bool ofASense)
    {
        var (a, b) = Pair(ofASense);
        await Set(FwData, a, type, "one");
        await Set(FwData, b, type, "two");
        await Import();

        await Set(FwData, b, type, "due");
        await Merge(inLite: true);

        (await SyncedText(type, ofASense)).Should().Be("due; one");
    }

    /// <summary>The remaining one had no text at the last sync, so the merge gave it that of the other one</summary>
    [Theory]
    [InlineData(CellarPropertyType.String, false), InlineData(CellarPropertyType.String, true)]
    [InlineData(CellarPropertyType.MultiUnicode, false), InlineData(CellarPropertyType.MultiUnicode, true)]
    [InlineData(CellarPropertyType.MultiString, false), InlineData(CellarPropertyType.MultiString, true)]
    public async Task ATextThatIsNewInTheRemainingOneInFieldWorks_DoesntReplaceTheOther(CellarPropertyType type, bool ofASense)
    {
        var (a, b) = Pair(ofASense);
        await Set(FwData, a, type, "one");
        await Import();

        await Set(FwData, b, type, "due");
        await Merge(inLite: true);

        (await SyncedText(type, ofASense)).Should().Be("due; one");
    }

    /// <summary>One side wrote the first text of both words, while the other side merged them</summary>
    [Theory, MemberData(nameof(Cases))]
    public async Task TheFirstTextsOfBoth_AreJoined(bool inLite, CellarPropertyType type, bool ofASense)
    {
        var (a, b) = Pair(ofASense);
        await Import();
        await Merge(inLite);
        // "obsolete" isn't a part that somebody joined
        await Set(inLite ? FwData : Crdt, a, type, "obsolete");
        await Set(inLite ? FwData : Crdt, b, type, "not obsolete");

        (await SyncedText(type, ofASense)).Should().Be("not obsolete; obsolete");
    }

    /// <summary>One side merged and so gave B the text of A. On the other side somebody wrote the first one of B</summary>
    [Theory, MemberData(nameof(Cases))]
    public async Task TheFirstTextOfTheRemainingOne_WrittenDuringAMerge_IsKept(bool inLite, CellarPropertyType type, bool ofASense)
    {
        var (a, b) = Pair(ofASense);
        await Set(FwData, a, type, "one");
        await Import();
        await Merge(inLite);
        await Set(inLite ? FwData : Crdt, b, type, "due");

        (await SyncedText(type, ofASense)).Should().Be(FieldWorksDropsIt(inLite, type) ? "due" : "due; one");
    }

    /// <summary>The word that stays was made after the last sync, by the one who merged</summary>
    [Theory, MemberData(nameof(Cases))]
    public async Task ATextThatChanged_WhenTheRemainingOneIsNew(bool inLite, CellarPropertyType type, bool ofASense)
    {
        await CreateEntry(FwData, "C", Sense("c1", "ec"));
        var c = ofASense ? "c1" : "C";
        await Set(FwData, c, type, "one");
        await Import();

        await CreateEntry(inLite ? Crdt : FwData, "N", Sense("n1", "en"));
        if (inLite) await MergeInLite("C", "N", ("c1", "n1"));
        else MergeInFieldWorks("C", "N", ("c1", "n1"));
        await Set(inLite ? FwData : Crdt, c, type, "uno");
        await SyncTwice();

        var n = await Entry(FwData, "N");
        (ofASense ? n.Senses.Single().CustomFields : n.CustomFields)!.Texts[Field(type, ofASense)]["en"].GetPlainText().Should().Be("uno");
    }

    [Theory, InlineData(false), InlineData(true)]
    public async Task AFormattedTextThatChanged_KeepsItsFormat(bool inLite)
    {
        await Set(FwData, "A", CellarPropertyType.String, "one");
        await Set(FwData, "B", CellarPropertyType.String, "two");
        await Import();

        var api = (IMiniLcmApi)(inLite ? FwData : Crdt);
        await api.SetCustomFieldTexts<Entry>(Id("A"), Id("A"), [new(Field(CellarPropertyType.String, false), "en", new RichString([new RichSpan { Text = "uno", Ws = "en", Bold = RichTextToggle.On }]))]);
        await Merge(inLite);
        await SyncTwice();

        var spans = (await Entry(FwData, "B")).CustomFields!.Texts[Field(CellarPropertyType.String, false)]["en"].Spans;
        spans.Where(s => s.Bold == RichTextToggle.On).Should().ContainSingle().Which.Text.Should().Be("uno");
        spans.Where(s => s.Bold != RichTextToggle.On).Should().NotBeEmpty();
    }

    [Theory, MemberData(nameof(Cases))]
    public async Task ATextInAnotherLanguage_IsKept(bool inLite, CellarPropertyType type, bool ofASense)
    {
        var (a, b) = Pair(ofASense);
        await Set(FwData, a, type, "un", "fr");
        await Set(FwData, b, type, "two");
        await Import();
        await Set(Crdt, a, type, "deux", "fr");
        await Merge(inLite);
        await SyncTwice();

        foreach (var api in new IMiniLcmApi[] { Crdt, FwData })
        {
            var entry = await Entry(api, "B");
            var texts = (ofASense ? entry.Senses.Single().CustomFields : entry.CustomFields)!.Texts[Field(type, ofASense)];
            // A field of the type String has room for only one, with runs in several languages
            if (type == CellarPropertyType.String) texts.Should().ContainSingle().Which.Value.GetPlainText().Should().ContainAll("two", "deux");
            else texts.ToDictionary(t => t.Key.Code, t => t.Value.GetPlainText()).Should().Equal(new Dictionary<string, string> { ["en"] = "two", ["fr"] = "deux" });
        }
    }

    /// <summary>Where there is room for one text, its language is that of the text, or the two sides would never be the same</summary>
    [Theory, InlineData(false), InlineData(true)]
    public async Task ASingleText_KeepsItsLanguage(bool inLite)
    {
        await Import();
        await Set(inLite ? FwData : Crdt, "A", CellarPropertyType.String, "un", "fr");
        await Merge(inLite);
        await SyncTwice();

        (await Entry(Crdt, "B")).CustomFields!.Texts[Field(CellarPropertyType.String, false)].Should().ContainSingle().Which.Key.Code.Should().Be("fr");
    }

    /// <summary>The merge itself has them, also in a project that never syncs with FieldWorks</summary>
    [Theory]
    [InlineData(false), InlineData(true)]
    public async Task MergingInLite_KeepsTheTextsWithoutAFieldWorksThatKnowsThem(bool ofASense)
    {
        await Import();
        await CreateEntry(Crdt, "N", Sense("n1"));
        await Set(Crdt, ofASense ? "n1" : "N", CellarPropertyType.MultiUnicode, "one");
        await MergeInLite("N", "B", ("n1", "b1"));

        (await Text(Crdt, CellarPropertyType.MultiUnicode, ofASense)).Should().Be("one");
        (await SyncedText(CellarPropertyType.MultiUnicode, ofASense)).Should().Be("one");
    }

    /// <summary>The changes are in both projects, but the snapshot is from before</summary>
    [Theory, MemberData(nameof(Cases))]
    public async Task ASyncThatWasKilled_WritesNothingTwice(bool inLite, CellarPropertyType type, bool ofASense)
    {
        var (a, b) = Pair(ofASense);
        await Set(FwData, a, type, "one");
        await Set(FwData, b, type, "two");
        await Import();
        await Set(Crdt, a, type, "uno");
        await Merge(inLite);
        await Fixture.SyncService.Sync(Crdt, FwData, await SavedSnapshot());

        // FieldWorks joins with a space
        (await SyncedText(type, ofASense)).Should().MatchRegex("^two;? uno$");
    }

    [Theory]
    [InlineData(CellarPropertyType.String, false), InlineData(CellarPropertyType.String, true)]
    [InlineData(CellarPropertyType.MultiUnicode, false), InlineData(CellarPropertyType.MultiUnicode, true)]
    [InlineData(CellarPropertyType.MultiString, false), InlineData(CellarPropertyType.MultiString, true)]
    public async Task TheSameMergeOnBothSides(CellarPropertyType type, bool ofASense)
    {
        var (a, b) = Pair(ofASense);
        await Set(FwData, a, type, "one");
        await Set(FwData, b, type, "two");
        await Import();

        await Merge(inLite: true);
        await Merge(inLite: false);

        (await SyncedText(type, ofASense)).Should().Be("two; one");
    }

    [Theory]
    [InlineData(CellarPropertyType.String, false), InlineData(CellarPropertyType.String, true)]
    [InlineData(CellarPropertyType.MultiUnicode, false), InlineData(CellarPropertyType.MultiUnicode, true)]
    public async Task TheOppositeMergeOnBothSides(CellarPropertyType type, bool ofASense)
    {
        var (a, b) = Pair(ofASense);
        await Set(FwData, a, type, "one");
        await Set(FwData, b, type, "two");
        await Import();

        await Merge(inLite: true);
        MergeInFieldWorks("B", "A", ("b1", "a1"));
        await SyncTwice();

        var values = (await Crdt.GetAllEntries().ToArrayAsync()).SelectMany(e => ofASense ? e.Senses.Select(s => s.CustomFields!) : [e.CustomFields!]);
        var words = values.SelectMany(v => v.Texts.Values).Should().ContainSingle().Which["en"].GetPlainText().Split([' ', ';'], StringSplitOptions.RemoveEmptyEntries).Order();
        if (Fixture.SyncConfig.RepeatFieldWorksMergesInCrdt) words.Should().Equal("one", "two");
        // Known limit: when the merge is synced as moves, a text that both have is there twice
        else words.Distinct().Should().Equal("one", "two");
    }

    /// <summary>It knows custom fields, but not merges: it writes the joined text, and goes on showing both words</summary>
    [Theory]
    [InlineData(CellarPropertyType.String, false), InlineData(CellarPropertyType.String, true)]
    [InlineData(CellarPropertyType.MultiUnicode, false), InlineData(CellarPropertyType.MultiUnicode, true)]
    [InlineData(CellarPropertyType.MultiString, false), InlineData(CellarPropertyType.MultiString, true)]
    public async Task AnOlderFwHeadless_SyncedTheJoinedTextFirst(CellarPropertyType type, bool ofASense)
    {
        var (a, b) = Pair(ofASense);
        await Set(FwData, a, type, "one");
        await Set(FwData, b, type, "two");
        await Import();
        await Set(Crdt, b, type, "two; one");
        await Sync();

        await Merge(inLite: true);

        (await SyncedText(type, ofASense)).Should().Be("two; one");
    }

    /// <summary>A phone that was offline, or has an older app, merges without the texts of fields that it doesn't know. The server knows them</summary>
    [Theory]
    [InlineData(CellarPropertyType.String, false, null), InlineData(CellarPropertyType.String, true, null)]
    [InlineData(CellarPropertyType.MultiUnicode, false, null), InlineData(CellarPropertyType.MultiUnicode, true, null)]
    [InlineData(CellarPropertyType.MultiString, false, null), InlineData(CellarPropertyType.MultiString, true, null)]
    [InlineData(CellarPropertyType.String, false, "uno"), InlineData(CellarPropertyType.String, true, "uno")]
    [InlineData(CellarPropertyType.MultiString, false, "uno"), InlineData(CellarPropertyType.MultiString, true, "uno")]
    public async Task ADeviceMergedThatDoesNotKnowTheField(CellarPropertyType type, bool ofASense, string? editedElsewhere)
    {
        var (a, b) = Pair(ofASense);
        await Set(FwData, a, type, "one");
        await Set(FwData, b, type, "two");
        await Import();

        await MergeWithoutCustomTexts(editedElsewhere is null ? null : () => Set(Crdt, a, type, editedElsewhere));

        (await SyncedText(type, ofASense)).Should().MatchRegex($"^two;? {editedElsewhere ?? "one"}$");
    }

    /// <summary>"cat" is a word in the other text, but not one that a merge joined to it</summary>
    [Theory]
    [InlineData(CellarPropertyType.String, false), InlineData(CellarPropertyType.String, true)]
    [InlineData(CellarPropertyType.MultiUnicode, false), InlineData(CellarPropertyType.MultiUnicode, true)]
    [InlineData(CellarPropertyType.MultiString, false), InlineData(CellarPropertyType.MultiString, true)]
    public async Task ADeviceMergedThatDoesNotKnowTheField_AndTheTextsShareAWord(CellarPropertyType type, bool ofASense)
    {
        var (a, b) = Pair(ofASense);
        await Set(FwData, a, type, "cat");
        await Set(FwData, b, type, "cat food");
        await Import();

        await MergeWithoutCustomTexts();

        (await SyncedText(type, ofASense)).Should().Be("cat food; cat");
    }

    /// <summary>Lite chose one of the two, and it only starts with the same word. So both changed the text, and FieldWorks wins</summary>
    [Theory]
    [InlineData(CellarPropertyType.String), InlineData(CellarPropertyType.MultiUnicode), InlineData(CellarPropertyType.MultiString)]
    public async Task AWordOfAChosenText_IsntReplaced(CellarPropertyType type)
    {
        await Set(FwData, "A", type, "cat food");
        await Set(FwData, "B", type, "cat");
        await Import();

        await MergeInLite("A", "B", result => result.CustomFields!.Texts[Field(type, false)]["en"] = new RichString("cat food", "en"));
        await Set(FwData, "B", type, "dog");

        (await SyncedText(type, false)).Should().Be("dog");
    }

    /// <summary>Also when they left out a text: that isn't one that the merge forgot</summary>
    [Theory]
    [InlineData(CellarPropertyType.String, "chosen"), InlineData(CellarPropertyType.String, "")]
    [InlineData(CellarPropertyType.MultiString, "chosen"), InlineData(CellarPropertyType.MultiString, "")]
    public async Task WhatWasChosenInLite_Wins(CellarPropertyType type, string chosen)
    {
        await Set(FwData, "A", type, "one");
        await Set(FwData, "B", type, "two");
        await Import();

        await MergeInLite("A", "B", result =>
        {
            if (chosen == "") result.CustomFields!.Texts.Remove(Field(type, false));
            else result.CustomFields!.Texts[Field(type, false)]["en"] = new RichString(chosen, "en");
        });

        (await SyncedText(type, false)).Should().Be(chosen);
    }

    /// <summary>On the merge page the user sees both texts. Keeping that of the remaining one changes nothing there, but it is a choice too</summary>
    [Theory]
    [InlineData(CellarPropertyType.String, false), InlineData(CellarPropertyType.String, true)]
    [InlineData(CellarPropertyType.MultiUnicode, false), InlineData(CellarPropertyType.MultiUnicode, true)]
    [InlineData(CellarPropertyType.MultiString, false), InlineData(CellarPropertyType.MultiString, true)]
    public async Task OnlyTheTextOfTheRemainingOne_WasChosenInLite(CellarPropertyType type, bool ofASense)
    {
        var (a, b) = Pair(ofASense);
        await Set(FwData, a, type, "one");
        await Set(FwData, b, type, "two");
        await Import();

        var target = await Entry(Crdt, "B");
        await Crdt.MergeEntries(await Entry(Crdt, "A"), target, target.Copy(), new Dictionary<Guid, Guid> { [Id("a1")] = Id("b1") }, customTextsChosen: true);

        (await SyncedText(type, ofASense)).Should().Be("two");
    }

    /// <summary>With the same headword it looks like a merge, but that would have kept the custom text. The one with nothing lost still counts as a merge</summary>
    [Theory]
    [InlineData(CellarPropertyType.String, false), InlineData(CellarPropertyType.String, true)]
    [InlineData(CellarPropertyType.MultiUnicode, false), InlineData(CellarPropertyType.MultiUnicode, true)]
    public async Task AMeaningMovedAndTheWordDeletedInFieldWorks_IsntAMerge(CellarPropertyType type, bool hadAText)
    {
        await Edit(FwData, "A", e => e.LexemeForm["en"] = "B");
        if (hadAText) await Set(FwData, "A", type, "one");
        await Import();
        await Edit(Crdt, "A", e => e.Note["en"] = new RichString("new in Lite", "en"));

        FwData.Do(() =>
        {
            LexEntry("B").SensesOS.Add(LexSense("a1"));
            LexEntry("A").Delete();
        });
        await SyncTwice();

        var note = (await Entry(FwData, "B")).Note;
        (note.TryGetValue("en", out var text) ? text.GetPlainText() : "").Should().Be(hadAText ? "" : "new in Lite");
    }

    /// <summary>The same for a meaning, whose example moved to one with the same gloss</summary>
    [Theory, InlineData(false), InlineData(true)]
    public async Task AnExampleMovedAndTheMeaningDeletedInFieldWorks_IsntAMerge(bool hadAText)
    {
        await Edit(FwData, "A", e => e.Senses[0].Gloss["en"] = "b1");
        if (hadAText) await Set(FwData, "a1", CellarPropertyType.String, "one");
        await Import();
        await Edit(Crdt, "A", e => e.Senses[0].Definition["en"] = new RichString("new in Lite", "en"));

        FwData.Do(() =>
        {
            LexSense("b1").ExamplesOS.Add(LexSense("a1").ExamplesOS[0]);
            LexSense("a1").Delete();
        });
        await SyncTwice();

        var definition = (await Entry(FwData, "B")).Senses.Single().Definition;
        (definition.TryGetValue("en", out var text) ? text.GetPlainText() : "").Should().Be(hadAText ? "" : "new in Lite");
    }

    [Theory, InlineData(false), InlineData(true)]
    public async Task ADeviceMergedThatDoesNotKnowTheField_AndTheRemainingOneHadNoText(bool ofASense)
    {
        await Set(FwData, Pair(ofASense).A, CellarPropertyType.String, "one");
        await Import();

        await MergeWithoutCustomTexts();

        (await SyncedText(CellarPropertyType.String, ofASense)).Should().Be("one");
    }

    /// <summary>The first sync that brings the field here also brings the merge to FieldWorks</summary>
    [Theory, MemberData(nameof(Cases))]
    public async Task TheFieldIsNew_InTheSameSyncAsTheMerge(bool inLite, CellarPropertyType type, bool ofASense)
    {
        await Import();
        var field = CreateCustomField($"New{type}{ofASense}{inLite}", type, ofASense);
        var (a, b) = Pair(ofASense);
        await SetField(FwData, a, field, "one");
        await SetField(FwData, b, field, "two");

        await Merge(inLite);
        await SyncTwice();

        foreach (var api in new IMiniLcmApi[] { Crdt, FwData })
            (await TextOfB(api, field, ofASense)).Should().MatchRegex(FieldWorksDropsIt(inLite, type) ? "^two$" : "^two;? one$");
    }

    /// <summary>The snapshot of a server from before custom fields says nothing about them</summary>
    [Theory, MemberData(nameof(Cases))]
    public async Task TheFirstSyncWithCustomFields_AlsoHasAMerge(bool inLite, CellarPropertyType type, bool ofASense)
    {
        FwData.ReadCustomFieldValues = false;
        await Import();
        foreach (var field in await Crdt.GetCustomFieldDefinitions().ToArrayAsync()) await Crdt.DeleteCustomFieldDefinition(field.Id);
        var old = await SavedSnapshot();
        FwData.ReadCustomFieldValues = true;
        var (a, b) = Pair(ofASense);
        await Set(FwData, a, type, "one");
        await Set(FwData, b, type, "two");

        await Merge(inLite);
        await Fixture.SyncService.Sync(Crdt, FwData, old with
        {
            CustomFieldDefinitions = null,
            Entries = [.. old.Entries.Select(e => e with { CustomFields = null, Senses = [.. e.Senses.Select(WithoutCustomFields)] })]
        });
        await Fixture.RegenerateAndGetSnapshot();
        await ShouldBeInSync();

        foreach (var api in new IMiniLcmApi[] { Crdt, FwData })
            (await Text(api, type, ofASense)).Should().MatchRegex(FieldWorksDropsIt(inLite, type) ? "^two$" : "^two;? one$");

        static Sense WithoutCustomFields(Sense sense)
        {
            var copy = sense.Copy();
            copy.CustomFields = null;
            return copy;
        }
    }

    /// <param name="meanwhile">What others do before they get the merge</param>
    private async Task MergeWithoutCustomTexts(Func<Task>? meanwhile = null)
    {
        if (meanwhile is not null) await meanwhile();
        (await Crdt.Merges.SubmitMergeEntries(Id("A"), Id("B"), new Dictionary<Guid, Guid> { [Id("a1")] = Id("b1") })).Should().BeTrue();
    }

    private Guid CreateCustomField(string name, CellarPropertyType type, bool ofASense)
    {
        var field = new FieldDescription(FwData.Cache) { Class = ofASense ? LexSenseTags.kClassId : LexEntryTags.kClassId, Name = name, Userlabel = name, HelpString = "", Type = type, WsSelector = -1 };
        FwData.Do(field.UpdateCustomField);
        return CustomFieldDefinition.MakeId(ofASense ? CustomFieldClass.Sense : CustomFieldClass.Entry, type.ToString(), name);
    }

    private async Task SetField(IMiniLcmApi api, string name, Guid fieldId, string text)
    {
        CustomFieldText[] texts = [new(fieldId, "en", new RichString(text, "en"))];
        if (char.IsLower(name[0])) await api.SetCustomFieldTexts<Sense>(await EntryOf(api, name), Id(name), texts);
        else await api.SetCustomFieldTexts<Entry>(Id(name), Id(name), texts);
    }

    private async Task<string> TextOfB(IMiniLcmApi api, Guid fieldId, bool ofASense)
    {
        var entry = await Entry(api, "B");
        var values = (ofASense ? entry.Senses.Single(s => s.Id == Id("b1")).CustomFields : entry.CustomFields)!;
        return values.Texts.TryGetValue(fieldId, out var texts) ? texts.Single().Value.GetPlainText() : "";
    }

    [Theory]
    [InlineData(CellarPropertyType.String, false), InlineData(CellarPropertyType.String, true)]
    [InlineData(CellarPropertyType.MultiUnicode, false), InlineData(CellarPropertyType.MultiUnicode, true)]
    [InlineData(CellarPropertyType.MultiString, false), InlineData(CellarPropertyType.MultiString, true)]
    public async Task UndoneInLite_AfterTheSync(CellarPropertyType type, bool ofASense)
    {
        var (a, b) = Pair(ofASense);
        await Set(FwData, a, type, "one");
        await Set(FwData, b, type, "two");
        await Import();
        await Merge(inLite: true);
        await SyncTwice();

        await Crdt.UndoMergeEntries(Id("A"));

        (await SyncedText(type, ofASense)).Should().Be("two");
        foreach (var api in new IMiniLcmApi[] { Crdt, FwData })
        {
            var entry = await Entry(api, "A");
            (ofASense ? entry.Senses.Single().CustomFields : entry.CustomFields)!.Texts[Field(type, ofASense)]["en"].GetPlainText().Should().Be("one");
        }
    }

    /// <summary>FieldWorks refuses the merge after it moved texts. The refused one keeps all it had, and nothing is lost</summary>
    [Theory, InlineData(false), InlineData(true)]
    public async Task AMergeThatLiblcmRefuses_KeepsTheTexts(bool ofASense)
    {
        var (a, b) = Pair(ofASense);
        var classId = ofASense ? LexSenseTags.kClassId : LexEntryTags.kClassId;
        var metaData = Create<IFwMetaDataCacheManaged>();
        var paragraphs = metaData.AddCustomField(ofASense ? "LexSense" : "LexEntry", "Paragraphs", CellarPropertyType.OwningAtomic, StTextTags.kClassId);
        var refused = metaData.AddCustomField(ofASense ? "LexSense" : "LexEntry", "Refused", CellarPropertyType.OwningAtomic, LexPronunciationTags.kClassId);
        var hvo = ofASense ? LexSense("a1").Hvo : LexEntry("A").Hvo;
        var data = FwData.Cache.DomainDataByFlid;
        FwData.Do(() =>
        {
            var text = (IStText)FwData.Cache.ServiceLocator.GetObject(data.MakeNewObject(StTextTags.kClassId, hvo, paragraphs, -2));
            text.AddNewTextPara(null).Contents = TsStringUtils.MakeString("paragraph", FwData.Cache.DefaultAnalWs);
            data.MakeNewObject(LexPronunciationTags.kClassId, hvo, refused, -2);
        });
        foreach (var type in Types)
        {
            await Set(FwData, a, type, "one");
            await Set(FwData, b, type, "two");
        }
        await Import();

        await Merge(inLite: true);
        await Sync();

        ((IStText)FwData.Cache.ServiceLocator.GetObject(data.get_ObjectProp(hvo, paragraphs))).ParagraphsOS.Should().ContainSingle();
        foreach (var type in Types)
        {
            (await SyncedText(type, ofASense)).Should().Be("two; one");
            var entries = await FwData.GetAllEntries().ToArrayAsync();
            var kept = (IHasCustomFields)(ofASense ? entries.SelectMany(e => e.Senses).Single(s => s.Id == Id("a1")) : entries.Single(e => e.Id == Id("A")));
            kept.CustomFields!.Texts[Field(type, ofASense)]["en"].GetPlainText().Should().Be("one");
        }
    }

    /// <summary>B had no text at the last sync. The side that merged wrote "dog" there, and the other one changed that of A</summary>
    [Theory, MemberData(nameof(Cases))]
    public async Task AChangedText_ThatHasTheWordsOfTheRemainingOne_DoesntReplaceIt(bool inLite, CellarPropertyType type, bool ofASense)
    {
        // FieldWorks' own merge leaves those of the merged one out
        if (!inLite && type == CellarPropertyType.MultiString) return;
        var (a, b) = ofASense ? ("a1", "b1") : ("A", "B");
        await Set(FwData, a, type, "cat");
        await Import();

        await Set(inLite ? FwData : Crdt, a, type, "dog food");
        await Set(inLite ? Crdt : FwData, b, type, "dog");
        await Merge(inLite);

        (await SyncedText(type, ofASense)).Should().BeOneOf("dog; dog food", "dog dog food");
    }

    /// <summary>FieldWorks repoints them, and the CRDT gets them from there. In the CRDT they don't keep a meaning from being merged</summary>
    [Theory, InlineData(false), InlineData(true)]
    public async Task ReversalEntries_LeadToTheRemainingMeaning(bool inLite)
    {
        var reversalId = Guid.Empty;
        FwData.Do(() =>
        {
            var index = Create<IReversalIndexRepository>().FindOrCreateIndexForWs(FwData.Cache.DefaultAnalWs);
            var reversal = Create<IReversalIndexEntryFactory>().Create();
            index.EntriesOC.Add(reversal);
            reversal.SensesRS.Add(LexSense("a1"));
            reversalId = reversal.Guid;
        });
        await Import();
        (await LinkedSenses()).Should().Equal(Id("a1"));

        await Merge(inLite);
        await SyncTwice();

        (await LinkedSenses()).Should().Equal(Id("b1"));
        Create<IReversalIndexEntryRepository>().GetObject(reversalId).SensesRS.Should().Equal(LexSense("b1"));

        async Task<Guid[]> LinkedSenses() => [.. (await Crdt.GetReversalEntries().SingleAsync(r => r.Id == reversalId)).SenseIds];
    }
}

/// <summary>The same while merges of FieldWorks are synced as moves and a delete, as they are until somebody turns the setting on</summary>
[Trait("Category", "Integration")]
public class MergeCustomFieldAsMovesTests(SyncFixture fixture) : MergeCustomFieldTests(fixture)
{
    public override async Task InitializeAsync()
    {
        await base.InitializeAsync();
        Fixture.SyncConfig.RepeatFieldWorksMergesInCrdt = false;
    }
}
