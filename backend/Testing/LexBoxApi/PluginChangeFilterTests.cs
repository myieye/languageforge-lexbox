using System.Text.Json;
using FluentAssertions;
using LexBoxApi.Services;
using LexCore.Sync;
using Microsoft.Extensions.Logging.Abstractions;
using SIL.Harmony.Core;

namespace Testing.LexBoxApi;

public class PluginChangeFilterTests
{
    private static readonly Guid PusherId = Guid.NewGuid();
    private const string EntryChange = "CreateEntryChange";

    private static ServerCommit Commit(string? authorId, params string[] changeTypes)
    {
        var commitId = Guid.NewGuid();
        return new ServerCommit(commitId)
        {
            ClientId = Guid.NewGuid(),
            HybridDateTime = new HybridDateTime(DateTimeOffset.UtcNow, 0),
            Metadata = new CommitMetadata { AuthorId = authorId },
            ChangeEntities = changeTypes.Select((type, index) => new ChangeEntity<ServerJsonChange>
            {
                Index = index,
                CommitId = commitId,
                EntityId = Guid.NewGuid(),
                Change = new() { Type = type, ExtensionData = new Dictionary<string, JsonElement>() }
            }).ToList()
        };
    }

    private static async Task<ServerCommit[]> Filter(params ServerCommit[] commits)
    {
        return await PluginChangeFilter
            .RemovePluginChanges(commits.ToAsyncEnumerable(), Guid.NewGuid(), PusherId, NullLogger.Instance)
            .ToArrayAsync();
    }

    [Fact]
    public async Task CommitsWithoutPluginChangesPassThrough()
    {
        var relayed = Commit(Guid.NewGuid().ToString(), EntryChange);
        var own = Commit(PusherId.ToString(), EntryChange);

        var result = await Filter(relayed, own);

        result.Should().Equal(relayed, own);
        result.Should().AllSatisfy(c => c.ChangeEntities.Should().ContainSingle());
    }

    [Theory]
    [InlineData(PluginChangeTypes.Create)]
    [InlineData(PluginChangeTypes.Edit)]
    [InlineData(PluginChangeTypes.Delete)]
    public async Task PushersOwnCommitIsKeptWithoutItsPluginChanges(string pluginChange)
    {
        var commit = Commit(PusherId.ToString(), EntryChange, pluginChange);

        var result = await Filter(commit);

        result.Should().ContainSingle().Which.Id.Should().Be(commit.Id);
        result[0].ChangeEntities.Select(c => c.Change.Type).Should().Equal(EntryChange);
    }

    [Fact]
    public async Task PushersOwnPluginOnlyCommitIsKeptEmpty()
    {
        var commit = Commit(PusherId.ToString(), PluginChangeTypes.Create);

        var result = await Filter(commit);

        result.Should().ContainSingle().Which.ChangeEntities.Should().BeEmpty();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("anonymous:device")]
    [InlineData("2f6a7d4e-5b1c-4c8e-9a3f-1d2e3f4a5b6c")]
    public async Task CommitPassedOnForSomeoneElseIsLeftOut(string? authorId)
    {
        var relayed = Commit(authorId, EntryChange, PluginChangeTypes.Create);
        var other = Commit(authorId, EntryChange);

        var result = await Filter(relayed, other);

        result.Should().Equal(other);
    }
}
