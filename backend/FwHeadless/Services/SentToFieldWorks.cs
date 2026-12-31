using System.Runtime.CompilerServices;
using System.Text.Json;
using FwDataMiniLcmBridge;
using LcmCrdt;
using LcmCrdt.Utils;
using Microsoft.EntityFrameworkCore;
using SIL.Harmony;
using SIL.Harmony.Core;

namespace FwHeadless.Services;

/// <summary>
/// The commits that FieldWorks has since the last finished merge: those that the merge gave it, and those that hold FieldWorks' own changes.
/// Our Harmony database can't tell, because the <see cref="HarmonySyncScheduler"/> fetches commits between merges.
/// </summary>
/// <param name="Commits">
/// How many per client, not only until when: commits can arrive long after their date. Also not one number for all of them: FieldWorks'
/// own commits that Lexbox doesn't have yet would hide as many edits that FieldWorks lacks.
/// </param>
public record SentToFieldWorks(SyncState Commits)
{
    private static string FilePath(FwDataProject project) => Path.Join(project.ProjectsPath, $"{project.Name}_sent_to_fieldworks.json");

    /// <returns>null if the project wasn't merged since this is recorded, or if the record can't be read</returns>
    public static async Task<SentToFieldWorks?> Read(FwDataProject project)
    {
        if (!File.Exists(FilePath(project))) return null;
        await using var file = File.OpenRead(FilePath(project));
        try
        {
            return await JsonSerializer.DeserializeAsync<SentToFieldWorks>(file) is { Commits: not null } sent ? sent : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    public Task Write(FwDataProject project) => Write(FilePath(project));

    public async Task Write(string path)
    {
        var newFile = path + ".tmp";
        await using (var file = File.Create(newFile)) await JsonSerializer.SerializeAsync(file, this);
        File.Move(newFile, path, overwrite: true);
    }

    /// <summary>
    /// For a reset. This version only needs the record for the sync status. A later one, which refuses to merge with an older backup,
    /// can tell by a project that has a snapshot but neither this nor a repo that it was reset.
    /// </summary>
    public static void Delete(FwDataProject project)
    {
        // File.Delete throws if the folder is missing
        if (File.Exists(FilePath(project))) File.Delete(FilePath(project));
    }

    /// <summary>Makes the record of a merge the project's</summary>
    public static void Replace(FwDataProject project, string recordOfMerge)
    {
        // It has none if this was stopped after the move, or if an older version made the merge
        if (File.Exists(recordOfMerge)) File.Move(recordOfMerge, FilePath(project), overwrite: true);
    }

    public static async Task<HashSet<Guid>> CommitIds(IDbContextFactory<LcmCrdtDbContext> dbContextFactory)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync();
        return await dbContext.Set<Commit>().Select(c => c.Id).ToHashSetAsync();
    }

    /// <param name="before">The commits from before the merge. Later ones only count if the merge wrote them.</param>
    public static async Task<SentToFieldWorks> AfterMerge(IDbContextFactory<LcmCrdtDbContext> dbContextFactory, HashSet<Guid> before)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync();
        return await Of(dbContext, (id, isFromFieldWorks) => before.Contains(id) || isFromFieldWorks);
    }

    /// <summary>A fork gets nothing but its merge, so FieldWorks has everything in it once the merge is sent</summary>
    public static async Task<SentToFieldWorks> OfFork(IDbContextFactory<LcmCrdtDbContext> dbContextFactory)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync();
        return await Of(dbContext, (_, _) => true);
    }

    /// <summary>What the next merge starts from if the project's snapshot is the one at that commit</summary>
    public static async Task<SentToFieldWorks?> AtCommit(IDbContextFactory<LcmCrdtDbContext> dbContextFactory, Guid commitId,
        bool preserveAllFieldWorksCommits)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync();
        var commits = dbContext.Set<Commit>();
        if (await commits.AsNoTracking().SingleOrDefaultAsync(c => c.Id == commitId) is not { } commit) return null;
        var after = await commits.WhereAfter(commit).Select(c => c.Id).ToHashSetAsync();
        return await Of(dbContext, (id, isFromFieldWorks) => !after.Contains(id) || (preserveAllFieldWorksCommits && isFromFieldWorks));
    }

    private static async Task<SentToFieldWorks> Of(LcmCrdtDbContext dbContext, Func<Guid, bool, bool> includes)
    {
        return new(new SyncState(await SIL.Harmony.Core.QueryHelpers.BuildSyncState(Included())));

        async IAsyncEnumerable<SimpleCommit> Included([EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            var commits = dbContext.Set<Commit>().AsNoTracking().Select(c => new { c.ClientId, c.Id, c.HybridDateTime.DateTime, c.Metadata });
            await foreach (var c in commits.AsAsyncEnumerable().WithCancellation(cancellationToken))
            {
                if (includes(c.Id, c.Metadata.AuthorName == CommitHelpers.FieldWorksAuthorName)) yield return new(c.ClientId, c.Id, c.DateTime);
            }
        }
    }

    /// <summary>How many commits FieldWorks lacks of those that are on the server or only here</summary>
    public int CountPending(IReadOnlyDictionary<Guid, int> onServer, IReadOnlyDictionary<Guid, int> local)
    {
        return onServer.Keys.Union(local.Keys).Sum(clientId => Math.Max(0,
            Math.Max(onServer.GetValueOrDefault(clientId), local.GetValueOrDefault(clientId)) - (Commits.GetClientState(clientId)?.CommitCount ?? 0)));
    }
}
