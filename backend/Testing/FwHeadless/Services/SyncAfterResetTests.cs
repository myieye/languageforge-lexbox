using LexCore.Sync;
using Microsoft.AspNetCore.Http.HttpResults;

namespace Testing.FwHeadless.Services;

/// <summary>
/// A project reset deletes the FieldWorks project here, but not the Harmony database and the snapshot.
/// Only a repo that builds on the last merge may be merged with those.
/// </summary>
public class SyncAfterResetTests(SyncSimulationTemplate template) : IClassFixture<SyncSimulationTemplate>
{
    private const string Initial = SyncSimulation.InitialGloss;
    private static readonly SyncSimulation.Glosses Synced = new("lite", "fieldworks");

    /// <summary>Returns the simulation after two syncs, with a backup from between them and one from after them</summary>
    private async Task<(SyncSimulation Simulation, object OldBackup, object NewBackup)> StartWithBackups()
    {
        var simulation = await template.StartSimulation();
        var oldBackup = simulation.Hub.Backup();
        await simulation.EditInLite("lite");
        simulation.EditInFieldWorks("fieldworks");
        (await simulation.Sync()).Status.Should().Be(SyncJobStatusEnum.Success);
        (await simulation.GlossesEverywhere()).Should().AllBeEquivalentTo(Synced);
        return (simulation, oldBackup, simulation.Hub.Backup());
    }

    [Theory]
    [InlineData(1)]
    // The second one would find the older backup here
    [InlineData(2)]
    public async Task AnOlderBackup_IsNotMerged_AsOftenAsSomeoneTries(int resets)
    {
        var (simulation, oldBackup, _) = await StartWithBackups();
        await using var _s = simulation;
        for (var i = 0; i < resets; i++)
        {
            await simulation.ResetProject();
            simulation.Hub.Restore(oldBackup);
            var result = await simulation.Sync();
            result.Status.Should().Be(SyncJobStatusEnum.ProjectIncompatible);
            result.Error.Should().Contain("doesn't have everything from the last FieldWorks Lite sync");
        }
        await simulation.Sync(onlyHarmony: true);
        (await simulation.Sync()).Status.Should().Be(SyncJobStatusEnum.ProjectIncompatible);

        (await simulation.GlossesInLite()).Should().Be(Synced);
        (await simulation.GlossesInSnapshot()).Should().Be(Synced);
        simulation.GlossesInFieldWorks().Should().Be(new SyncSimulation.Glosses(Initial, Initial), "nothing was sent");
    }

    /// <summary>It would find everything in the old repository, and then send that to the new one</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ASyncDuringAReset_LeavesTheOldRepositoryAlone(bool onlyHarmony)
    {
        var (simulation, oldBackup, _) = await StartWithBackups();
        await using var _s = simulation;
        simulation.IsBeingReset = true;
        await simulation.ResetProject();

        var result = await simulation.Sync(onlyHarmony);

        result.Status.Should().Be(SyncJobStatusEnum.ProjectIncompatible);
        result.Error.Should().Contain("being reset");
        simulation.Hub.Restore(oldBackup);
        simulation.IsBeingReset = false;
        (await simulation.Sync()).Status.Should().Be(SyncJobStatusEnum.ProjectIncompatible);
        (await simulation.GlossesInLite()).Should().Be(Synced);
        simulation.GlossesInFieldWorks().Should().Be(new SyncSimulation.Glosses(Initial, Initial), "the admin chose that backup");
    }

    /// <summary>Lexbox can stop before it asks for our copy to be deleted, and an admin can leave a reset unfinished for long</summary>
    [Fact]
    public async Task AnUnfinishedReset_DoesNotStopAProjectThatStillHasItsRepo()
    {
        var (simulation, _, _) = await StartWithBackups();
        await using var _s = simulation;
        simulation.IsBeingReset = true;
        await simulation.EditInLite("newer");

        (await simulation.Sync()).Status.Should().Be(SyncJobStatusEnum.Success);

        (await simulation.GlossesEverywhere()).Should().AllBeEquivalentTo(Synced with { LiteWord = "newer" });
    }

    [Fact]
    public async Task AnOlderBackup_IsMerged_OnceFieldWorksSentWhatIsMissing()
    {
        var (simulation, oldBackup, newBackup) = await StartWithBackups();
        await using var _s = simulation;
        await simulation.ResetProject();
        simulation.Hub.Restore(oldBackup);
        (await simulation.Sync()).Status.Should().Be(SyncJobStatusEnum.ProjectIncompatible);

        simulation.Hub.SendFromFieldWorks(newBackup);

        (await simulation.Sync()).Status.Should().Be(SyncJobStatusEnum.Success);
        (await simulation.GlossesEverywhere()).Should().AllBeEquivalentTo(Synced);
    }

    [Fact]
    public async Task ALaterReset_NeedsEverythingFromTheSyncsSinceTheFirstOne()
    {
        var (simulation, _, firstBackup) = await StartWithBackups();
        await using var _s = simulation;
        await simulation.ResetProject();
        await simulation.EditInLite("newer");
        (await simulation.Sync()).Status.Should().Be(SyncJobStatusEnum.Success);

        await simulation.ResetProject();
        simulation.Hub.Restore(firstBackup);

        (await simulation.Sync()).Status.Should().Be(SyncJobStatusEnum.ProjectIncompatible);
        (await simulation.GlossesInLite()).LiteWord.Should().Be("newer");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ABackupWithTheLastSync_IsMerged(bool editedSince)
    {
        var (simulation, _, _) = await StartWithBackups();
        await using var _s = simulation;
        var expected = Synced;
        if (editedSince)
        {
            simulation.EditInFieldWorks("newer");
            await simulation.EditInLite("newer too");
            expected = new("newer too", "newer");
        }
        await simulation.ResetProject();

        (await simulation.Sync()).Status.Should().Be(SyncJobStatusEnum.Success);

        (await simulation.GlossesEverywhere()).Should().AllBeEquivalentTo(expected);
    }

    /// <summary>What an admin can do if there is only an older backup</summary>
    [Fact]
    public async Task AnOlderBackup_WithASnapshotOfThatTime_GetsTheNewerEditsBack()
    {
        await using var simulation = await template.StartSimulation();
        var oldBackup = simulation.Hub.Backup();
        var lastCommitInOldBackup = (await simulation.CommitsOnServer()).Last().Id;
        await simulation.EditInLite("lite");
        simulation.EditInFieldWorks("fieldworks");
        (await simulation.Sync()).Status.Should().Be(SyncJobStatusEnum.Success);
        await simulation.ResetProject();
        simulation.Hub.Restore(oldBackup);
        (await simulation.Sync()).Status.Should().Be(SyncJobStatusEnum.ProjectIncompatible);

        (await simulation.RegenerateSnapshot(commitId: lastCommitInOldBackup)).Result.Should().BeOfType<Ok>();

        (await simulation.Sync()).Status.Should().Be(SyncJobStatusEnum.Success);
        (await simulation.GlossesEverywhere()).Should().AllBeEquivalentTo(Synced);
    }

    /// <summary>For example if the words were deleted on purpose, or the repo was rebuilt with new commit ids</summary>
    [Fact]
    public async Task AnyRepo_IsMerged_OnceAnAdminAcceptsItAsItIs()
    {
        var (simulation, oldBackup, _) = await StartWithBackups();
        await using var _s = simulation;
        await simulation.ResetProject();
        simulation.Hub.Restore(oldBackup);
        (await simulation.Sync()).Status.Should().Be(SyncJobStatusEnum.ProjectIncompatible);

        (await simulation.RegenerateSnapshot()).Result.Should().BeOfType<Ok>();

        (await simulation.Sync()).Status.Should().Be(SyncJobStatusEnum.Success);
        (await simulation.GlossesEverywhere()).Should().AllBeEquivalentTo(new SyncSimulation.Glosses(Initial, Initial));
    }

    /// <summary>An admin can only accept a repo that they could have looked at</summary>
    [Fact]
    public async Task BeforeARepoIsRestored_AnAdminCannotAcceptIt()
    {
        var (simulation, oldBackup, _) = await StartWithBackups();
        await using var _s = simulation;
        await simulation.ResetProject();

        (await simulation.RegenerateSnapshot()).Result.Should().BeOfType<ProblemHttpResult>().Which.StatusCode.Should().Be(409);

        simulation.Hub.Restore(oldBackup);
        (await simulation.Sync()).Status.Should().Be(SyncJobStatusEnum.ProjectIncompatible);
        (await simulation.GlossesInLite()).Should().Be(Synced);
    }

    /// <summary>A second reset makes it another repo</summary>
    [Fact]
    public async Task AcceptingARepo_DoesNotAcceptAnOlderOneAfterALaterReset()
    {
        var (simulation, oldBackup, newBackup) = await StartWithBackups();
        await using var _s = simulation;
        simulation.DeleteRepo();
        await simulation.ResetProject();
        simulation.Hub.Restore(newBackup);
        (await simulation.Sync()).Status.Should().Be(SyncJobStatusEnum.ProjectIncompatible);
        (await simulation.RegenerateSnapshot()).Result.Should().BeOfType<Ok>();

        await simulation.ResetProject();
        simulation.Hub.Restore(oldBackup);

        (await simulation.Sync()).Status.Should().Be(SyncJobStatusEnum.ProjectIncompatible);
        (await simulation.GlossesInLite()).Should().Be(Synced);
    }

    [Fact]
    public async Task WhenTheLastCommitsAreUnknown_OnlyAnAdminCanGoOn_AndTheMessageSaysSo()
    {
        var (simulation, _, _) = await StartWithBackups();
        await using var _s = simulation;
        simulation.DeleteRepo();
        await simulation.ResetProject();

        var result = await simulation.Sync();
        result.Status.Should().Be(SyncJobStatusEnum.ProjectIncompatible);
        result.Error.Should().Contain("Lexbox admin").And.NotContain("Send/Receive", "that wouldn't help");

        (await simulation.RegenerateSnapshot()).Result.Should().BeOfType<Ok>();
        (await simulation.Sync()).Status.Should().Be(SyncJobStatusEnum.Success);
        (await simulation.GlossesEverywhere()).Should().AllBeEquivalentTo(Synced);
    }

    /// <summary>That version only deleted the repo, and left no record</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AResetByAnOlderVersion_IsNoticedByTheFirstSync(bool afterAHarmonySync)
    {
        var (simulation, oldBackup, _) = await StartWithBackups();
        await using var _s = simulation;
        simulation.DeleteRepo();
        // Such a version didn't write this either
        File.Delete(Path.Join(simulation.FwDataProject.ProjectsPath, "fw_sent_to_fieldworks.json"));
        simulation.Hub.Restore(oldBackup);
        if (afterAHarmonySync) (await simulation.Sync(onlyHarmony: true)).Status.Should().Be(SyncJobStatusEnum.SuccessHarmonyOnly);

        (await simulation.Sync()).Status.Should().Be(SyncJobStatusEnum.ProjectIncompatible);
        (await simulation.GlossesInLite()).Should().Be(Synced);

        (await simulation.RegenerateSnapshot()).Result.Should().BeOfType<Ok>();
        (await simulation.Sync()).Status.Should().Be(SyncJobStatusEnum.Success);
        // The next time that the repo is gone, nobody has reset the project
        simulation.DeleteRepo();
        (await simulation.Sync()).Status.Should().Be(SyncJobStatusEnum.Success);
    }

    [Fact]
    public async Task AHarmonySync_ComparesNoFilesWithAnOlderBackup()
    {
        var (simulation, oldBackup, newBackup) = await StartWithBackups();
        await using var _s = simulation;
        await simulation.ResetProject();
        simulation.Hub.Restore(oldBackup);
        var before = simulation.MediaSyncs;

        (await simulation.Sync(onlyHarmony: true)).Status.Should().Be(SyncJobStatusEnum.SuccessHarmonyOnly);
        (await simulation.Sync()).Status.Should().Be(SyncJobStatusEnum.ProjectIncompatible);
        simulation.MediaSyncs.Should().Be(before, "that would delete the newer files for everyone");

        simulation.Hub.SendFromFieldWorks(newBackup);
        (await simulation.Sync()).Status.Should().Be(SyncJobStatusEnum.Success);
        simulation.MediaSyncs.Should().BeGreaterThan(before);
    }

    [Theory]
    [InlineData(SendReceiveFault.AnswerLost, false)]
    // Neither project has the merge, so a file that is committed after the clone must not be taken for it
    [InlineData(SendReceiveFault.PushFails, true)]
    public async Task APendingMerge_IsKept_UntilTheRepoHasEverythingAgain(SendReceiveFault fault, bool hasOtherUncommittedFile)
    {
        await using var simulation = await template.StartSimulation();
        var oldBackup = simulation.Hub.Backup();
        await simulation.EditInLite("lite");
        simulation.EditInFieldWorks("fieldworks");
        simulation.Hub.NextFault = fault;
        (await simulation.Sync()).Status.Should().Be(SyncJobStatusEnum.SendReceiveFailed);
        var newBackup = simulation.Hub.Backup();
        await simulation.ResetProject();
        simulation.Hub.Restore(oldBackup);
        (await simulation.Sync()).Status.Should().Be(SyncJobStatusEnum.ProjectIncompatible);
        await simulation.EditInLite("newer");

        simulation.Hub.SendFromFieldWorks(newBackup);
        simulation.Hub.HasOtherUncommittedFile = hasOtherUncommittedFile;

        (await simulation.Sync()).Status.Should().Be(SyncJobStatusEnum.Success);
        (await simulation.GlossesEverywhere()).Should().AllBeEquivalentTo(new SyncSimulation.Glosses("newer", "fieldworks"));
    }
}
