using FwLiteProjectSync.Tests.Fixtures;
using MiniLcm;
using MiniLcm.Models;
using MiniLcm.SyncHelpers;

namespace FwLiteProjectSync.Tests;

/// <summary>Somebody moves a meaning or an example in FW Lite, while somebody who can't know that changes the place in FieldWorks.</summary>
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

    /// <summary>The sync says what the new first meaning is put before. That one is in another word by now, and the new one used to go last.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task TheFirstMeaningLeaves_AndFieldWorksPutsAnotherFirst(bool isNew)
    {
        await CreateEntry(FwData, "Word", Sense("first"), Sense("second"), Sense("last"));
        await CreateEntry(FwData, "Other", Sense("own"));
        await Import();

        await Crdt.MoveSense(Id("Other"), Id("first"), new BetweenPosition(Id("own"), null), MoveKind.Reparent);
        if (isNew) await FwData.CreateSense(Id("Word"), Sense("new"), new BetweenPosition(null, Id("first")));
        else await FwData.MoveSense(Id("Word"), Id("last"), new BetweenPosition(null, Id("first")));
        await SyncTwice();

        Guid[] expected = isNew ? [Id("new"), Id("second"), Id("last")] : [Id("last"), Id("second")];
        (await Entry(Crdt, "Word")).Senses.Select(s => s.Id).Should().Equal(expected);
    }

    [Fact]
    public async Task TheFirstExampleLeaves_AndFieldWorksPutsAnotherFirst()
    {
        await CreateEntry(FwData, "Word", Sense("from", "first", "second", "last"), Sense("into"));
        await Import();

        await Crdt.MoveExampleSentence(Id("Word"), Id("into"), Id("first"), new BetweenPosition(null, null), MoveKind.Reparent);
        await FwData.MoveExampleSentence(Id("Word"), Id("from"), Id("last"), new BetweenPosition(null, Id("first")));
        await SyncTwice();

        (await Entry(Crdt, "Word")).Senses[0].ExampleSentences.Select(e => e.Id).Should().Equal(Id("last"), Id("second"));
    }
}
