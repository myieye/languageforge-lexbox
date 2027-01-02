using FluentAssertions;
using LexBoxApi.Services;
using LexCore.Entities;
using LexData;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using SIL.Harmony.Core;
using Testing.Fixtures;

namespace Testing.LexCore.Services;

/// <summary>
/// Phones update late, so clients with the released Harmony sync through a server that has the new one and the other
/// way round. A gap (a commit written at or before a head that was already sent) must reach everyone, and its repair
/// must stay small and stop once it is done.
/// </summary>
[Collection(nameof(TestingServicesFixture))]
[Trait("Category", "RequiresDb")]
public class HarmonyMixedVersionTests
{
    private static readonly DateTimeOffset Start = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
    private readonly CrdtCommitService _crdtCommitService;
    private readonly LexBoxDbContext _dbContext;

    public HarmonyMixedVersionTests(TestingServicesFixture testing)
    {
        var serviceProvider = testing.ConfigureServices(collection => collection.AddSingleton<CrdtCommitService>());
        _crdtCommitService = serviceProvider.GetRequiredService<CrdtCommitService>();
        _dbContext = serviceProvider.GetRequiredService<LexBoxDbContext>();
    }

    private interface IPeer
    {
        Task<SyncState> GetState();
        Task<ServerCommit[]> GetMissing(SyncState localState, SyncState remoteState);
        /// <returns>how many were new</returns>
        Task<int> Add(ServerCommit[] commits);
    }

    private class InMemoryPeer(bool updated) : IPeer
    {
        public List<ServerCommit> Commits { get; } = [];

        public async Task<SyncState> GetState() => new(await QueryHelpers.BuildSyncState(
            Commits.Select(c => new SimpleCommit(c.ClientId, c.Id, c.DateTime)).ToAsyncEnumerable()));

        public Task<ServerCommit[]> GetMissing(SyncState localState, SyncState remoteState) => Task.FromResult(updated
            ? [.. Commits.GetCommitsMissingFromRemote<ServerCommit, ServerJsonChange>(localState, remoteState)]
            : MissingInReleasedVersion(localState, remoteState).ToArray());

        //what QueryHelpers.GetCommitsMissingFromRemote did before it looked for gaps
        private IEnumerable<ServerCommit> MissingInReleasedVersion(SyncState localState, SyncState remoteState)
        {
            foreach (var local in localState.ClientStates)
            {
                var commits = Commits.Where(c => c.ClientId == local.ClientId);
                var remote = remoteState.GetClientState(local.ClientId);
                if (remote is not null)
                {
                    if (local.MaxTimestamp > remote.MaxTimestamp)
                        commits = commits.Where(c => c.DateTime.ToUnixTimeMilliseconds() > remote.MaxTimestamp);
                    else if (local == remote || local.CommitCount < remote.CommitCount) continue;
                }
                foreach (var commit in commits) yield return commit;
            }
        }

        public Task<int> Add(ServerCommit[] commits)
        {
            var newCommits = commits.ExceptBy(Commits.Select(c => c.Id), c => c.Id).ToArray();
            Commits.AddRange(newCommits);
            return Task.FromResult(newCommits.Length);
        }
    }

    private class RealServer(CrdtCommitService service, Guid projectId) : IPeer
    {
        public Task<SyncState> GetState() => service.GetSyncState(projectId);

        public async Task<ServerCommit[]> GetMissing(SyncState localState, SyncState remoteState)
        {
            var missing = await service.GetMissingCommits(projectId, localState, remoteState).ToArrayAsync();
            var count = await service.ApproximatelyCountMissingCommits(projectId, localState, remoteState);
            count.Should().Be(missing.Length, "the pending count must match what is sent");
            return missing;
        }

        public Task<int> Add(ServerCommit[] commits) => service.AddCommits(projectId, commits.ToAsyncEnumerable());
    }

    private record Sent(int Down, int Up, int NewOnServer = 0);

    //the same steps as Harmony's SyncService.SyncWith
    private static async Task<Sent> Sync(IPeer client, IPeer server)
    {
        var clientState = await client.GetState();
        var serverState = await server.GetState();
        var down = await server.GetMissing(serverState, clientState);
        var up = await client.GetMissing(await client.GetState(), serverState);
        await client.Add(down);
        return new Sent(down.Length, up.Length, await server.Add(up));
    }

    private static ServerCommit NewCommit(Guid clientId, DateTimeOffset dateTime, Guid? id = null, long counter = 0) => new(id ?? Guid.NewGuid())
    {
        ClientId = clientId,
        HybridDateTime = new HybridDateTime(dateTime, counter),
        ProjectId = Guid.Empty,
        Metadata = new CommitMetadata(),
        ChangeEntities = []
    };

    private async Task<IPeer> CreateServer(bool updated)
    {
        if (!updated) return new InMemoryPeer(updated: false);
        var projectId = Guid.NewGuid();
        _dbContext.Projects.Add(new Project
        {
            Id = projectId,
            Code = $"mixed-versions-{projectId:N}",
            Name = "Mixed versions",
            RetentionPolicy = RetentionPolicy.Test,
            Type = ProjectType.FLEx,
            IsConfidential = false,
            Users = [],
            Organizations = [],
            LastCommit = null
        });
        await _dbContext.SaveChangesAsync();
        return new RealServer(_crdtCommitService, projectId);
    }

    public static IEnumerable<object[]> AllVersions =>
        from writer in new[] { false, true }
        from server in new[] { false, true }
        from reader in new[] { false, true }
        select new object[] { writer, server, reader };

    private static readonly Sent Nothing = new(0, 0);

    [Theory]
    [MemberData(nameof(AllVersions))]
    public async Task AGapReachesEveryone_ThenNothingIsSentAgain(bool writerUpdated, bool serverUpdated, bool readerUpdated)
    {
        var clientId = Guid.NewGuid();
        var writer = new InMemoryPeer(writerUpdated);
        var reader = new InMemoryPeer(readerUpdated);
        var server = await CreateServer(serverUpdated);
        await writer.Add([NewCommit(clientId, Start)]);
        await Sync(writer, server);
        await Sync(reader, server);
        await writer.Add([NewCommit(clientId, Start.AddSeconds(-5)), NewCommit(clientId, Start.AddSeconds(1))]);

        //a side without the new version repairs a gap only once the heads are the same again, so one sync later
        var syncsNeeded = writerUpdated && serverUpdated ? 1 : 2;
        for (var i = 0; i < syncsNeeded; i++)
        {
            await Sync(writer, server);
            await Sync(reader, server);
        }

        (await server.GetState()).ClientStates.Should().Equal((await writer.GetState()).ClientStates);
        reader.Commits.Should().BeEquivalentTo(writer.Commits, o => o.Including(c => c.Id));
        (await Sync(writer, server)).Should().Be(Nothing);
        (await Sync(reader, server)).Should().Be(Nothing);
    }

    /// <summary>While a clock is behind the newest commit, Harmony repeats that commit's time with a higher counter</summary>
    [Theory]
    [MemberData(nameof(AllVersions))]
    public async Task CommitsThatShareATimeAfterAClockWasCorrected_ReachAReaderThatHasTheFirst(bool writerUpdated, bool serverUpdated, bool readerUpdated)
    {
        var clientId = Guid.NewGuid();
        var writer = new InMemoryPeer(writerUpdated);
        var reader = new InMemoryPeer(readerUpdated);
        var server = await CreateServer(serverUpdated);
        await writer.Add([NewCommit(clientId, Start)]);
        await Sync(writer, server);
        await Sync(reader, server);
        await writer.Add([NewCommit(clientId, Start, counter: 1)]);
        await Sync(writer, server);
        await writer.Add([NewCommit(clientId, Start, counter: 2), NewCommit(clientId, Start.AddSeconds(1))]);
        await Sync(writer, server);
        if (!writerUpdated) await Sync(writer, server);

        await Sync(reader, server);

        var sent = (await server.GetState()).ClientStates;
        sent.Should().Equal((await writer.GetState()).ClientStates);
        if (serverUpdated) (await reader.GetState()).ClientStates.Should().Equal(sent, "the reader can't apply the last one without the others");
        await Sync(reader, server);
        (await reader.GetState()).ClientStates.Should().Equal(sent);
        (await Sync(writer, server)).Should().Be(Nothing);
        (await Sync(reader, server)).Should().Be(Nothing);
    }

    [Theory]
    [MemberData(nameof(AllVersions))]
    public async Task WhileTheWriterKeepsWriting_OnlyTheMissingCommitIsSentAgain(bool writerUpdated, bool serverUpdated, bool readerUpdated)
    {
        var clientId = Guid.NewGuid();
        var writer = new InMemoryPeer(writerUpdated);
        var reader = new InMemoryPeer(readerUpdated);
        var server = await CreateServer(serverUpdated);
        await writer.Add([.. Enumerable.Range(-10, 11).Select(i => NewCommit(clientId, Start.AddSeconds(i)))]);
        await Sync(writer, server);
        await Sync(reader, server);
        await writer.Add([NewCommit(clientId, Start.AddMinutes(-1))]);

        var up = new List<int>();
        var down = new List<int>();
        for (var i = 1; i <= 4; i++)
        {
            await writer.Add([NewCommit(clientId, Start.AddSeconds(i))]);
            up.Add((await Sync(writer, server)).Up);
            down.Add((await Sync(reader, server)).Down);
        }

        //the one in the gap and the new one
        up.Should().Equal(writerUpdated ? [2, 1, 1, 1] : [1, 1, 1, 1]);
        down.Should().Equal(writerUpdated && serverUpdated ? [2, 1, 1, 1] : [1, 1, 1, 1]);
    }

    /// <summary>a client restored from a backup lacks commits it once sent, so both sides hold some that the other lacks</summary>
    [Theory]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task ARestoredClient_StopsSendingItsHistory_AfterASyncWithoutNewCommits(bool clientUpdated, bool serverUpdated)
    {
        var clientId = Guid.NewGuid();
        var server = await CreateServer(serverUpdated);
        var client = new InMemoryPeer(clientUpdated);
        await client.Add([NewCommit(clientId, Start)]);
        await Sync(client, server);
        await server.Add([NewCommit(clientId, Start.AddSeconds(1))]);

        for (var i = 1; i <= 3; i++)
        {
            await client.Add([NewCommit(clientId, Start.AddMinutes(i)), NewCommit(clientId, Start.AddMinutes(i).AddSeconds(1))]);
            var sent = await Sync(client, server);
            //more new commits than it lacks, so the server can't tell that it lacks one
            sent.Should().Be(new Sent(Down: 0, Up: clientUpdated ? client.Commits.Count : 2, NewOnServer: 2));
        }

        await Sync(client, server);
        (await server.GetState()).ClientStates.Should().Equal((await client.GetState()).ClientStates);
        client.Commits.Should().HaveCount(8);
        (await Sync(client, server)).Should().Be(Nothing);
    }

    /// <summary>
    /// Some projects hold one commit id under a different client id on each side. The server skips ids it has, so the two
    /// never agree. An updated side sends that one commit on every sync, a released one the whole history on syncs without
    /// new commits. Nothing is stored or announced for it.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AnIdUnderTwoClientIds_CostsOneCommitAndNeverCountsAsNew(bool clientUpdated)
    {
        var clientId = Guid.NewGuid();
        var sharedId = Guid.NewGuid();
        var server = await CreateServer(updated: true);
        var client = new InMemoryPeer(clientUpdated);
        var otherClientId = Guid.NewGuid();
        await server.Add([NewCommit(otherClientId, Start, sharedId),
            .. Enumerable.Range(1, 20).Select(i => NewCommit(otherClientId, Start.AddSeconds(i)))]);
        await client.Add([NewCommit(clientId, Start, sharedId),
            .. Enumerable.Range(1, 20).Select(i => NewCommit(clientId, Start.AddSeconds(i)))]);
        await Sync(client, server);

        (await Sync(client, server)).Should().Be(new Sent(Down: 1, Up: clientUpdated ? 1 : 21, NewOnServer: 0));

        await client.Add([NewCommit(clientId, Start.AddMinutes(1))]);
        (await Sync(client, server)).Should().Be(new Sent(Down: 1, Up: clientUpdated ? 2 : 1, NewOnServer: 1));
    }

    /// <summary>more ids than one query asks for, in the order the client applies them</summary>
    [Fact]
    public async Task ALongRunOfMissingCommits_IsSentInOrderWithoutTheRest()
    {
        var clientId = Guid.NewGuid();
        var server = await CreateServer(updated: true);
        ServerCommit[] commits = [.. Enumerable.Range(0, 3000).Select(i => NewCommit(clientId, Start.AddSeconds(i)))];
        await server.Add(commits);
        var reader = new InMemoryPeer(updated: true);
        await reader.Add([.. commits[..700], .. commits[1901..2900]]);

        var sent = await server.GetMissing(await server.GetState(), await reader.GetState());

        sent.Select(c => c.Id).Should().Equal([.. commits[700..1901].Select(c => c.Id), .. commits[2900..].Select(c => c.Id)]);
    }

    /// <summary>clients that aren't updated give commits tenths of a microsecond, which Postgres cuts off</summary>
    [Fact]
    public async Task TimesThatPostgresShortens_AreNotTakenForAGap()
    {
        var clientId = Guid.NewGuid();
        var server = await CreateServer(updated: true);
        var client = new InMemoryPeer(updated: true);
        await client.Add([NewCommit(clientId, Start.AddTicks(9_999)), NewCommit(clientId, Start.AddMilliseconds(1).AddTicks(9_996))]);
        await Sync(client, server);
        (await Sync(client, server)).Should().Be(Nothing);

        await client.Add([NewCommit(clientId, Start.AddMilliseconds(2).AddTicks(9_999))]);
        (await Sync(client, server)).Should().Be(new Sent(Down: 0, Up: 1, NewOnServer: 1));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task RandomHistories_OfOldAndNewClients_ReachEveryoneAndThenStaySilent(bool serverUpdated)
    {
        for (var seed = 0; seed < 30; seed++)
        {
            var random = new Random(seed);
            var server = await CreateServer(serverUpdated);
            //two devices share a client id, as after copying a project folder
            var shared = Guid.NewGuid();
            Guid[] clientIds = [shared, shared, Guid.NewGuid(), Guid.NewGuid()];
            InMemoryPeer[] clients = [.. clientIds.Select(_ => new InMemoryPeer(updated: random.Next(2) == 0))];
            var written = new HashSet<Guid>();
            for (var step = 0; step < 60; step++)
            {
                var i = random.Next(clients.Length);
                if (random.Next(3) == 0)
                {
                    await Sync(clients[i], server);
                    continue;
                }
                //often at or before a commit that was already sent
                var commit = NewCommit(clientIds[i], Start.AddMilliseconds(step * 10 + random.Next(-100, 20)));
                written.Add(commit.Id);
                await clients[i].Add([commit]);
            }

            var rounds = 0;
            var quiet = false;
            while (!quiet && rounds++ < 6)
            {
                quiet = true;
                foreach (var client in clients) quiet &= await Sync(client, server) == Nothing;
            }

            quiet.Should().BeTrue("seed {0} must stop sending", seed);
            foreach (var client in clients) client.Commits.Select(c => c.Id).Should().BeEquivalentTo(written, "seed {0}", seed);
            (await server.GetState()).ClientStates.Sum(c => c.CommitCount).Should().Be(written.Count);
        }
    }
}
