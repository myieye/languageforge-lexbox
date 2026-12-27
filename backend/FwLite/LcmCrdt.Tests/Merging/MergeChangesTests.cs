using LcmCrdt.Changes;
using LcmCrdt.Changes.Comments;
using LcmCrdt.Changes.Entries;
using MiniLcm.Media;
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
        MergeWriter.Merge(_words, Id(source), Id(target), combine.ToDictionary(c => Id(c.From), c => Id(c.Into)));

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

    /// <summary>B can't go when it got something that Ben didn't know about, and A can't when what Ann chose for B is lost with B. Both can be merged again</summary>
    [Fact]
    public Task AChain() => Both(() => Merge("A", "B"), () => Merge("B", "C"),
        "B#t(a1#ta:ea+pa) C(b1:eb+pb) D() C>B D~a1",
        "A() C#t(a1#ta:ea+pa b1:eb+pb) D() D~a1");

    /// <summary>What Ann chose for b1 can't follow b1 to where Ben merged it, so a1 stays, to be merged again</summary>
    [Theory]
    [InlineData(true, "B#t() C(b1#ta:ea+pa+pb c1:eb) D() C>B D~b1")]
    [InlineData(false, "A() C#t(a1+pa c1#ta:ea:eb+pb) D() D~c1")]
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

    /// <summary>Two people combine a1 with different meanings. Its pictures go with it, not also to the second one.</summary>
    [Fact]
    public async Task PicturesGoOnlyWhereTheMeaningWent()
    {
        await devices.Ann.Commit(devices.Now(), Merge("A", "B", ("a1", "b1")));
        await devices.Ben.Commit(devices.Now(), Sense("d1", "D"), new MergeChange<Sense>(Id("a1"), Id("d1")), new TakeMergedChange<Sense>(Id("d1"), Id("a1")));
        (await Result()).Should().Be("B#t(b1#ta:ea:eb+pa+pb) C() D(d1) C>B D~b1");
    }

    /// <summary>The apps hide a variant of a meaning that is in the variant itself, as FieldWorks does</summary>
    [Fact]
    public Task TheSameWordIntoTwoOthers_AllGoesToTheFirst() => Both(() => Merge("A", "B"), () => Merge("A", "D"),
        "B#t(a1#ta:ea+pa b1:eb+pb) C() D() C>B D~a1",
        "B(b1:eb+pb) C() D#t(a1#ta:ea+pa) C>D D~a1");

    [Fact]
    public Task AMeaningAdded_GoesAlongOrKeepsTheWord() => Both(() => Merge("A", "B"), () => [Sense("late", "A")],
        "B#t(a1#ta:ea+pa b1:eb+pb late) C() D() C>B D~a1",
        "A(late) B#t(a1#ta:ea+pa b1:eb+pb) C() D() C>B D~a1");

    [Fact]
    public Task AnExampleAddedToACombinedMeaning() => Both(() => Merge("A", "B", ("a1", "b1")), () => [Example("late", "a1")],
        "B#t(b1#ta:ea:eb:late+pa+pb) C() D() C>B D~b1",
        "B#t(a1:late+pa b1#ta:ea:eb+pb) C() D() C>B D~b1");

    [Fact]
    public Task AMeaningAndAnExampleMovedToWhatWasMerged() => Both(
        () => Merge("A", "B", ("a1", "b1")),
        () => [new MoveSenseToEntryChange(Id("b1"), Id("A"), 2), new MoveExampleSentenceToSenseChange(Id("eb"), Id("a1"), 2)],
        "B#t(b1#ta:ea:eb+pa+pb) C() D() C>B D~b1",
        "A(b1#ta:ea+pb) B#t(a1:eb+pa) C() D() C>B D~b1");

    /// <summary>A picture is part of its meaning, so the meaning comes back for one that was added later. One from before goes along.</summary>
    [Fact]
    public Task APictureAddedToACombinedMeaning() => Both(() => Merge("A", "B", ("a1", "b1")), () => [Picture("late", "a1")],
        "B#t(a1+late b1#ta:ea:eb+pa+pb) C() D() C>B D~b1",
        "B#t(b1#ta:ea:eb+late+pa+pb) C() D() C>B D~b1");

    [Fact]
    public async Task OnlyTheMeaningItWasMergedInto_GetsThePictures()
    {
        await devices.Ann.Commit(devices.Now(), [Sense("d1", "D"), .. Merge("A", "B", ("a1", "b1")), new TakeMergedChange<Sense>(Id("d1"), Id("a1"))]);
        (await Result()).Should().Be("B#t(b1#ta:ea:eb+pa+pb) C() D(d1) C>B D~b1");
    }

    /// <summary>
    /// Known limit: what comes after the merge stays with the deleted ones, as an edit of a field does. It is there again after an undo.
    /// </summary>
    [Fact]
    public async Task ADomainAPublicationAndATypeAdded_GoAlongWhenTheyWereAddedBefore()
    {
        var domain = new SemanticDomain { Id = Id("domain"), Code = "1", Name = { { "en", "domain" } } };
        var publication = new Publication { Id = Id("publication"), Name = { { "en", "publication" } } };
        var type = new ComplexFormType { Id = Id("type"), Name = new() { { "en", "type" } } };
        await devices.Ann.Commit(devices.Now(), new CreateSemanticDomainChange(domain), new CreatePublicationChange(publication.Id, publication.Name),
            new CreateComplexFormType(type.Id, type.Name));
        await devices.SyncAll();
        var (first, second, third) = (devices.Now(), devices.Now(), devices.Now());
        IChange[] added = [new AddSemanticDomainChange(domain, Id("a1")), new AddPublicationChange(Id("A"), publication), new AddComplexFormTypeChange(Id("A"), type)];
        await devices.Ben.Commit(first, added);
        await devices.Ann.Commit(second, Merge("A", "B", ("a1", "b1")));
        (await Result()).Should().Be("B[publication type]#t(b1[domain]#ta:ea:eb+pa+pb) C() D() C>B D~b1");

        await devices.Ann.Commit(third, await MergeWriter.Undo(devices.Ann, _words, Merge("A", "B")));
        (await Result()).Should().StartWith("A[publication type]#t(a1[domain]#ta:ea+pa) B(b1:eb+pb)");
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
    public async Task UndoWithoutKnowingAllPictures_LeavesTheOthersWhereTheyAre()
    {
        var (first, second, third) = (devices.Now(), devices.Now(), devices.Now());
        var merge = Merge("A", "B", ("a1", "b1"));
        await devices.Ben.Commit(first, Picture("late", "a1"));
        await devices.Ann.Commit(second, merge);
        await devices.Ann.Commit(third, await MergeWriter.Undo(devices.Ann, _words, merge));
        (await Result()).Should().Be("A#t(a1#ta:ea+pa) B(b1:eb+late+pb) C() D() C>A D~a1");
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
        var before = _words;
        _words = await devices.Ben.Words();
        await devices.Ben.Commit(devices.Now(), Merge("B", "C", ("b1", "c1")));
        if (known) await devices.SyncAll();
        await devices.Ann.Commit(devices.Now(), await MergeWriter.Undo(devices.Ann, before, merge));
        (await Result()).Should().Be(known
            ? "A#t(a1#ta:ea+pa) C(c1:eb+pb) D() C>A D~a1"
            : "A(a1) C#t(c1#ta:ea:eb+pa+pb) D() D~c1");
    }

    [Fact]
    public Task ACommentAdded() => Both(() => Merge("A", "B", ("a1", "b1")), () => [Thread("late", "A", SubjectType.Entry), Thread("late2", "a1", SubjectType.Sense)],
        "B#late#t(b1#late2#ta:ea:eb+pa+pb) C() D() C>B D~b1",
        "A#late() B#t(a1#late2+pa b1#ta:ea:eb+pb) C() D() C>B D~b1");

    [Fact]
    public Task LinksAdded() => Both(
        () => Merge("A", "B", ("a1", "b1")),
        () => [Component("D", "A"), new AddVariantChange(Id("C~a1"), Id("C"), Id("A"), Id("a1"))],
        "B#t(b1#ta:ea:eb+pa+pb) C() D() C>B D>B C~b1 D~b1",
        "A() B#t(a1+pa b1#ta:ea:eb+pb) C() D() C>B D>A C~a1 D~b1");

    /// <summary>Whoever links them saw two different words. A link that comes later has nothing left to link.</summary>
    [Fact]
    public Task TheTwoAreLinked() => Both(() => Merge("A", "B"), () => [Component("A", "B")],
        "B#t(a1#ta:ea+pa b1:eb+pb) C() D() C>B D~a1",
        "A() B#t(a1#ta:ea+pa b1:eb+pb) C() D() A>B C>B D~a1");

    /// <summary>
    /// B~A never was there, because it closed a loop with A>B. The merge takes A>B away, as a link between the two, but a word that Ben added a meaning to stays.
    /// So at the end nothing links the two, and no link was lost that anybody saw.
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
        (await Result()).Should().Be("A(late) B#t(a1#ta:ea+pa b1:eb+pb) C() D() C>B D~a1");
    }

    /// <summary>Known limit: whoever deletes the remaining word later doesn't know what it has by then</summary>
    [Fact]
    public Task TheRemainingWordIsDeleted() => Both(() => Merge("A", "B", ("a1", "b1")), () => [new DeleteChange<Entry>(Id("B"))],
        "C() D()",
        Before.Replace(" B(b1:eb+pb)", ""));

    [Fact]
    public Task TheMergedWordIsDeleted() => Both(() => Merge("A", "B"), () => [new DeleteChange<Entry>(Id("A"))],
        "B#t(a1#ta:ea+pa b1:eb+pb) C() D() C>B D~a1",
        "B(b1:eb+pb) C() D()");

    [Fact]
    public Task TheRemainingMeaningIsDeleted() => Both(() => Merge("A", "B", ("a1", "b1")), () => [new DeleteChange<Sense>(Id("b1"))],
        "B#t() C() D() C>B",
        "B#t(a1#ta:ea+pa) C() D() C>B D~a1");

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

    /// <summary>The screen refuses such a pair, but two people can still bring it about</summary>
    [Fact]
    public async Task ALinkThatWouldCloseALoop_StaysWithTheWord()
    {
        await OneAfterTheOther([Component("B", "C")], () => Merge("A", "B"));
        (await Result()).Should().Be("A() B#t(a1#ta:ea+pa b1:eb+pb) C() D() B>C C>A D~a1");
    }

    [Fact]
    public async Task AVariantLinkThatWouldCloseALoop_StaysWithTheWord()
    {
        await OneAfterTheOther([new AddVariantChange(Id("D~A"), Id("D"), Id("A")), new AddVariantChange(Id("B~D"), Id("B"), Id("D"))], () => Merge("A", "B"));
        (await Result()).Should().Be("A() B#t(a1#ta:ea+pa b1:eb+pb) C() D() C>B B~D D~A D~a1");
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
    public async Task AMergeOfWhatIsMissingOrOfAnotherKind_DoesNothing()
    {
        await devices.Ann.Commit(devices.Now(),
            new RepointChange<Sense>(Id("a1"), Id("A"), Guid.NewGuid()),
            new RepointChange<Sense>(Id("a1"), Id("A"), Id("b1")),
            new RepointChange<Sense>(Id("a1"), Guid.NewGuid(), Id("B")),
            new RepointChange<Variant>(Id("D~a1"), Id("a1"), Id("B")),
            // the pictures stay with a meaning that wasn't merged
            new TakeMergedChange<Sense>(Id("b1"), Id("a1")),
            new TakeMergedChange<Sense>(Id("b1"), Id("A")),
            new UndoSenseMergeChange(Id("a1"), Id("A"), Id("B"), [Id("pb")]),
            new MergeChange<Entry>(Id("C"), Guid.NewGuid()),
            new MergeChange<Entry>(Id("C"), Id("b1")),
            new MergeChange<Entry>(Id("C"), Id("C")),
            new MergeChange<Entry>(Id("A"), Id("B")));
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
        var undo = await MergeWriter.Undo(devices.Ben, _words, merge);
        await devices.Ben.Commit(devices.Now(), undo);
        // Ann undoes it too, before she sees that Ben did
        await devices.Ann.Commit(devices.Now(), await MergeWriter.Undo(devices.Ann, _words, merge));
        await devices.SyncAll();

        (await Result()).Should().Be(combined
            ? "A#t(a1#ta:ea+pa) B(b1:eb:late+pb b2) C() D() C>A D~a1"
            : "A#t(a1#ta:ea:late+pa) B(b1:eb+pb b2) C() D() C>A D~a1");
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

        await devices.Ann.Commit(devices.Now(), new DeleteChange<Entry>(Id("A")));
        await devices.Ann.Commit(devices.Now(), Sense("a3", "A"));
        (await Result()).Should().StartWith("B#t(a1#ta:ea+pa b1:eb+pb) C()");
    }

    [Fact]
    public async Task AMeaningThatCameBack_IsAnOrdinaryOneAgain()
    {
        var merge = Merge("A", "B", ("a1", "b1"));
        await devices.Ann.Commit(devices.Now(), merge);
        await devices.Ann.Commit(devices.Now(), await MergeWriter.Undo(devices.Ann, _words, merge));
        await devices.Ann.Commit(devices.Now(), new DeleteChange<Sense>(Id("a1")));
        await devices.Ann.Commit(devices.Now(), Example("late", "a1"));
        (await Result()).Should().Be("A#t() B(b1:eb+pb) C() D() C>A");
    }

    /// <summary>b1 isn't in the word any more where a1 was merged into it, and that word is gone</summary>
    [Fact]
    public async Task APictureAddedLater_ComesWithItsMeaningToWhereTheOtherOneIsNow()
    {
        await devices.Ann.Commit(devices.Now(), Merge("A", "B", ("a1", "b1")));
        await devices.Ann.Commit(devices.Now(), new MoveSenseToEntryChange(Id("b1"), Id("C"), 1), new DeleteChange<Entry>(Id("B")));
        await devices.Ben.Commit(devices.Now(), Picture("late", "a1"));
        (await Result()).Should().StartWith("C(a1+late b1#ta:ea:eb+pa+pb) D()");
    }

    [Fact]
    public async Task UndoOfAMeaning_WhoseWordWasMerged_PutsItIntoTheRemainingWord()
    {
        await devices.Ann.Commit(devices.Now(), MergeWriter.Combine(_words, Id("a1"), Id("b1")));
        _words = await devices.Ann.Words();
        await devices.Ann.Commit(devices.Now(), Merge("A", "C"));
        await devices.Ann.Commit(devices.Now(), new UndoSenseMergeChange(Id("a1"), Id("A"), Id("b1"), [Id("pa")]), new RemoveSensePictureChange(Id("pa"), Id("b1")));
        (await Result()).Should().Be("B(b1#ta:ea:eb+pb) C#t(a1+pa) D() D~b1");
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
        await devices.Ben.Commit(devices.Now(), new DeleteChange<Entry>(Id("A")));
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
        await devices.Ann.Commit(devices.Now(), new UndoSenseMergeChange(Id("a1"), Id("A"), Id("b1"), [Id("pa")]),
            new GiveBackMergedChange(Id("b1"), Id("a1"), [Id("pa"), Id("pb")], [Id("domain")]));
        (await Result()).Should().Be("A#t(a1+pa) B(b1[domain]#ta:ea:eb+pb) C() D() C>A D~b1");
    }

    /// <summary>
    /// A known limit: Ben gives b1 the domain that a1 has, while Ann merges the two and undoes it. She doesn't know of his change, and nothing tells
    /// the two apart, so b1 loses it. a1 has it, and it can be given again
    /// </summary>
    [Theory]
    [InlineData("before the merge", false)]
    [InlineData("before the merge", true)]
    [InlineData("before the undo", false)]
    [InlineData("before the undo", true)]
    public async Task UndoOfAMeaning_TakesTheDomainThatSomebodyGaveTheOther_WhenThatHasntArrivedYet(string time, bool replacesAnother)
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
        (await Result()).Should().Be($"A#t(a1[domain]+pa) B(b1{(replacesAnother ? "" : "[old]")}#ta:ea:eb+pb) C() D() C>A D~b1");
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

    /// <summary>A picture that came to a1 late has brought it back, so the undo adds the others to it</summary>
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
        await devices.Ann.Commit(devices.Now(), new DeleteChange<Sense>(Id("b1")));
        if (!lateBeforeDelete) await devices.Ben.Commit(devices.Now(), Picture("late", "a1"));
        await devices.Ann.Commit(devices.Now(), UndoOfTheMeaning());
        (await Result()).Should().Be($"A#t({(lateBeforeDelete ? "" : "a1+late+pa")}) B({(lateBeforeDelete ? "a1+late+pa" : "")}) C() D() C>A");
    }

    private IChange[] CombineTheMeanings() => MergeWriter.Combine(_words, Id("a1"), Id("b1"));
    private IChange[] UndoOfTheMeaning() =>
        [new UndoSenseMergeChange(Id("a1"), Id("A"), Id("b1"), [Id("pa")]), new GiveBackMergedChange(Id("b1"), Id("a1"), [Id("pa")], [Id("domain")])];

    [Fact]
    public async Task UndoOfAMeaning_WhoseWordIsGone_DoesNothing()
    {
        await devices.Ann.Commit(devices.Now(), Merge("A", "B", ("a1", "b1")));
        await devices.Ann.Commit(devices.Now(), new DeleteChange<Entry>(Id("B")));
        await devices.Ann.Commit(devices.Now(), new UndoSenseMergeChange(Id("a1"), Id("A"), Id("b1"), [Id("pa")]));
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
        link.ChangeEntities.Single().AuthoredModelVersion = LcmCrdtKernel.ComponentLinksModelVersion - 1;
        await ((SIL.Harmony.ISyncable)devices.Ann.Fixture.DataModel).AddRangeFromSync([link]);
        (await Result()).Should().Be("B#t() C() D() E(b1#ta:ea:eb+pa+pb) C>B C>b1 D~b1");
    }

    /// <summary>
    /// A new kind of object that names an entry or a sense needs a rule for merges. Without one, it is left at the merged word,
    /// or keeps the word from being merged at all when the id is in <see cref="IObjectWithId.GetReferences"/>.
    /// </summary>
    [Fact]
    public void EveryKindThatNamesAnEntryOrSense_CanBeRepointed()
    {
        var kinds = LcmCrdtKernel.AllObjectTypes().Where(type => type.GetProperties().Any(p =>
            (p.PropertyType == typeof(Guid) || p.PropertyType == typeof(Guid?) || p.PropertyType.IsAssignableTo(typeof(IEnumerable<Guid>)))
            && (p.Name.Contains("Entry") || p.Name.Contains("Sense") || p.Name == nameof(CommentThread.SubjectId)))).ToArray();

        kinds.Should().BeEquivalentTo([typeof(Sense), typeof(ExampleSentence), typeof(ComplexFormComponent), typeof(Variant), typeof(CommentThread)]);
        kinds.Should().OnlyContain(kind => kind.IsAssignableTo(typeof(IRepointable)));
    }

    /// <summary>
    /// Fails for a new change that names another object. When that is an entry or a sense, the change needs <see cref="Merges.FollowMerges"/>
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
            "Merge:Entry.IntoId", "Merge:Sense.IntoId", "TakeMerged:Entry.FromId", "TakeMerged:Sense.FromId",
            .. from kind in new[] { "Sense", "ExampleSentence", "CommentThread", "ComplexFormComponent", "Variant" }
               from end in new[] { "FromId", "IntoId" }
               select $"Repoint:{kind}.{end}",
            "UndoSenseMergeChange.EntryId", "UndoSenseMergeChange.FromId", "GiveBackMergedChange.ToId",
        ];
        string[] namesSomethingElse =
        [
            "SetPartOfSpeechChange.PartOfSpeechId", "CreateSenseChange.PartOfSpeechId",
            "RemoveSemanticDomainChange.SemanticDomainId", "ReplaceSemanticDomainChange.OldSemanticDomainId",
            "RemovePublicationChange.PublicationId", "ReplacePublicationChange.OldPublicationId",
            "RemoveComplexFormTypeChange.ComplexFormTypeId", "AddVariantTypeChange.VariantTypeId", "RemoveVariantTypeChange.VariantTypeId",
            "RemoveTranslationChange.TranslationId", "UpdateTranslationChange.TranslationId", "SetFirstTranslationIdChange.TranslationId",
            "CreateSensePictureChange.PictureId", "UpdateSensePictureChange.PictureId", "ReorderSensePictureChange.PictureId",
            "RemoveSensePictureChange.PictureId", "UndoSenseMergeChange.PictureIds", "GiveBackMergedChange.PictureIds", "GiveBackMergedChange.SemanticDomainIds",
            "CreateUserCommentChange.CommentThreadId", "CreateUserCommentChange.PreviousCommentId",
        ];

        LcmCrdtKernel.AllRegisteredChanges()
            .SelectMany(change => change.Type.GetProperties()
                .Where(p => p.Name != nameof(IChange.EntityId))
                .Where(p => p.PropertyType == typeof(Guid) || p.PropertyType == typeof(Guid?) || p.PropertyType.IsAssignableTo(typeof(IEnumerable<Guid>)))
                .Select(p => $"{change.Discriminator}.{p.Name}"))
            .Should().BeEquivalentTo([.. followsMerges, .. partOfAMerge, .. namesSomethingElse]);
    }

    private async Task OneAfterTheOther(IChange[] first, Func<IChange[]> merge)
    {
        if (first.Length > 0) await devices.Ann.Commit(devices.Now(), first);
        _words = await devices.Ann.Words();
        await devices.Ann.Commit(devices.Now(), merge());
    }

    private async Task<string> Result()
    {
        await devices.SyncAll();
        return await devices.ShouldAgree(async device => (await device.Words()).Show(_names));
    }
}
