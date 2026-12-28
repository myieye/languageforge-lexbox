using LcmCrdt.Changes;
using LcmCrdt.Changes.Comments;
using LcmCrdt.Changes.CustomJsonPatches;
using LcmCrdt.Changes.Entries;
using LcmCrdt.Merging;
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

        await devices.Ann.Commit(third, await MergeWriter.Undo(devices.Ann, Id("A")));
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
        await devices.Ann.Commit(third, await MergeWriter.Undo(devices.Ann, Id("A")));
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
        _words = await devices.Ben.Words();
        await devices.Ben.Commit(devices.Now(), Merge("B", "C", ("b1", "c1")));
        if (known) await devices.SyncAll();
        await devices.Ann.Commit(devices.Now(), await MergeWriter.Undo(devices.Ann, Id("A")));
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

    [Fact]
    public Task LinksAddedFromAndToTheMergedWord() => Both(
        () => Merge("A", "B"),
        () => [Entry("E"), Component("A", "E"), new AddVariantChange(Id("A~E"), Id("A"), Id("E")), Entry("F"), new AddVariantChange(Id("F~A"), Id("F"), Id("A"))],
        "B#t(a1#ta:ea+pa b1:eb+pb) C() D() E() F() B>E C>B B~E D~a1 F~B",
        "A() B#t(a1#ta:ea+pa b1:eb+pb) C() D() E() F() A>E C>B A~E D~a1 F~A");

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
        var undo = await MergeWriter.Undo(devices.Ben, Id("A"));
        await devices.Ben.Commit(devices.Now(), undo);
        // Ann undoes it too, before she sees that Ben did
        await devices.Ann.Commit(devices.Now(), await MergeWriter.Undo(devices.Ann, Id("A")));
        await devices.SyncAll();

        (await Result()).Should().Be(combined
            ? "A#t(a1#ta:ea+pa) B(b1:eb:late+pb b2) C() D() C>A D~a1"
            : "A#t(a1#ta:ea:late+pa) B(b1:eb+pb b2) C() D() C>A D~a1");
    }

    /// <summary>A picture that Ben added to a1 offline has brought it back, next to b1, which has everything else of a1</summary>
    [Theory]
    [InlineData("nothing", "A#t(a1[domain]#ta:ea+late+pa) B(b1:eb+pb) C() D(d1) C>A D~a1")]
    [InlineData("add to a1", "A#t(a1[domain]#ta#tc:ea:ec+late+pa) B(b1:eb+pb) C() D(d1) C>A D>a1 D~a1")]
    [InlineData("add to b1", "A#t(a1[domain]#ta:ea+late+pa) B(b1#tc:eb:ec+pb+pc) C() D(d1) C>A D~a1")]
    [InlineData("remove and move", "A#t(a1[domain]#ta+late) B(b1:eb+pb) C(c1:ea) D(d1) C>A D~a1")]
    [InlineData("move a1", "A#t() B(b1:eb+pb) C(a1[domain]#ta:ea+late+pa) D(d1) C>A D~a1")]
    [InlineData("move b1", "A#t(a1[domain]#ta:ea+late+pa) B() C(b1:eb+pb) D(d1) C>A D~a1")]
    [InlineData("delete a1", "A#t(a1[domain]#ta:ea+late+pa) B(b1:eb+pb) C() D(d1) C>A D~a1")]
    [InlineData("combine b1 into a1", "A#t(a1[domain]#ta:ea:eb+late+pa+pb) B() C() D(d1) C>A D~a1")]
    [InlineData("combine a1 again", "A#t(a1[domain]#ta:ea+late+pa) B(b1:eb+pb) C() D(d1) C>A D~a1")]
    [InlineData("merge B into C", "A#t(a1[domain]#ta:ea+late+pa) C(b1:eb+pb) D(d1) C>A D~a1")]
    [InlineData("merge B into D", "A#t(a1[domain]#ta:ea+late+pa) C() D(d1[domain]:eb+pb) C>A D~a1")]
    public async Task Undo_WhenAPictureBroughtAMeaningBack(string since, string expected)
    {
        await MergeAndBringBack();
        IChange[] changes = since switch
        {
            "add to a1" => [Example("ec", "a1"), Thread("tc", "a1", SubjectType.Sense), new AddEntryComponentChange(Id("D>a1"), 1, Id("D"), Id("A"), Id("a1"))],
            "add to b1" => [Example("ec", "b1"), Thread("tc", "b1", SubjectType.Sense), Picture("pc", "b1")],
            "remove and move" => [new RemoveSensePictureChange(Id("pa"), Id("b1")), Sense("c1", "C"), new MoveExampleSentenceToSenseChange(Id("ea"), Id("c1"), 1)],
            "move a1" => [new MoveSenseToEntryChange(Id("a1"), Id("C"), 1)],
            "move b1" => [new MoveSenseToEntryChange(Id("b1"), Id("C"), 1)],
            "delete a1" => [new DeleteChange<Sense>(Id("a1"))],
            "combine b1 into a1" => EntryMerge.CombineSenses(_words, Id("b1"), Id("a1")),
            "combine a1 again" => EntryMerge.CombineSenses(_words, Id("a1"), Id("b1")),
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

    private async Task MergeAndBringBack()
    {
        var domain = new SemanticDomain { Id = Id("domain"), Code = "1", Name = { { "en", "domain" } } };
        await devices.Ann.Commit(devices.Now(), new CreateSemanticDomainChange(domain), new AddSemanticDomainChange(domain, Id("a1")), Sense("d1", "D"));
        await devices.SyncAll();
        _words = await devices.Ann.Words();
        await devices.Ann.Commit(devices.Now(), Merge("A", "B", ("a1", "b1")));
        await devices.Ben.Commit(devices.Now(), Picture("late", "a1"));
        (await Result()).Should().Be("B#t(a1[domain]+late b1[domain]#ta:ea:eb+pa+pb) C() D(d1) C>B D~b1");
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
        await devices.Ann.Commit(devices.Now(), new DeleteChange<Entry>(Id("B")));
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
        await devices.Ann.Commit(times[3], new DeleteChange<Entry>(Id("B")));
        if (annKnows) await devices.SyncAll();
        await devices.Ann.Commit(times[5], await MergeWriter.Undo(devices.Ann, Id("A")));
        (await Result()).Should().Be("A(a1:ea+late+pa) C() D() C>A D~a1");
    }

    /// <summary>
    /// The merge also combined b2 with b1. Ann undoes it before she knows that Ben deleted B, so b2 can't come back.
    /// Then its picture and domain stay in b1, which somebody moved elsewhere before, or restores with B.
    /// Known limit: the undo doesn't reach what else was deleted with B, such as a1, because Ann didn't know that it was.
    /// </summary>
    [Theory]
    [InlineData(true, "A() C(b1[domain]:eb+pb+pb2) D()")]
    [InlineData(false, "A() B#t(b1[domain]+pb+pb2) C() D()")]
    public async Task Undo_BeforeItIsKnownThatAMeaningCantComeBack_LeavesItsContentsInTheOther(bool isMoved, string expected)
    {
        var domain = new SemanticDomain { Id = Id("domain"), Code = "1", Name = { { "en", "domain" } } };
        await devices.Ann.Commit(devices.Now(), Sense("b2", "B"), Picture("pb2", "b2"), new CreateSemanticDomainChange(domain), new AddSemanticDomainChange(domain, Id("b2")));
        _words = await devices.Ann.Words();
        await devices.Ann.Commit(devices.Now(), Merge("A", "B", ("b2", "b1")));
        if (isMoved) await devices.Ann.Commit(devices.Now(), new MoveSenseToEntryChange(Id("b1"), Id("C"), 1));
        await devices.SyncAll();

        await devices.Ben.Commit(devices.Now(), new DeleteChange<Entry>(Id("B")));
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

    /// <summary>
    /// What was deleted together with B comes back with A, but not what somebody deleted on its own.
    /// Known limit: comments stay with the deleted word or meaning, because <see cref="RepointChange{T}"/> moves nothing away from those.
    /// </summary>
    [Theory]
    [InlineData(false, "nothing", "A(a1#ta:ea+pa) C() D() C>A D~a1")]
    [InlineData(true, "nothing", "A(a1:ea+pa) C() D() C>A D~a1")]
    [InlineData(false, "the example", "A(a1#ta+pa) C() D() C>A D~a1")]
    [InlineData(true, "the links", "A(a1:ea+pa) C() D()")]
    [InlineData(false, "the meaning", "A() C() D() C>A")]
    [InlineData(false, "nothing, but they were moved", "A() D()")]
    [InlineData(true, "nothing, and B was edited later", "A(a1:ea+pa) C() D() C>A D~a1")]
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
        await devices.Ann.Commit(devices.Now(), new DeleteChange<Entry>(Id("B")));
        if (deletedBefore == "nothing, but they were moved") await devices.Ann.Commit(devices.Now(), new DeleteChange<Entry>(Id("C")));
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
        await devices.Ann.Commit(devices.Now(), new DeleteChange<Entry>(Id("B")));
        await devices.Ann.Commit(devices.Now(), await MergeWriter.Undo(devices.Ann, Id("A")));
        (await Result()).Should().Be("A(a1#ta:ea:eb:late+pa) C() D() C>A D>a1 D~a1");
        (await devices.Ann.Latest(Id("D~a1"))).Should().Match<Variant>(v => v.HideMinorEntry && v.Comment["en"].GetPlainText() == "later");
    }

    /// <summary>The same for variant links</summary>
    [Fact]
    public async Task Undo_AfterTheOtherWordWasDeleted_KeepsTheVariantLinksAndTypesAddedMeanwhile()
    {
        var typeId = Guid.NewGuid();
        await devices.Ann.Commit(devices.Now(), Merge("A", "B"));
        await devices.Ann.Commit(devices.Now(), new CreateVariantTypeChange(typeId, new() { { "en", "later" } }),
            new AddVariantTypeChange(Id("D~a1"), typeId), new AddVariantChange(Id("C~a1"), Id("C"), null, Id("a1")));
        await devices.Ann.Commit(devices.Now(), new DeleteChange<Entry>(Id("B")));

        await devices.Ann.Commit(devices.Now(), await MergeWriter.Undo(devices.Ann, Id("A")));

        (await Result()).Should().Be("A(a1#ta:ea+pa) C() D() C>A C~a1 D~a1");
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
        await devices.Ann.Commit(devices.Now(), new DeleteChange<Entry>(Id("B")));
        await devices.Ann.Commit(devices.Now(), await MergeWriter.Undo(devices.Ann, Id("A")));
        (await Result()).Should().Be("A(a1#ta+pa) C() D() C>A D~a1");
    }

    /// <summary>The merge also combined a2 with a1, so what a2 had was in a1 when B was deleted</summary>
    [Fact]
    public async Task Undo_AfterTheOtherWordWasDeleted_GivesACombinedMeaningItsOwnBack()
    {
        await devices.Ann.Commit(devices.Now(), Sense("a2", "A"), Example("e2", "a2"), new AddEntryComponentChange(Id("D>a2"), 1, Id("D"), Id("A"), Id("a2")));
        _words = await devices.Ann.Words();
        await devices.Ann.Commit(devices.Now(), Merge("A", "B", ("a2", "a1")));
        await devices.Ann.Commit(devices.Now(), new DeleteChange<Entry>(Id("B")));
        await devices.Ann.Commit(devices.Now(), await MergeWriter.Undo(devices.Ann, Id("A")));
        (await Result()).Should().Be("A(a1#ta:ea+pa a2:e2) C() D() C>A D>a2 D~a1");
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
        await devices.Ann.Commit(devices.Now(), new DeleteChange<Entry>(Id("B")));
        await devices.Ann.Commit(devices.Now(), await MergeWriter.Undo(devices.Ann, Id(undoneFirst)));
        await devices.Ann.Commit(devices.Now(), await MergeWriter.Undo(devices.Ann, Id(undoneLast)));
        (await Result()).Should().Be("A(a1#ta:ea+pa) C(c1:ec) D() D>c1 D~a1");
    }

    [Fact]
    public async Task Undo_AfterTheOtherWordWasDeleted_RevertsWhatWasChosenForAMeaning()
    {
        await devices.Ann.Commit(devices.Now(), [.. Merge("A", "B"),
            new JsonPatchChange<Sense>(Id("a1"), new JsonPatchDocument<Sense>().Replace(s => s.Gloss["en"], "chosen"))]);
        await devices.Ann.Commit(devices.Now(), new DeleteChange<Entry>(Id("B")));
        await devices.Ann.Commit(devices.Now(), await MergeWriter.Undo(devices.Ann, Id("A")));
        (await Result()).Should().Be("A(a1#ta:ea+pa) C() D() C>A D~a1");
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
        await devices.Ann.Commit(devices.Now(), [.. Merge("A", "B", ("b2", "b1")),
            new JsonPatchChange<Sense>(Id("b1"), chosen is null
                ? new JsonPatchDocument<Sense>().Remove(s => s.Gloss["en"])
                : new JsonPatchDocument<Sense>().Replace(s => s.Gloss["en"], chosen))]);
        await devices.Ann.Commit(devices.Now(), new MoveSenseToEntryChange(Id("b1"), Id("C"), 1));
        await devices.Ann.Commit(devices.Now(), new DeleteChange<Entry>(Id("B")));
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
        await devices.Ann.Commit(devices.Now(), new DeleteChange<Entry>(Id("B")));
        await devices.Ann.Commit(devices.Now(), await MergeWriter.Undo(devices.Ann, Id("A")));
        (await devices.Ann.Latest(Id("a1"))).Should().BeOfType<Sense>().Which.Pictures.Should().ContainSingle().Which.Caption["en"].GetPlainText().Should().Be("later");
    }

    /// <summary>D was a variant of a1, which became part of D's own meaning</summary>
    [Fact]
    public async Task AMeaningThatWasCombinedIntoOneOfItsVariant_LosesTheLink()
    {
        await devices.Ann.Commit(devices.Now(), Sense("d1", "D"));
        _words = await devices.Ann.Words();

        await devices.Ann.Commit(devices.Now(), EntryMerge.CombineSenses(_words, Id("a1"), Id("d1")));

        (await Result()).Should().Be("A#t() B(b1:eb+pb) C() D(d1#ta:ea+pa) C>A");
        (await devices.Ann.Latest(Id("D~a1")))!.DeletedAt.Should().NotBeNull();
    }

    /// <summary>D is a variant of both a1 and a2, for different reasons. Of the two links only one is left</summary>
    [Fact]
    public async Task TwoMeaningsThatAreCombinedIntoAThirdOne_KeepTheTypesAndCommentsOfBothLinks()
    {
        var (dialectal, spelling) = (Guid.NewGuid(), Guid.NewGuid());
        await devices.Ann.Commit(devices.Now(), Sense("a2", "A"), new AddVariantChange(Id("C~a1"), Id("C"), null, Id("a1"), [new() { Id = dialectal }], comment: Comment("one")),
            new AddVariantChange(Id("C~a2"), Id("C"), null, Id("a2"), [new() { Id = spelling }], comment: Comment("two")));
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

    /// <summary>Ann undoes the merge before she gets the picture that brings a1 back</summary>
    [Fact]
    public async Task Undo_BeforeAPictureArrives_ThatBringsAMeaningBack()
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

        await devices.Ann.Commit(devices.Now(), new DeleteChange<Entry>(Id("A")));
        await devices.Ann.Commit(devices.Now(), Sense("a3", "A"));
        (await Result()).Should().StartWith("B#t(a1#ta:ea+pa b1:eb+pb) C()");
    }

    [Fact]
    public async Task AMeaningThatCameBack_IsAnOrdinaryOneAgain()
    {
        var merge = Merge("A", "B", ("a1", "b1"));
        await devices.Ann.Commit(devices.Now(), merge);
        await devices.Ann.Commit(devices.Now(), await MergeWriter.Undo(devices.Ann, Id("A")));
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
        await devices.Ann.Commit(devices.Now(), EntryMerge.CombineSenses(_words, Id("a1"), Id("b1")));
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

    private IChange[] CombineTheMeanings() => EntryMerge.CombineSenses(_words, Id("a1"), Id("b1"));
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

        // Only the sync writes these. FieldWorks repoints its own, and the sync takes them over: MergeCustomFieldTests.ReversalEntries_LeadToTheRemainingMeaning.
        // They need a change that repoints them before an app can edit them
        Type[] comeFromFieldWorks = [typeof(ReversalEntry)];
        kinds.Should().BeEquivalentTo([typeof(Sense), typeof(ExampleSentence), typeof(ComplexFormComponent), typeof(Variant), typeof(CommentThread), .. comeFromFieldWorks]);
        kinds.Except(comeFromFieldWorks).Should().OnlyContain(kind => kind.IsAssignableTo(typeof(IRepointable)));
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
            "SetCustomFieldText:Entry.FieldId", "SetCustomFieldText:Sense.FieldId", "SetCustomFieldText:ExampleSentence.FieldId",
            "CreateReversalEntryChange.ParentId", "CreateReversalEntryChange.PartOfSpeechId", "SetParentChange:ReversalEntry.ParentId",
        ];
        // See EveryKindThatNamesAnEntryOrSense_CanBeRepointed
        string[] comeFromFieldWorks =
        [
            "CreateReversalEntryChange.SenseIds", "AddReversalSenseChange.SenseId", "AddReversalSenseChange.AfterSenseId", "RemoveReversalSenseChange.SenseId",
        ];

        LcmCrdtKernel.AllRegisteredChanges()
            .SelectMany(change => change.Type.GetProperties()
                .Where(p => p.Name != nameof(IChange.EntityId))
                .Where(p => p.PropertyType == typeof(Guid) || p.PropertyType == typeof(Guid?) || p.PropertyType.IsAssignableTo(typeof(IEnumerable<Guid>)))
                .Select(p => $"{change.Discriminator}.{p.Name}"))
            .Should().BeEquivalentTo([.. followsMerges, .. partOfAMerge, .. namesSomethingElse, .. comeFromFieldWorks]);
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
