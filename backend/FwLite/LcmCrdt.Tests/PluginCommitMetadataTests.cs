using System.Text;
using FwLiteShared.Events;
using FwLiteShared.Services;
using FwLiteShared.Sync;
using LcmCrdt.Utils;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.JSInterop;
using MiniLcm.Exceptions;
using MiniLcm.Media;
using MiniLcm.Tests;
using SIL.Harmony.Resource;

namespace LcmCrdt.Tests;

public class PluginCommitMetadataTests : IAsyncLifetime
{
    private const string UserName = "Plugin Test User";
    private const string UserId = "plugin-test-user-id";
    private readonly MiniLcmApiFixture _fixture = MiniLcmApiFixture.Create();
    private MiniLcmJsInvokable _invokable = null!;
    private Plugin _plugin = null!;

    public async Task InitializeAsync()
    {
        await _fixture.InitializeAsync();
        var projectService = _fixture.GetService<CurrentProjectService>();
        await projectService.UpdateLastUser(UserName, UserId);
        await projectService.UpdateUserRole(UserProjectRole.Manager);
        _invokable = new MiniLcmJsInvokable(
            _fixture.Api,
            new NoSyncService(),
            projectService.Project,
            NullLogger<MiniLcmJsInvokable>.Instance,
            new MiniLcmApiNotifyWrapperFactory(new ProjectEventBus(new GlobalEventBus(NullLogger<GlobalEventBus>.Instance), NullLogger<ProjectEventBus>.Instance)),
            TestMiniLcmWrappers.CreateUserFacingWrappers(),
            _fixture.GetService<CommitMetadataInterceptor>());
        _plugin = await _invokable.CreatePlugin(new Plugin
        {
            Id = Guid.NewGuid(),
            Name = "Word importer",
            MediaUri = new MediaUri(Guid.NewGuid(), "test.lexbox.org"),
        });
    }

    public async Task DisposeAsync()
    {
        _invokable?.Dispose();
        await _fixture.DisposeAsync();
    }

    [Fact]
    public async Task CreateEntryForPlugin_StampsThePluginAndKeepsTheUserAsAuthor()
    {
        var entry = await _invokable.CreateEntryForPlugin(_plugin.Id, NewEntry("apple"), new CreateEntryOptions());
        var userEntry = await _invokable.CreateEntry(NewEntry("typed afterwards"), new CreateEntryOptions());

        (await CommitsFor(entry.Id)).Should().NotBeEmpty().And.AllSatisfy(AssertStampedByPlugin);
        (await CommitsFor(userEntry.Id)).Should().NotBeEmpty().And.AllSatisfy(AssertNotStamped);
    }

    [Fact]
    public async Task UpdateEntryForPlugin_StampsOnlyThePluginsCommits()
    {
        var before = await _invokable.CreateEntry(NewEntry("apple"), new CreateEntryOptions());
        var createCommitIds = (await CommitsFor(before.Id)).Select(c => c.Id).ToHashSet();
        var after = before.Copy();
        after.LexemeForm["en"] = "apples";

        await _invokable.UpdateEntryForPlugin(_plugin.Id, before, after);

        var commits = await CommitsFor(before.Id);
        commits.Where(c => createCommitIds.Contains(c.Id)).Should().NotBeEmpty().And.AllSatisfy(AssertNotStamped);
        commits.Where(c => !createCommitIds.Contains(c.Id)).Should().NotBeEmpty().And.AllSatisfy(AssertStampedByPlugin);
    }

    [Fact]
    public async Task UserEditWhileAPluginUploadIsInFlight_IsNotStamped()
    {
        var stream = new PausedStreamReference("captured audio");
        var upload = _invokable.SaveFileForPlugin(_plugin.Id, stream, new LcmFileMetadata("capture.txt", "text/plain"));
        await stream.Opened;

        var userEntry = await _invokable.CreateEntry(NewEntry("typed by the user"), new CreateEntryOptions());
        stream.Resume();
        var response = await upload;

        response.Result.Should().Be(UploadFileResult.SavedLocally);
        (await CommitsFor(userEntry.Id)).Should().NotBeEmpty().And.AllSatisfy(AssertNotStamped);
        AssertStampedByPlugin((await CommitsFor(response.MediaUri!.Value.FileId)).Should().ContainSingle().Subject);
    }

    [Fact]
    public async Task WriteForAPluginNotInTheProject_IsRefused()
    {
        var entry = NewEntry("apple");

        var act = () => _invokable.CreateEntryForPlugin(Guid.NewGuid(), entry, new CreateEntryOptions());

        await act.Should().ThrowAsync<NotFoundException>();
        (await _fixture.Api.GetEntry(entry.Id)).Should().BeNull();
    }

    private static Entry NewEntry(string lexeme) => new() { Id = Guid.NewGuid(), LexemeForm = { ["en"] = lexeme } };

    private async Task<Commit[]> CommitsFor(Guid entityId)
    {
        await using var dbContext = await _fixture.GetService<IDbContextFactory<LcmCrdtDbContext>>().CreateDbContextAsync();
        return await dbContext.Set<Commit>().AsNoTracking()
            .Where(c => c.ChangeEntities.Any(ce => ce.EntityId == entityId))
            .ToArrayAsync();
    }

    private void AssertStampedByPlugin(Commit commit)
    {
        commit.Metadata[CommitHelpers.PluginIdProp].Should().Be(_plugin.Id.ToString());
        commit.Metadata[CommitHelpers.PluginNameProp].Should().Be(_plugin.Name);
        commit.Metadata.AuthorName.Should().Be(UserName);
        commit.Metadata.AuthorId.Should().Be(UserId);
    }

    private static void AssertNotStamped(Commit commit)
    {
        commit.Metadata.ExtraMetadata.Should().NotContainKey(CommitHelpers.PluginIdProp)
            .And.NotContainKey(CommitHelpers.PluginNameProp);
        commit.Metadata.AuthorName.Should().Be(UserName);
    }

    private class NoSyncService : IBackgroundSyncService
    {
        public void TriggerSync(Guid projectId, Guid? ignoredClientId = null) { }
        public void TriggerSync(IProjectIdentifier project) { }
        public void TriggerSync(CrdtProject crdtProject) { }
    }

    /// <summary>Holds the upload open until <see cref="Resume"/>, the way a slow read from JS would.</summary>
    private class PausedStreamReference(string content) : IJSStreamReference
    {
        private readonly byte[] _bytes = Encoding.UTF8.GetBytes(content);
        private readonly TaskCompletionSource _opened = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource _resume = new(TaskCreationOptions.RunContinuationsAsynchronously);

#pragma warning disable VSTHRD003 // our own TaskCompletionSources
        public Task Opened => _opened.Task;
        public void Resume() => _resume.SetResult();
        public long Length => _bytes.Length;

        public async ValueTask<Stream> OpenReadStreamAsync(long maxAllowedSize = 512000, CancellationToken cancellationToken = default)
        {
            _opened.SetResult();
            await _resume.Task;
            return new MemoryStream(_bytes);
        }
#pragma warning restore VSTHRD003

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, object?[]? args) => throw new NotSupportedException();
        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, CancellationToken cancellationToken, object?[]? args) => throw new NotSupportedException();
    }
}
