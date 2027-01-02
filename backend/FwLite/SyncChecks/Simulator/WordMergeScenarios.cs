using SyncChecks.Checks;
using SyncChecks.RawFwData;

namespace SyncChecks.Simulator;

/// <summary>
/// Somebody merges two words or moves a meaning, while others edit them. The merge has to be the same one everywhere, and nothing may go with the word that is gone:
/// not what the others changed in it, and not what only FieldWorks knows.
/// </summary>
public class WordMergeScenarios : IAsyncLifetime
{
    private const string FwLite = "FwLite";
    private const string Ben = "Ben";
    private const string Flex = "x";

    private World _world = null!;

    public Task InitializeAsync() => Task.CompletedTask;

    private async Task Start(bool? repeatsMerges = null)
    {
        _world = await World.Start(repeatsMerges: repeatsMerges);
        await _world.AddFwLiteUser(FwLite);
        await _world.AddFwLiteUser(Ben);
        await _world.AddFlexUser(Flex);
    }

    public async Task DisposeAsync() => await _world.DisposeAsync();

    [Fact]
    public async Task MergedInFwLite_WhileOthersEditBoth()
    {
        await Start();
        await _world.MergeEntries(FwLite, 0, 1);
        var gloss = await _world.EditGloss(Flex, 0, 0);
        var added = await _world.EditDefinition(Ben, 0, 1);
        await _world.AddExample(Ben, 0, 0);
        await _world.EditGloss(Flex, 1, 0);
        await _world.EditGloss(Ben, 1, 1);
        await _world.MoveSense(Ben, 2, 0, 3);

        await _world.Sync(Ben);
        await _world.Sync(FwLite);
        await _world.Sync(Flex);
        await _world.Merge();

        var end = await _world.SettleAndJudge(nameof(MergedInFwLite_WhileOthersEditBoth));
        end.Values[new(World.SenseName(0, 0), FinalState.Gloss, "en")].Should().Be(gloss);
        end.Values[new(World.SenseName(0, 1), FinalState.Definition, "en")].Should().Be(added);
        AllomorphsOf(1).Should().Be(1, "FieldWorks keeps the form of the merged word as an allomorph, and only its own merge does that");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task MergedInFlex_WhileOthersEditBoth(bool repeatsMerges)
    {
        await Start(repeatsMerges);
        await _world.MergeEntries(Flex, 0, 1);
        var gloss = await _world.EditGloss(FwLite, 0, 0);
        await _world.AddSense(FwLite, 0);
        await _world.AddExample(Ben, 0, 1);
        await _world.EditDefinition(Ben, 1, 0);
        await _world.MoveSense(FwLite, 2, 0, 3);

        await _world.Sync(FwLite);
        await _world.Sync(Flex);
        await _world.Merge();
        await _world.Sync(Ben);

        var end = await _world.SettleAndJudge(nameof(MergedInFlex_WhileOthersEditBoth), new Finding(FindingKind.OverwrittenByConflict, "LexSense.(owner)", 1));
        end.Values[new(World.SenseName(0, 0), FinalState.Gloss, "en")].Should().Be(gloss);
        end.Values[new(World.SenseName(0, 0), Field.Owner)].Should().Be(World.EntryName(1));
        AllomorphsOf(1).Should().Be(1);
    }

    /// <summary>The meaning goes on to a third word, and the word it was merged into gets more</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task MergedInFwLite_AndMovedOn(bool repeatsMerges)
    {
        await Start(repeatsMerges);
        await _world.MergeEntries(FwLite, 0, 1);
        await _world.Sync(FwLite);
        await _world.Merge();
        await _world.Sync(Ben);
        await _world.Sync(Flex);

        await _world.MoveSense(Ben, 0, 0, 2);
        await _world.MergeEntries(Flex, 3, 1);
        await _world.SetPartOfSpeech(FwLite, 0, 1, _world.PartsOfSpeech[0]);
        await _world.Sync(Ben);
        await _world.Sync(Flex);
        await _world.Merge();

        var end = await _world.SettleAndJudge(nameof(MergedInFwLite_AndMovedOn));
        end.Values[new(World.SenseName(0, 0), Field.Owner)].Should().Be(World.EntryName(2));
        end.Values[new(World.SenseName(3, 0), Field.Owner)].Should().Be(World.EntryName(1));
        AllomorphsOf(1).Should().Be(2);
    }

    private int AllomorphsOf(int entry)
    {
        var files = _world.Simulation.ReadHub().Files;
        return files.Owned(files.Objects[SimulatedProject.EntryId(entry).ToString()], "AlternateForms").Length;
    }
}
