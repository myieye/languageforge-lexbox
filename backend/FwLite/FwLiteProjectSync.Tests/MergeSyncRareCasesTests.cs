using FluentAssertions.Execution;
using FwDataMiniLcmBridge.Tests.MiniLcmTests;
using FwLiteProjectSync.Tests.Fixtures;
using MiniLcm;
using MiniLcm.SyncHelpers;
using MiniLcm.Models;
using SIL.LCModel;

namespace FwLiteProjectSync.Tests;

/// <summary>The words are A(a1:ea a2), B(b1:eb b2) and C(c1:ec), as in <see cref="MergeSyncTests"/></summary>
[Trait("Category", "Integration")]
public class MergeSyncRareCasesTests(SyncFixture fixture) : MergeSyncTestsBase(fixture)
{
    public override async Task InitializeAsync()
    {
        await base.InitializeAsync();
        await CreateEntry(FwData, "A", Sense("a1", "ea"), Sense("a2"));
        await CreateEntry(FwData, "B", Sense("b1", "eb"), Sense("b2"));
        await CreateEntry(FwData, "C", Sense("c1", "ec"));
        await Import();
    }

    /// <summary>The sync that was killed had moved b2 already, so it is in B in the snapshot and in N in Lite</summary>
    [Theory, InlineData(false), InlineData(true)]
    public async Task KilledBeforeTheSnapshot_WithAMeaningThatWentToANewWord(bool isKilled)
    {
        await CreateEntry(FwData, "N", Sense("n1", "en"));
        MergeInFieldWorks("A", "N");
        FwData.Do(() => LexEntry("N").SensesOS.Add(LexSense("b2")));
        if (isKilled) await Fixture.SyncService.Sync(Crdt, FwData, await SavedSnapshot());

        (await SyncTwice()).Should().Be("B(b1:eb) C(c1:ec) N(n1:en a1:ea a2 b2)");
    }

    [Theory, InlineData("b1"), InlineData("n1")]
    public async Task CombinedWithAMeaning_InAWordThatLiteDeleted(string into)
    {
        await AddSense(FwData, "B", Sense("n1", "en"));
        MergeInFieldWorks("A", "B", ("a1", into));
        await Crdt.DeleteEntry(Id("B"));

        (await SyncTwice()).Should().Be("A(a1:ea a2) C(c1:ec)");
    }

    /// <summary>Without the merge of the words</summary>
    [Theory, InlineData("b1"), InlineData("n1")]
    public async Task OnlyTheMeaningWasCombined_InAWordThatLiteDeleted(string into)
    {
        await AddSense(FwData, "B", Sense("n1", "en"));
        FwData.Do(() => LexSense(into).MergeObject(LexSense("a1"), true));
        await Crdt.DeleteEntry(Id("B"));

        (await SyncTwice()).Should().Be("A(a1:ea a2) C(c1:ec)");
    }

    [Theory, InlineData("b1"), InlineData("n1")]
    public async Task CombinedWithAMeaning_AndLiteDeletedBothWords(string into)
    {
        await AddSense(FwData, "B", Sense("n1", "en"));
        MergeInFieldWorks("A", "B", ("a1", into));
        await Crdt.DeleteEntry(Id("A"));
        await Crdt.DeleteEntry(Id("B"));

        (await SyncTwice()).Should().Be("C(c1:ec)");
    }

    /// <summary>B is gone in Lite too, but nobody deleted it</summary>
    [Theory]
    [InlineData("b1", false, "C(c1:ec b1:eb:ea b2 n1:en a2)")]
    [InlineData("n1", false, "C(c1:ec b1:eb b2 n1:en:ea a2)")]
    [InlineData("n1", true, "A(a2) C(c1:ec b1:eb b2 n1:en:ea)")]
    public async Task CombinedWithAMeaning_InAWordThatLiteMerged(string into, bool onlyTheMeaning, string expected)
    {
        await AddSense(FwData, "B", Sense("n1", "en"));
        if (onlyTheMeaning) FwData.Do(() => LexSense(into).MergeObject(LexSense("a1"), true));
        else MergeInFieldWorks("A", "B", ("a1", into));
        await MergeInLite("B", "C");

        (await SyncTwice()).Should().Be(expected);
        (await Entry(Crdt, "C")).Senses.Single(s => s.Id == Id("n1")).Gloss["en"].Should().StartWith("n1");
    }

    /// <summary>What Lite did with these words besides, and everything that the new meaning has itself</summary>
    [Theory]
    [InlineData("mergedIntoANewWord", "C(c1:ec) N(m1 b1:eb b2 n1:en:ea+p a2)", "n1; a1")]
    [InlineData("mergedBoth", "C(c1:ec a2 b1:eb b2 n1:en:ea+p)", "n1; a1")]
    [InlineData("editedTheMeaning", "C(c1:ec b1:eb b2 n1:en:ea+p a2)", "n1; edited")]
    [InlineData("addedToTheMeaning", "C(c1:ec b1:eb b2 n1:en:ea:late+p a2)", "n1; a1")]
    [InlineData("combinedTheMeaningElsewhere", "C(c1:ec:ea a2 b1:eb b2 n1:en+p)", "n1; a1")]
    public async Task CombinedWithAMeaning_InAWordThatLiteMerged_NothingIsLostOrDoubled(string inLite, string expected, string gloss)
    {
        var domain = await FwData.CreateSemanticDomain(new() { Id = Guid.NewGuid(), Name = { { "en", inLite } }, Code = inLite, Abbreviation = { { "en", inLite } } });
        await AddSense(FwData, "B", Sense("n1", "en"));
        await AddPicture(FwData, "n1", "p");
        await FwData.AddSemanticDomainToSense(Id("n1"), domain);
        MergeInFieldWorks("A", "B", ("a1", "n1"));
        switch (inLite)
        {
            case "mergedIntoANewWord": await CreateEntry(Crdt, "N", Sense("m1")); break;
            case "mergedBoth": await MergeInLite("A", "C"); break;
            case "editedTheMeaning": await Edit(Crdt, "A", e => e.Senses[0].Gloss["en"] = "edited"); break;
            case "addedToTheMeaning": await Crdt.CreateExampleSentence(Id("A"), Id("a1"), new() { Id = New("late"), Sentence = { { "en", new RichString("x", "en") } } }); break;
            case "combinedTheMeaningElsewhere": await MergeInLite("A", "C", ("a1", "c1")); break;
        }
        await MergeInLite("B", inLite == "mergedIntoANewWord" ? "N" : "C");

        (await SyncTwice()).Should().Be(expected);
        var combined = (await Entry(Crdt, inLite == "mergedIntoANewWord" ? "N" : "C")).Senses.Single(s => s.Id == Id("n1"));
        combined.Gloss["en"].Should().Be(gloss);
        combined.SemanticDomains.Should().ContainSingle(d => d.Id == domain.Id);
    }

    /// <summary>FieldWorks added n1 to B, so it goes back there. a2 stays where the sync put it: the merge that is undone didn't know that FieldWorks had moved it to B</summary>
    [Fact]
    public async Task CombinedWithAMeaning_InAWordThatLiteMerged_AndUndoLater()
    {
        await AddSense(FwData, "B", Sense("n1", "en"));
        MergeInFieldWorks("A", "B", ("a1", "n1"));
        await MergeInLite("B", "C");
        await SyncTwice();

        await Crdt.UndoMergeEntries(Id("B"));

        (await SyncTwice()).Should().Be("B(b1:eb b2 n1:en:ea) C(c1:ec a2)");
    }

    /// <summary>The last snapshot has b1 in B, but the texts must be compared with those that it has now</summary>
    [Theory, InlineData(false), InlineData(true)]
    public async Task TextsFromFieldWorks_GoWithAMeaningIntoOneThatIsInAnotherWordNow(bool moves)
    {
        await FwData.UpdateSense(Id("A"), Id("a1"), new UpdateObjectInput<Sense>().Set(s => s.Definition["en"], new RichString("defined in FieldWorks", "en")));
        await MergeInLite("A", "B", ("a1", "b1"));
        if (moves) await Crdt.MoveSense(Id("C"), Id("b1"), new BetweenPosition(null, null), MoveKind.Reparent);

        await SyncTwice();

        foreach (var api in new IMiniLcmApi[] { Crdt, FwData })
        {
            (await api.GetSense(Id(moves ? "C" : "B"), Id("b1")))!.Definition["en"].GetPlainText().Should().Be("defined in FieldWorks");
        }
    }

    /// <summary>B went to a word that Lite deleted later</summary>
    [Fact]
    public async Task CombinedWithAMeaning_InAWordThatLiteMergedAndThenDeleted()
    {
        await AddSense(FwData, "B", Sense("n1", "en"));
        MergeInFieldWorks("A", "B", ("a1", "n1"));
        await MergeInLite("B", "C");
        await Crdt.DeleteEntry(Id("C"));

        (await SyncTwice()).Should().Be("A(a1:ea a2)");
    }

    /// <summary>The combined meaning was only in Lite, so the last snapshot doesn't know it</summary>
    [Fact]
    public async Task FieldWorksDeletedAMeaning_IntoWhichANewOneWasCombined()
    {
        await CreateEntry(Crdt, "N", Sense("n1", "en"));
        await MergeInLite("N", "B", ("n1", "b1"));
        await FwData.DeleteSense(Id("B"), Id("b1"));

        (await SyncTwice()).Should().Be("A(a1:ea a2) B(b1:eb:en b2) C(c1:ec)");
    }

    /// <summary>Nothing but the merge itself tells that something would be lost with C: what was merged had no meanings or examples</summary>
    [Theory]
    [InlineData("a word", "A(a1:ea a2) B(b1:eb b2) C(c1:ec)")]
    [InlineData("a meaning", "A(a1:ea) B(b1:eb b2) C(c1:ec)")]
    public async Task FieldWorksDeletedAWord_IntoWhichSomethingEmptyWasMerged(string what, string expected)
    {
        if (what == "a word")
        {
            await CreateEntry(FwData, "N");
            await Sync();
            await MergeInLite("N", "C");
        }
        else await Crdt.Merges.SubmitCombineSenses(Id("a2"), Id("c1"));
        await FwData.DeleteEntry(Id("C"));

        (await SyncTwice()).Should().Be(expected);
    }

    [Fact]
    public async Task FieldWorksDeletedAMeaning_IntoWhichAnEmptyOneWasCombined()
    {
        await Crdt.Merges.SubmitCombineSenses(Id("a2"), Id("b1"));
        await FwData.DeleteSense(Id("B"), Id("b1"));

        (await SyncTwice()).Should().Be("A(a1:ea) B(b1:eb b2) C(c1:ec)");
    }

    /// <summary>Everything that Lite combined was in A already, so the one who deleted A saw all of it</summary>
    [Fact]
    public async Task FieldWorksDeletedAWord_InWhichMeaningsWereCombined()
    {
        await Crdt.Merges.SubmitCombineSenses(Id("a2"), Id("a1"));
        await FwData.DeleteEntry(Id("A"));

        (await SyncTwice()).Should().Be("B(b1:eb b2) C(c1:ec)");
    }

    /// <summary>FwHeadless only sends something when the sync says that something changed on that side</summary>
    [Theory, InlineData(true), InlineData(false)]
    public async Task AMergeIsCounted(bool inLite)
    {
        if (inLite) await MergeInLite("A", "B");
        else MergeInFieldWorks("A", "B");

        var result = await Sync();

        (inLite ? result.FwdataChanges : result.CrdtChanges).Should().BePositive();
    }

    /// <summary>Only a merge keeps them</summary>
    [Theory]
    [InlineData(true, "A(a1:ea a2) C(c1:ec)")]
    [InlineData(false, "A(a1:ea a2) B(b2) C(c1:ec)")]
    public async Task FieldWorksDeletedAWordOrMeaning_ThatLiteAddedTo(bool isWord, string expected)
    {
        if (isWord)
        {
            await AddSense(Crdt, "B", Sense("n1", "en"));
            await FwData.DeleteEntry(Id("B"));
        }
        else
        {
            await Crdt.CreateExampleSentence(Id("B"), Id("b1"), new() { Id = New("late"), Sentence = { { "en", new RichString("x", "en") } } });
            await FwData.DeleteSense(Id("B"), Id("b1"));
        }

        (await SyncTwice()).Should().Be(expected);
    }

    [Fact]
    public async Task FieldWorksCombinedWithAMeaningThatLiteCombined()
    {
        await Crdt.CreateExampleSentence(Id("A"), Id("a1"), new() { Id = New("late"), Sentence = { { "en", new RichString("x", "en") } } });
        await Comment("a1", "ta1");
        await MergeInLite("B", "C", ("b1", "c1"));
        MergeInFieldWorks("A", "B", ("a1", "b1"));

        (await SyncTwice()).Should().Be("C(c1:ec:eb:ea:late b2 a2)");
        (await SubjectOf("ta1")).Should().Be("c1");
    }

    /// <summary>Only what is new counts, or such a meaning could never be deleted again</summary>
    [Fact]
    public async Task CombinedWithANewMeaning_ThatLiteDeletedAfterASyncThatStopped()
    {
        await AddSense(FwData, "A", Sense("a3"));
        FwData.Do(() => LexSense("a3").MergeObject(LexSense("a1"), true));
        await Fixture.SyncService.Sync(Crdt, FwData, await SavedSnapshot());
        await Crdt.DeleteSense(Id("A"), Id("a3"));

        await SyncTwice();
    }

    [Fact]
    public async Task AMeaningWithAnOlderMerge_CanBeDeleted()
    {
        await MergeInLite("A", "B", ("a1", "b1"));
        await SyncTwice();
        await FwData.DeleteSense(Id("B"), Id("b1"));

        (await SyncTwice()).Should().Be("B(b2 a2) C(c1:ec)");
    }

    [Fact]
    public async Task FieldWorksDeletedTheRemainingMeaning_ItKeepsItsPlace()
    {
        await MergeInLite("A", "B", ("a1", "b2"));
        await FwData.DeleteSense(Id("B"), Id("b2"));

        (await SyncTwice()).Should().Be("B(b1:eb b2:ea a2) C(c1:ec)");
    }

    /// <summary>a2 has no example or picture that would tell where it went</summary>
    [Fact]
    public async Task FieldWorksCombinedEveryMeaning()
    {
        await Comment("A", "tA");
        MergeInFieldWorks("A", "B", ("a1", "b1"), ("a2", "b2"));

        (await SyncTwice()).Should().Be("B(b1:eb:ea b2) C(c1:ec)");
        (await SubjectOf("tA")).Should().Be("B");
    }

    /// <summary>FieldWorks still had the merged word and meaning, so that is where somebody added and removed these. A meaning's domains go to the one it was combined with</summary>
    [Fact]
    public async Task ListItemsThatFieldWorksChangedMeanwhile_AreKept()
    {
        (Guid Publication, Guid Type, SemanticDomain Domain) added = await CreateListItems("added"), removed = await CreateListItems("removed");
        await FwData.AddPublication(Id("A"), removed.Publication);
        await FwData.AddComplexFormType(Id("A"), removed.Type);
        await FwData.AddSemanticDomainToSense(Id("a1"), removed.Domain);
        await SyncTwice();
        await MergeInLite("A", "B", ("a1", "b1"));
        await FwData.RemovePublication(Id("A"), removed.Publication);
        await FwData.RemoveComplexFormType(Id("A"), removed.Type);
        await FwData.RemoveSemanticDomainFromSense(Id("a1"), removed.Domain.Id);
        await FwData.AddPublication(Id("A"), added.Publication);
        await FwData.AddComplexFormType(Id("A"), added.Type);
        await FwData.AddSemanticDomainToSense(Id("a1"), added.Domain);

        (await SyncTwice()).Should().Be("B(b1:eb:ea b2 a2) C(c1:ec)");

        using var _ = new AssertionScope();
        foreach (IMiniLcmApi api in new IMiniLcmApi[] { Crdt, FwData })
        {
            var b = await Entry(api, "B");
            b.PublishIn.Select(p => p.Id).Should().Contain(added.Publication).And.NotContain(removed.Publication);
            b.ComplexFormTypes.Select(t => t.Id).Should().Equal(added.Type);
            b.Senses[0].SemanticDomains.Select(d => d.Id).Should().Equal(added.Domain.Id);
        }

        async Task<(Guid, Guid, SemanticDomain)> CreateListItems(string name) => (
            (await FwData.CreatePublication(new() { Id = Guid.NewGuid(), Name = { { "en", name } } })).Id,
            (await FwData.CreateComplexFormType(new() { Id = Guid.NewGuid(), Name = new() { { "en", name } } })).Id,
            await FwData.CreateSemanticDomain(new() { Id = Guid.NewGuid(), Name = { { "en", name } }, Code = name, Abbreviation = { { "en", name } } }));
    }

    /// <summary>Links of the merged word, in each direction</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task LinksThatFieldWorksChangedMeanwhile_AreKept(bool isRemoved)
    {
        await CreateEntry(FwData, "D", Sense("d1"));
        await CreateEntry(FwData, "E", Sense("e1"));
        await CreateEntry(FwData, "F", Sense("f1"));
        if (isRemoved) await ChangeLinks();
        await Sync();
        await MergeInLite("A", "B");
        if (!isRemoved) await ChangeLinks();
        else
        {
            var a = await Entry(FwData, "A");
            foreach (var link in a.Components.Concat(a.ComplexForms)) await FwData.DeleteComplexFormComponent(link);
            foreach (var link in a.VariantOf.Concat(a.Variants)) await FwData.DeleteVariant(link);
        }

        (await SyncTwice()).Should().Be("B(b1:eb b2 a1:ea a2) C(c1:ec) D(d1) E(e1) F(f1)" + (isRemoved ? "" : " B>C D>B B~E F~B"));

        async Task ChangeLinks()
        {
            await Component(FwData, "A", "C");
            await Component(FwData, "D", "A");
            await VariantLink(FwData, "A", "E");
            await VariantLink(FwData, "F", "A");
        }
    }
}
