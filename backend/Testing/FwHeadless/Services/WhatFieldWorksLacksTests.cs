using FwHeadless.Routes;
using FwHeadless.Services;
using FwLiteProjectSync;
using LcmCrdt;
using LcmCrdt.Project;
using LexCore.Entities;
using LexCore.Sync;
using LexData;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using MiniLcm;
using MiniLcm.Models;
using SIL.Harmony.Config;
using SIL.Harmony.Core;

namespace Testing.FwHeadless.Services;

/// <summary>
/// The sync status says how many commits FieldWorks lacks. FwHeadless itself gets them long before that,
/// because the <see cref="HarmonySyncScheduler"/> fetches them without a merge.
/// </summary>
public class WhatFieldWorksLacksTests : IAsyncLifetime
{
    private static readonly Guid Alice = Guid.NewGuid();
    private static readonly Guid Bob = Guid.NewGuid();
    private readonly SyncWorkerTestHarness _h = new();
    private readonly LexBoxDbContext _lexbox;
    private readonly ServiceProvider _crdtServices;
    private bool _lexboxIsDown;

    private string CrdtFile => _h.Config.GetCrdtFile(_h.ProjectCode, _h.ProjectId);
    private string SnapshotFile => Path.Join(_h.ProjectFolder, "fw_snapshot.json");

    public WhatFieldWorksLacksTests()
    {
        _lexbox = new(new DbContextOptionsBuilder<LexBoxDbContext>()
            .UseSqlite(SqliteLexBoxDb.ConnectionString(Path.Join(_h.Config.ProjectStorageRoot, "lexbox.sqlite"))).Options, [SqliteLexBoxDb.Model]);
        _crdtServices = new ServiceCollection().AddSingleton<IConfiguration>(new ConfigurationBuilder().Build()).AddLogging().AddLcmCrdtClientCore().BuildServiceProvider();
        _h.OnHarmonySync = SyncHarmony;
        _h.SyncJobStatusMock.Setup(s => s.SyncStatus(_h.ProjectId)).Returns(SyncJobStatus.NotRunning);
    }

    public async Task InitializeAsync()
    {
        await _lexbox.Database.EnsureCreatedAsync();
        _lexbox.Projects.Add(new Project
        {
            Id = _h.ProjectId, Code = _h.ProjectCode, Name = "test", Description = null, Type = ProjectType.FLEx, RetentionPolicy = RetentionPolicy.Dev,
            IsConfidential = null, LastCommit = null, Organizations = [], Users = []
        });
        await _lexbox.SaveChangesAsync();
    }

    public async Task DisposeAsync()
    {
        await _lexbox.DisposeAsync();
        await _crdtServices.DisposeAsync();
        SqliteConnection.ClearAllPools();
        _h.Dispose();
    }

    private async Task<int> Pending()
    {
        var result = await MergeRoutes.GetMergeStatus(
            new ProjectContextFromIdService(Options.Create(_h.Config), _h.ProjectLookupMock.Object, _crdtServices.GetRequiredService<ProjectDataCache>()),
            _h.ProjectLookupMock.Object,
            _h.SendReceiveMock.Object,
            Options.Create(_h.Config),
            _h.SyncJobStatusMock.Object,
            _crdtServices.GetRequiredService<IOptions<HarmonyConfig>>(),
            _lexbox,
            new SyncHostedService(null!, NullLogger<SyncHostedService>.Instance, new MemoryCache(new MemoryCacheOptions())),
            _h.ProjectId);
        var status = result.Result.Should().BeOfType<Ok<ProjectSyncStatus>>().Which.Value!;
        status.status.Should().Be(ProjectSyncStatusEnum.ReadyToSync);
        return status.PendingCrdtChanges;
    }

    private async Task<SyncJobStatusEnum> Merge(params string[] fromFieldWorks)
    {
        _h.OnMerge = api => Create(api, fromFieldWorks);
        return (await _h.RunAsync(new SyncResult(fromFieldWorks.Length, 1))).Status;
    }

    private static async Task Create(IMiniLcmApi api, params string[] names)
    {
        foreach (var name in names) await api.CreatePartOfSpeech(new PartOfSpeech { Id = Guid.NewGuid(), Name = { ["en"] = name } });
    }

    /// <summary>Someone's app sends an edit to Lexbox</summary>
    private async Task Edit(Guid client, DateTimeOffset? date = null)
    {
        _lexbox.Add(new ServerCommit(Guid.NewGuid())
        {
            ProjectId = _h.ProjectId, ClientId = client, HybridDateTime = new HybridDateTime(date ?? DateTimeOffset.UtcNow, 0)
        });
        await _lexbox.SaveChangesAsync();
    }

    /// <summary>What a Harmony sync does: both sides then have the same commits</summary>
    private async Task SyncHarmony()
    {
        if (_lexboxIsDown) throw new HttpRequestException("Lexbox is down");
        var onServer = await _lexbox.Set<ServerCommit>().AsNoTracking().Where(c => c.ProjectId == _h.ProjectId).ToDictionaryAsync(c => c.Id);
        var local = await LocalCommitIds();
        foreach (var commit in onServer.Values.Where(c => !local.ContainsKey(c.Id))) await AddLocally(commit);
        foreach (var (id, (client, date)) in local.Where(c => !onServer.ContainsKey(c.Key)))
        {
            _lexbox.Add(new ServerCommit(id) { ProjectId = _h.ProjectId, ClientId = client, HybridDateTime = new HybridDateTime(date, 0) });
        }
        await _lexbox.SaveChangesAsync();
    }

    private async Task<SqliteConnection> OpenCrdtFile()
    {
        var connection = new SqliteConnection($"Data Source={CrdtFile};Pooling=False");
        await connection.OpenAsync();
        return connection;
    }

    private async Task<Dictionary<Guid, (Guid Client, DateTimeOffset Date)>> LocalCommitIds()
    {
        await using var connection = await OpenCrdtFile();
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT Id, ClientId, DateTime FROM Commits";
        await using var reader = await command.ExecuteReaderAsync();
        var commits = new Dictionary<Guid, (Guid, DateTimeOffset)>();
        while (await reader.ReadAsync())
            commits.Add(reader.GetGuid(0), (reader.GetGuid(1), new DateTimeOffset(DateTime.SpecifyKind(reader.GetDateTime(2), DateTimeKind.Utc))));
        return commits;
    }

    private async Task AddLocally(ServerCommit commit)
    {
        await using var connection = await OpenCrdtFile();
        await using var command = connection.CreateCommand();
        command.CommandText = "INSERT INTO Commits (Id, ClientId, Counter, DateTime, Metadata, IsSnapshotCheckpoint) VALUES ($id, $client, 0, $date, '{}', 0)";
        command.Parameters.AddWithValue("$id", commit.Id);
        command.Parameters.AddWithValue("$client", commit.ClientId);
        command.Parameters.AddWithValue("$date", commit.DateTime.UtcDateTime);
        await command.ExecuteNonQueryAsync();
    }

    [Fact]
    public async Task AnEditThatOnlyFwHeadlessHasIsPending()
    {
        await Merge();
        await Edit(Alice);
        (await Pending()).Should().Be(1);

        await SyncHarmony();

        (await Pending()).Should().Be(1);
    }

    [Fact]
    public async Task NothingIsPendingAfterAMergeThatTookEditsAndWroteSome()
    {
        await Merge();
        await Edit(Alice);
        await SyncHarmony();
        await Edit(Bob);

        (await Merge("one", "two")).Should().Be(SyncJobStatusEnum.Success);

        (await Pending()).Should().Be(0);
    }

    [Fact]
    public async Task AnEditThatArrivesDuringAMergeIsPending()
    {
        await Merge();
        _h.OnMerge = async api =>
        {
            await Edit(Alice);
            // one that had started before the merge
            await SyncHarmony();
            await Edit(Bob);
            await Create(api, "one");
        };

        await _h.RunAsync(new SyncResult(1, 1));

        (await Pending()).Should().Be(2);
    }

    /// <summary>It has the same client id as the merge</summary>
    [Fact]
    public async Task AnEditThroughFwHeadlessApiDuringAMergeIsPending()
    {
        await Merge();
        _h.OnMerge = async api =>
        {
            await Create(api, "from FieldWorks");
            Task fromApi;
            using (ExecutionContext.SuppressFlow()) fromApi = Task.Run(() => Create(api, "from the API"));
            await fromApi;
        };

        await _h.RunAsync(new SyncResult(1, 1));

        (await Pending()).Should().Be(1);
    }

    [Fact]
    public async Task AnEditThatIsOlderThanTheMergeIsPending()
    {
        await Edit(Alice);
        await Merge();
        await Edit(Alice, DateTimeOffset.UtcNow.AddYears(-1));
        await Edit(Bob, DateTimeOffset.UtcNow.AddYears(-1));

        await SyncHarmony();

        (await Pending()).Should().Be(2);
    }

    [Theory]
    [InlineData("Some error occurred")]
    [InlineData("Rolling back... validation failed")]
    public async Task EditsStayPendingWhenTheyCouldNotBeSent(string output)
    {
        await Merge();
        await Edit(Alice);
        _h.SetSendReceiveResults(new SendReceiveHelpers.LfMergeBridgeResult("success"),
            new SendReceiveHelpers.LfMergeBridgeResult(output, ProgressHelper.CreateErrorProgress()));

        (await Merge()).Should().NotBe(SyncJobStatusEnum.Success);

        (await Pending()).Should().Be(1);
    }

    [Fact]
    public async Task EditsStayPendingWhenTheMergeIsRefused()
    {
        await Merge();
        await Edit(Alice);
        _h.SetSyncBlockedInfo(new SyncBlockedInfo { IsBlocked = true });

        (await Merge()).Should().Be(SyncJobStatusEnum.SyncBlocked);
        await SyncHarmony();

        (await Pending()).Should().Be(1);
    }

    /// <summary>FieldWorks' own commits that Lexbox lacks mustn't make up for edits that FieldWorks lacks</summary>
    [Fact]
    public async Task AnEditIsPendingAlthoughTheLastMergeWasNotUploaded()
    {
        await Merge();
        _h.OnMerge = async api =>
        {
            await Create(api, "one", "two");
            _lexboxIsDown = true;
        };
        await FluentActions.Awaiting(() => _h.RunAsync(new SyncResult(2, 1))).Should().ThrowAsync<HttpRequestException>();
        _lexboxIsDown = false;
        (await Pending()).Should().Be(0);

        await Edit(Alice);

        (await Pending()).Should().Be(1);
        await SyncHarmony();
        (await Pending()).Should().Be(1);
    }
}
