using LcmCrdt;
using LcmCrdt.Project;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;
using SIL.Harmony;
using SIL.Harmony.Config;
using SIL.Harmony.Core;

namespace FwHeadless.Services;

// TODO: Pick better name
public class ProjectContextFromIdService(IOptions<FwHeadlessConfig> config, IProjectLookupService projectLookupService, ProjectDataCache projectDataCache)
{
    public async Task PopulateProjectContext(HttpContext context, Func<Task> next)
    {
        if (context.GetProjectId() is Guid projectId && await FindCrdtProject(projectId) is { } project)
        {
            await context.RequestServices.GetRequiredService<CurrentProjectService>().SetupProjectContext(project);
        }
        await next();
    }

    /// <summary>
    /// The headless harmony project for <paramref name="projectId"/>, or null when Lexbox doesn't know the project
    /// or FwHeadless holds no CRDT copy of it yet.
    /// </summary>
    public async Task<CrdtProject?> FindCrdtProject(Guid projectId)
    {
        var projectCode = await projectLookupService.GetProjectCode(projectId);
        if (projectCode is null) return null;
        var crdtFile = config.Value.GetCrdtFile(projectCode, projectId);
        if (!File.Exists(crdtFile)) return null;
        return new CrdtProject("crdt", crdtFile, projectDataCache);
    }

    /// <summary>
    /// Like <see cref="FindCrdtProject"/>, but also null until a merge has finished, since before that the CRDT copy
    /// may hold a partial import.
    /// </summary>
    public async Task<CrdtProject?> FindReadyCrdtProject(Guid projectId)
    {
        var projectCode = await projectLookupService.GetProjectCode(projectId);
        if (projectCode is null || !config.Value.IsHeadlessHarmonyProjectReady(projectCode, projectId)) return null;
        return new CrdtProject("crdt", config.Value.GetCrdtFile(projectCode, projectId), projectDataCache);
    }
}

/// <param name="CountAfter">How many are dated after the time that was asked for</param>
public record LocalCommits(IReadOnlyDictionary<Guid, int> CountByClient, DateTimeOffset? LastDate, int CountAfter)
{
    /// <summary>
    /// Reads them without opening the project, so without waiting for its rebuild or starting one. They are the same before and after it.
    /// </summary>
    /// <returns>null if there is no database any more</returns>
    public static async Task<LocalCommits?> Read(CrdtProject project, IOptions<HarmonyConfig> harmonyConfig, DateTimeOffset? countAfter = null)
    {
        // Never creates the file: a sync would take an empty one for the project and fail. Never from the pool: that can still
        // have a connection to the deleted database of a project that was synced again since.
        await using var connection = new SqliteConnection(new SqliteConnectionStringBuilder
        {
            DataSource = project.DbPath, Mode = SqliteOpenMode.ReadWrite, Pooling = false
        }.ConnectionString);
        try
        {
            await connection.OpenAsync();
        }
        catch (SqliteException) when (!File.Exists(project.DbPath))
        {
            return null;
        }
        await using var dbContext = new LcmCrdtDbContext(new DbContextOptionsBuilder<LcmCrdtDbContext>().UseSqlite(connection).Options, harmonyConfig);
        var commits = dbContext.Set<Commit>();
        return new(
            await commits.GroupBy(c => c.ClientId).Select(g => new { g.Key, Count = g.Count() }).ToDictionaryAsync(g => g.Key, g => g.Count),
            await commits.MaxAsync(c => (DateTimeOffset?)c.HybridDateTime.DateTime),
            countAfter is null ? 0 : await commits.CountAsync(c => c.HybridDateTime.DateTime > countAfter));
    }
}

/// <summary>
/// Marks a route that works on the opened harmony project of its projectId. The first opening after an update may rebuild
/// the whole project, which takes a minute or more for a large one, so other routes mustn't wait for that.
/// </summary>
public sealed class OpensProjectAttribute : Attribute;

public static class ProjectContextMiddleware
{
    public static IApplicationBuilder UseProjectContext(this IApplicationBuilder app) => app.Use((context, next) =>
    {
        if (context.GetEndpoint()?.Metadata.GetMetadata<OpensProjectAttribute>() is null) return next();
        var renameThisService = context.RequestServices.GetRequiredService<ProjectContextFromIdService>();
        return renameThisService.PopulateProjectContext(context, next);
    });
}
