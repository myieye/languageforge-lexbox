using FwLiteProjectSync.Tests.Fixtures;
using MiniLcm;
using MiniLcm.Models;
using MiniLcm.SyncHelpers;

namespace FwLiteProjectSync.Tests;

/// <summary>Somebody moves a meaning or an example in FW Lite, while somebody who can't know that deletes the place in FieldWorks.</summary>
[Trait("Category", "Integration")]
public class MoveMeetsEditOfItsTargetTests(SyncFixture fixture) : MergeSyncTestsBase(fixture)
{
    /// <summary>Nobody deleted the meaning. It used to be deleted on both sides, with everything in it.</summary>
    [Fact]
    public async Task AMeaningGoesToAWord_ThatFieldWorksDeletes()
    {
        await CreateEntry(FwData, "From", Sense("moved", "example"), Sense("stays"));
        await CreateEntry(FwData, "Into", Sense("own"));
        await Import();

        await Crdt.MoveSense(Id("Into"), Id("moved"), new BetweenPosition(Id("own"), null), MoveKind.Reparent);
        await FwData.DeleteEntry(Id("Into"));
        await SyncTwice();

        (await Entry(FwData, "From")).Senses.Select(s => s.Id).Should().Equal(Id("stays"));
        var moved = (await Entry(FwData, "Into")).Senses.Single(s => s.Id == Id("moved"));
        moved.ExampleSentences.Should().ContainSingle().Which.Id.Should().Be(Id("example"));
    }

    [Fact]
    public async Task AnExampleGoesToAMeaning_ThatFieldWorksDeletes()
    {
        await CreateEntry(FwData, "Word", Sense("from", "moved", "stays"), Sense("into"));
        await Import();

        await Crdt.MoveExampleSentence(Id("Word"), Id("into"), Id("moved"), new BetweenPosition(null, null), MoveKind.Reparent);
        await FwData.DeleteSense(Id("Word"), Id("into"));
        await SyncTwice();

        (await Entry(FwData, "Word")).Senses.SelectMany(s => s.ExampleSentences).Select(e => e.Id).Should().BeEquivalentTo([Id("stays"), Id("moved")]);
    }

    /// <summary>The word has it before and after, but in another meaning, which is gone in FieldWorks</summary>
    [Fact]
    public async Task AnExampleGoesToAnotherMeaningOfAWord_ThatFieldWorksDeletesAllButTheFirstOf()
    {
        await CreateEntry(FwData, "Word", Sense("from", "moved", "stays"), Sense("into"));
        await CreateEntry(FwData, "Other", Sense("own"));
        await Import();

        await Crdt.MoveExampleSentence(Id("Word"), Id("into"), Id("moved"), new BetweenPosition(null, null), MoveKind.Reparent);
        await FwData.MoveSense(Id("Other"), Id("from"), new BetweenPosition(Id("own"), null), MoveKind.Reparent);
        await FwData.DeleteEntry(Id("Word"));

        (await SyncTwice()).Should().Be("Other(own from:stays) Word(into:moved)");
    }

    /// <summary>FieldWorks's move wins, so there is nothing to keep the word or meaning for</summary>
    [Fact]
    public async Task FieldWorksMovesItToo_AndDeletesWhereLitePutIt()
    {
        await CreateEntry(FwData, "From", Sense("meaning"), Sense("source", "example"));
        await CreateEntry(FwData, "Into", Sense("own"));
        await CreateEntry(FwData, "Third", Sense("other"), Sense("third"));
        await Import();

        await Crdt.MoveSense(Id("Into"), Id("meaning"), new BetweenPosition(Id("own"), null), MoveKind.Reparent);
        await Crdt.MoveExampleSentence(Id("Third"), Id("other"), Id("example"), new BetweenPosition(null, null), MoveKind.Reparent);
        await FwData.MoveSense(Id("Third"), Id("meaning"), new BetweenPosition(Id("third"), null), MoveKind.Reparent);
        await FwData.MoveExampleSentence(Id("Third"), Id("third"), Id("example"), new BetweenPosition(null, null), MoveKind.Reparent);
        await FwData.DeleteEntry(Id("Into"));
        await FwData.DeleteSense(Id("Third"), Id("other"));

        (await SyncTwice()).Should().Be("From(source) Third(third:example meaning)");
    }

    /// <summary>What FW Lite knows of the word comes back with it: links in both directions and comments</summary>
    [Fact]
    public async Task TheWordComesBackWithItsLinksAndComments()
    {
        await CreateEntry(FwData, "From", Sense("moved"), Sense("stays"));
        await CreateEntry(FwData, "Into", Sense("own"), Sense("last"));
        await CreateEntry(FwData, "Part");
        await CreateEntry(FwData, "Whole");
        await Component(FwData, "Into", "Part");
        await Component(FwData, "Whole", "Into", "own");
        await VariantLink(FwData, "From", "Into");
        await Import();
        await Comment("Into", "comment");
        await Comment("own", "comment on sense");

        await Crdt.MoveSense(Id("Into"), Id("moved"), new BetweenPosition(Id("last"), null), MoveKind.Reparent);
        await FwData.DeleteEntry(Id("Into"));

        (await SyncTwice()).Should().Be("From(stays) Into(own last moved) Part() Whole() Into>Part Whole>own From~Into");
        (await SubjectOf("comment")).Should().Be("Into");
        (await SubjectOf("comment on sense")).Should().Be("own");
    }

    [Fact]
    public async Task TheWordHasNoForm()
    {
        await CreateEntry(FwData, "From", Sense("moved"), Sense("stays"));
        await CreateEntry(FwData, "Into", Sense("own"));
        await Edit(FwData, "Into", e => e.LexemeForm.Values.Clear());
        await Import();

        await Crdt.MoveSense(Id("Into"), Id("moved"), new BetweenPosition(Id("own"), null), MoveKind.Reparent);
        await FwData.DeleteEntry(Id("Into"));

        (await SyncTwice()).Should().Be("From(stays) Into(own moved)");
    }

    [Fact]
    public async Task BothDeleteTheWord()
    {
        await CreateEntry(FwData, "From", Sense("moved"), Sense("stays"));
        await CreateEntry(FwData, "Into", Sense("own"));
        await Import();

        await Crdt.MoveSense(Id("Into"), Id("moved"), new BetweenPosition(Id("own"), null), MoveKind.Reparent);
        await Crdt.DeleteEntry(Id("Into"));
        await FwData.DeleteEntry(Id("Into"));

        (await SyncTwice()).Should().Be("From(stays)");
    }

    /// <summary>There is nothing to keep the word for</summary>
    [Fact]
    public async Task AWordThatOnlyLostAMeaning_StaysDeleted()
    {
        await CreateEntry(FwData, "From", Sense("moved"), Sense("stays"));
        await CreateEntry(FwData, "Into", Sense("own"));
        await Import();

        await Crdt.MoveSense(Id("Into"), Id("moved"), new BetweenPosition(Id("own"), null), MoveKind.Reparent);
        await FwData.DeleteEntry(Id("From"));
        await SyncTwice();

        (await FwData.GetEntry(Id("From"))).Should().BeNull();
        (await Entry(FwData, "Into")).Senses.Select(s => s.Id).Should().Equal(Id("own"), Id("moved"));
    }
}
