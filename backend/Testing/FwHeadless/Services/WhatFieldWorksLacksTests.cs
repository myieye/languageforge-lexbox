using FwHeadless.Routes;
using FwHeadless.Services;
using LcmCrdt;
using LcmCrdt.Project;
using LexCore.Entities;
using LexCore.Sync;
using LexData;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Moq;
using SIL.Harmony.Config;
using SIL.Harmony.Core;

namespace Testing.FwHeadless.Services;

/// <summary>
/// The sync status says how many commits FieldWorks lacks. FwHeadless itself gets them long before that,
/// because the <see cref="HarmonySyncScheduler"/> fetches them without a merge. With the real merge.
/// </summary>
public class WhatFieldWorksLacksTests(SyncSimulationTemplate template) : IClassFixture<SyncSimulationTemplate>
{
    private static string RecordFile(SyncSimulation simulation) => Path.Join(simulation.FwDataProject.ProjectsPath, "fw_sent_to_fieldworks.json");

    /// <summary>What the real route says</summary>
    /// <summary>The gloss, and the same text in a custom field</summary>
    private const int CommitsPerEdit = 2;

    private static async Task<int> Pending(SyncSimulation simulation)
    {
        var file = Path.Join(simulation.Config.ProjectStorageRoot, $"status-{Guid.NewGuid():N}.db");
        await using var lexbox = new LexBoxDbContext(
            new DbContextOptionsBuilder<LexBoxDbContext>().UseSqlite(SqliteLexBoxDb.ConnectionString(file)).Options, [SqliteLexBoxDb.Model]);
        await lexbox.Database.EnsureCreatedAsync();
        lexbox.Projects.Add(new Project
        {
            Id = simulation.ProjectId, Code = "test-project", Name = "test", Description = null, Type = ProjectType.FLEx, RetentionPolicy = RetentionPolicy.Dev,
            IsConfidential = null, LastCommit = null, Organizations = [], Users = []
        });
        foreach (var commit in await simulation.CommitsInLexbox())
            lexbox.Add(new ServerCommit(commit.Id) { ProjectId = simulation.ProjectId, ClientId = commit.ClientId, HybridDateTime = commit.HybridDateTime });
        await lexbox.SaveChangesAsync();

        await using var services = new ServiceCollection().AddSingleton<IConfiguration>(new ConfigurationBuilder().Build()).AddLogging()
            .AddLcmCrdtClientCore().BuildServiceProvider();
        var lookup = Mock.Of<IProjectLookupService>(s => s.GetProjectCode(simulation.ProjectId) == ValueTask.FromResult<string?>("test-project"));
        var config = Options.Create(simulation.Config);
        var result = await MergeRoutes.GetMergeStatus(
            new ProjectContextFromIdService(config, lookup, services.GetRequiredService<ProjectDataCache>()),
            lookup,
            simulation.Hub,
            config,
            Mock.Of<ISyncJobStatusService>(s => s.SyncStatus(simulation.ProjectId) == SyncJobStatus.NotRunning),
            services.GetRequiredService<IOptions<HarmonyConfig>>(),
            lexbox,
            simulation.SyncHostedService,
            simulation.ProjectId);
        return result.Result.Should().BeOfType<Ok<ProjectSyncStatus>>().Which.Value!.PendingCrdtChanges;
    }

    [Fact]
    public async Task AnEditThatOnlyFwHeadlessHasIsPendingUntilTheMerge()
    {
        await using var simulation = await template.StartSimulation();
        (await Pending(simulation)).Should().Be(0);
        await simulation.EditInLite("one");
        (await Pending(simulation)).Should().Be(CommitsPerEdit);

        await simulation.Sync(onlyHarmony: true);
        (await Pending(simulation)).Should().Be(CommitsPerEdit);

        simulation.EditInFieldWorks("fieldworks");
        (await simulation.Sync()).Status.Should().Be(SyncJobStatusEnum.Success);
        (await Pending(simulation)).Should().Be(0);
    }

    [Fact]
    public async Task EditsThatArriveDuringAMergeArePending()
    {
        await using var simulation = await template.StartSimulation();
        simulation.EditInFieldWorks("fieldworks");
        simulation.DuringNextMerge = async () =>
        {
            await simulation.EditInLite("one");
            // through the API of FwHeadless, or by a Harmony sync that had started before
            await simulation.EditOnServer("two");
        };

        await simulation.Sync();
        (await Pending(simulation)).Should().Be(2 * CommitsPerEdit);

        await simulation.Sync();
        (await Pending(simulation)).Should().Be(0);
    }

    public static TheoryData<SendReceiveFault> Faults => new(Enum.GetValues<SendReceiveFault>());
    public static TheoryData<CrashPoint> CrashPoints => new(Enum.GetValues<CrashPoint>());

    [Theory]
    [MemberData(nameof(Faults))]
    public Task EditsStayPendingWhenSendReceiveFails(SendReceiveFault fault) => EditsStayPending(fault, null);

    [Theory]
    [MemberData(nameof(CrashPoints))]
    public Task EditsStayPendingWhenFwHeadlessIsKilled(CrashPoint crash) => EditsStayPending(null, crash);

    private async Task EditsStayPending(SendReceiveFault? fault, CrashPoint? crash)
    {
        await using var simulation = await template.StartSimulation();
        await simulation.EditInLite("one");
        // so that hg has something to merge
        simulation.Hub.BeforeNextSend = () => simulation.EditInFieldWorks("fieldworks");
        simulation.Hub.NextFault = fault;
        simulation.NextCrash = crash;

        (await simulation.SyncUnlessKilled())?.Status.Should().NotBe(SyncJobStatusEnum.Success);

        // killed at its very end, the merge is finished
        var isFinished = crash is CrashPoint.AfterReplacingTheSnapshot;
        if (isFinished) (await Pending(simulation)).Should().Be(0);
        else (await Pending(simulation)).Should().BePositive();

        await simulation.EditInLite("two");
        await simulation.Sync(onlyHarmony: true);
        if (isFinished) (await Pending(simulation)).Should().Be(CommitsPerEdit);
        else (await Pending(simulation)).Should().BeGreaterThan(1);

        (await simulation.Sync()).Status.Should().Be(SyncJobStatusEnum.Success);
        (await simulation.Sync()).Status.Should().Be(SyncJobStatusEnum.Success);
        (await Pending(simulation)).Should().Be(0);
    }

    /// <summary>FieldWorks' own commits that Lexbox lacks mustn't make up for edits that FieldWorks lacks</summary>
    [Fact]
    public async Task AnEditIsPendingAlthoughTheLastMergeWasNotUploaded()
    {
        await using var simulation = await template.StartSimulation();
        simulation.EditInFieldWorks("fieldworks");
        simulation.DuringNextMerge = () =>
        {
            simulation.LexboxIsDown = true;
            return Task.CompletedTask;
        };
        (await simulation.Sync()).Status.Should().Be(SyncJobStatusEnum.CrdtSyncFailed);
        simulation.LexboxIsDown = false;
        (await Pending(simulation)).Should().Be(0);

        await simulation.EditInLite("one");

        (await Pending(simulation)).Should().Be(CommitsPerEdit);
    }

    [Fact]
    public async Task ANewSnapshotKeepsASentMergeInTheRecord()
    {
        await using var simulation = await template.StartSimulation();
        await simulation.EditInLite("one");
        simulation.EditInFieldWorks("fieldworks");
        simulation.NextCrash = CrashPoint.BeforeUpload;
        (await simulation.SyncUnlessKilled()).Should().BeNull();

        // at the last commit, which is the edit
        (await simulation.RegenerateSnapshot(discardPendingMerge: true, preserveAllFieldWorksCommits: true)).Result.Should().BeOfType<Ok>();

        (await Pending(simulation)).Should().Be(0);
        await simulation.EditInLite("two");
        (await Pending(simulation)).Should().Be(CommitsPerEdit);
    }

    /// <summary>Projects that were merged by an older version have only the snapshot</summary>
    [Fact]
    public async Task WithoutARecordEditsSinceTheLastMergeArePending()
    {
        await using var simulation = await template.StartSimulation();
        simulation.EditInFieldWorks("fieldworks");
        await simulation.Sync();
        File.Delete(RecordFile(simulation));
        (await Pending(simulation)).Should().Be(0);

        await simulation.EditInLite("one");
        await simulation.Sync(onlyHarmony: true);

        (await Pending(simulation)).Should().Be(CommitsPerEdit);
    }

    /// <summary>For example a first merge that was stopped, or a project of which only the commits were restored</summary>
    [Fact]
    public async Task EverythingIsPendingBeforeAMergeIsFinished()
    {
        await using var simulation = await template.StartSimulation();
        await simulation.EditInLite("one");
        File.Delete(RecordFile(simulation));
        File.Delete(simulation.SnapshotPath);

        (await Pending(simulation)).Should().Be((await simulation.CommitsInLexbox()).Length);
        (await simulation.Sync(onlyHarmony: true)).Status.Should().Be(SyncJobStatusEnum.SuccessHarmonyOnly);
        (await Pending(simulation)).Should().Be((await simulation.CommitsInLexbox()).Length);
    }
}
