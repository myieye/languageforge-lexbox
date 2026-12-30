using FwDataMiniLcmBridge.Tests.MiniLcmTests;
using FwLiteProjectSync.Tests.Fixtures;
using MiniLcm;
using MiniLcm.SyncHelpers;
using SIL.LCModel;

namespace FwLiteProjectSync.Tests;

/// <summary>What needs the subsenses, homograph numbers and sort positions of other pull requests too</summary>
[Trait("Category", "Integration")]
public class MovesOnEverythingTests(SyncFixture fixture) : MergeSyncTestsBase(fixture)
{
    [Fact]
    public async Task AWordThatIsKeptForAMovedMeaning_KeepsItsSubsenses()
    {
        await CreateEntry(FwData, "From", Sense("moved"), Sense("stays"));
        await CreateEntry(FwData, "Into", Sense("own"), Sense("last"));
        FwData.Do(() => { Create<ILexSenseFactory>().Create(New("sub"), LexSense("own")).Gloss.set_String(FwData.Cache.DefaultAnalWs, "sub"); });
        await Import();

        await Crdt.MoveSense(Id("Into"), Id("moved"), new BetweenPosition(Id("last"), null), MoveKind.Reparent);
        await FwData.DeleteEntry(Id("Into"));

        (await SyncTwice()).Should().Be("From(stays) Into(own sub last moved)");
        LexSense("sub").Owner.Should().Be(LexSense("own"));
    }

    [Fact]
    public async Task AWordThatIsKeptForAMovedMeaning_KeepsItsHomographNumber()
    {
        await CreateEntry(FwData, "Same");
        await CreateEntry(FwData, "From", Sense("moved"), Sense("stays"));
        await CreateEntry(FwData, "Into", Sense("own"));
        await Edit(FwData, "Into", e => e.LexemeForm["en"] = "Same");
        await Import();

        await Crdt.MoveSense(Id("Into"), Id("moved"), new BetweenPosition(Id("own"), null), MoveKind.Reparent);
        await FwData.DeleteEntry(Id("Into"));

        (await SyncTwice()).Should().Be("From(stays) Into(own moved) Same()");
        (await Entry(FwData, "Into")).HomographNumber.Should().Be((await Entry(Crdt, "Into")).HomographNumber).And.NotBe(0);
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
