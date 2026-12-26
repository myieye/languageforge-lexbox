using FwDataMiniLcmBridge.Tests.MiniLcmTests;
using FwLiteProjectSync.Tests.Fixtures;
using MiniLcm;
using MiniLcm.Models;
using SIL.LCModel;
using SIL.LCModel.Core.Cellar;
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
        FwData.ReadCustomFieldValues = true;
        foreach (var classId in new[] { LexEntryTags.kClassId, LexSenseTags.kClassId })
        foreach (var type in Types)
        {
            FieldDescription.ClearDataAbout();
            if (FieldDescription.FieldDescriptors(FwData.Cache).Any(f => f.IsCustomField && f.Class == classId && f.Name == type.ToString())) continue;
            var field = new FieldDescription(FwData.Cache) { Class = classId, Name = type.ToString(), Userlabel = type.ToString(), HelpString = "", Type = type, WsSelector = -1 };
            FwData.Do(field.UpdateCustomField);
        }

        if ((await FwData.GetWritingSystems()).Analysis.All(ws => ws.WsId.Code != "fr"))
            await FwData.CreateWritingSystem(new WritingSystem { Id = Guid.NewGuid(), WsId = "fr", Name = "fr", Abbreviation = "fr", Font = "Arial", Type = WritingSystemType.Analysis });

        await CreateEntry(FwData, "A", Sense("a1", "ea"));
        await CreateEntry(FwData, "B", Sense("b1", "eb"));
    }

    private static Guid Field(CellarPropertyType type, bool ofASense) =>
        CustomFieldDefinition.MakeId(ofASense ? CustomFieldClass.Sense : CustomFieldClass.Entry, type.ToString(), type.ToString());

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

    /// <summary>
    /// Pending: whether a merge carries these is a question for the format of #224. Today its changes leave the custom texts of A on the deleted A, and
    /// MergeEntries doesn't look at the CustomFields of the chosen result. They come back with the next sync, from FieldWorks' own merge. They don't when
    /// FieldWorks never had A or its text, and in a project that never syncs with FieldWorks. An undo has them again, because the deleted A keeps them.
    /// </summary>
    [Theory(Skip = "Pending: merging in FW Lite alone leaves the custom texts of the merged entry behind (#224 with #202)")]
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
