using System.Text.Json;
using FluentAssertions;
using LexBoxApi.Services;
using LexCore.Sync;
using SIL.Harmony.Core;

namespace Testing.LexBoxApi;

public class PluginChangeFilterTests
{
    private const string EntryChange = "CreateEntryChange";
    private readonly HashSet<Guid> _pluginFileIds = [];
    private bool _pusherManagesProject;
    private int _pluginFileLookups;
    private int _roleLookups;

    private static ChangeEntity<ServerJsonChange> Change(string type, Guid? entityId = null, params (string Key, string? Value)[] properties)
    {
        return new ChangeEntity<ServerJsonChange>
        {
            Index = 0,
            CommitId = Guid.Empty,
            EntityId = entityId ?? Guid.NewGuid(),
            Change = new()
            {
                Type = type,
                ExtensionData = properties.ToDictionary(p => p.Key, p => JsonSerializer.SerializeToElement(p.Value))
            }
        };
    }

    private static ServerCommit Commit(params ChangeEntity<ServerJsonChange>[] changes)
    {
        return new ServerCommit(Guid.NewGuid())
        {
            ClientId = Guid.NewGuid(),
            HybridDateTime = new HybridDateTime(DateTimeOffset.UtcNow, 0),
            ChangeEntities = [..changes]
        };
    }

    private async Task<ServerCommit[]> Filter(params ServerCommit[] commits)
    {
        return await PluginChangeFilter.RemovePluginChanges(commits.ToAsyncEnumerable(),
                () =>
                {
                    _roleLookups++;
                    return Task.FromResult(_pusherManagesProject);
                },
                () =>
                {
                    _pluginFileLookups++;
                    return Task.FromResult(_pluginFileIds);
                },
                (_, _) => { })
            .ToArrayAsync();
    }

    private static IEnumerable<string> ChangeTypes(ServerCommit commit) => commit.ChangeEntities.Select(c => c.Change.Type);

    [Fact]
    public async Task OtherChangesPassThroughWithoutLookups()
    {
        var entityId = Guid.NewGuid();
        var commit = Commit(Change(EntryChange, entityId, ("entityId", entityId.ToString())), Change(EntryChange));

        var result = await Filter(commit);

        result.Should().ContainSingle().Which.ChangeEntities.Should().HaveCount(2);
        _roleLookups.Should().Be(0);
        _pluginFileLookups.Should().Be(0);
    }

    [Theory]
    [InlineData(PluginChangeTypes.Create)]
    [InlineData(PluginChangeTypes.Edit)]
    [InlineData(PluginChangeTypes.Delete)]
    public async Task PluginChangesAreRemovedAndTheCommitKept(string pluginChange)
    {
        var commit = Commit(Change(EntryChange), Change(pluginChange));

        var result = await Filter(commit);

        result.Should().ContainSingle().Which.Id.Should().Be(commit.Id);
        ChangeTypes(result[0]).Should().Equal(EntryChange);
    }

    [Fact]
    public async Task APluginOnlyCommitIsKeptEmpty()
    {
        var result = await Filter(Commit(Change(PluginChangeTypes.Create)));

        result.Should().ContainSingle().Which.ChangeEntities.Should().BeEmpty();
    }

    [Fact]
    public async Task NothingIsRemovedWhenThePusherManagesTheProject()
    {
        _pusherManagesProject = true;

        var result = await Filter(Commit(Change(PluginChangeTypes.Create)), Commit(Change(PluginChangeTypes.Edit)));

        result.Should().AllSatisfy(c => c.ChangeEntities.Should().ContainSingle());
        _roleLookups.Should().Be(1);
    }

    [Fact]
    public async Task AChangeNamingAnotherEntityIsRemoved()
    {
        var commit = Commit(Change(EntryChange, Guid.NewGuid(), ("entityId", Guid.NewGuid().ToString())));

        var result = await Filter(commit);

        result.Should().ContainSingle().Which.ChangeEntities.Should().BeEmpty();
    }

    [Theory]
    [InlineData(PluginChangeFilter.ResourceUploaded)]
    [InlineData(PluginChangeFilter.ResourceCreated)]
    public async Task AResourceMayOnlyPointAtTheFileWithItsOwnId(string resourceChange)
    {
        var resourceId = Guid.NewGuid();
        var otherFile = Guid.NewGuid().ToString("N");
        var ownFile = resourceId.ToString("N");

        var result = await Filter(
            Commit(Change(resourceChange, resourceId, ("remoteId", ownFile))),
            Commit(Change(resourceChange, resourceId, ("remoteId", otherFile))),
            Commit(Change(resourceChange, resourceId)),
            Commit(Change(resourceChange, resourceId, ("remoteId", ownFile), ("RemoteId", otherFile))));

        result.Select(c => c.ChangeEntities.Count).Should().Equal(1, 0, 0, 0);
    }

    [Fact]
    public async Task DeletingAPluginFilesResourceIsRemoved()
    {
        var pluginFile = Guid.NewGuid();
        _pluginFileIds.Add(pluginFile);

        var result = await Filter(
            Commit(Change(PluginChangeFilter.ResourceDeleted, pluginFile)),
            Commit(Change(PluginChangeFilter.ResourceDeleted)));

        result.Select(c => c.ChangeEntities.Count).Should().Equal(0, 1);
        _pluginFileLookups.Should().Be(1);
    }
}
