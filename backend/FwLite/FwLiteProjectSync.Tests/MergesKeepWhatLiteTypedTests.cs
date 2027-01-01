using FwLiteProjectSync.Tests.Fixtures;
using LcmCrdt;
using LcmCrdt.Changes;
using LcmCrdt.Tests.Utils;
using Microsoft.Extensions.DependencyInjection;
using MiniLcm;
using MiniLcm.Media;
using MiniLcm.Models;
using MiniLcm.SyncHelpers;
using SIL.Harmony;
using SIL.Harmony.Changes;
using SIL.Harmony.Core;

namespace FwLiteProjectSync.Tests;

/// <summary>
/// Somebody merges A into B in FieldWorks while <see cref="FwLiteProjectSyncConfig.RepeatFieldWorksMergesInCrdt"/> is off. What Lite changed in A since the last sync goes along,
/// with edits that every app understands. The words are A(a1:ea a2), B(b1:eb) and C(c1), and FieldWorks also merges a1 into b1.
/// </summary>
[Trait("Category", "Integration")]
public class MergesKeepWhatLiteTypedTests(SyncFixture fixture) : MergeSyncTestsBase(fixture)
{
    private const string Merged = "B(b1:eb:ea a2) C(c1)";

    public override async Task InitializeAsync()
    {
        await base.InitializeAsync();
        Fixture.SyncConfig.RepeatFieldWorksMergesInCrdt = false;
        await CreateEntry(FwData, "A", Sense("a1", "ea"), Sense("a2"));
        await CreateEntry(FwData, "B", Sense("b1", "eb"));
        await CreateEntry(FwData, "C", Sense("c1"));
        await Import();
    }

    public enum Field { Note, LiteralMeaning, CitationForm, Gloss, Definition }

    private static readonly Field[] _fields = [Field.Note, Field.LiteralMeaning, Field.CitationForm, Field.Gloss];

    /// <param name="inDefinition">or in all the others at once</param>
    /// <param name="beforeA">the text of A at the last sync. After that Lite makes <paramref name="a"/> of it</param>
    /// <param name="beforeB">the text of B at the last sync. After that Lite makes <paramref name="b"/> of it</param>
    /// <param name="fwB">what FieldWorks wrote in B after the merge, or null</param>
    [Theory]
    [MemberData(nameof(Texts))]
    public async Task TextsTypedInTheMergedOne(bool inDefinition, string beforeA, string a, string beforeB, string b, string? fwB, string expected)
    {
        Field[] fields = inDefinition ? [Field.Definition] : _fields;
        // A meaning without any text isn't recognized as merged
        if (!inDefinition) await SetText(FwData, "A", Field.Definition, "text");
        await SetTexts(FwData, "A", beforeA);
        await SetTexts(FwData, "B", beforeB);
        await Sync();
        await SetTexts(Crdt, "A", a);
        await SetTexts(Crdt, "B", b);
        MergeInFieldWorks("A", "B", ("a1", "b1"));
        if (fwB is not null) await SetTexts(FwData, "B", fwB);

        // Also when the first sync doesn't get to save its snapshot
        if (beforeA == "") await Fixture.SyncService.Sync(Crdt, FwData, await SavedSnapshot());
        (await SyncTwice()).Should().Be(Merged);

        foreach (var field in fields)
        {
            var separator = field is Field.Gloss or Field.Definition ? "; " : " ";
            (await GetText(Crdt, "B", field)).Should().Be(expected.Replace(" + ", separator), field.ToString());
            (await GetText(FwData, "B", field)).Should().Be(expected.Replace(" + ", separator), field.ToString());
        }

        async Task SetTexts(IMiniLcmApi api, string name, string text)
        {
            foreach (var field in fields) await SetText(api, name, field, text);
        }
    }

    /// <summary>" + " is how FieldWorks joins that text, "; " how Lite does</summary>
    public static TheoryData<bool, string, string, string, string, string?, string> Texts()
    {
        TheoryData<bool, string, string, string, string, string?, string> cases = [];
        foreach (var inDefinition in new[] { false, true })
        {
            // B has none, so A's is written there
            cases.Add(inDefinition, "", "typed", "", "", null, "typed");
            cases.Add(inDefinition, "old", "typed", "", "", null, "typed");
            cases.Add(inDefinition, "old", "", "", "", null, "old");
            cases.Add(inDefinition, "old", "old", "", "", null, "old");
            // B has one, which always stays
            cases.Add(inDefinition, "", "typed", "own", "own", null, "own; typed");
            cases.Add(inDefinition, "old", "typed", "own", "own", null, "own + typed");
            cases.Add(inDefinition, "", "own", "own", "own", null, "own");
            cases.Add(inDefinition, "own", "typed", "own", "own", null, "own; typed");
            // Lite changed both
            cases.Add(inDefinition, "", "typed", "", "mine", null, "mine; typed");
            cases.Add(inDefinition, "", "same", "", "same", null, "same");
            cases.Add(inDefinition, "", "typed", "own", "mine", null, "mine; typed");
            // The merge joined A's to B's, and Lite changed B's
            cases.Add(inDefinition, "old", "old", "own", "mine", null, "mine + old");
            cases.Add(inDefinition, "old", "typed", "own", "mine", null, "mine + typed");
            // The merge gave A's to B, and Lite typed B's first one
            cases.Add(inDefinition, "old", "old", "", "mine", null, "mine; old");
            // FieldWorks changed it too
            cases.Add(inDefinition, "", "typed", "", "", "new", "new; typed");
            cases.Add(inDefinition, "", "typed", "own", "own", "new", "new; typed");
        }
        return cases;
    }

    [Theory]
    [InlineData("add a meaning", "B(b1:eb:ea a2 a3:e3) C(c1)")]
    [InlineData("add a meaning with an example of the merged one", "B(b1:eb a2 a3:ea) C(c1)")]
    [InlineData("move a meaning away", "B(b1:eb:ea) C(c1 a2)")]
    [InlineData("move a meaning to a new word", "B(b1:eb:ea) C(c1) D(a2)")]
    [InlineData("move a meaning to the same word", "B(b1:eb:ea a2) C(c1)")]
    [InlineData("move a meaning into it", "B(b1:eb:ea a2 c1) C()")]
    [InlineData("add an example", "B(b1:eb:ea:e4 a2) C(c1)")]
    [InlineData("move an example away", "B(b1:eb a2) C(c1:ea)")]
    [InlineData("move an example into it", "B(b1:ea:eb a2) C(c1)")]
    [InlineData("delete a meaning", "B(b1:eb:ea) C(c1)")]
    [InlineData("delete the merged meaning", "B(b1:eb:ea a2) C(c1)")]
    [InlineData("delete the word", "B(b1:eb:ea a2) C(c1)")]
    [InlineData("merge the other word into a third", "C(c1 b1:eb:ea a2 a3:e3)")]
    public async Task MeaningsAndExamples(string lite, string expected)
    {
        switch (lite)
        {
            case "add a meaning": await AddSense(Crdt, "A", Sense("a3", "e3")); break;
            case "add a meaning with an example of the merged one":
                await AddSense(Crdt, "A", Sense("a3"));
                await MoveExample("A", "a3", "ea");
                break;
            case "move a meaning away": await Move("a2", "C"); break;
            case "move a meaning to a new word":
                await CreateEntry(Crdt, "D");
                await Move("a2", "D");
                break;
            case "move a meaning to the same word": await Move("a2", "B"); break;
            case "move a meaning into it": await Move("c1", "A"); break;
            case "add an example": await Crdt.CreateExampleSentence(Id("A"), Id("a1"), new() { Id = New("e4"), Sentence = { { "en", new("e4", "en") } } }); break;
            case "move an example away": await MoveExample("C", "c1", "ea"); break;
            case "move an example into it": await MoveExample("A", "a1", "eb"); break;
            case "delete a meaning": await Crdt.DeleteSense(Id("A"), Id("a2")); break;
            case "delete the merged meaning": await Crdt.DeleteSense(Id("A"), Id("a1")); break;
            case "delete the word": await Crdt.DeleteEntry(Id("A")); break;
            case "merge the other word into a third":
                await AddSense(Crdt, "A", Sense("a3", "e3"));
                await MergeInLite("B", "C");
                break;
        }
        MergeInFieldWorks("A", "B", ("a1", "b1"));

        (await SyncTwice()).Should().Be(expected);
        await Fixture.Services.GetRequiredService<DataModel>().RegenerateSnapshots();
        (await ShouldBeInSync()).Should().Be(expected);
    }

    [Fact]
    public async Task APictureAddedToAMergedMeaning()
    {
        await AddPicture(Crdt, "a1", "p");
        MergeInFieldWorks("A", "B", ("a1", "b1"));
        await Sync();

        // FieldWorks can't have the same address without the file, so the rest of them isn't compared
        (await Show(Crdt)).Should().Be("B(b1:eb:ea+p a2) C(c1)");
        (await Show(FwData)).Should().Be("B(b1:eb:ea+p a2) C(c1)");
    }

    /// <summary>And not the one that A had before, which FieldWorks took away after the merge</summary>
    [Fact]
    public async Task ADomainAddedToAMergedMeaning()
    {
        SemanticDomain Domain(string code) => new() { Id = Guid.NewGuid(), Code = code, Abbreviation = new() { { "en", code } }, Name = new() { { "en", code } } };
        var (old, added) = (Domain("1.1"), Domain("1.2"));
        await FwData.CreateSemanticDomain(old);
        await FwData.CreateSemanticDomain(added);
        await FwData.AddSemanticDomainToSense(Id("a1"), old);
        await Sync();
        await Crdt.AddSemanticDomainToSense(Id("a1"), added);
        MergeInFieldWorks("A", "B", ("a1", "b1"));
        await FwData.RemoveSemanticDomainFromSense(Id("b1"), old.Id);

        (await SyncTwice()).Should().Be(Merged);
        (await Entry(FwData, "B")).Senses[0].SemanticDomains.Select(d => d.Id).Should().Equal(added.Id);
    }

    [Theory]
    [InlineData(false, "B(b1:eb:ea a2) C() D(c1)")]
    [InlineData(true, "B(b1:eb:ea a2) C()")]
    public async Task WhatLiteMovedIntoAMergedWord_GoesWhereFieldWorksMovedIt(bool isDeleted, string expected)
    {
        await Move("c1", "A");
        MergeInFieldWorks("A", "B", ("a1", "b1"));
        if (isDeleted) await FwData.DeleteSense(Id("C"), Id("c1"));
        else
        {
            await CreateEntry(FwData, "D");
            await FwData.MoveSense(Id("D"), Id("c1"), new(null, null), MoveKind.Reparent);
        }

        (await SyncTwice()).Should().Be(expected);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task WhatLiteMovedOutOfAMergedOne_IntoSomethingThatFieldWorksDeleted(bool isExample)
    {
        if (isExample) await MoveExample("C", "c1", "ea");
        else await Move("a2", "C");
        MergeInFieldWorks("A", "B", ("a1", "b1"));
        await FwData.DeleteEntry(Id("C"));

        (await SyncTwice()).Should().Be("B(b1:eb:ea a2)");
    }

    [Fact]
    public async Task ALinkToAMeaningThatLiteMovedElsewhereStays()
    {
        await CreateEntry(FwData, "D");
        await Component(FwData, "D", "A", "a2");
        await VariantLink(FwData, "D", "A", "a2");
        await Sync();
        await Move("a2", "C");
        MergeInFieldWorks("A", "B", ("a1", "b1"));

        (await SyncTwice()).Should().Be("B(b1:eb:ea) C(c1 a2) D() D>a2 D~a2");
    }

    /// <summary>B's meaning would go with A otherwise</summary>
    [Fact]
    public async Task AMeaningMovedFromTheOneThatStays()
    {
        await Move("b1", "A");
        await SetText(Crdt, "C", Field.Note, "typed");
        MergeInFieldWorks("A", "B");

        (await SyncTwice()).Should().Be("B(a1:ea a2 b1:eb) C(c1)");
    }

    /// <summary>Somebody who deletes a word doesn't want what is in it in another one, not even when a part of it went there</summary>
    [Theory]
    [InlineData("deletes it", "B(b1:eb) C(c1)", "own")]
    [InlineData("deletes it and gives B its text", "B(b1:eb) C(c1)", "own old")]
    [InlineData("moves one meaning", "B(b1:eb a1:ea) C(c1)", "own")]
    [InlineData("moves all meanings", "B(b1:eb a1:ea a2) C(c1)", "own")]
    [InlineData("moves the meanings to two words", "B(b1:eb a1:ea) C(c1 a2)", "own")]
    [InlineData("moves the example", "B(b1:eb:ea) C(c1)", "own")]
    public async Task AWordThatWasOnlyDeletedInFieldWorks(string fieldWorks, string expected, string note)
    {
        await SetText(FwData, "A", Field.Note, "old");
        await SetText(FwData, "B", Field.Note, "own");
        await Sync();
        await SetText(Crdt, "A", Field.Note, "typed");
        await SetText(Crdt, "A", Field.Gloss, "typed");
        await AddSense(Crdt, "A", Sense("a3", "e3"));
        switch (fieldWorks)
        {
            case "deletes it and gives B its text": await SetText(FwData, "B", Field.Note, "own old"); break;
            case "moves one meaning": await MoveInFieldWorks("a1", "B"); break;
            case "moves all meanings":
                await MoveInFieldWorks("a1", "B");
                await MoveInFieldWorks("a2", "B");
                break;
            case "moves the meanings to two words":
                await MoveInFieldWorks("a1", "B");
                await MoveInFieldWorks("a2", "C");
                break;
            case "moves the example": await FwData.MoveExampleSentence(Id("B"), Id("b1"), Id("ea"), new(null, null), MoveKind.Reparent); break;
        }
        await FwData.DeleteEntry(Id("A"));

        (await SyncTwice()).Should().Be(expected);
        (await GetText(FwData, "B", Field.Note)).Should().Be(note);

        Task MoveInFieldWorks(string sense, string entry) => FwData.MoveSense(Id(entry), Id(sense), new(null, null), MoveKind.Reparent);
    }

    [Fact]
    public async Task BothSidesMergeTheSame()
    {
        await SetText(Crdt, "A", Field.Note, "typed");
        await MergeInLite("A", "B", result => result.Note["en"] = new("typed", "en"), ("a1", "b1"));
        await SetText(FwData, "B", Field.Note, "new");
        MergeInFieldWorks("A", "B", ("a1", "b1"));

        (await SyncTwice()).Should().Be(Merged);
        (await GetText(FwData, "B", Field.Note)).Should().Be("new; typed");
    }

    /// <summary>A stays, with what was typed there. B gets A's old text from FieldWorks, and that doesn't replace what was typed in B</summary>
    [Fact]
    public async Task LiteMergedAnotherWordIntoTheMergedOne()
    {
        await SetText(FwData, "A", Field.Note, "old");
        await SetText(FwData, "B", Field.Note, "own");
        await Sync();
        await SetText(Crdt, "A", Field.Note, "typed");
        await SetText(Crdt, "B", Field.Note, "mine");
        await MergeInLite("C", "A");
        MergeInFieldWorks("A", "B", ("a1", "b1"));

        (await SyncTwice()).Should().Be("A(a1 c1) B(b1:eb:ea a2)");
        (await GetText(FwData, "A", Field.Note)).Should().Be("typed");
        (await GetText(FwData, "B", Field.Note)).Should().Be("mine old");
    }

    [Fact]
    public async Task TwoWordsMergedIntoOne()
    {
        await SetText(Crdt, "A", Field.Note, "from A");
        await SetText(Crdt, "C", Field.Note, "from C");
        await AddSense(Crdt, "A", Sense("a3"));
        await AddSense(Crdt, "C", Sense("c3"));
        MergeInFieldWorks("A", "B");
        MergeInFieldWorks("C", "B");

        (await SyncTwice()).Should().Be("B(b1:eb a1:ea a2 c1 a3 c3)");
        (await GetText(FwData, "B", Field.Note)).Should().Be("from A; from C");
    }

    [Fact]
    public async Task OnlyAMeaningMergedIntoAnother()
    {
        await SetText(Crdt, "A", Field.Gloss, "typed");
        await Crdt.CreateExampleSentence(Id("A"), Id("a1"), new() { Id = New("e4"), Sentence = { { "en", new("e4", "en") } } });
        FwData.Cache.ActionHandlerAccessor.BeginUndoTask("undo", "redo");
        LexSense("a2").MergeObject(LexSense("a1"), true);
        FwData.Cache.ActionHandlerAccessor.EndUndoTask();

        (await SyncTwice()).Should().Be("A(a2:ea:e4) B(b1:eb) C(c1)");
        (await Entry(FwData, "A")).Senses[0].Gloss["en"].Should().Be("a2; typed");
    }

    [Fact]
    public async Task MergedIntoAWordThatIsNewInFieldWorks()
    {
        await SetText(Crdt, "A", Field.Note, "typed");
        await AddSense(Crdt, "A", Sense("a3", "e3"));
        await Move("a2", "C");
        await CreateEntry(FwData, "D", Sense("d1", "ed"));
        MergeInFieldWorks("A", "D", ("a1", "d1"));

        (await SyncTwice()).Should().Be("B(b1:eb) C(c1 a2) D(d1:ed:ea a3:e3)");
        (await GetText(FwData, "D", Field.Note)).Should().Be("typed");
    }

    /// <summary>
    /// From a device that was offline and typed before the sync that brought the merge. Everybody has the same, but what it did to A stays with A, as before:
    /// nothing says any more where that went. And what it wrote in the text that got A's is older than that, so it loses, as with any two edits of one text.
    /// </summary>
    [Theory]
    [InlineData("types in A", Merged, "typed")]
    [InlineData("adds a meaning to A", Merged, "typed")]
    [InlineData("adds an example to the meaning that moved", "B(b1:eb:ea a2:late) C(c1)", "typed")]
    [InlineData("adds a meaning to B", "B(b1:eb:ea late a2) C(c1)", "typed")]
    [InlineData("types in B", Merged, "typed")]
    [InlineData("deletes B", "C(c1)", null)]
    public async Task LateCommits(string late, string expected, string? note)
    {
        var early = DateTimeOffset.UtcNow;
        await SetText(Crdt, "A", Field.Note, "typed");
        MergeInFieldWorks("A", "B", ("a1", "b1"));
        await Sync();
        IChange[] changes = late switch
        {
            "types in A" => [NoteOf("A")],
            "adds a meaning to A" => [new CreateSenseChange(Sense("late"), Id("A"))],
            "adds an example to the meaning that moved" => [new CreateExampleSentenceChange(new() { Id = New("late"), Sentence = { { "en", new("late", "en") } } }, Id("a2"))],
            "adds a meaning to B" => [new CreateSenseChange(new() { Id = New("late"), Order = 1.5 }, Id("B"))],
            "types in B" => [NoteOf("B")],
            _ => [new DeleteChange<Entry>(Id("B"))],
        };
        await ((ISyncable)Fixture.Services.GetRequiredService<DataModel>()).AddRangeFromSync([SyncedCommit.Create(new HybridDateTime(early, 0), changes)]);

        (await SyncTwice()).Should().Be(expected);
        if (note is not null) (await GetText(FwData, "B", Field.Note)).Should().Be(note);
        await Fixture.Services.GetRequiredService<DataModel>().RegenerateSnapshots();
        (await ShouldBeInSync()).Should().Be(expected);

        IChange NoteOf(string name)
        {
            var patch = new UpdateObjectInput<Entry>().Set(e => e.Note["en"], new RichString("late", "en"));
            return new JsonPatchChange<Entry>(Id(name), patch.Patch);
        }
    }

    private Task Move(string sense, string entry) => Crdt.MoveSense(Id(entry), Id(sense), new(null, null), MoveKind.Reparent);
    private Task MoveExample(string entry, string sense, string example) =>
        Crdt.MoveExampleSentence(Id(entry), Id(sense), Id(example), new(null, null), MoveKind.Reparent);

    private async Task SetText(IMiniLcmApi api, string name, Field field, string text)
    {
        if (await GetText(api, name, field) == text) return;
        await Edit(api, name, e =>
        {
            switch (field)
            {
                case Field.Note: SetRich(e.Note); break;
                case Field.LiteralMeaning: SetRich(e.LiteralMeaning); break;
                case Field.CitationForm: Set(e.CitationForm); break;
                case Field.Gloss: Set(First(e, name).Gloss); break;
                case Field.Definition: SetRich(First(e, name).Definition); break;
            }
        });

        void Set(MultiString texts)
        {
            if (text == "") texts.Values.Remove("en");
            else texts["en"] = text;
        }

        void SetRich(RichMultiString texts)
        {
            if (text == "") texts.Remove("en");
            else texts["en"] = new RichString(text, "en");
        }
    }

    private Sense First(Entry entry, string name) => entry.Senses.Single(s => Names[s.Id] == name.ToLower() + "1");

    private async Task<string> GetText(IMiniLcmApi api, string name, Field field)
    {
        var entry = await Entry(api, name);
        return field switch
        {
            Field.Note => Rich(entry.Note),
            Field.LiteralMeaning => Rich(entry.LiteralMeaning),
            Field.CitationForm => Plain(entry.CitationForm),
            Field.Gloss => Plain(First(entry, name).Gloss),
            _ => Rich(First(entry, name).Definition),
        };

        static string Plain(MultiString texts) => texts.Values.TryGetValue("en", out var text) ? text : "";
        static string Rich(RichMultiString texts) => texts.TryGetValue("en", out var text) ? text.GetPlainText() : "";
    }
}
