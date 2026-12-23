using SyncChecks.Checks;

namespace SyncChecks.Simulator;

/// <summary>
/// Several people edit and sync. <see cref="World"/> checks that nothing gets lost, so a scenario only says what they do,
/// and proves that their edits really met.
/// </summary>
public class MergeScenarios : IAsyncLifetime
{
    private const string FwLite = "FwLite";
    private const string X = "x";
    private const string Y = "y";
    private const string Server = "FieldWorks Lite";

    private World _world = null!;

    public async Task InitializeAsync()
    {
        _world = await World.Start();
        await _world.AddFwLiteUser(FwLite);
        await _world.AddFlexUser(X);
        await _world.AddFlexUser(Y);
    }

    public async Task DisposeAsync() => await _world.DisposeAsync();

    /// <summary>Past bug #2508: Mercurial kept one whole file and dropped the other, so the edits of whoever sent first were gone.</summary>
    [Theory]
    [InlineData(X, Y)]
    [InlineData(Y, X)]
    public async Task ThreePeopleEditOneEntry_InDifferentFields(string sendsFirst, string sendsDuringTheMerge)
    {
        var gloss = await _world.EditGloss(FwLite, 0, 0);
        await _world.EditCitationForm(FwLite, 0);
        var definition = await _world.EditDefinition(X, 0, 0);
        await _world.EditGloss(X, 0, 1);
        var portuguese = await _world.EditGloss(Y, 0, 0, "pt");
        await _world.EditGloss(Y, 0, 2);
        NobodyKnewOfTheOthers();

        await _world.Sync(FwLite);
        await _world.Sync(sendsFirst);
        var mergedFiles = 0;
        await _world.Merge(meanwhile: async () =>
        {
            await _world.Sync(sendsDuringTheMerge);
            mergedFiles = PrivateRuntime.CountMergedFiles();
        });
        ShouldHaveMerged($"{sendsDuringTheMerge} + {sendsFirst}", $"{Server} + {sendsDuringTheMerge}");
        (PrivateRuntime.CountMergedFiles() - mergedFiles).Should().BePositive("the server has to merge the files itself");

        var end = await _world.SettleAndJudge(nameof(ThreePeopleEditOneEntry_InDifferentFields));
        var sense = World.SenseName(0, 0);
        end.Values[new(sense, FinalState.Gloss, "en")].Should().Be(gloss);
        end.Values[new(sense, FinalState.Definition, "en")].Should().Be(definition);
        end.Values[new(sense, FinalState.Gloss, "pt")].Should().Be(portuguese);
    }

    [Fact]
    public async Task OnlyAPartOfSpeechChangesInFwLite()
    {
        var partOfSpeech = _world.PartsOfSpeech[0];
        await _world.SetPartOfSpeech(FwLite, 0, 0, partOfSpeech);
        await _world.Sync(FwLite);
        await _world.Merge();
        await _world.SettleAndJudge(nameof(OnlyAPartOfSpeechChangesInFwLite));

        // Any other edit takes it along
        await _world.EditGloss(FwLite, 1, 0);
        await _world.Sync(FwLite);
        await _world.Merge();
        FinalState.Read(_world.Simulation.ReadHub().Files).Values[new(World.SenseName(0, 0), FinalState.PartOfSpeech)].Should().Be(partOfSpeech.ToString());
    }

    /// <summary>FLEx brings an entry back if someone else had edited it. By then FwLite has deleted it too, and has to follow.</summary>
    [Fact]
    public async Task ADeletedEntryComesBackFromFlex_AfterFwLiteDeletedItToo()
    {
        await _world.Delete(X, 0);
        var edit = await _world.EditGloss(Y, 0, 0);
        NobodyKnewOfTheOthers();
        await _world.Sync(X);
        await _world.Merge();
        await _world.Sync(FwLite);
        (await _world.Read(FwLite)).Objects.Should().NotContain(World.EntryName(0), "the delete has to reach FwLite first");

        await _world.Sync(Y);
        ShouldHaveMerged($"{Y} + {Server}");
        FinalState.Read(_world.Simulation.ReadHub().Files).Objects.Should().Contain(World.EntryName(0), "the merge has to bring it back");
        await _world.Merge();
        await _world.Sync(FwLite);

        // Whether it can still be edited
        var later = await _world.EditGloss(FwLite, 0, 1);
        var end = await _world.SettleAndJudge(nameof(ADeletedEntryComesBackFromFlex_AfterFwLiteDeletedItToo));
        end.Values[new(World.SenseName(0, 0), FinalState.Gloss, "en")].Should().Be(edit);
        end.Values[new(World.SenseName(0, 1), FinalState.Gloss, "en")].Should().Be(later);
    }

    [Fact]
    public async Task OneDeletesWhatTheOtherEdits_InFwLiteAndFlex()
    {
        await _world.Delete(FwLite, 0);
        await _world.EditGloss(X, 0, 0);
        await _world.EditGloss(FwLite, 1, 0);
        await _world.Delete(X, 1);
        var other = await _world.EditGloss(FwLite, 2, 0);
        NobodyKnewOfTheOthers();

        await _world.Sync(FwLite);
        await _world.Sync(X);
        await _world.Merge();

        // Nobody is told that their edit is gone
        var end = await _world.SettleAndJudge(nameof(OneDeletesWhatTheOtherEdits_InFwLiteAndFlex), new Finding(FindingKind.OverwrittenByDelete, "LexEntry", 2));
        end.Objects.Should().NotContain([World.EntryName(0), World.EntryName(1)]);
        end.Values[new(World.SenseName(2, 0), FinalState.Gloss, "en")].Should().Be(other);
    }

    private void NobodyKnewOfTheOthers()
    {
        var authors = _world.Log.Edits.ToDictionary(edit => edit.Number, edit => edit.Author);
        authors.Values.Distinct().Count().Should().BeGreaterThan(1);
        _world.Log.Edits.Should().OnlyContain(edit => edit.Known.All(known => authors[known] == edit.Author), "the edits have to be made at the same time");
    }

    private void ShouldHaveMerged(params string[] merges) => _world.Simulation.HgHub.Merges(SimulatedProject.Code).Should().Equal(merges);
}
