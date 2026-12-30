using System.Data;
using LcmCrdt.Data;
using Microsoft.Extensions.Options;
using SIL.Harmony;
using SIL.Harmony.Changes;
using SIL.Harmony.Core;

namespace LcmCrdt.Harmony;

public class HarmonyChangeWriter(
    DataModel dataModel,
    CommitMetadataInterceptor commitMetadataInterceptor,
    IOptions<LcmCrdtConfig> config,
    CurrentProjectService projectService,
    CurrentAuthorService currentAuthorService,
    LcmCrdtDbContextFactory dbContextFactory
)
{
    // read on use, not at construction, so services that inject this writer can be built before the project context is set
    private Guid ClientId => projectService.ProjectData.ClientId;
    public ProjectData ProjectData => projectService.ProjectData;

    /// <summary>
    /// The metadata (author, client version) every commit written for the current user should carry,
    /// including commits written through Harmony APIs other than this writer, like <c>ResourceService</c>.
    /// </summary>
    public CommitMetadata NewMetadata()
    {
        //todo, if a user logs out and in with another account, this will be out of date until the next sync
        var author = currentAuthorService.GetCurrentAuthor();
        var metadata = new CommitMetadata
        {
            ClientVersion = AppVersion.Version,
            AuthorName = author.Name,
            AuthorId = author.Id
        };
        commitMetadataInterceptor.Apply(metadata);
        if (config.Value.RequireCommitAuthor && string.IsNullOrEmpty(metadata.AuthorName) && string.IsNullOrEmpty(metadata.AuthorId))
            throw new InvalidOperationException(
                $"Refusing to write a commit with no author, wrap the write in {nameof(CommitMetadataInterceptor)}.{nameof(CommitMetadataInterceptor.Intercept)} to name one");
        return metadata;
    }

    public async Task<Commit> AddChange(IChange change)
    {
        AssertWritable();
        var commit = await dataModel.AddChange(ClientId, change, commitMetadata: NewMetadata());
        return commit;
    }

    public async Task AddChanges(IEnumerable<IChange> changes)
    {
        AssertWritable();
        await dataModel.AddManyChanges(ClientId, changes, commitMetadata: NewMetadata);
    }

    /// <summary>
    /// Writes all changes in one commit, however many there are. For changes that only work together: <see cref="AddChanges"/> makes several commits of more than 100
    /// </summary>
    public async Task AddCommit(IEnumerable<IChange> changes, Action<CommitMetadata>? label = null)
    {
        AssertWritable();
        var metadata = NewMetadata();
        label?.Invoke(metadata);
        await dataModel.AddChanges(ClientId, changes, metadata);
    }

    /// <summary>
    /// For an edit that takes several writes: either all of them are saved, or none, also if the app is killed.
    /// Nobody else sees or syncs any of it before that. They stay commits of their own.
    /// </summary>
    public async Task SaveTogether(Func<Task> write)
    {
        if (dbContextFactory.IsInTransaction)
        {
            await write();
            return;
        }
        // everything that writes waits for this lock first. SQLite's own would block the thread, and give up after 30 seconds
        using var locked = await dataModel.LockForTransaction();
        await dbContextFactory.InTransaction(write);
    }

    /// <summary>
    /// For comment changes, which roles that can't edit the project (Commenter) may still make.
    /// </summary>
    public async Task AddCommentChange(IChange change)
    {
        AssertCanComment();
        await dataModel.AddChange(ClientId, change, commitMetadata: NewMetadata());
    }

    /// <inheritdoc cref="AddCommentChange"/>
    public async Task AddCommentChanges(IEnumerable<IChange> changes)
    {
        AssertCanComment();
        await dataModel.AddManyChanges(ClientId, changes, commitMetadata: NewMetadata);
    }

    private void AssertCanComment()
    {
        if (!ProjectData.CanComment)
            throw new ReadOnlyException(
                $"you can't comment on this project because you are logged in with the {ProjectData.Role} role.");
    }

    private void AssertWritable()
    {
        if (ProjectData.IsReadonly)
            throw new ReadOnlyException(
                $"project is readonly because you are logged in with the {ProjectData.Role} role. If your role recently changed, try refreshing the server project list on the home page.");
    }
}
