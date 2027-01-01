using LcmCrdt.Changes;
using LcmCrdt.Changes.Comments;
using LcmCrdt.Changes.CustomJsonPatches;
using LcmCrdt.Changes.Entries;
using LcmCrdt.Changes.Merging;
using LcmCrdt.Merging;
using LcmCrdt.Tests.Utils;
using MiniLcm.Media;
using SIL.Harmony;
using SIL.Harmony.Changes;
using SIL.Harmony.Core;
using SystemTextJsonPatch;

namespace LcmCrdt.Tests.Merging;

/// <summary>Two people change the same words offline, and at least one of them merges them</summary>
public class MergeChangesTests(MergeDevices devices) : IClassFixture<MergeDevices>, IAsyncLifetime
{
    private const string Before = "A#t(a1#ta:ea+pa) B(b1:eb+pb) C() D() C>A D~a1";
    private readonly Dictionary<Guid, string> _names = [];
    private Words _words = null!;

    private Guid Id(string name)
    {
        var known = _names.FirstOrDefault(n => n.Value == name).Key;
        if (known != default) return known;
        var id = Guid.NewGuid();
        _names[id] = name;
        return id;
    }

    public async Task InitializeAsync()
    {
        await devices.RenewWhenLong();
        await devices.Server.Commit(devices.Now(),
        [
            Entry("A"), Entry("B"), Entry("C"), Entry("D"),
            Sense("a1", "A"), Sense("b1", "B"), Example("ea", "a1"), Example("eb", "b1"), Picture("pa", "a1"), Picture("pb", "b1"),
            Component("C", "A"), new AddVariantChange(Id("D~a1"), Id("D"), Id("A"), Id("a1")),
            Thread("t", "A", SubjectType.Entry), Thread("ta", "a1", SubjectType.Sense)
        ]);
        await devices.SyncAll();
        _words = await devices.Server.Words();
        _words.Show(_names).Should().Be(Before);
    }

    public Task DisposeAsync() => Task.CompletedTask;

    private IChange Entry(string name) => new CreateEntryChange(new Entry { Id = Id(name), LexemeForm = { { "en", name } } });
    private IChange Sense(string name, string entry) => new CreateSenseChange(new Sense { Id = Id(name), Gloss = { { "en", name } }, Order = 1 }, Id(entry));
    private IChange Example(string name, string sense) => new CreateExampleSentenceChange(new ExampleSentence { Id = Id(name), Order = 1 }, Id(sense));
    private IChange Picture(string name, string sense) => new CreateSensePictureChange(new Picture { Id = Id(name), MediaUri = new MediaUri(Id(name), "test") }, Id(sense));
    private IChange Component(string from, string to) => new AddEntryComponentChange(Id($"{from}>{to}"), 1, Id(from), Id(to));
    private IChange Thread(string name, string subject, SubjectType type) => new CreateCommentThreadChange(new CommentThread { Id = Id(name), SubjectId = Id(subject), SubjectType = type });
    private IChange[] Merge(string source, string target, params (string From, string Into)[] combine) =>
        Merge(source, target, combine, []);
    private IChange[] Merge(string source, string target, (string From, string Into)[] combine, params IChange[] edits) =>
        MergeWriter.Merge(_words, Id(source), Id(target), combine.ToDictionary(c => Id(c.From), c => Id(c.Into)), edits);
    private IChange Gloss(string sense, string text) => new JsonPatchChange<Sense>(Id(sense), new JsonPatchDocument<Sense>().Replace(s => s.Gloss["en"], text));
    private IChange Headword(string entry, string text) => new JsonPatchChange<Entry>(Id(entry), new JsonPatchDocument<Entry>().Replace(e => e.LexemeForm["en"], text));

    private static async Task<string> Texts(MergeDevices.Device device, IReadOnlyDictionary<Guid, string> names)
    {
        var words = await device.Words();
        return string.Join(' ', words.Entries.Where(e => names.ContainsKey(e.Id)).OrderBy(e => names[e.Id], StringComparer.Ordinal).Select(e =>
            $"{names[e.Id]}'{e.LexemeForm["en"]}'({string.Join(' ', words.Senses.Where(s => s.EntryId == e.Id).OrderBy(s => names[s.Id], StringComparer.Ordinal).Select(s => $"{names[s.Id]}'{s.Gloss["en"]}'"))})"));
    }

    private async Task<string> ResultingTexts()
    {
        await devices.SyncAll();
        return await devices.ShouldAgree(device => Texts(device, _names));
    }

    /// <summary>Both write before they know of the other. In every order of their clocks and of their syncs.</summary>
    private async Task Both(Func<IChange[]> ann, Func<IChange[]> ben, string whenAnnIsFirst, string whenBenIsFirst)
    {
        foreach (var (annIsFirst, annSyncsFirst) in new[] { (true, true), (true, false), (false, true), (false, false) })
        {
            var (first, second) = (devices.Now(), devices.Now());
            await devices.Ann.Commit(annIsFirst ? first : second, ann());
            await devices.Ben.Commit(annIsFirst ? second : first, ben());
            await devices.SyncAll(annSyncsFirst);
            var result = await devices.ShouldAgree(async device => (await device.Words()).Show(_names));
            result.Should().Be(annIsFirst ? whenAnnIsFirst : whenBenIsFirst, $"ann's clock {(annIsFirst ? "is" : "isn't")} first, and ann {(annSyncsFirst ? "syncs" : "doesn't sync")} first");
            if (!annSyncsFirst && !annIsFirst) return;
            _names.Clear();
            await InitializeAsync();
        }
    }

    private Task Both(Func<IChange[]> ann, Func<IChange[]> ben, string always) => Both(ann, ben, always, always);

    [Fact]
    public Task TheSameMergeTwice() => Both(() => Merge("A", "B"), () => Merge("A", "B"),
        "B#t(a1#ta:ea+pa b1:eb+pb) C() D() C>B D~a1");

    [Fact]
    public Task TheSameMergeTwice_ThatCombinesTheMeanings() => Both(() => Merge("A", "B", ("a1", "b1")), () => Merge("A", "B", ("a1", "b1")),
        "B#t(b1#ta:ea:eb+pa+pb) C() D() C>B D~b1");

    [Fact]
    public Task OppositeMerges() => Both(() => Merge("A", "B"), () => Merge("B", "A"),
        "B#t(a1#ta:ea+pa b1:eb+pb) C() D() C>B D~a1",
        "A#t(a1#ta:ea+pa b1:eb+pb) C() D() C>A D~a1");

    [Fact]
    public Task OppositeMerges_ThatCombineTheMeanings() => Both(() => Merge("A", "B", ("a1", "b1")), () => Merge("B", "A", ("b1", "a1")),
        "B#t(b1#ta:ea:eb+pa+pb) C() D() C>B D~b1",
        "A#t(a1#ta:ea:eb+pa+pb) C() D() C>A D~a1");

    [Fact]
    public Task OneCombinesTheMeanings_TheOtherOnlyMerges() => Both(() => Merge("A", "B", ("a1", "b1")), () => Merge("A", "B"),
        "B#t(b1#ta:ea:eb+pa+pb) C() D() C>B D~b1");

    [Fact]
    public Task OneCombinesTheMeanings_TheOtherOnlyMergesTheOppositeWay() => Both(() => Merge("A", "B", ("a1", "b1")), () => Merge("B", "A"),
        "B#t(b1#ta:ea:eb+pa+pb) C() D() C>B D~b1",
        "A#t(b1#ta:ea:eb+pa+pb) C() D() C>A D~b1");

    /// <summary>
    /// B can't go when it got something that Ben didn't know about: what Ann chose for B has texts that Ben's choice for C lacks.
    /// And A can't go when what Ann chose for B is lost with B. They can be merged again
    /// </summary>
    [Fact]
    public Task AChain() => Both(() => Merge("A", "B"), () => Merge("B", "C"),
        "B#t(a1#ta:ea+pa b1:eb+pb) C() D() C>B D~a1",
        "A#t(a1#ta:ea+pa) C(b1:eb+pb) D() C>A D~a1");

    /// <summary>What Ann chose for b1 can't follow b1 to where Ben merged it, so a1 stays, to be merged again</summary>
    [Theory]
    [InlineData(true, "B#t(b1#ta:ea:eb+pa+pb) C(c1) D() C>B D~b1")]
    [InlineData(false, "A#t(a1#ta:ea+pa) C(c1:eb+pb) D() C>A D~a1")]
    public async Task AChain_ThatCombinesTheMeanings(bool annIsFirst, string expected)
    {
        await devices.Server.Commit(devices.Now(), Sense("c1", "C"));
        await devices.SyncAll();
        _words = await devices.Server.Words();
        var (first, second) = (devices.Now(), devices.Now());
        await devices.Ann.Commit(annIsFirst ? first : second, Merge("A", "B", ("a1", "b1")));
        await devices.Ben.Commit(annIsFirst ? second : first, Merge("B", "C", ("b1", "c1")));
        (await Result()).Should().Be(expected);
    }

    /// <summary>
    /// Ann chose a text for b1 that has the one of a1. Ben didn't know that when he chose the text for c1, so B and b1 stay.
    /// The same when FieldWorks combined a1 and b1, which the sync writes as a change of its own.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AChain_KeepsTheTextsThatWereChosenForTheOneInTheMiddle(bool onlyTheMeanings)
    {
        await devices.Server.Commit(devices.Now(), Sense("c1", "C"), new MoveSenseToEntryChange(Id("a1"), Id(onlyTheMeanings ? "B" : "A"), 3));
        await devices.SyncAll();
        _words = await devices.Server.Words();
        await devices.Ann.Commit(devices.Now(), onlyTheMeanings
            ? [new MergeChange<Sense>(Id("a1"), Id("b1"), edits: [Gloss("b1", "b1; a1")])]
            : Merge("A", "B", [("a1", "b1")], Gloss("b1", "b1; a1")));
        await devices.Ben.Commit(devices.Now(), Merge("B", "C", [("b1", "c1")], Gloss("c1", "c1; b1")));

        (await Result()).Should().StartWith(onlyTheMeanings ? "A#t() C(b1#ta:ea:eb+pa+pb c1) D()" : "B#t(b1#ta:ea:eb+pa+pb) C(c1) D()");
        (await devices.Ben.Words()).Senses.Select(s => s.Gloss["en"]).Should().Contain("b1; a1");
    }

    /// <summary>
    /// Ann takes the headword of A for B, and joins the glosses. When the two aren't merged after all, B keeps its own texts:
    /// otherwise they would be gone, or there would be two words A
    /// </summary>
    [Theory]
    [InlineData("deletes A", "B'B'(b1'b1') C'C'() D'D'()")]
    [InlineData("merges A into C", "B'B'(b1'b1') C'C'(a1'a1') D'D'()")]
    [InlineData("merges D into A", "A'A'(a1'a1') B'B'(b1'b1') C'C'()")]
    [InlineData("closes a loop", "A'A'(a1'a1') B'B'(b1'b1') C'C'() D'D'()")]
    // Only the meanings aren't
    [InlineData("deletes a1", "B'A'(b1'b1') C'C'() D'D'()")]
    [InlineData("moves b1", "B'A'() C'C'(b1'b1; a1') D'D'()")]
    [InlineData("merges a1 into C", "B'A'(b1'b1') C'C'(c1'c1') D'D'()")]
    public async Task TheChosenTexts_AreOnlyWrittenWhenTheMergeHappens(string before, string expected)
    {
        if (before == "merges a1 into C") await devices.Server.Commit(devices.Now(), Sense("c1", "C"));
        await devices.SyncAll();
        await devices.Ben.Commit(devices.Now(), before switch
        {
            "deletes A" => [new DeleteChange<Entry>(Id("A"))],
            "deletes a1" => [new DeleteChange<Sense>(Id("a1"))],
            "moves b1" => [new MoveSenseToEntryChange(Id("b1"), Id("C"), 1)],
            "merges A into C" => Merge("A", "C"),
            "merges D into A" => Merge("D", "A"),
            "merges a1 into C" => [new MergeChange<Sense>(Id("a1"), Id("c1"))],
            _ => [Component("B", "D"), Component("D", "A")]
        });
        await devices.Ann.Commit(devices.Now(), Merge("A", "B", [("a1", "b1")], Headword("B", "A"), Gloss("b1", "b1; a1")));
        (await ResultingTexts()).Should().Be(expected);
    }

    /// <summary>As with any two edits, the later one wins, for each text. The opposite merge does nothing, so its texts aren't there after an undo of the other</summary>
    [Fact]
    public async Task TheTextsOfTwoMergesOfTheSameWords()
    {
        var (first, second, third) = (devices.Now(), devices.Now(), devices.Now());
        await devices.Ann.Commit(first, Merge("A", "B", [("a1", "b1")], Headword("B", "Ann"), Gloss("b1", "Ann")));
        await devices.Ben.Commit(second, Merge("A", "B", [("a1", "b1")], Gloss("b1", "Ben")));
        await devices.Server.Commit(third, Merge("B", "A", [("b1", "a1")], Headword("A", "Server"), Gloss("a1", "Server")));
        (await ResultingTexts()).Should().Be("B'Ann'(b1'Ben') C'C'() D'D'()");

        await devices.Ann.Commit(devices.Now(), await MergeWriter.Undo(devices.Ann, Id("A")));
        (await ResultingTexts()).Should().Be("A'A'(a1'a1') B'B'(b1'Ben') C'C'() D'D'()");
    }

    /// <summary>Both combine a1 and a2 with b1. Neither says that the other one of the two was there already, but nothing is hidden</summary>
    [Fact]
    public async Task TheTextsOfTwoMergesOfTheSameWords_ThatCombineTwoMeaningsWithOne()
    {
        await devices.Server.Commit(devices.Now(), Sense("a2", "A"));
        await devices.SyncAll();
        _words = await devices.Server.Words();
        (string, string)[] combine = [("a1", "b1"), ("a2", "b1")];
        await devices.Ann.Commit(devices.Now(), Merge("A", "B", combine, Gloss("b1", "Ann")));
        await devices.Ben.Commit(devices.Now(), Merge("A", "B", combine, Gloss("b1", "Ben")));
        (await ResultingTexts()).Should().Be("B'B'(b1'Ben') C'C'() D'D'()");
    }

    /// <summary>Ann merged A and then C into B. Ben only merges A, later and without knowing of either, so his texts lack those of C</summary>
    [Fact]
    public async Task TheTextsOfTheSameMerge_DontHideThoseOfAnotherOne()
    {
        var bensMerge = Merge("A", "B", [("a1", "b1")], Headword("B", "Ben"), Gloss("b1", "Ben"));
        await devices.Ann.Commit(devices.Now(), Merge("A", "B", [("a1", "b1")], Headword("B", "B; A"), Gloss("b1", "b1; a1")));
        _words = await devices.Ann.Words();
        await devices.Ann.Commit(devices.Now(), Merge("C", "B", [], Headword("B", "B; A; C")));
        await devices.Ben.Commit(devices.Now(), bensMerge);
        (await ResultingTexts()).Should().Be("B'B; A; C'(b1'Ben') D'D'()");
    }

    /// <summary>
    /// Ann joins A to B, and Ben joins C. The later text would hide the other one, so what it belongs to isn't merged, and can be again:
    /// the word when both chose a text for B, or only the meaning. Without a chosen text, nothing is hidden
    /// </summary>
    [Theory]
    [InlineData("headword", "B'B; A'(a1'a1' b1'b1') C'C'(c1'c1') D'D'()")]
    [InlineData("gloss", "B'B'(b1'b1; a1' c1'c1') D'D'()")]
    [InlineData("none", "B'B'(a1'a1' b1'b1' c1'c1') D'D'()")]
    public async Task TwoWordsMergedIntoTheSameOne_KeepTheTextsOfBoth(string chosen, string expected)
    {
        await devices.Server.Commit(devices.Now(), Sense("c1", "C"));
        await devices.SyncAll();
        await devices.Ann.Commit(devices.Now(), MergeIntoB("A", "a1"));
        await devices.Ben.Commit(devices.Now(), MergeIntoB("C", "c1"));
        (await ResultingTexts()).Should().Be(expected);

        IChange[] MergeIntoB(string word, string meaning) => chosen switch
        {
            "headword" => Merge(word, "B", [], Headword("B", "B; " + word)),
            "gloss" => Merge(word, "B", [(meaning, "b1")], Gloss("b1", "b1; " + meaning)),
            _ => Merge(word, "B")
        };
    }

    /// <summary>Ann merges A into B and corrects b1 at the same time, without combining it. Her text lacks what Ben joined to b1, so his stays</summary>
    [Theory]
    [InlineData(false, "b1; d1")]
    [InlineData(true, "Ann")]
    public async Task ATextOfAMeaningThatIsntCombined_DoesntHideThatOfAMergeItsAuthorDidntKnow(bool annKnows, string expected)
    {
        await devices.Server.Commit(devices.Now(), Sense("d1", "D"));
        await devices.SyncAll();
        await devices.Ben.Commit(devices.Now(), new MergeChange<Sense>(Id("d1"), Id("b1"), edits: [Gloss("b1", "b1; d1")]));
        if (annKnows) await devices.SyncAll();
        _words = await devices.Ann.Words();
        await devices.Ann.Commit(devices.Now(), Merge("A", "B", [], Headword("B", "Ann"), Gloss("b1", "Ann")));
        (await ResultingTexts()).Should().Be($"B'Ann'(a1'a1' b1'{expected}') C'C'() D'D'()");
    }

    /// <summary>A later app may have a field that this one can't write. Half a merge would be worse than none: this app does all of it after its update</summary>
    [Fact]
    public async Task AMergeWithATextInAFieldOfALaterApp_IsLeftOutAsAWhole()
    {
        var patch = new JsonPatchDocument<Entry>();
        patch.Operations.Add(new("add", "/FieldOfALaterApp/en", null, "text"));
        var commit = SyncedCommit.Create(devices.Now(), Merge("A", "B", [("a1", "b1")], Headword("B", "Ann"), Gloss("b1", "Ann"), new JsonPatchChange<Entry>(Id("B"), patch)));
        foreach (var change in commit.ChangeEntities) change.AuthoredModelVersion = devices.Ann.Fixture.HarmonyConfig.CurrentModelVersion + 1;
        await ((ISyncable)devices.Ann.Fixture.DataModel).AddRangeFromSync([commit]);
        (await Result()).Should().Be(Before);
        (await ResultingTexts()).Should().Be("A'A'(a1'a1') B'B'(b1'b1') C'C'() D'D'()");
    }

    /// <summary>Somebody else changed the text that the merge takes out or replaces, or took it out</summary>
    [Theory]
    [InlineData(null, null, null)]
    [InlineData(null, "Ann", "Ann")]
    [InlineData("Ben", null, null)]
    [InlineData("Ben", "Ann", "Ann")]
    public async Task ATextThatSomebodyElseChangedToo_GetsTheChosenOne(string? bens, string? anns, string? expected)
    {
        await devices.Server.Commit(devices.Now(), NoteOfB(null, "note"));
        await devices.SyncAll();
        await devices.Ben.Commit(devices.Now(), NoteOfB("note", bens));
        await devices.Ann.Commit(devices.Now(), Merge("A", "B", [], NoteOfB("note", anns)));
        await devices.SyncAll();
        (await devices.ShouldAgree(async device => (await device.Words()).Entries.Single(e => e.Id == Id("B")).Note is { Count: > 0 } note ? note["en"].GetPlainText() : "none"))
            .Should().Be(expected ?? "none");

        IChange NoteOfB(string? before, string? after) => EntryMerge.Edits(With(before), With(after)).Single();
        Entry With(string? note) => new() { Id = Id("B"), Note = note is null ? [] : new() { { "en", new RichString(note, "en") } } };
    }

    /// <summary>Both undo the merge, and Ann goes on working before Ben's undo arrives, which has nothing to do then</summary>
    [Fact]
    public async Task UndoTwice_KeepsWhatWasWrittenAfterTheFirst()
    {
        await devices.Ann.Commit(devices.Now(), Merge("A", "B", [("a1", "b1")], Headword("B", "A"), Gloss("b1", "b1; a1")));
        await devices.SyncAll();
        var bensUndo = await MergeWriter.Undo(devices.Ben, Id("A"));
        await devices.Ann.Commit(devices.Now(), await MergeWriter.Undo(devices.Ann, Id("A")));
        await devices.Ann.Commit(devices.Now(), Headword("B", "Ann"), Gloss("b1", "Ann"));
        await devices.Ben.Commit(devices.Now(), bensUndo);
        (await ResultingTexts()).Should().Be("A'A'(a1'a1') B'Ann'(b1'Ann') C'C'() D'D'()");
    }

    /// <summary>Ben knows of Ann's merge and adds C to it. Ann doesn't know that when she undoes hers, and what Ben chose has the texts of C too</summary>
    [Fact]
    public async Task Undo_LeavesTheTextsOfALaterMerge_ThatItsAuthorDidntKnow()
    {
        await devices.Server.Commit(devices.Now(), Sense("c1", "C"));
        await devices.Ann.SyncWith(devices.Server);
        await devices.Ann.Commit(devices.Now(), Merge("A", "B", [("a1", "b1")], Headword("B", "B; A"), Gloss("b1", "b1; a1")));
        await devices.SyncAll();
        _words = await devices.Ben.Words();
        await devices.Ben.Commit(devices.Now(), Merge("C", "B", [("c1", "b1")], Headword("B", "B; A; C"), Gloss("b1", "b1; a1; c1")));
        await devices.Ann.Commit(devices.Now(), await MergeWriter.Undo(devices.Ann, Id("A")));
        (await ResultingTexts()).Should().Be("A'A'(a1'a1') B'B; A; C'(b1'b1; a1; c1') D'D'()");
    }

    /// <summary>Two people combine a1 with different meanings. Its pictures go with it, not also to the second one.</summary>
    [Fact]
    public async Task PicturesGoOnlyWhereTheMeaningWent()
    {
        await devices.Ann.Commit(devices.Now(), Merge("A", "B", ("a1", "b1")));
        await devices.Ben.Commit(devices.Now(), Sense("d1", "D"), new MergeChange<Sense>(Id("a1"), Id("d1")));
        (await Result()).Should().Be("B#t(b1#ta:ea:eb+pa+pb) C() D(d1) C>B D~b1");
    }

    /// <summary>The apps hide a variant of a meaning that is in the variant itself, as FieldWorks does</summary>
    [Fact]
    public Task TheSameWordIntoTwoOthers_AllGoesToTheFirst() => Both(() => Merge("A", "B"), () => Merge("A", "D"),
        "B#t(a1#ta:ea+pa b1:eb+pb) C() D() C>B D~a1",
        "B(b1:eb+pb) C() D#t(a1#ta:ea+pa) C>D D~a1");

    [Fact]
    public Task AMeaningAdded_GoesAlong() => Both(() => Merge("A", "B"), () => [Sense("late", "A")],
        "B#t(a1#ta:ea+pa b1:eb+pb late) C() D() C>B D~a1");

    [Fact]
    public Task AnExampleAddedToACombinedMeaning() => Both(() => Merge("A", "B", ("a1", "b1")), () => [Example("late", "a1")],
        "B#t(b1#ta:ea:eb:late+pa+pb) C() D() C>B D~b1");

    [Fact]
    public Task AMeaningAndAnExampleMovedToWhatWasMerged() => Both(
        () => Merge("A", "B", ("a1", "b1")),
        () => [new MoveSenseToEntryChange(Id("b1"), Id("A"), 2), new MoveExampleSentenceToSenseChange(Id("eb"), Id("a1"), 2)],
        "B#t(b1#ta:ea:eb+pa+pb) C() D() C>B D~b1");

    [Fact]
    public Task APictureAddedToACombinedMeaning() => Both(() => Merge("A", "B", ("a1", "b1")), () => [Picture("late", "a1")],
        "B#t(b1#ta:ea:eb+late+pa+pb) C() D() C>B D~b1");

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ADomainAPublicationAndATypeAdded_GoAlong(bool beforeTheMerge)
    {
        var domain = new SemanticDomain { Id = Id("domain"), Code = "1", Name = { { "en", "domain" } } };
        var publication = new Publication { Id = Id("publication"), Name = { { "en", "publication" } } };
        var type = new ComplexFormType { Id = Id("type"), Name = new() { { "en", "type" } } };
        await devices.Ann.Commit(devices.Now(), new CreateSemanticDomainChange(domain), new CreatePublicationChange(publication.Id, publication.Name),
            new CreateComplexFormType(type.Id, type.Name));
        await devices.SyncAll();
        var (first, second, third) = (devices.Now(), devices.Now(), devices.Now());
        IChange[] added = [new AddSemanticDomainChange(domain, Id("a1")), new AddPublicationChange(Id("A"), publication), new AddComplexFormTypeChange(Id("A"), type)];
        await devices.Ben.Commit(beforeTheMerge ? first : second, added);
        await devices.Ann.Commit(beforeTheMerge ? second : first, Merge("A", "B", ("a1", "b1")));
        (await Result()).Should().Be("B[publication type]#t(b1[domain]#ta:ea:eb+pa+pb) C() D() C>B D~b1");

        await devices.Ann.Commit(third, await MergeWriter.Undo(devices.Ann, Id("A")));
        (await Result()).Should().Be("A[publication type]#t(a1[domain]#ta:ea+pa) B(b1:eb+pb) C() D() C>A D~a1");
    }

    /// <summary>Ben takes things away from the merged word, which he still sees. They go from the remaining one, but not what that has itself, or somebody moved on</summary>
    [Fact]
    public async Task WhatIsRemovedOrEditedOfTheMergedWord_IsAlsoOfTheOther()
    {
        SemanticDomain[] domains = [.. new[] { "d1", "d2" }.Select(name => new SemanticDomain { Id = Id(name), Code = name, Name = { { "en", name } } })];
        var publication = new Publication { Id = Id("publication"), Name = { { "en", "publication" } } };
        await devices.Ann.Commit(devices.Now(), new CreateSemanticDomainChange(domains[0]), new CreateSemanticDomainChange(domains[1]), new CreatePublicationChange(publication.Id, publication.Name),
            new AddSemanticDomainChange(domains[0], Id("a1")), new AddSemanticDomainChange(domains[1], Id("a1")), new AddSemanticDomainChange(domains[1], Id("b1")),
            new AddPublicationChange(Id("A"), publication), Picture("pa2", "a1"), Picture("pa3", "a1"));
        await devices.SyncAll();
        await devices.Ann.Commit(devices.Now(), Merge("A", "B", ("a1", "b1")));
        await devices.Ann.Commit(devices.Now(), new RemoveSensePictureChange(Id("pa3"), Id("b1")));
        await devices.Ben.Commit(devices.Now(), new RemoveSemanticDomainChange(Id("d1"), Id("a1")), new RemoveSemanticDomainChange(Id("d2"), Id("a1")),
            new RemovePublicationChange(Id("A"), publication.Id), new RemoveSensePictureChange(Id("pa"), Id("a1")),
            Caption("pa2"), Caption("pa3"));
        (await Result()).Should().Be("B#t(b1[d2]#ta:ea:eb+pa2+pb) C() D() C>B D~b1");
        (await devices.Ann.Latest(Id("b1"))).Should().BeOfType<Sense>().Which.Pictures.Single(p => p.Id == Id("pa2")).Caption["en"].GetPlainText().Should().Be("later");

        await devices.Ann.Commit(devices.Now(), await MergeWriter.Undo(devices.Ann, Id("A")));
        (await Result()).Should().Be("A#t(a1#ta:ea+pa2) B(b1[d2]:eb+pb) C() D() C>A D~a1");

        IChange Caption(string picture) => new UpdateSensePictureChange(Id(picture), Id("a1"), new JsonPatchDocument<Picture>().Add(p => p.Caption["en"], new RichString("later", "en")));
    }

    /// <summary>
    /// Ann works on the remaining meaning and Ben on the merged one, which he still sees. Each picture gets its own edit by Ben, Ann and Ben again:
    /// it ends as if both had worked on the same one
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task EditsOfAPictureOnBothSides_AreAllThere(bool undo)
    {
        (string What, Action<Picture, string> Apply, Func<string, JsonPatchDocument<Picture>> Patch)[] edits =
        [
            ("en", (p, text) => p.Caption["en"] = new RichString(text, "en"), text => new JsonPatchDocument<Picture>().Add(p => p.Caption["en"], new RichString(text, "en"))),
            ("fr", (p, text) => p.Caption["fr"] = new RichString(text, "fr"), text => new JsonPatchDocument<Picture>().Add(p => p.Caption["fr"], new RichString(text, "fr"))),
            ("no en", (p, _) => p.Caption.Remove("en"), _ => new JsonPatchDocument<Picture>().Remove(p => p.Caption["en"])),
            ("image", (p, text) => p.MediaUri = Media(text), text => new JsonPatchDocument<Picture>().Replace(p => p.MediaUri, Media(text)))
        ];
        var cases = (from first in edits from second in edits from third in edits select new[] { first, second, third })
            .ToDictionary(c => $"Ben {c[0].What}, Ann {c[1].What}, Ben {c[2].What}");
        var expected = cases.Keys.ToDictionary(name => name, name => new Picture { Id = Id(name), MediaUri = Media(name), Caption = { { "en", new RichString("old", "en") } } });
        await devices.Ann.Commit(devices.Now(), [.. expected.Values.Select(p => new CreateSensePictureChange(p.Copy(), Id("a1")))]);
        await devices.SyncAll();
        await devices.Ann.Commit(devices.Now(), Merge("A", "B", ("a1", "b1")));
        for (var i = 0; i < 3; i++)
        {
            List<IChange> changes = [];
            foreach (var (name, steps) in cases)
            {
                // Removing a text that isn't there is an error
                if (steps[i].What == "no en" && steps.Take(i).Any(step => step.What == "no en")) continue;
                steps[i].Apply(expected[name], $"{name} {i}");
                changes.Add(new UpdateSensePictureChange(Id(name), Id(i == 1 ? "b1" : "a1"), steps[i].Patch($"{name} {i}")));
            }
            await (i == 1 ? devices.Ann : devices.Ben).Commit(devices.Now(), [.. changes]);
        }
        await devices.SyncAll();
        if (undo) await devices.Ann.Commit(devices.Now(), await MergeWriter.Undo(devices.Ann, Id("A")));
        await Result();

        var pictures = (await devices.Ann.Latest(Id(undo ? "a1" : "b1"))).Should().BeOfType<Sense>().Which.Pictures.ToDictionary(p => p.Id);
        cases.Keys.Where(name => Show(pictures[Id(name)]) != Show(expected[name])).Should().BeEmpty();

        MediaUri Media(string text) => new(Id("file of " + text), "test");
        string Show(Picture p) => $"{p.MediaUri} {string.Join(", ", p.Caption.OrderBy(t => t.Key.Code).Select(t => $"{t.Key}: {t.Value.GetPlainText()}"))}";
    }

    /// <summary>Ben adds things to the merged word, which he still sees</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Undo_BringsBackWhatWasAddedToTheMergedWord(bool isChain)
    {
        await devices.Ann.Commit(devices.Now(), Merge("A", "B", ("a1", "b1")));
        if (isChain)
        {
            _words = await devices.Ann.Words();
            await devices.Ann.Commit(devices.Now(), Merge("B", "D"));
        }
        await devices.Ben.Commit(devices.Now(), Sense("a2", "A"), Example("e2", "a1"), Thread("t2", "A", SubjectType.Entry), Thread("t3", "a1", SubjectType.Sense),
            new AddEntryComponentChange(Id("C>a1"), 1, Id("C"), Id("A"), Id("a1")), Entry("E"), Component("A", "E"),
            new MoveExampleSentenceToSenseChange(Id("eb"), Id("a1"), 2));
        (await Result()).Should().StartWith(isChain ? "C() D#t#t2(a2 b1#t3#ta:e2:ea:eb+pa+pb)" : "B#t#t2(a2 b1#t3#ta:e2:ea:eb+pa+pb)");

        await devices.Ann.Commit(devices.Now(), await MergeWriter.Undo(devices.Ann, Id("A")));

        (await Result()).Should().Be($"A#t#t2(a1#t3#ta:e2:ea:eb+pa a2) {(isChain ? "C() D(b1+pb)" : "B(b1+pb) C() D()")} E() A>E C>A C>a1 D~a1");
    }

    /// <summary>The merges took A>B away, and A>C because B>C says the same. Both have moved on by the time of the undo</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Undo_BringsBackTheLinksThatWereDropped(bool isTheFirstUndoneFirst)
    {
        await devices.Ann.Commit(devices.Now(), new DeleteChange<ComplexFormComponent>(Id("C>A")), Entry("E"), Component("A", "B"), Component("A", "E"), Component("B", "E"),
            new AddVariantChange(Id("A~E"), Id("A"), Id("E")), new AddVariantChange(Id("D~E"), Id("D"), Id("E")));
        await devices.Ann.Commit(devices.Now(), Merge("A", "D"));
        await devices.Ann.Commit(devices.Now(), Merge("B", "D"));
        (await Result()).Should().Be("C() D#t(a1#ta:ea+pa b1:eb+pb) E() D>E D~E D~a1");

        await devices.Ann.Commit(devices.Now(), await MergeWriter.Undo(devices.Ann, Id(isTheFirstUndoneFirst ? "A" : "B")));
        (await Result()).Should().Be(isTheFirstUndoneFirst
            ? "A#t(a1#ta:ea+pa) C() D(b1:eb+pb) E() A>D A>E D>E A~E D~E D~a1"
            : "B(b1:eb+pb) C() D#t(a1#ta:ea+pa) E() B>E D>B D>E D~E D~a1");
        await devices.Ann.Commit(devices.Now(), await MergeWriter.Undo(devices.Ann, Id(isTheFirstUndoneFirst ? "B" : "A")));
        (await Result()).Should().Be("A#t(a1#ta:ea+pa) B(b1:eb+pb) C() D() E() A>B A>E B>E A~E D~E D~a1");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task APictureThatWasRemoved_DoesntComeBackWithTheSameMergeBySomebodyElse(bool sameTime)
    {
        var time = devices.Now();
        HybridDateTime Next(int counter) => sameTime ? new(time, counter) : new(devices.Now(), 0);
        await devices.Ann.Commit(Next(0), Merge("A", "B", ("a1", "b1")));
        await devices.Ann.Commit(Next(1), new RemoveSensePictureChange(Id("pa"), Id("b1")));
        await devices.Ben.Commit(Next(2), Merge("A", "B", ("a1", "b1")));
        (await Result()).Should().StartWith("B#t(b1#ta:ea:eb+pb)");
    }

    /// <summary>A sync with FieldWorks moves a picture by creating it again, with the same id</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task APictureThatIsInTheOtherMeaningAlready_IsThereOnce(bool beforeTheMerge)
    {
        var (first, second) = (devices.Now(), devices.Now());
        await devices.Ann.Commit(beforeTheMerge ? second : first, Merge("A", "B", ("a1", "b1")));
        await devices.Ben.Commit(beforeTheMerge ? first : second, Picture("pa", beforeTheMerge ? "b1" : "a1"));
        (await Result()).Should().Be("B#t(b1#ta:ea:eb+pa+pb) C() D() C>B D~b1");
    }

    [Fact]
    public async Task UndoWithoutKnowingAllPictures_BringsThemAllBack()
    {
        var (first, second, third) = (devices.Now(), devices.Now(), devices.Now());
        var merge = Merge("A", "B", ("a1", "b1"));
        await devices.Ben.Commit(first, Picture("late", "a1"));
        await devices.Ann.Commit(second, merge);
        await devices.Ann.Commit(third, await MergeWriter.Undo(devices.Ann, Id("A")));
        (await Result()).Should().Be("A#t(a1#ta:ea+late+pa) B(b1:eb+pb) C() D() C>A D~a1");
    }

    /// <summary>The meaning a1 went into was merged itself, so a1's picture is in c1 by now</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task UndoOfTheFirstOfTwoMerges(bool known)
    {
        await devices.Server.Commit(devices.Now(), Sense("c1", "C"));
        await devices.SyncAll();
        _words = await devices.Ann.Words();
        var merge = Merge("A", "B", ("a1", "b1"));
        await devices.Ann.Commit(devices.Now(), merge);
        await devices.SyncAll();
        _words = await devices.Ben.Words();
        await devices.Ben.Commit(devices.Now(), Merge("B", "C", ("b1", "c1")));
        if (known) await devices.SyncAll();
        await devices.Ann.Commit(devices.Now(), await MergeWriter.Undo(devices.Ann, Id("A")));
        (await Result()).Should().Be("A#t(a1#ta:ea+pa) C(c1:eb+pb) D() C>A D~a1");
    }

    [Fact]
    public Task ACommentAdded() => Both(() => Merge("A", "B", ("a1", "b1")), () => [Thread("late", "A", SubjectType.Entry), Thread("late2", "a1", SubjectType.Sense)],
        "B#late#t(b1#late2#ta:ea:eb+pa+pb) C() D() C>B D~b1");

    [Fact]
    public Task LinksAdded() => Both(
        () => Merge("A", "B", ("a1", "b1")),
        () => [Component("D", "A"), new AddVariantChange(Id("C~a1"), Id("C"), Id("A"), Id("a1"))],
        "B#t(b1#ta:ea:eb+pa+pb) C() D() C>B D>B C~b1 D~b1");

    [Fact]
    public Task LinksAddedFromAndToTheMergedWord() => Both(
        () => Merge("A", "B"),
        () => [Entry("E"), Component("A", "E"), new AddVariantChange(Id("A~E"), Id("A"), Id("E")), Entry("F"), new AddVariantChange(Id("F~A"), Id("F"), Id("A"))],
        "B#t(a1#ta:ea+pa b1:eb+pb) C() D() E() F() B>E C>B B~E D~a1 F~B");

    /// <summary>A link between the two has nothing left to link, whenever it comes</summary>
    [Fact]
    public Task TheTwoAreLinked() => Both(() => Merge("A", "B"), () => [Component("A", "B")],
        "B#t(a1#ta:ea+pa b1:eb+pb) C() D() C>B D~a1");

    /// <summary>
    /// B~A never was there, because it closed a loop with A>B. The merge takes A>B away, as a link between the two.
    /// </summary>
    [Fact]
    public async Task ALinkThatClosedALoop_IsntThereEither_WhenTheMergeTakesTheOtherLinkAway()
    {
        await devices.Server.Commit(devices.Now(), Component("A", "B"));
        await devices.Server.Commit(devices.Now(), new AddVariantChange(Id("B~A"), Id("B"), Id("A")));
        await devices.SyncAll();
        _words = await devices.Server.Words();
        _words.Show(_names).Should().Be(Before.Replace(" C>A", " A>B C>A"));

        await devices.Ben.Commit(devices.Now(), Sense("late", "A"));
        await devices.Ann.Commit(devices.Now(), Merge("A", "B"));
        (await Result()).Should().Be("B#t(a1#ta:ea+pa b1:eb+pb late) C() D() C>B D~a1");
    }

    /// <summary>Ben means B as he sees it, not A, which he still sees too. So it ends as when he deletes it before the merge</summary>
    [Fact]
    public Task TheRemainingWordIsDeleted_BySomebodyWhoDoesntKnowThatItHasAnotherOne() => Both(() => Merge("A", "B", ("a1", "b1")), () => [new DeleteChange<Entry>(Id("B"))],
        Before.Replace(" B(b1:eb+pb)", ""));

    [Fact]
    public Task TheRemainingMeaningIsDeleted_BySomebodyWhoDoesntKnowThatItHasAnotherOne() => Both(() => Merge("A", "B", ("a1", "b1")), () => [new DeleteChange<Sense>(Id("b1"))],
        "B#t(a1#ta:ea+pa) C() D() C>B D~a1");

    /// <summary>Then neither is there, in whatever order he deletes them</summary>
    [Theory]
    [InlineData("A", "B", "C() D()")]
    [InlineData("B", "A", "C() D()")]
    [InlineData("a1", "b1", "B#t() C() D() C>B")]
    [InlineData("b1", "a1", "B#t() C() D() C>B")]
    public async Task BothAreDeleted_BySomebodyWhoDoesntKnowThatTheyWereMerged(string first, string second, string expected)
    {
        await devices.Ann.Commit(devices.Now(), Merge("A", "B", ("a1", "b1")));
        foreach (var name in new[] { first, second })
            await devices.Ben.Commit(devices.Now(), char.IsUpper(name[0]) ? new DeleteChange<Entry>(Id(name)) : new DeleteChange<Sense>(Id(name)));
        (await Result()).Should().Be(expected);
    }

    /// <summary>
    /// Ann combined b1 with a1, which stays in A. b1 can't come back into B, so what it had stays in a1, as after an undo.
    /// It would be gone if Ben had deleted B before the merge
    /// </summary>
    [Fact]
    public Task TheRemainingWordIsDeleted_AfterItsMeaningWentIntoOneOfTheOther() => Both(() => Merge("A", "B", ("b1", "a1")), () => [new DeleteChange<Entry>(Id("B"))],
        "A#t(a1#ta:ea:eb+pa+pb) C() D() C>A D~a1",
        Before.Replace(" B(b1:eb+pb)", ""));

    /// <summary>a1 comes from a word that wasn't merged itself</summary>
    [Fact]
    public Task TheWordWithARemainingMeaningIsDeleted_BySomebodyWhoDoesntKnowThatItHasAnotherOne() => Both(() => [new MergeChange<Sense>(Id("a1"), Id("b1"))], () => [new DeleteChange<Entry>(Id("B"))],
        Before.Replace(" B(b1:eb+pb)", ""));

    [Fact]
    public async Task TheWordWithARemainingMeaningIsDeleted_BySomebodyWhoKnowsThatItHasAnotherOne()
    {
        await devices.Ann.Commit(devices.Now(), new MergeChange<Sense>(Id("a1"), Id("b1")));
        await devices.Ann.Commit(devices.Now(), await MergeWriter.Delete<Entry>(devices.Ann, Id("B")));
        (await Result()).Should().Be("A#t() C() D() C>A");
    }

    /// <summary>What Ben knows goes with the word. D and d1 don't: he hasn't seen that they were merged too</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task TheRemainingWordIsDeleted_BySomebodyWhoKnowsOneOfTwoMerges(bool deleteMeaning)
    {
        await devices.Server.Commit(devices.Now(), Sense("d1", "D"));
        await devices.SyncAll();
        _words = await devices.Server.Words();
        await devices.Server.Commit(devices.Now(), Merge("A", "B", ("a1", "b1")));
        await devices.SyncAll();
        await devices.Ann.Commit(devices.Now(), Merge("D", "B", ("d1", "b1")));
        await devices.Ben.Commit(devices.Now(), deleteMeaning ? await MergeWriter.Delete<Sense>(devices.Ben, Id("b1")) : await MergeWriter.Delete<Entry>(devices.Ben, Id("B")));
        (await Result()).Should().Be(deleteMeaning ? "B#t(d1) C() C>B" : "C() D(d1)");
    }

    /// <summary>Ben deletes B with what he knows of A in it, before he sees that Ann has taken A out again. A isn't what he meant then</summary>
    [Fact]
    public async Task TheRemainingWordIsDeleted_AfterAnUndoThatSomebodyDoesntKnow()
    {
        await devices.Ann.Commit(devices.Now(), Merge("A", "B", ("a1", "b1")));
        await devices.SyncAll();
        await devices.Ann.Commit(devices.Now(), await MergeWriter.Undo(devices.Ann, Id("A")));
        await devices.Ben.Commit(devices.Now(), await MergeWriter.Delete<Entry>(devices.Ben, Id("B")));
        (await Result()).Should().Be(Before.Replace(" B(b1:eb+pb)", ""));
    }

    /// <summary>Ben still sees all three words, and deletes B and C. He never deleted A, which is in B, and that in C</summary>
    [Theory]
    [InlineData("B", "C")]
    [InlineData("C", "B")]
    [InlineData("b1", "c1")]
    [InlineData("c1", "b1")]
    public async Task TwoOfAChainAreDeleted_BySomebodyWhoDoesntKnowThatTheyWereMerged(string first, string second)
    {
        var isWord = first is "B" or "C";
        await devices.Server.Commit(devices.Now(), Sense("c1", "C"));
        await devices.SyncAll();
        await devices.Ann.Commit(devices.Now(), isWord ? Merge("A", "B") : [new MergeChange<Sense>(Id("a1"), Id("b1"))]);
        _words = await devices.Ann.Words();
        await devices.Ann.Commit(devices.Now(), isWord ? Merge("B", "C") : [new MergeChange<Sense>(Id("b1"), Id("c1"), included: [Id("a1")])]);
        foreach (var name in new[] { first, second })
            await devices.Ben.Commit(devices.Now(), isWord ? new DeleteChange<Entry>(Id(name)) : new DeleteChange<Sense>(Id(name)));
        (await Result()).Should().Be(isWord ? "A#t(a1#ta:ea+pa) D() D~a1" : "A#t(a1#ta:ea+pa) B() C() D() C>A D~a1");
    }

    /// <summary>Ann joins the texts of all three. Ben merges the last two without knowing that the first one is in them, so his text lacks that one's</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task TheLastTwoOfAChainAreMergedAgain_BySomebodyWhoDoesntKnowTheFirst_KeepsTheTextOfAll(bool isWord)
    {
        await devices.Server.Commit(devices.Now(), Sense("c1", "C"));
        await devices.SyncAll();
        var ofBen = isWord ? Merge("B", "C", [], Headword("C", "c; b")) : [MergeWriter.Combine(_words, Id("b1"), Id("c1"), Gloss("c1", "c; b"))];
        await devices.Ann.Commit(devices.Now(), isWord ? Merge("A", "B", [], Headword("B", "b; a")) : [MergeWriter.Combine(_words, Id("a1"), Id("b1"), Gloss("b1", "b; a"))]);
        _words = await devices.Ann.Words();
        await devices.Ann.Commit(devices.Now(), isWord ? Merge("B", "C", [], Headword("C", "c; b; a")) : [MergeWriter.Combine(_words, Id("b1"), Id("c1"), Gloss("c1", "c; b; a"))]);
        await devices.Ben.Commit(devices.Now(), ofBen);
        (await ResultingTexts()).Should().Contain(isWord ? "C'c; b; a'(" : "c1'c; b; a'");
    }

    /// <summary>Ben merged the last two of a chain himself, and never saw the first one go. Who knows all three deletes them all</summary>
    [Theory]
    [InlineData(true, false)]
    [InlineData(true, true)]
    [InlineData(false, false)]
    [InlineData(false, true)]
    public async Task TheLastOfAChainIsDeleted_BySomebodyWhoDoesntKnowTheFirst(bool isWord, bool knowsAll)
    {
        await devices.Server.Commit(devices.Now(), Sense("c1", "C"));
        await devices.SyncAll();
        var ofBen = isWord ? Merge("B", "C") : [MergeWriter.Combine(_words, Id("b1"), Id("c1"))];
        await devices.Ann.Commit(devices.Now(), isWord ? Merge("A", "B") : [MergeWriter.Combine(_words, Id("a1"), Id("b1"))]);
        _words = await devices.Ann.Words();
        await devices.Ann.Commit(devices.Now(), isWord ? Merge("B", "C") : [MergeWriter.Combine(_words, Id("b1"), Id("c1"))]);
        await devices.Ben.Commit(devices.Now(), ofBen);
        if (knowsAll) await devices.SyncAll();
        var device = knowsAll ? devices.Ann : devices.Ben;
        await device.Commit(devices.Now(), isWord ? await MergeWriter.Delete<Entry>(device, Id("C")) : await MergeWriter.Delete<Sense>(device, Id("c1")));
        (await Result()).Should().Be((isWord, knowsAll) switch
        {
            (true, true) => "D()",
            (true, false) => "A#t(a1#ta:ea+pa) D() D~a1",
            (false, true) => "A#t() B() C() D() C>A",
            (false, false) => "A#t(a1#ta:ea+pa) B() C() D() C>A D~a1"
        });
    }

    /// <summary>Ben links the two without knowing that they are one word now. His link has to wait for an undo, as one from before the merge does</summary>
    [Theory]
    [InlineData(true, true)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(false, false)]
    public async Task ALinkBetweenTheTwo_AddedAfterTheMerge_IsThereAfterTheUndo(bool isVariant, bool isFromMerged)
    {
        var (from, to) = isFromMerged ? ("A", "B") : ("B", "A");
        await devices.Ann.Commit(devices.Now(), Merge("A", "B"));
        await devices.Ben.Commit(devices.Now(), isVariant ? new AddVariantChange(Id($"{from}~{to}"), Id(from), Id(to)) : Component(from, to));
        (await Result()).Should().NotContain($" {from}~").And.NotContain($" {from}>").And.NotContain(" B~B").And.NotContain(" B>B");
        await devices.Ann.Commit(devices.Now(), await MergeWriter.Undo(devices.Ann, Id("A")));
        (await Result()).Should().Contain(isVariant ? $"{from}~{to}" : $"{from}>{to}");
    }

    /// <summary>E into F, F into G, and then the undos. The link only comes back where its author put it, not between F and G</summary>
    [Theory]
    [InlineData(true, "E", "F")]
    [InlineData(true, "F", "E")]
    [InlineData(true, "F")]
    [InlineData(false, "E", "F")]
    [InlineData(false, "F", "E")]
    [InlineData(false, "F")]
    public async Task ALinkAddedAfterAChainOfMerges_ComesBackWhereItWas(bool isVariant, params string[] undone)
    {
        await devices.Server.Commit(devices.Now(), Entry("E"), Entry("F"), Entry("G"));
        await devices.SyncAll();
        await devices.Ann.Commit(devices.Now(), Merge("E", "F"));
        _words = await devices.Ann.Words();
        await devices.Ann.Commit(devices.Now(), Merge("F", "G"));
        await devices.Ben.Commit(devices.Now(), isVariant ? new AddVariantChange(Id("E~F"), Id("E"), Id("F")) : Component("E", "F"));
        foreach (var name in undone) await devices.Ann.Commit(devices.Now(), await MergeWriter.Undo(devices.Ann, Id(name)));
        var links = (await Result()).Split(' ').Where(l => l[0] is 'E' or 'F' or 'G' && l[1] != '(').ToArray();
        links.Should().Equal(undone.Length == 2 ? [isVariant ? "E~F" : "E>F"] : []);
    }

    /// <summary>Ben takes his link away again before the undo</summary>
    [Fact]
    public async Task ALinkBetweenTheTwo_ThatItsAuthorDeleted_StaysAwayAfterTheUndo()
    {
        await devices.Ann.Commit(devices.Now(), Merge("A", "B"));
        await devices.Ben.Commit(devices.Now(), new AddVariantChange(Id("A~B"), Id("A"), Id("B")));
        await devices.Ben.Commit(devices.Now(), new DeleteChange<Variant>(Id("A~B")));
        await devices.SyncAll();
        await devices.Ann.Commit(devices.Now(), await MergeWriter.Undo(devices.Ann, Id("A")));
        (await Result()).Should().NotContain("A~B");
    }

    /// <summary>The undo names only what went into it directly, and that stays so</summary>
    [Fact]
    public async Task TheLastMergeOfAChainIsUndone_TakesItsTextBack()
    {
        await devices.Ann.Commit(devices.Now(), Merge("A", "B", [], Headword("B", "b; a")));
        _words = await devices.Ann.Words();
        await devices.Ann.Commit(devices.Now(), Merge("B", "C", [], Headword("C", "c; b; a")));
        _words = await devices.Ann.Words();
        await devices.Ann.Commit(devices.Now(), Merge("C", "D", [], Headword("D", "d; c; b; a")));
        await devices.Ann.Commit(devices.Now(), await MergeWriter.Undo(devices.Ann, Id("C")));
        (await ResultingTexts()).Should().Contain("C'c; b; a'").And.Contain("D'D'");
    }

    /// <summary>Meanings were combined, and Ben deletes the words they went to. Nobody deleted A or a1</summary>
    [Theory]
    [InlineData("a1 into b1, b1 into c1", "B", "C")]
    [InlineData("a1 into b1, b1 into c1", "C", "B")]
    [InlineData("a1 into b1, B into C with its meaning", "B", "C")]
    [InlineData("a1 into b1, B into C with its meaning", "C", "B")]
    [InlineData("a1 into b1, B into C", "B", "C")]
    [InlineData("a1 into b1, B into C", "C", "B")]
    [InlineData("a1 into c1, A into B", "B", "C")]
    [InlineData("a1 into c1, A into B", "C", "B")]
    public async Task TheWordsThatAMeaningWentToAreDeleted_BySomebodyWhoDoesntKnowThat(string merges, string first, string second)
    {
        await devices.Server.Commit(devices.Now(), Sense("c1", "C"));
        await devices.SyncAll();
        foreach (var merge in merges.Split(", "))
        {
            _words = await devices.Ann.Words();
            await devices.Ann.Commit(devices.Now(), merge.Split(' ') switch
            {
                [var a, "into", var b] when char.IsLower(a[0]) => [MergeWriter.Combine(_words, Id(a), Id(b))],
                [var a, "into", var b] => Merge(a, b),
                [var a, "into", var b, ..] => Merge(a, b, (a.ToLower() + "1", b.ToLower() + "1")),
                _ => throw new ArgumentException(merge)
            });
        }
        foreach (var name in new[] { first, second }) await devices.Ben.Commit(devices.Now(), new DeleteChange<Entry>(Id(name)));
        (await Result()).Should().Be("A#t(a1#ta:ea+pa) D() D~a1");
    }

    /// <summary>
    /// Ben knows that a1 is part of b1, but not that B and b1 went into C and c1 since. He deletes C, and A, which is empty as he sees it.
    /// So b1 goes back to B with a1 in it
    /// </summary>
    [Fact]
    public async Task TheWordThatAMeaningWentToIsDeleted_BySomebodyWhoKnowsWhatWasInItBefore()
    {
        await devices.Server.Commit(devices.Now(), Sense("c1", "C"), new MergeChange<Sense>(Id("a1"), Id("b1")));
        await devices.SyncAll();
        _words = await devices.Ann.Words();
        await devices.Ann.Commit(devices.Now(), Merge("B", "C"));
        await devices.Ann.Commit(devices.Now(), new MergeChange<Sense>(Id("b1"), Id("c1"), included: [Id("a1")]));
        foreach (var name in new[] { "C", "A" }) await devices.Ben.Commit(devices.Now(), await MergeWriter.Delete<Entry>(devices.Ben, Id(name)));
        (await Result()).Should().Be("B(b1#ta:ea:eb+pa+pb) D() D~b1");
    }

    /// <summary>Ben deletes B, so A comes back, but not the meaning of A that he deleted as well</summary>
    [Fact]
    public async Task AMeaningAndTheWordItWentToAreDeleted_BySomebodyWhoDoesntKnowThat()
    {
        await devices.Server.Commit(devices.Now(), Sense("c1", "C"));
        await devices.SyncAll();
        await devices.Ann.Commit(devices.Now(), Merge("A", "B"));
        await devices.Ann.Commit(devices.Now(), new MergeChange<Sense>(Id("a1"), Id("b1")));
        await devices.Ben.Commit(devices.Now(), new DeleteChange<Sense>(Id("a1")));
        await devices.Ben.Commit(devices.Now(), new DeleteChange<Entry>(Id("B")));
        (await Result()).Should().Be("A#t() C(c1) D() C>A");
    }

    /// <summary>Here Ben deletes the meaning itself too</summary>
    [Fact]
    public async Task AMeaningAndTheWordsItWentToAreDeleted_BySomebodyWhoDoesntKnowThat()
    {
        await devices.Server.Commit(devices.Now(), Sense("c1", "C"));
        await devices.SyncAll();
        await devices.Ann.Commit(devices.Now(), new MergeChange<Sense>(Id("a1"), Id("b1")));
        await devices.Ann.Commit(devices.Now(), new MergeChange<Sense>(Id("b1"), Id("c1"), included: [Id("a1")]));
        await devices.Ben.Commit(devices.Now(), new DeleteChange<Sense>(Id("a1")));
        foreach (var name in new[] { "B", "C" }) await devices.Ben.Commit(devices.Now(), new DeleteChange<Entry>(Id(name)));
        (await Result()).Should().Be("A#t() D()");
    }

    /// <summary>Ben deletes B, so A isn't in it any more. That a meaning of D is part of a1 has nothing to do with B</summary>
    [Fact]
    public async Task TheRemainingWordIsDeleted_AfterAMeaningWasCombinedInTheOther()
    {
        await devices.Server.Commit(devices.Now(), Sense("d1", "D"), Example("ed", "d1"));
        await devices.SyncAll();
        await devices.Ann.Commit(devices.Now(), new MergeChange<Sense>(Id("d1"), Id("a1")));
        _words = await devices.Ann.Words();
        await devices.Ann.Commit(devices.Now(), Merge("A", "B"));
        await devices.Ben.Commit(devices.Now(), new DeleteChange<Entry>(Id("B")));
        (await Result()).Should().Be("A#t(a1#ta:ea:ed+pa) C() D() C>A D~a1");
    }

    /// <summary>Somebody whose app doesn't know merges never knows what was merged. The other word is there as they still saw it</summary>
    [Theory]
    [InlineData("B", true, "A#t(a1#ta:ea+pa) C() D() C>A D~a1")]
    [InlineData("B", false, "A#t(a1#ta:ea+pa) C() D() C>A D~a1")]
    [InlineData("b1", true, "B#t(a1#ta:ea+pa) C() D() C>B D~a1")]
    [InlineData("b1", false, "B#t(a1#ta:ea+pa) C() D() C>B D~a1")]
    [InlineData("A", true, "B#t(b1#ta:ea:eb+pa+pb) C() D() C>B D~b1")]
    public async Task SomebodyWhoSeesBothDeletesOne_AfterTheMergeArrived(string deleted, bool combined, string expected)
    {
        await devices.Ann.Commit(devices.Now(), combined ? Merge("A", "B", ("a1", "b1")) : Merge("A", "B"));
        await devices.SyncAll();
        await devices.Ben.Commit(devices.Now(), deleted == "b1" ? new DeleteChange<Sense>(Id(deleted)) : new DeleteChange<Entry>(Id(deleted)));
        (await Result()).Should().Be(expected);
    }

    [Fact]
    public Task TheMergedWordIsDeleted() => Both(() => Merge("A", "B"), () => [new DeleteChange<Entry>(Id("A"))],
        "B#t(a1#ta:ea+pa b1:eb+pb) C() D() C>B D~a1",
        "B(b1:eb+pb) C() D()");

    [Fact]
    public Task AMeaningThatSomebodyMovedElsewhere_StaysThere() => Both(() => Merge("A", "B"),
        () => [new MoveSenseToEntryChange(Id("a1"), Id("C"), 1)],
        "B#t(b1:eb+pb) C(a1#ta:ea+pa) D() C>B D~a1");

    [Fact]
    public async Task LinksThatWouldBeThereTwice_AppearOnce()
    {
        IChange[] links = [Component("C", "B"), Component("A", "B"), new AddVariantChange(Id("D~b1"), Id("D"), Id("B"), Id("b1"))];
        await OneAfterTheOther(links, () => Merge("A", "B", ("a1", "b1")));
        (await Result()).Should().Be("B#t(b1#ta:ea:eb+pa+pb) C() D() C>B D~b1");
    }

    /// <summary>The screen refuses such a pair, but two people can still bring it about. Then nothing is merged, rather than half of it</summary>
    [Fact]
    public async Task ALinkThatWouldCloseALoop_KeepsBothWords()
    {
        await OneAfterTheOther([Component("B", "C")], () => Merge("A", "B", ("a1", "b1")));
        (await Result()).Should().Be("A#t(a1#ta:ea+pa) B(b1:eb+pb) C() D() B>C C>A D~a1");
    }

    [Fact]
    public async Task AVariantLinkThatWouldCloseALoop_KeepsBothWords()
    {
        await OneAfterTheOther([new AddVariantChange(Id("D~A"), Id("D"), Id("A")), new AddVariantChange(Id("B~D"), Id("B"), Id("D"))], () => Merge("A", "B"));
        (await Result()).Should().Be("A#t(a1#ta:ea+pa) B(b1:eb+pb) C() D() C>A B~D D~A D~a1");
    }

    /// <summary>As when a meaning moves into the word that links it: the link stays, and the apps don't show it as long as both are in one word</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ALinkToAMeaningThatComesIntoTheLinkingWord_Stays(bool combined)
    {
        IChange[] links = [new AddEntryComponentChange(Id("B>a1"), 1, Id("B"), Id("A"), Id("a1")), new AddVariantChange(Id("B~a1"), Id("B"), Id("A"), Id("a1"))];
        await OneAfterTheOther(links, () => combined ? Merge("A", "B", ("a1", "b1")) : Merge("A", "B"));
        (await Result()).Should().Be(combined
            ? "B#t(b1#ta:ea:eb+pa+pb) C() D() B>b1 C>B B~b1 D~b1"
            : "B#t(a1#ta:ea+pa b1:eb+pb) C() D() B>a1 C>B B~a1 D~a1");
        (await devices.Ann.Fixture.Api.GetEntry(Id("B"))).Should().Match<Entry>(e => e.Components.Count == 0 && e.VariantOf.Count == 0);

        await devices.Ann.Commit(devices.Now(), await MergeWriter.Undo(devices.Ann, Id("A")));
        (await Result()).Should().Be("A#t(a1#ta:ea+pa) B(b1:eb+pb) C() D() B>a1 C>A B~a1 D~a1");
    }

    [Fact]
    public async Task ALinkThatWasMoved_HasTheHeadwordsOfItsNewEnds()
    {
        await OneAfterTheOther([], () => Merge("A", "B"));
        await OneAfterTheOther([], () => Merge("C", "D"));
        await OneAfterTheOther([Entry("E")], () => Merge("D", "E"));
        (await devices.Ann.Latest(Id("C>A"))).Should().Match<ComplexFormComponent>(c => c.ComplexFormHeadword == "E" && c.ComponentHeadword == "B");
        (await devices.Ann.Latest(Id("D~a1"))).Should().Match<Variant>(v => v.VariantHeadword == "E");
    }

    [Fact]
    public async Task WhatIsMovedKeepsItsOrder_AfterWhatIsThere()
    {
        await OneAfterTheOther([], () => Merge("A", "B", ("a1", "b1")));
        (await devices.Ann.Words()).Examples.Where(e => _names.ContainsKey(e.Id)).OrderBy(e => e.Order).Select(e => _names[e.Id]).Should().Equal("eb", "ea");
        var pictures = (await devices.Ann.Latest(Id("b1"))).Should().BeOfType<Sense>().Which.Pictures;
        pictures.Single(p => p.Id == Id("pa")).Order.Should().BeGreaterThan(pictures.Single(p => p.Id == Id("pb")).Order);
    }

    [Fact]
    public async Task TheExamplesOfSeveralCombinedMeanings_StayTogether()
    {
        await devices.Ann.Commit(devices.Now(), [Sense("a2", "A"), Sense("a3", "A"), .. new[] { "a1", "a2", "a3" }.SelectMany(s => new[] { 5, 6, 7 }.Select(order =>
            new CreateExampleSentenceChange(new ExampleSentence { Id = Id($"{s} {order}"), Order = order }, Id(s))))]);
        _words = await devices.Ann.Words();
        await devices.Ann.Commit(devices.Now(), Merge("A", "B", ("a1", "b1"), ("a2", "b1"), ("a3", "b1")));
        await devices.SyncAll();
        var examples = (await devices.Ben.Words()).Examples.Where(e => e.SenseId == Id("b1")).OrderBy(e => e.Order).ToArray();
        examples.Select(e => e.Order).Should().OnlyHaveUniqueItems();
        var names = examples.Select(e => _names[e.Id]).Where(name => name.Contains(' ')).ToArray();
        names.Should().Equal(names.Select(name => name[..2]).Distinct().SelectMany(s => new[] { $"{s} 5", $"{s} 6", $"{s} 7" }));
    }

    [Fact]
    public async Task AMergeOfWhatIsMissingOrOfAnotherKind_DoesNothing()
    {
        await devices.Ann.Commit(devices.Now(),
            new MergeChange<Sense>(Id("a1"), Guid.NewGuid()),
            new MergeChange<Sense>(Id("a1"), Id("B")),
            new MergeChange<Sense>(Id("a1"), Id("a1")),
            new UndoMergeChange<Sense>(Id("a1")),
            new UndoMergeChange<Entry>(Id("A")),
            new MergeChange<Entry>(Id("C"), Guid.NewGuid()),
            new MergeChange<Entry>(Id("C"), Id("b1")),
            new MergeChange<Entry>(Id("C"), Id("C")),
            new MergeChange<Entry>(Id("C"), Id("t")));
        (await Result()).Should().Be(Before);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Undo_PutsBackWhatWasMoved_AndKeepsWhatCameLater(bool combined)
    {
        var merge = combined ? Merge("A", "B", ("a1", "b1")) : Merge("A", "B");
        await devices.Ann.Commit(devices.Now(), merge);
        await devices.SyncAll();
        await devices.Ben.Commit(devices.Now(), Example("late", combined ? "b1" : "a1"), Sense("b2", "B"));
        var undo = await MergeWriter.Undo(devices.Ben, Id("A"));
        await devices.Ben.Commit(devices.Now(), undo);
        // Ann undoes it too, before she sees that Ben did
        await devices.Ann.Commit(devices.Now(), await MergeWriter.Undo(devices.Ann, Id("A")));
        await devices.SyncAll();

        (await Result()).Should().Be(combined
            ? "A#t(a1#ta:ea+pa) B(b1:eb:late+pb b2) C() D() C>A D~a1"
            : "A#t(a1#ta:ea:late+pa) B(b1:eb+pb b2) C() D() C>A D~a1");
    }

    /// <summary>Ben added a picture to a1 offline, which went to b1, and then does something else before Ann undoes the merge</summary>
    [Theory]
    [InlineData("nothing", "A#t(a1[domain]#ta:ea+late+pa) B(b1:eb+pb) C() D(d1) C>A D~a1")]
    [InlineData("add to a1", "A#t(a1[domain]#ta#tc:ea:ec+late+pa) B(b1:eb+pb) C() D(d1) C>A D>a1 D~a1")]
    [InlineData("add to b1", "A#t(a1[domain]#ta:ea+late+pa) B(b1#tc:eb:ec+pb+pc) C() D(d1) C>A D~a1")]
    [InlineData("remove and move", "A#t(a1[domain]#ta+late) B(b1:eb+pb) C(c1:ea) D(d1) C>A D~a1")]
    [InlineData("move a1", "A#t() B(b1:eb+pb) C(a1[domain]#ta:ea+late+pa) D(d1) C>A D~a1")]
    [InlineData("move b1", "A#t(a1[domain]#ta:ea+late+pa) B() C(b1:eb+pb) D(d1) C>A D~a1")]
    [InlineData("delete a1", "A#t(a1[domain]#ta:ea+late+pa) B(b1:eb+pb) C() D(d1) C>A D~a1")]
    [InlineData("combine b1 into a1", "A#t(a1[domain]#ta:ea+late+pa) B(b1:eb+pb) C() D(d1) C>A D~a1")]
    [InlineData("combine a1 again", "A#t(a1[domain]#ta:ea+late+pa) B(b1:eb+pb) C() D(d1) C>A D~a1")]
    [InlineData("merge B into C", "A#t(a1[domain]#ta:ea+late+pa) C(b1:eb+pb) D(d1) C>A D~a1")]
    [InlineData("merge B into D", "A#t(a1[domain]#ta:ea+late+pa) C() D(d1:eb+pb) C>A D~a1")]
    public async Task Undo_AfterALatePictureAndMore(string since, string expected)
    {
        await MergeAndAddALatePicture();
        IChange[] changes = since switch
        {
            "add to a1" => [Example("ec", "a1"), Thread("tc", "a1", SubjectType.Sense), new AddEntryComponentChange(Id("D>a1"), 1, Id("D"), Id("A"), Id("a1"))],
            "add to b1" => [Example("ec", "b1"), Thread("tc", "b1", SubjectType.Sense), Picture("pc", "b1")],
            "remove and move" => [new RemoveSensePictureChange(Id("pa"), Id("b1")), Sense("c1", "C"), new MoveExampleSentenceToSenseChange(Id("ea"), Id("c1"), 1)],
            "move a1" => [new MoveSenseToEntryChange(Id("a1"), Id("C"), 1)],
            "move b1" => [new MoveSenseToEntryChange(Id("b1"), Id("C"), 1)],
            "delete a1" => [new DeleteChange<Sense>(Id("a1"))],
            "combine b1 into a1" => [new MergeChange<Sense>(Id("b1"), Id("a1"))],
            "combine a1 again" => [new MergeChange<Sense>(Id("a1"), Id("b1"))],
            "merge B into C" => Merge("B", "C"),
            "merge B into D" => Merge("B", "D", ("a1", "d1"), ("b1", "d1")),
            _ => [],
        };
        if (changes.Length > 0) await devices.Ben.Commit(devices.Now(), changes);
        await devices.SyncAll();

        await devices.Ann.Commit(devices.Now(), await MergeWriter.Undo(devices.Ann, Id("A")));
        // Ben undoes it too, before he sees that Ann did
        await devices.Ben.Commit(devices.Now(), await MergeWriter.Undo(devices.Ben, Id("A")));

        (await Result()).Should().Be(expected);
    }

    private async Task MergeAndAddALatePicture()
    {
        var domain = new SemanticDomain { Id = Id("domain"), Code = "1", Name = { { "en", "domain" } } };
        await devices.Ann.Commit(devices.Now(), new CreateSemanticDomainChange(domain), new AddSemanticDomainChange(domain, Id("a1")), Sense("d1", "D"));
        await devices.SyncAll();
        _words = await devices.Ann.Words();
        await devices.Ann.Commit(devices.Now(), Merge("A", "B", ("a1", "b1")));
        await devices.Ben.Commit(devices.Now(), Picture("late", "a1"));
        (await Result()).Should().Be("B#t(b1[domain]#ta:ea:eb+late+pa+pb) C() D(d1) C>B D~b1");
        _words = await devices.Ben.Words();
    }

    /// <summary>B was deleted, so a1 comes back with its own picture. b1 has that too, in case somebody restores B, before or after the undo or without knowing of it</summary>
    [Theory]
    [InlineData("after", "A(a1:ea+pa) B(b1:eb+pb) C() D()")]
    [InlineData("before", "A(a1:ea+pa) B(b1:eb+pb) C() D()")]
    [InlineData("offline, earlier", "A(a1:ea+pa) B(b1:eb+pb) C() D()")]
    [InlineData("offline, later", "A(a1:ea+pa) B(b1:eb+pb) C() D()")]
    // a1 is back already, and takes its own picture from b1
    [InlineData("after, with a late picture", "A(a1:ea+late+pa) B(b1:eb+pb) C() D()")]
    [InlineData("not, but the picture was removed", "A(a1:ea) C() D()")]
    [InlineData("not, but the picture was moved", "A(a1:ea) C(c1+pa) D()")]
    public async Task Undo_AfterTheOtherWordWasDeleted_LeavesNoPictureInBoth(string restored, string expected)
    {
        await devices.Ann.Commit(devices.Now(), Merge("A", "B", ("a1", "b1")));
        if (restored.StartsWith("not")) await devices.Ann.Commit(devices.Now(), new RemoveSensePictureChange(Id("pa"), Id("b1")));
        if (restored.EndsWith(" moved")) await devices.Ann.Commit(devices.Now(), Sense("c1", "C"), Picture("pa", "c1"));
        if (restored.EndsWith("late picture")) await devices.Ann.Commit(devices.Now(), Picture("late", "a1"));
        await devices.Ann.Commit(devices.Now(), await MergeWriter.Delete<Entry>(devices.Ann, Id("B")));
        await devices.SyncAll();
        var (first, second) = (devices.Now(), devices.Now());

        if (restored == "before") await RestoreB(devices.Ann, first);
        if (restored == "offline, earlier") await RestoreB(devices.Ben, first);
        await devices.Ann.Commit(second, await MergeWriter.Undo(devices.Ann, Id("A")));
        if (restored.StartsWith("after")) await RestoreB(devices.Ann, devices.Now());
        if (restored == "offline, later") await RestoreB(devices.Ben, devices.Now());

        (await Result()).Replace("#ta", "").Replace("#t", "").Split(" C>")[0].Split(" D~")[0].Should().Be(expected);

        Task RestoreB(MergeDevices.Device device, DateTimeOffset time) => device.Commit(time,
            new JsonPatchChange<Entry>(Id("B"), new JsonPatchDocument<Entry>().Replace(e => e.DeletedAt, null)),
            new JsonPatchChange<Sense>(Id("b1"), new JsonPatchDocument<Sense>().Replace(s => s.DeletedAt, null)),
            new JsonPatchExampleSentenceChange(Id("ea"), new JsonPatchDocument<ExampleSentence>().Replace(e => e.DeletedAt, null)),
            new JsonPatchExampleSentenceChange(Id("eb"), new JsonPatchDocument<ExampleSentence>().Replace(e => e.DeletedAt, null)));
    }

    /// <summary>Ann deletes B and undoes the merge, while Ben adds a picture to a1 offline</summary>
    [Theory]
    [InlineData("before the merge", false)]
    [InlineData("before the delete", false)]
    [InlineData("before the undo", false)]
    [InlineData("after the undo", false)]
    [InlineData("before the merge", true)]
    [InlineData("before the delete", true)]
    [InlineData("before the undo", true)]
    public async Task Undo_AfterTheOtherWordWasDeleted_KeepsAllPictures_WhenALatePictureArrives(string late, bool annKnows)
    {
        var times = Enumerable.Range(0, 7).Select(_ => devices.Now()).ToArray();
        var time = late switch { "before the merge" => times[0], "before the delete" => times[2], "before the undo" => times[4], _ => times[6] };
        await devices.Ben.Commit(time, Picture("late", "a1"));
        await devices.Ann.Commit(times[1], Merge("A", "B", ("a1", "b1")));
        await devices.Ann.Commit(times[3], await MergeWriter.Delete<Entry>(devices.Ann, Id("B")));
        if (annKnows) await devices.SyncAll();
        await devices.Ann.Commit(times[5], await MergeWriter.Undo(devices.Ann, Id("A")));
        (await Result()).Should().Be("A#t(a1#ta:ea+late+pa) C() D() C>A D~a1");
    }

    /// <summary>
    /// The merge also combined b2 with b1. Ann undoes it before she knows that Ben deleted B, so b2 can't come back.
    /// Then its picture and domain stay in b1, which somebody moved elsewhere before, or restores with B.
    /// What else was deleted with B, such as a1, comes back although Ann didn't know that it was.
    /// </summary>
    [Theory]
    [InlineData(true, "A#t(a1#ta:ea+pa) C(b1[domain]:eb+pb+pb2) D() C>A D~a1")]
    [InlineData(false, "A#t(a1#ta:ea+pa) B(b1[domain]+pb+pb2) C() D() C>A D~a1")]
    public async Task Undo_BeforeItIsKnownThatAMeaningCantComeBack_LeavesItsContentsInTheOther(bool isMoved, string expected)
    {
        var domain = new SemanticDomain { Id = Id("domain"), Code = "1", Name = { { "en", "domain" } } };
        await devices.Ann.Commit(devices.Now(), Sense("b2", "B"), Picture("pb2", "b2"), new CreateSemanticDomainChange(domain), new AddSemanticDomainChange(domain, Id("b2")));
        _words = await devices.Ann.Words();
        await devices.Ann.Commit(devices.Now(), Merge("A", "B", ("b2", "b1")));
        if (isMoved) await devices.Ann.Commit(devices.Now(), new MoveSenseToEntryChange(Id("b1"), Id("C"), 1));
        await devices.SyncAll();

        await devices.Ben.Commit(devices.Now(), await MergeWriter.Delete<Entry>(devices.Ben, Id("B")));
        await devices.Ann.Commit(devices.Now(), await MergeWriter.Undo(devices.Ann, Id("A")));
        if (!isMoved)
        {
            await devices.SyncAll();
            await devices.Ann.Commit(devices.Now(),
                new JsonPatchChange<Entry>(Id("B"), new JsonPatchDocument<Entry>().Replace(e => e.DeletedAt, null)),
                new JsonPatchChange<Sense>(Id("b1"), new JsonPatchDocument<Sense>().Replace(s => s.DeletedAt, null)));
        }
        (await Result()).Should().Be(expected);
    }

    /// <summary>What was deleted together with B comes back with A, but not what somebody deleted on its own</summary>
    [Theory]
    [InlineData(false, "nothing", "A#t(a1#ta:ea+pa) C() D() C>A D~a1")]
    [InlineData(true, "nothing", "A#t(a1#ta:ea+pa) C() D() C>A D~a1")]
    [InlineData(false, "the example", "A#t(a1#ta+pa) C() D() C>A D~a1")]
    [InlineData(true, "the links", "A#t(a1#ta:ea+pa) C() D()")]
    [InlineData(false, "the meaning", "A#t() C() D() C>A")]
    [InlineData(false, "nothing, but they were moved", "A#t() D()")]
    [InlineData(false, "nothing, but twice", "A#t(a1#ta:ea+pa) C() D() C>A D~a1")]
    [InlineData(true, "nothing, but twice", "A#t(a1#ta:ea+pa) C() D() C>A D~a1")]
    [InlineData(true, "nothing, and B was edited later", "A#t(a1#ta:ea+pa) C() D() C>A D~a1")]
    public async Task Undo_AfterTheOtherWordWasDeleted_BringsBackWhatWentWithIt(bool combined, string deletedBefore, string expected)
    {
        await devices.Ann.Commit(devices.Now(), combined ? Merge("A", "B", ("a1", "b1")) : Merge("A", "B"));
        IChange[] deletes = deletedBefore switch
        {
            "the example" => [new DeleteChange<ExampleSentence>(Id("ea"))],
            "the links" => [new DeleteChange<ComplexFormComponent>(Id("C>A")), new DeleteChange<Variant>(Id("D~a1"))],
            "the meaning" => [new DeleteChange<Sense>(Id("a1"))],
            _ => []
        };
        if (deletes.Length > 0) await devices.Ann.Commit(devices.Now(), deletes);
        if (deletedBefore == "nothing, but they were moved") await devices.Ann.Commit(devices.Now(), new MoveSenseToEntryChange(Id("a1"), Id("C"), 1));
        await devices.Ann.Commit(devices.Now(), await MergeWriter.Delete<Entry>(devices.Ann, Id("B")));
        if (deletedBefore == "nothing, but they were moved") await devices.Ann.Commit(devices.Now(), await MergeWriter.Delete<Entry>(devices.Ann, Id("C")));
        // A sync that stopped halfway deletes it all again, also one by one
        if (deletedBefore == "nothing, but twice")
            await devices.Ann.Commit(devices.Now(), new DeleteChange<ComplexFormComponent>(Id("C>A")), new DeleteChange<ExampleSentence>(Id("ea")), new DeleteChange<Sense>(Id("a1")), new DeleteChange<Entry>(Id("B")));
        if (deletedBefore == "nothing, and B was edited later")
            await devices.Ann.Commit(devices.Now(), new JsonPatchChange<Entry>(Id("B"), new JsonPatchDocument<Entry>().Replace(e => e.HomographNumber, 2)));
        await devices.Ann.Commit(devices.Now(), await MergeWriter.Undo(devices.Ann, Id("A")));
        (await Result()).Should().Be(expected);
    }

    /// <summary>Between the merge and the delete, somebody added to the meaning and changed the link</summary>
    [Fact]
    public async Task Undo_AfterTheOtherWordWasDeleted_KeepsWhatWasAddedAndEditedMeanwhile()
    {
        await devices.Ann.Commit(devices.Now(), Merge("A", "B"));
        await devices.Ann.Commit(devices.Now(), Example("late", "a1"), new AddEntryComponentChange(Id("D>a1"), 1, Id("D"), Id("B"), Id("a1")), new MoveExampleSentenceToSenseChange(Id("eb"), Id("a1"), 5), Example("lb", "b1"),
            new JsonPatchChange<Variant>(Id("D~a1"), new JsonPatchDocument<Variant>().Replace(v => v.HideMinorEntry, true).Add(v => v.Comment["en"], new RichString("later", "en"))));
        await devices.Ann.Commit(devices.Now(), await MergeWriter.Delete<Entry>(devices.Ann, Id("B")));
        await devices.Ann.Commit(devices.Now(), await MergeWriter.Undo(devices.Ann, Id("A")));
        (await Result()).Should().Be("A#t(a1#ta:ea:eb:late+pa) C() D() C>A D>a1 D~a1");
        (await devices.Ann.Latest(Id("D~a1"))).Should().Match<Variant>(v => v.HideMinorEntry && v.Comment["en"].GetPlainText() == "later");
    }

    /// <summary>The same for variant links</summary>
    [Fact]
    public async Task Undo_AfterTheOtherWordWasDeleted_KeepsTheVariantLinksAndTypesAddedMeanwhile()
    {
        var typeId = Guid.NewGuid();
        await devices.Ann.Commit(devices.Now(), Merge("A", "B"));
        await devices.Ann.Commit(devices.Now(), new CreateVariantTypeChange(typeId, new() { { "en", "later" } }),
            new AddVariantTypeChange(Id("D~a1"), typeId), new AddVariantChange(Id("C~a1"), Id("C"), Id("B"), Id("a1")));
        await devices.Ann.Commit(devices.Now(), await MergeWriter.Delete<Entry>(devices.Ann, Id("B")));

        await devices.Ann.Commit(devices.Now(), await MergeWriter.Undo(devices.Ann, Id("A")));

        (await Result()).Should().Be("A#t(a1#ta:ea+pa) C() D() C>A C~a1 D~a1");
        (await devices.Ann.Latest(Id("D~a1"))).Should().BeOfType<Variant>().Which.Types.Should().ContainSingle(t => t.Id == typeId);
    }

    [Fact]
    public async Task Undo_KeepsALaterPartOfSpeech()
    {
        var partOfSpeechId = Guid.NewGuid();
        await devices.Ann.Commit(devices.Now(), Merge("A", "B"));
        await devices.Ann.Commit(devices.Now(), new CreatePartOfSpeechChange(partOfSpeechId, new() { { "en", "later" } }), new SetPartOfSpeechChange(Id("a1"), partOfSpeechId));

        await devices.Ann.Commit(devices.Now(), await MergeWriter.Undo(devices.Ann, Id("A")));

        (await Result()).Should().Be(Before);
        (await devices.Ann.Latest(Id("a1"))).Should().BeOfType<Sense>().Which.PartOfSpeechId.Should().Be(partOfSpeechId);
    }

    [Fact]
    public async Task Undo_AfterTheOtherWordWasDeleted_LeavesAnExampleThatWasMovedThere()
    {
        await devices.Ann.Commit(devices.Now(), Merge("A", "B"));
        await devices.Ann.Commit(devices.Now(), new MoveExampleSentenceToSenseChange(Id("ea"), Id("b1"), 2));
        await devices.Ann.Commit(devices.Now(), await MergeWriter.Delete<Entry>(devices.Ann, Id("B")));
        await devices.Ann.Commit(devices.Now(), await MergeWriter.Undo(devices.Ann, Id("A")));
        (await Result()).Should().Be("A#t(a1#ta+pa) C() D() C>A D~a1");
    }

    /// <summary>The merge also combined a2 with a1, so what a2 had was in a1 when B was deleted</summary>
    [Fact]
    public async Task Undo_AfterTheOtherWordWasDeleted_GivesACombinedMeaningItsOwnBack()
    {
        await devices.Ann.Commit(devices.Now(), Sense("a2", "A"), Example("e2", "a2"), new AddEntryComponentChange(Id("D>a2"), 1, Id("D"), Id("A"), Id("a2")));
        _words = await devices.Ann.Words();
        await devices.Ann.Commit(devices.Now(), Merge("A", "B", ("a2", "a1")));
        await devices.Ann.Commit(devices.Now(), await MergeWriter.Delete<Entry>(devices.Ann, Id("B")));
        await devices.Ann.Commit(devices.Now(), await MergeWriter.Undo(devices.Ann, Id("A")));
        (await Result()).Should().Be("A#t(a1#ta:ea+pa a2:e2) C() D() C>A D>a2 D~a1");
    }

    /// <summary>C was merged into B as well, and c1 combined with a1</summary>
    [Theory]
    [InlineData("C", "A")]
    [InlineData("A", "C")]
    public async Task Undo_AfterTheOtherWordWasDeleted_OfTwoMerges(string undoneFirst, string undoneLast)
    {
        await devices.Ann.Commit(devices.Now(), Sense("c1", "C"), Example("ec", "c1"), new AddEntryComponentChange(Id("D>c1"), 1, Id("D"), Id("C"), Id("c1")));
        _words = await devices.Ann.Words();
        await devices.Ann.Commit(devices.Now(), Merge("A", "B"));
        _words = await devices.Ann.Words();
        await devices.Ann.Commit(devices.Now(), Merge("C", "B", ("c1", "a1")));
        await devices.Ann.Commit(devices.Now(), await MergeWriter.Delete<Entry>(devices.Ann, Id("B")));
        await devices.Ann.Commit(devices.Now(), await MergeWriter.Undo(devices.Ann, Id(undoneFirst)));
        await devices.Ann.Commit(devices.Now(), await MergeWriter.Undo(devices.Ann, Id(undoneLast)));
        (await Result()).Should().Be("A#t(a1#ta:ea+pa) C(c1:ec) D() C>A D>c1 D~a1");
    }

    [Fact]
    public async Task Undo_AfterTheOtherWordWasDeleted_RevertsWhatWasChosenForAMeaning()
    {
        await devices.Ann.Commit(devices.Now(), Merge("A", "B", [], Gloss("a1", "chosen")));
        await devices.Ann.Commit(devices.Now(), await MergeWriter.Delete<Entry>(devices.Ann, Id("B")));
        await devices.Ann.Commit(devices.Now(), await MergeWriter.Undo(devices.Ann, Id("A")));
        (await Result()).Should().Be("A#t(a1#ta:ea+pa) C() D() C>A D~a1");
        (await devices.Ann.Latest(Id("a1"))).Should().BeOfType<Sense>().Which.Gloss["en"].Should().Be("a1");
    }

    /// <summary>The merge also joined the glosses of b2 and b1. b2 can't come back without B, so its gloss stays in b1, which was moved away</summary>
    [Theory]
    [InlineData("b1; b2", "b1; b2")]
    [InlineData(null, "b1")]
    public async Task Undo_LeavesAJoinedText_WhenTheMergedMeaningCantComeBack(string? chosen, string expected)
    {
        await devices.Ann.Commit(devices.Now(), Sense("b2", "B"));
        _words = await devices.Ann.Words();
        await devices.Ann.Commit(devices.Now(), Merge("A", "B", [("b2", "b1")],
            chosen is null ? new JsonPatchChange<Sense>(Id("b1"), new JsonPatchDocument<Sense>().Remove(s => s.Gloss["en"])) : Gloss("b1", chosen)));
        await devices.Ann.Commit(devices.Now(), new MoveSenseToEntryChange(Id("b1"), Id("C"), 1));
        await devices.Ann.Commit(devices.Now(), await MergeWriter.Delete<Entry>(devices.Ann, Id("B")));
        await devices.Ann.Commit(devices.Now(), await MergeWriter.Undo(devices.Ann, Id("A")));
        (await Result()).Should().NotContain("b2");
        (await devices.Ann.Latest(Id("b1"))).Should().BeOfType<Sense>().Which.Gloss["en"].Should().Be(expected);
    }

    /// <summary>Ben gives B the publication and type that A has, before he knows of the merge. Ann knows of that when she undoes it</summary>
    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public async Task Undo_LeavesThePublicationAndTypeThatSomebodyGaveTheOtherWordMeanwhile(bool isChain, bool replacesAnother)
    {
        var publication = new Publication { Id = Id("publication"), Name = { { "en", "publication" } } };
        var type = new ComplexFormType { Id = Id("type"), Name = new() { { "en", "type" } } };
        await devices.Ann.Commit(devices.Now(), new CreatePublicationChange(publication.Id, publication.Name), new CreateComplexFormType(type.Id, type.Name),
            new AddPublicationChange(Id("A"), publication), new AddComplexFormTypeChange(Id("A"), type));
        await devices.SyncAll();
        _words = await devices.Ann.Words();
        await devices.Ann.Commit(devices.Now(), Merge("A", "B"));
        await devices.Ben.Commit(devices.Now(),
            replacesAnother ? new ReplacePublicationChange(Id("B"), publication, Guid.NewGuid()) : new AddPublicationChange(Id("B"), publication),
            new AddComplexFormTypeChange(Id("B"), type));
        await devices.SyncAll();
        if (isChain)
        {
            _words = await devices.Ann.Words();
            await devices.Ann.Commit(devices.Now(), Merge("B", "C"));
        }
        await devices.Ann.Commit(devices.Now(), await MergeWriter.Undo(devices.Ann, Id("A")));
        (await Result()).Should().StartWith("A[publication type]#t(a1#ta:ea+pa) " + (isChain ? "C[publication type](" : "B[publication type](") + "b1:eb+pb)");
    }

    /// <summary>The same for the domain of a combined meaning. What was taken away again was given by nobody in the end</summary>
    [Theory]
    [InlineData("before the merge", "add", "[domain old]")]
    [InlineData("before the merge", "replace", "[domain]")]
    [InlineData("after the merge", "add", "[domain old]")]
    [InlineData("after the merge", "replace", "[domain]")]
    [InlineData("before the merge", "add and remove", "[old]")]
    public async Task Undo_LeavesTheDomainThatSomebodyGaveTheOtherMeaningMeanwhile(string time, string what, string expected)
    {
        var domain = new SemanticDomain { Id = Id("domain"), Code = "1", Name = { { "en", "domain" } } };
        var old = new SemanticDomain { Id = Id("old"), Code = "2", Name = { { "en", "old" } } };
        await devices.Ann.Commit(devices.Now(), new CreateSemanticDomainChange(domain), new CreateSemanticDomainChange(old),
            new AddSemanticDomainChange(domain, Id("a1")), new AddSemanticDomainChange(old, Id("b1")));
        await devices.SyncAll();
        _words = await devices.Ann.Words();
        var (first, merge, second) = (devices.Now(), devices.Now(), devices.Now());
        IChange add = new AddSemanticDomainChange(domain, Id("b1"));
        await devices.Ben.Commit(time == "before the merge" ? first : second, what switch
        {
            "add" => [add],
            "replace" => [new ReplaceSemanticDomainChange(old.Id, domain, Id("b1"))],
            _ => [add, new RemoveSemanticDomainChange(domain.Id, Id("b1"))]
        });
        await devices.Ann.Commit(merge, Merge("A", "B", ("a1", "b1")));
        await devices.SyncAll();
        await devices.Ann.Commit(devices.Now(), await MergeWriter.Undo(devices.Ann, Id("A")));
        (await Result()).Should().Be($"A#t(a1[domain]#ta:ea+pa) B(b1{expected}:eb+pb) C() D() C>A D~a1");
    }

    /// <summary>B had all that A has, but not any more when the merge brought it again</summary>
    [Fact]
    public async Task Undo_TakesWhatTheOtherWordHadOnlyBeforeTheMerge()
    {
        Publication[] publications = [.. new[] { "p1", "p2", "p3" }.Select(name => new Publication { Id = Id(name), Name = { { "en", name } } })];
        var type = new ComplexFormType { Id = Id("type"), Name = new() { { "en", "type" } } };
        SemanticDomain[] domains = [.. new[] { "d1", "d2" }.Select(name => new SemanticDomain { Id = Id(name), Code = name, Name = { { "en", name } } })];
        await devices.Ann.Commit(devices.Now(), [
            .. publications.Select(p => new CreatePublicationChange(p.Id, p.Name)), new CreateComplexFormType(type.Id, type.Name), .. domains.Select(d => new CreateSemanticDomainChange(d)),
            .. new[] { "A", "B" }.SelectMany(word => new IChange[] { new AddPublicationChange(Id(word), publications[0]), new AddPublicationChange(Id(word), publications[1]), new AddComplexFormTypeChange(Id(word), type) }),
            new AddSemanticDomainChange(domains[0], Id("a1")), new AddSemanticDomainChange(domains[0], Id("b1"))
        ]);
        await devices.Ann.Commit(devices.Now(), new RemovePublicationChange(Id("B"), Id("p1")), new ReplacePublicationChange(Id("B"), publications[2], Id("p2")),
            new RemoveComplexFormTypeChange(Id("B"), type.Id), new ReplaceSemanticDomainChange(Id("d1"), domains[1], Id("b1")));
        _words = await devices.Ann.Words();
        await devices.Ann.Commit(devices.Now(), Merge("A", "B", ("a1", "b1")));
        await devices.Ann.Commit(devices.Now(), await MergeWriter.Undo(devices.Ann, Id("A")));
        (await Result()).Should().Be("A[p1 p2 type]#t(a1[d1]#ta:ea+pa) B[p3](b1[d2]:eb+pb) C() D() C>A D~a1");
    }

    [Fact]
    public async Task Undo_AfterTheOtherWordWasDeleted_KeepsALaterCaption()
    {
        await devices.Ann.Commit(devices.Now(), Merge("A", "B", ("a1", "b1")));
        await devices.Ann.Commit(devices.Now(), new UpdateSensePictureChange(Id("pa"), Id("b1"),
            new JsonPatchDocument<Picture>().Add(p => p.Caption["en"], new RichString("later", "en"))));
        await devices.Ann.Commit(devices.Now(), await MergeWriter.Delete<Entry>(devices.Ann, Id("B")));
        await devices.Ann.Commit(devices.Now(), await MergeWriter.Undo(devices.Ann, Id("A")));
        (await devices.Ann.Latest(Id("a1"))).Should().BeOfType<Sense>().Which.Pictures.Should().ContainSingle().Which.Caption["en"].GetPlainText().Should().Be("later");
    }

    /// <summary>D was a variant of a1, which became part of D's own meaning. The apps hide such a link, see TheSameWordIntoTwoOthers_AllGoesToTheFirst</summary>
    [Fact]
    public async Task AMeaningThatWasCombinedIntoOneOfItsVariant_KeepsTheLink()
    {
        await devices.Ann.Commit(devices.Now(), Sense("d1", "D"));
        _words = await devices.Ann.Words();

        await devices.Ann.Commit(devices.Now(), new MergeChange<Sense>(Id("a1"), Id("d1")));

        (await Result()).Should().Be("A#t() B(b1:eb+pb) C() D(d1#ta:ea+pa) C>A D~d1");
    }

    /// <summary>D is a variant of both a1 and a2, for different reasons. Of the two links only one is left</summary>
    [Fact]
    public async Task TwoMeaningsThatAreCombinedIntoAThirdOne_KeepTheTypesAndCommentsOfBothLinks()
    {
        var (dialectal, spelling) = (Guid.NewGuid(), Guid.NewGuid());
        await devices.Ann.Commit(devices.Now(), Sense("a2", "A"), new AddVariantChange(Id("C~a1"), Id("C"), Id("A"), Id("a1"), [new() { Id = dialectal }], comment: Comment("one")),
            new AddVariantChange(Id("C~a2"), Id("C"), Id("A"), Id("a2"), [new() { Id = spelling }], comment: Comment("two")));
        _words = await devices.Ann.Words();

        await devices.Ann.Commit(devices.Now(), Merge("A", "B", ("a1", "b1"), ("a2", "b1")));

        (await Result()).Should().EndWith(" C~b1 D~b1");
        var link = (await devices.Ann.Words()).Variants.Single(v => v.VariantEntryId == Id("C"));
        link.Types.Select(t => t.Id).Should().BeEquivalentTo([dialectal, spelling]);
        link.Comment["en"].GetPlainText().Split("; ").Should().BeEquivalentTo("one", "two");

        static RichMultiString Comment(string text) => new() { { "en", new RichString(text, "en") } };
    }

    [Fact]
    public async Task Undo_TakesALinkAlong_ThatWasAddedToAMovedMeaning()
    {
        await devices.Ann.Commit(devices.Now(), Merge("A", "B"));
        await devices.Ann.Commit(devices.Now(), new AddEntryComponentChange(Id("D>a1"), 1, Id("D"), Id("B"), Id("a1")));
        await devices.Ann.Commit(devices.Now(), await MergeWriter.Undo(devices.Ann, Id("A")));
        (await Result()).Should().Be("A#t(a1#ta:ea+pa) B(b1:eb+pb) C() D() C>A D>a1 D~a1");
    }

    /// <summary>a1 only moved with the merge. A later one combined it, and took its comment along</summary>
    [Fact]
    public async Task Undo_TakesBackTheCommentOfAMeaning_ThatWasCombinedLater()
    {
        await devices.Ann.Commit(devices.Now(), Sense("c1", "C"));
        _words = await devices.Ann.Words();
        await devices.Ann.Commit(devices.Now(), Merge("A", "B"));
        _words = await devices.Ann.Words();
        await devices.Ann.Commit(devices.Now(), Merge("B", "C", ("a1", "c1")));
        (await Result()).Should().Be("C#t(b1:eb+pb c1#ta:ea+pa) D() D~c1");

        await devices.Ann.Commit(devices.Now(), await MergeWriter.Undo(devices.Ann, Id("A")));

        (await Result()).Should().Be("A#t(a1#ta:ea+pa) C(b1:eb+pb c1) D() C>A D~a1");
    }

    /// <summary>D is a variant of A and of C. When B went into C, with A in it by then, both links said the same</summary>
    [Fact]
    public async Task Undo_BringsBackALink_ThatALaterMergeDropped()
    {
        await devices.Ann.Commit(devices.Now(), new AddVariantChange(Id("D~A"), Id("D"), Id("A")), new AddVariantChange(Id("D~C"), Id("D"), Id("C")));
        _words = await devices.Ann.Words();
        await devices.Ann.Commit(devices.Now(), Merge("A", "B"));
        _words = await devices.Ann.Words();
        await devices.Ann.Commit(devices.Now(), Merge("B", "C"));
        (await Result()).Should().Be("C#t(a1#ta:ea+pa b1:eb+pb) D() D~C D~a1");

        await devices.Ann.Commit(devices.Now(), await MergeWriter.Undo(devices.Ann, Id("A")));

        (await Result()).Should().Be("A#t(a1#ta:ea+pa) C(b1:eb+pb) D() C>A D~A D~C D~a1");
    }

    /// <summary>C was in B once and had the same publication, but that merge was undone and C deleted</summary>
    [Fact]
    public async Task Undo_TakesThePublicationAway_ThatAWordHadWhoseMergeWasUndone()
    {
        var publication = new Publication { Id = Id("publication"), Name = { { "en", "publication" } } };
        await devices.Ann.Commit(devices.Now(), new CreatePublicationChange(publication.Id, publication.Name),
            new AddPublicationChange(Id("A"), publication), new AddPublicationChange(Id("C"), publication));
        _words = await devices.Ann.Words();
        await devices.Ann.Commit(devices.Now(), Merge("C", "B"));
        await devices.Ann.Commit(devices.Now(), await MergeWriter.Undo(devices.Ann, Id("C")));
        await devices.Ann.Commit(devices.Now(), new DeleteChange<Entry>(Id("C")));
        _words = await devices.Ann.Words();
        await devices.Ann.Commit(devices.Now(), Merge("A", "B"));

        await devices.Ann.Commit(devices.Now(), await MergeWriter.Undo(devices.Ann, Id("A")));

        (await Result()).Should().Be("A[publication]#t(a1#ta:ea+pa) B(b1:eb+pb) D() D~a1");
    }

    [Fact]
    public async Task Undo_BeforeALatePictureArrives()
    {
        await devices.Ann.Commit(devices.Now(), Merge("A", "B", ("a1", "b1")));
        await devices.Ben.Commit(devices.Now(), Picture("late", "a1"));
        await devices.Ann.Commit(devices.Now(), await MergeWriter.Undo(devices.Ann, Id("A")));
        (await Result()).Should().Be("A#t(a1#ta:ea+late+pa) B(b1:eb+pb) C() D() C>A D~a1");
    }

    /// <summary>However a merged word comes back, nothing is passed on any more, also when it is deleted again</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AWordThatCameBack_IsAnOrdinaryOneAgain(bool createdAgain)
    {
        await devices.Ann.Commit(devices.Now(), Merge("A", "B"));
        await devices.Ann.Commit(devices.Now(), createdAgain
            ? Entry("A")
            : new JsonPatchChange<Entry>(Id("A"), new JsonPatchDocument<Entry>().Replace(e => e.DeletedAt, null)));
        await devices.Ann.Commit(devices.Now(), Sense("a2", "A"));
        (await Result()).Should().StartWith("A(a2) B#t(a1#ta:ea+pa b1:eb+pb)");

        await devices.Ann.Commit(devices.Now(), await MergeWriter.Delete<Entry>(devices.Ann, Id("A")));
        await devices.Ann.Commit(devices.Now(), Sense("a3", "A"));
        (await Result()).Should().StartWith("B#t(a1#ta:ea+pa b1:eb+pb) C()");
    }

    /// <summary>An undo should do that, but FieldWorks refuses a picture that is there twice, so nothing else may do harm either</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AMeaningThatIsRestoredWithoutAnUndo_HasItsPicturesAlone(bool isChain)
    {
        await devices.Ann.Commit(devices.Now(), Sense("c1", "C"));
        await devices.Ann.Commit(devices.Now(), new MergeChange<Sense>(Id("a1"), Id("b1")));
        if (isChain) await devices.Ann.Commit(devices.Now(), new MergeChange<Sense>(Id("b1"), Id("c1"), included: [Id("a1")]));
        await devices.Ann.Commit(devices.Now(), new JsonPatchChange<Sense>(Id("a1"), new JsonPatchDocument<Sense>().Replace(s => s.DeletedAt, null)));
        (await Result()).Should().Be(isChain ? "A#t(a1+pa) B() C(c1#ta:ea:eb+pb) D() C>A D~c1" : "A#t(a1+pa) B(b1#ta:ea:eb+pb) C(c1) D() C>A D~b1");
    }

    [Fact]
    public async Task AMeaningThatCameBack_IsAnOrdinaryOneAgain()
    {
        var merge = Merge("A", "B", ("a1", "b1"));
        await devices.Ann.Commit(devices.Now(), merge);
        await devices.Ann.Commit(devices.Now(), await MergeWriter.Undo(devices.Ann, Id("A")));
        await devices.Ann.Commit(devices.Now(), await MergeWriter.Delete<Sense>(devices.Ann, Id("a1")));
        await devices.Ann.Commit(devices.Now(), Example("late", "a1"));
        (await Result()).Should().Be("A#t() B(b1:eb+pb) C() D() C>A");
    }

    [Fact]
    public async Task APictureAddedLater_GoesToWhereTheOtherMeaningIsNow()
    {
        await devices.Ann.Commit(devices.Now(), Merge("A", "B", ("a1", "b1")));
        await devices.Ann.Commit(devices.Now(), new MoveSenseToEntryChange(Id("b1"), Id("C"), 1), await MergeWriter.Delete<Entry>(devices.Ann, Id("B")));
        await devices.Ben.Commit(devices.Now(), Picture("late", "a1"));
        (await Result()).Should().StartWith("C(b1#ta:ea:eb+late+pa+pb) D()");
    }

    [Fact]
    public async Task UndoOfAMeaning_WhoseWordWasMerged_PutsItIntoTheRemainingWord()
    {
        await devices.Ann.Commit(devices.Now(), [new MergeChange<Sense>(Id("a1"), Id("b1"))]);
        _words = await devices.Ann.Words();
        await devices.Ann.Commit(devices.Now(), Merge("A", "C"));
        await devices.Ann.Commit(devices.Now(), new UndoMergeChange<Sense>(Id("a1")));
        (await Result()).Should().Be("B(b1:eb+pb) C#t(a1#ta:ea+pa) D() D~a1");
    }

    /// <summary>The author of the undo couldn't know that Ben deleted A</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task UndoOfAMeaning_WhoseWordIsGone_LeavesItsContentsInTheOther(bool annSyncsFirst)
    {
        var domain = new SemanticDomain { Id = Id("domain"), Code = "1", Name = { { "en", "domain" } } };
        await devices.Ann.Commit(devices.Now(), new CreateSemanticDomainChange(domain), new AddSemanticDomainChange(domain, Id("a1")));
        await devices.Ann.Commit(devices.Now(), CombineTheMeanings());
        await devices.Ben.Commit(devices.Now(), await MergeWriter.Delete<Entry>(devices.Ben, Id("A")));
        await devices.Ann.Commit(devices.Now(), UndoOfTheMeaning());
        await devices.SyncAll(annSyncsFirst);
        (await Result()).Should().Be("B(b1[domain]#ta:ea:eb+pa+pb) C() D() D~b1");
    }

    [Fact]
    public async Task UndoOfAMeaning_LeavesWhatTheMergedOneDoesntHave()
    {
        var domain = new SemanticDomain { Id = Id("domain"), Code = "1", Name = { { "en", "domain" } } };
        await devices.Ann.Commit(devices.Now(), new CreateSemanticDomainChange(domain), new AddSemanticDomainChange(domain, Id("b1")));
        await devices.Ann.Commit(devices.Now(), CombineTheMeanings());
        await devices.Ann.Commit(devices.Now(), new UndoMergeChange<Sense>(Id("a1")));
        (await Result()).Should().Be("A#t(a1#ta:ea+pa) B(b1[domain]:eb+pb) C() D() C>A D~a1");
    }

    /// <summary>
    /// Ben gives b1 the domain that a1 has, while Ann merges the two and undoes it. She doesn't know of his change, but it counts where it comes in time
    /// </summary>
    [Theory]
    [InlineData("before the merge", false)]
    [InlineData("before the merge", true)]
    [InlineData("before the undo", false)]
    [InlineData("before the undo", true)]
    public async Task UndoOfAMeaning_LeavesTheDomainThatSomebodyGaveTheOther_AlsoWhenThatHasntArrivedYet(string time, bool replacesAnother)
    {
        var domain = new SemanticDomain { Id = Id("domain"), Code = "1", Name = { { "en", "domain" } } };
        var old = new SemanticDomain { Id = Id("old"), Code = "2", Name = { { "en", "old" } } };
        await devices.Ann.Commit(devices.Now(), new CreateSemanticDomainChange(domain), new CreateSemanticDomainChange(old),
            new AddSemanticDomainChange(domain, Id("a1")), new AddSemanticDomainChange(old, Id("b1")));
        await devices.SyncAll();
        var (first, merge, second) = (devices.Now(), devices.Now(), devices.Now());
        await devices.Ben.Commit(time == "before the merge" ? first : second, replacesAnother
            ? new ReplaceSemanticDomainChange(old.Id, domain, Id("b1"))
            : new AddSemanticDomainChange(domain, Id("b1")));
        await devices.Ann.Commit(merge, CombineTheMeanings());
        await devices.Ann.Commit(devices.Now(), UndoOfTheMeaning());
        (await Result()).Should().Be($"A#t(a1[domain]#ta:ea+pa) B(b1{(replacesAnother ? "[domain]" : "[domain old]")}:eb+pb) C() D() C>A D~a1");
    }

    /// <summary>A word lists a publication or complex form type also after that was deleted</summary>
    [Fact]
    public async Task ADeletedPublicationOrType_DoesntGoAlong()
    {
        var publication = new Publication { Id = Id("publication"), Name = { { "en", "publication" } } };
        var type = new ComplexFormType { Id = Id("type"), Name = new() { { "en", "type" } } };
        await devices.Ann.Commit(devices.Now(), new CreatePublicationChange(publication.Id, publication.Name), new CreateComplexFormType(type.Id, type.Name),
            new AddPublicationChange(Id("A"), publication), new AddComplexFormTypeChange(Id("A"), type));
        await devices.Ann.Commit(devices.Now(), new DeleteChange<Publication>(publication.Id), new DeleteChange<ComplexFormType>(type.Id));
        await devices.Ann.Commit(devices.Now(), Merge("A", "B"));
        (await Result()).Should().Be("B#t(a1#ta:ea+pa b1:eb+pb) C() D() C>B D~a1");
    }

    [Fact]
    public async Task UndoOfAMeaning_PutsALatePictureAfterItsOwn()
    {
        await devices.Ann.Commit(devices.Now(), CombineTheMeanings());
        await devices.Ben.Commit(devices.Now(), Picture("late", "a1"));
        await devices.SyncAll();
        await devices.Ann.Commit(devices.Now(), UndoOfTheMeaning());
        await devices.SyncAll();
        (await devices.Ben.Latest(Id("a1"))).Should().BeOfType<Sense>().Which.Pictures.OrderBy(p => p.Order).Select(p => _names[p.Id]).Should().Equal("pa", "late");
    }

    /// <summary>Ann deletes b1 and undoes, before she knows that Ben added a picture to a1</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task UndoOfAMeaning_AfterTheOtherWasDeleted_KeepsAllPictures(bool lateBeforeDelete)
    {
        await devices.Ann.Commit(devices.Now(), CombineTheMeanings());
        if (lateBeforeDelete) await devices.Ben.Commit(devices.Now(), Picture("late", "a1"));
        await devices.Ann.Commit(devices.Now(), await MergeWriter.Delete<Sense>(devices.Ann, Id("b1")));
        if (!lateBeforeDelete) await devices.Ben.Commit(devices.Now(), Picture("late", "a1"));
        await devices.Ann.Commit(devices.Now(), UndoOfTheMeaning());
        (await Result()).Should().Be("A#t(a1#ta:ea+late+pa) B() C() D() C>A D~a1");
    }

    private IChange[] CombineTheMeanings() => [new MergeChange<Sense>(Id("a1"), Id("b1"))];
    private IChange[] UndoOfTheMeaning() =>
        [new UndoMergeChange<Sense>(Id("a1"))];

    [Fact]
    public async Task UndoOfAMeaning_WhoseWordIsGone_DoesNothing()
    {
        await devices.Ann.Commit(devices.Now(), Merge("A", "B", ("a1", "b1")));
        await devices.Ann.Commit(devices.Now(), await MergeWriter.Delete<Entry>(devices.Ann, Id("B")));
        await devices.Ann.Commit(devices.Now(), new UndoMergeChange<Sense>(Id("a1")));
        (await Result()).Should().Be("C() D()");
    }

    [Fact]
    public async Task AWordMergedTwice_PassesThingsOnToTheLastOne()
    {
        await devices.Ann.Commit(devices.Now(), Merge("A", "B"));
        _words = await devices.Ann.Words();
        await devices.Ann.Commit(devices.Now(), Merge("B", "C"));
        await devices.Ben.Commit(devices.Now(), Sense("late", "A"));
        await devices.SyncAll();
        (await Result()).Should().Be("C#t(a1#ta:ea+pa b1:eb+pb late) D() D~a1");
    }

    /// <summary>Such a link keeps the entry it names, but the merged meaning isn't in that one</summary>
    [Fact]
    public async Task ALinkWithTheOldRules_FollowsTheMeaning()
    {
        await devices.Ann.Commit(devices.Now(), Merge("A", "B", ("a1", "b1")));
        await devices.Ann.Commit(devices.Now(), Entry("E"), new MoveSenseToEntryChange(Id("b1"), Id("E"), 1));
        var link = Utils.SyncedCommit.Create(devices.Now(), new AddEntryComponentChange(Id("old"), 1, Id("C"), Id("A"), Id("a1")));
        link.ChangeEntities.Single().AuthoredModelVersion = LcmCrdtKernel.LinksModelVersion - 1;
        await ((SIL.Harmony.ISyncable)devices.Ann.Fixture.DataModel).AddRangeFromSync([link]);
        (await Result()).Should().Be("B#t() C() D() E(b1#ta:ea:eb+pa+pb) C>B C>b1 D~b1");
    }

    /// <summary>
    /// A new kind of object that names an entry or a sense needs a rule for merges. Without one, it is left at the merged word,
    /// or keeps the word from being merged at all when the id is in <see cref="IObjectWithId.GetReferences"/>.
    /// </summary>
    [Fact]
    public void EveryKindThatNamesAnEntryOrSense_CanFollowAMerge()
    {
        var kinds = LcmCrdtKernel.AllObjectTypes().Where(type => type.GetProperties().Any(p =>
            (p.PropertyType == typeof(Guid) || p.PropertyType == typeof(Guid?) || p.PropertyType.IsAssignableTo(typeof(IEnumerable<Guid>)))
            && (p.Name.Contains("Entry") || p.Name.Contains("Sense") || p.Name == nameof(CommentThread.SubjectId)))).ToArray();

        // Only the sync writes these. FieldWorks repoints its own, and the sync takes them over: MergeCustomFieldTests.ReversalEntries_LeadToTheRemainingMeaning.
        Type[] comeFromFieldWorks = [typeof(ReversalEntry)];
        // Says that somebody checked this word, not the one it went into: that one needs another check
        Type[] stayWithTheirWord = [typeof(ReviewMark)];
        kinds.Should().BeEquivalentTo([typeof(Sense), typeof(ExampleSentence), typeof(ComplexFormComponent), typeof(Variant), typeof(CommentThread), .. comeFromFieldWorks, .. stayWithTheirWord]);
    }

    /// <summary>
    /// Fails for a new change that names another object. When that is an entry or a sense, the change needs <see cref="Merges"/>
    /// and a case above, or what someone adds with it offline is lost when that entry or sense was merged. Then add it to the first list.
    /// </summary>
    [Fact]
    public void EveryChangeThatNamesAnEntryOrSense_FollowsMerges()
    {
        string[] followsMerges =
        [
            "CreateSenseChange.EntryId", "MoveSenseToEntryChange.EntryId",
            "CreateExampleSentenceChange.SenseId", "MoveExampleSentenceToSenseChange.SenseId",
            "AddEntryComponentChange.ComplexFormEntryId", "AddEntryComponentChange.ComponentEntryId", "AddEntryComponentChange.ComponentSenseId",
            "AddVariantChange.VariantEntryId", "AddVariantChange.MainEntryId", "AddVariantChange.MainSenseId",
            "CreateCommentThreadChange.SubjectId",
        ];
        string[] partOfAMerge =
        [
            "Merge:Entry.IntoId", "Merge:Sense.IntoId", "Merge:Entry.Included", "Merge:Sense.Included", "Merge:Entry.SeenCommits", "Merge:Sense.SeenCommits", "UndoMerge:Entry.IntoId", "UndoMerge:Sense.IntoId", "UndoMerge:Entry.Included", "UndoMerge:Sense.Included", "DeleteWithMerged:Entry.Included", "DeleteWithMerged:Sense.Included",
        ];
        string[] namesSomethingElse =
        [
            "SetPartOfSpeechChange.PartOfSpeechId", "CreateSenseChange.PartOfSpeechId",
            "RemoveSemanticDomainChange.SemanticDomainId", "ReplaceSemanticDomainChange.OldSemanticDomainId",
            "RemovePublicationChange.PublicationId", "ReplacePublicationChange.OldPublicationId",
            "RemoveComplexFormTypeChange.ComplexFormTypeId", "AddVariantTypeChange.VariantTypeId", "RemoveVariantTypeChange.VariantTypeId",
            "RemoveTranslationChange.TranslationId", "UpdateTranslationChange.TranslationId", "SetFirstTranslationIdChange.TranslationId",
            "CreateSensePictureChange.PictureId", "UpdateSensePictureChange.PictureId", "ReorderSensePictureChange.PictureId",
            "RemoveSensePictureChange.PictureId",
            "CreateUserCommentChange.CommentThreadId", "CreateUserCommentChange.PreviousCommentId",
            "SetCustomFieldText:Entry.FieldId", "SetCustomFieldText:Sense.FieldId", "SetCustomFieldText:ExampleSentence.FieldId",
            "CreateReversalEntryChange.ParentId", "CreateReversalEntryChange.PartOfSpeechId", "SetParentChange:ReversalEntry.ParentId",
            "CreateCustomFieldDefinitionChange.ListId", "EditCustomFieldDefinitionChange.ListId",
        ];
        // See EveryKindThatNamesAnEntryOrSense_CanBeRepointed
        string[] comeFromFieldWorks =
        [
            "CreateReversalEntryChange.SenseIds", "AddReversalSenseChange.SenseId", "AddReversalSenseChange.AfterSenseId", "RemoveReversalSenseChange.SenseId",
            "SetParentChange:Sense.ParentId",
        ];

        string[] stayWithTheirWord = ["SetReviewMarkChange.EntryId", "SetReviewMarkChange.Seen"];

        LcmCrdtKernel.AllRegisteredChanges()
            .SelectMany(change => change.Type.GetProperties()
                .Where(p => p.Name != nameof(IChange.EntityId))
                .Where(p => p.PropertyType == typeof(Guid) || p.PropertyType == typeof(Guid?) || p.PropertyType == typeof(Optional<Guid?>) || p.PropertyType.IsAssignableTo(typeof(IEnumerable<Guid>)))
                .Select(p => $"{change.Discriminator}.{p.Name}"))
            .Should().BeEquivalentTo([.. followsMerges, .. partOfAMerge, .. namesSomethingElse, .. comeFromFieldWorks, .. stayWithTheirWord]);
    }

    private async Task OneAfterTheOther(IChange[] first, Func<IChange[]> merge)
    {
        if (first.Length > 0) await devices.Ann.Commit(devices.Now(), first);
        _words = await devices.Ann.Words();
        await devices.Ann.Commit(devices.Now(), merge());
    }

    /// <summary>Ann takes back her own merge. Ben's, which she never saw, comes first when it arrives and stays</summary>
    [Fact]
    public async Task Undo_LeavesAnEarlierMergeIntoAnotherWord_ThatArrivesLater()
    {
        var bensTime = devices.Now();
        await devices.Ann.Commit(devices.Now(), Merge("A", "B"));
        await devices.Ann.Commit(devices.Now(), await MergeWriter.Undo(devices.Ann, Id("A")));
        await devices.Ben.Commit(bensTime, Merge("A", "D"));
        (await Result()).Should().Be("B(b1:eb+pb) C() D#t(a1#ta:ea+pa) C>D D~a1");
    }

    /// <summary>The same for a meaning that Ann's merge would have combined</summary>
    [Fact]
    public async Task Undo_LeavesAnEarlierMergeOfAMeaning_ThatArrivesLater()
    {
        await devices.Server.Commit(devices.Now(), Sense("d1", "D"));
        await devices.SyncAll();
        _words = await devices.Server.Words();
        var bensTime = devices.Now();
        await devices.Ann.Commit(devices.Now(), Merge("B", "A", ("b1", "a1")));
        await devices.Ann.Commit(devices.Now(), await MergeWriter.Undo(devices.Ann, Id("B")));
        await devices.Ben.Commit(bensTime, new MergeChange<Sense>(Id("b1"), Id("d1")));
        (await Result()).Should().Be("A#t(a1#ta:ea+pa) B() C() D(d1:eb+pb) C>A D~a1");
    }

    /// <summary>Ben still saw both words. Each link he added says the same as one that is there because of the merge, until that is undone</summary>
    [Fact]
    public async Task Undo_BringsBackALinkThatRepeatedOneOfTheOtherWord()
    {
        await devices.Ann.Commit(devices.Now(), Component("D", "B"));
        await devices.Ann.Commit(devices.Now(), Merge("A", "B"));
        await devices.Ben.Commit(devices.Now(), Component("D", "A"), new AddEntryComponentChange(Id("C>B"), 2, Id("C"), Id("B")),
            Entry("E"), new AddVariantChange(Id("E~B"), Id("E"), Id("B")), new AddVariantChange(Id("E~A"), Id("E"), Id("A")));
        (await Result()).Should().Be("B#t(a1#ta:ea+pa b1:eb+pb) C() D() E() C>B D>B D~a1 E~B");

        await devices.Ann.Commit(devices.Now(), await MergeWriter.Undo(devices.Ann, Id("A")));

        (await Result()).Should().Be("A#t(a1#ta:ea+pa) B(b1:eb+pb) C() D() E() C>A C>B D>A D>B D~a1 E~A E~B");
    }

    /// <summary>Ben still sees both words. He adds a link that says the same as one of the merged word, and deletes it again. An undo doesn't bring it back</summary>
    [Fact]
    public async Task Undo_DoesntBringBackALinkThatSomebodyDeleted()
    {
        await devices.Ann.Commit(devices.Now(), Merge("A", "B"));
        await devices.Ben.Commit(devices.Now(), new AddEntryComponentChange(Id("C>B"), 2, Id("C"), Id("B")), Entry("E"), new AddVariantChange(Id("E~A"), Id("E"), Id("A")),
            new AddVariantChange(Id("E~B"), Id("E"), Id("B")));
        await devices.Ben.Commit(devices.Now(), new DeleteChange<ComplexFormComponent>(Id("C>B")), new DeleteChange<Variant>(Id("E~B")));
        (await Result()).Should().Be("B#t(a1#ta:ea+pa b1:eb+pb) C() D() E() C>B D~a1 E~B");

        await devices.Ann.Commit(devices.Now(), await MergeWriter.Undo(devices.Ann, Id("A")));

        (await Result()).Should().Be("A#t(a1#ta:ea+pa) B(b1:eb+pb) C() D() E() C>A D~a1 E~A");
    }

    [Fact]
    public async Task UndoTwice_MergeAgain_AndUndoAgain()
    {
        await devices.Ann.Commit(devices.Now(), Merge("A", "B", ("a1", "b1")));
        await devices.SyncAll();
        var (annsUndo, bensUndo) = (await MergeWriter.Undo(devices.Ann, Id("A")), await MergeWriter.Undo(devices.Ben, Id("A")));
        await devices.Ann.Commit(devices.Now(), annsUndo);
        await devices.Ben.Commit(devices.Now(), bensUndo);
        (await Result()).Should().Be(Before);

        await devices.Ben.Commit(devices.Now(), Merge("A", "B"));
        (await Result()).Should().Be("B#t(a1#ta:ea+pa b1:eb+pb) C() D() C>B D~a1");
        await devices.Ann.Commit(devices.Now(), await MergeWriter.Undo(devices.Ann, Id("A")));
        (await Result()).Should().Be(Before);

        await devices.Ann.Commit(devices.Now(), Merge("B", "A", ("b1", "a1")));
        (await Result()).Should().Be("A#t(a1#ta:ea:eb+pa+pb) C() D() C>A D~a1");
        await devices.Ben.Commit(devices.Now(), await MergeWriter.Undo(devices.Ben, Id("B")));
        (await Result()).Should().Be(Before);
    }

    /// <summary>Ben was offline between the merge and its undo, and wrote to both words as he saw them</summary>
    [Fact]
    public async Task Undo_BeforeWhatSomebodyWroteBetweenArrives()
    {
        await devices.Ann.Commit(devices.Now(), Merge("A", "B", ("a1", "b1")));
        var bensTime = devices.Now();
        await devices.Ann.Commit(devices.Now(), await MergeWriter.Undo(devices.Ann, Id("A")));
        await devices.Ben.Commit(bensTime, Sense("a2", "A"), Sense("b2", "B"), Example("ea2", "a1"), Example("eb2", "b1"), Component("D", "A"), Component("D", "B"),
            Thread("ta2", "a1", SubjectType.Sense), Thread("tb", "B", SubjectType.Entry));
        (await Result()).Should().Be("A#t(a1#ta#ta2:ea:ea2+pa a2) B#tb(b1:eb:eb2+pb b2) C() D() C>A D>A D>B D~a1");
    }

    private async Task<string> Result()
    {
        await devices.SyncAll();
        return await devices.ShouldAgree(async device => (await device.Words()).Show(_names));
    }
}
