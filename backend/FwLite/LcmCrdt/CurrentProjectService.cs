using MiniLcm.Exceptions;
using System.Collections.Concurrent;
using LcmCrdt.Data;
using LcmCrdt.FullTextSearch;
using LcmCrdt.Project;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using SIL.Harmony;
using SIL.Harmony.Config;

namespace LcmCrdt;

public class CurrentProjectService(
    IServiceProvider services,
    ProjectDataCache projectDataCache,
    CrdtProjectsService crdtProjectsService,
    ILogger<CrdtProjectsService> logger)
{
    private CrdtProject? _project;
    //creating a DbContext depends on the CurrentProjectService, so we can't create it in the constructor otherwise we'll create a circular dependency
    private IDbContextFactory<LcmCrdtDbContext> DbContextFactory => services.GetRequiredService<IDbContextFactory<LcmCrdtDbContext>>();
    private EntrySearchServiceFactory? EntrySearchServiceFactory => services.GetService<EntrySearchServiceFactory>();
    public CrdtProject Project => _project ?? throw new InvalidOperationException("Not in the context of a project");
    public CrdtProject? MaybeProject => _project;

    //only works because PopulateProjectDataCache is called first in the request pipeline
    public ProjectData ProjectData => projectDataCache.CachedProjectData(Project) ?? throw new InvalidOperationException(
        $"Project data not found for project {MaybeProject?.Name}, call PopulateProjectDataCache first or use GetProjectData");

    public async ValueTask<ProjectData> GetProjectData(bool forceRefresh = false)
    {
        var result = projectDataCache.CachedProjectData(Project);
        if (result is null || forceRefresh)
        {
            await using var dbContext = await DbContextFactory.CreateDbContextAsync();
            result = await dbContext.ProjectData.AsNoTracking().FirstAsync();
            projectDataCache.SetProjectData(Project, result);
        }
        if (result is null) throw new InvalidOperationException($"Project data not found for project '{MaybeProject?.Name}'");

        return result;
    }

    public void ValidateProjectScope()
    {
        if (Project is null)
            throw new InvalidOperationException($"Project is null for project '{MaybeProject?.Name}', there's a bug and {nameof(SetupProjectContext)} was not called");
    }

    private static string CacheKey(CrdtProject project)
    {
        return project.DbPath + "|ProjectData";
    }

    public static ProjectData? LookupProjectData(IMemoryCache memoryCache, CrdtProject project)
    {
        return memoryCache.Get<ProjectData>(CacheKey(project));
    }

    /// <summary>
    /// Setup the project context for a new db, this will not trigger a refresh or setup for ProjectData, you probably want to call SetupProjectContext instead
    /// </summary>
    public void SetupProjectContextForNewDb(CrdtProject project)
    {
        _project = project;
        FailedUpgrades.TryRemove(project.DbPath, out _);
    }

    public void ClearProjectContext()
    {
        _project = null;
    }

    public async ValueTask<ProjectData> SetupProjectContext(CrdtProject project)
    {
        using var activity = LcmCrdtActivitySource.Value.StartActivity();
        activity?.SetTag("app.project_code", project.Name);
        if (_project != null && project != _project)
            throw new InvalidOperationException($"Cannot setup project context for '{project.Name}' when already in context of project '{_project.Name}'");
        _project = project;
        //migrate will only execute once with a static which tracks if we've already migrated
        await MigrateDb();
        return await RefreshProjectData();
    }

    public async ValueTask<ProjectData> SetupProjectContext(string projectCode)
    {
        return await SetupProjectContext(crdtProjectsService.GetProject(projectCode) ?? throw NotFoundException.ForType<CrdtProject>(projectCode));
    }

    public async ValueTask<ProjectData> RefreshProjectData()
    {
        return Project.Data = await GetProjectData(true);
    }

    private static readonly ConcurrentDictionary<string, Lazy<Task>> MigrationTasks = [];
    private static readonly ConcurrentDictionary<string, Exception> FailedUpgrades = [];

    /// <summary>
    /// Call it before commits are exchanged. After a failed upgrade a project shows less than it has, e.g. no merges that came while an
    /// older app skipped them. Edits made on that are kept and worked out again once the upgrade succeeds. But a sync would count them
    /// as done, and what it then works out from the old snapshots, like late edits of a merged entry, nobody does again.
    /// </summary>
    public void ThrowIfUpgradeFailed()
    {
        if (FailedUpgrades.TryGetValue(Project.DbPath, out var failure)) throw new ProjectUpgradeFailedException(failure);
    }
    private Task MigrateDb()
    {
        //ensure we only execute migrations once, this avoids race conditions, as well as doing duplicate work on startup
        //design based on https://andrewlock.net/making-getoradd-on-concurrentdictionary-thread-safe-using-lazy/
        var dbPath = Project.DbPath;
#pragma warning disable VSTHRD011
        var migration = MigrationTasks.GetOrAdd(dbPath, _ => new Lazy<Task>(Execute));
#pragma warning restore VSTHRD011
        return AwaitMigration(dbPath, migration);

        static async Task AwaitMigration(string dbPath, Lazy<Task> migration)
        {
            try
            {
                await migration.Value;
            }
            catch
            {
                // Forget a failed attempt so the next open tries again instead of rethrowing this failure for the
                // rest of the session. Removes only this attempt: a retry that already started is kept.
                MigrationTasks.TryRemove(KeyValuePair.Create(dbPath, migration));
                throw;
            }
        }
        async Task Execute()
        {
            try
            {
                await using var dbContext = await DbContextFactory.CreateDbContextAsync();
                await LeftoverMigrationLock.Remove(dbContext, logger);
                await dbContext.Database.MigrateAsync();
                await ReconcileModelVersions();

                if (EntrySearchServiceFactory is not null)
                {
                    await using var ess = EntrySearchServiceFactory.CreateSearchService(dbContext);
                    await ess.RegenerateIfMissing();
                }
            }
            catch (Exception e)
            {
                logger.LogError(e, "Failed to migrate database for project '{Project}'", Project.Name);
                throw;
            }
        }

    }

    private async Task ReconcileModelVersions()
    {
        try
        {
            //replays changes authored under model versions this db hasn't applied yet, must run before the db is used
            await services.GetRequiredService<DataModel>().ReconcileModelVersions();
            FailedUpgrades.TryRemove(Project.DbPath, out _);
        }
        catch (Exception e) when (!services.GetRequiredService<IOptions<LcmCrdtConfig>>().Value.ThrowOnModelVersionReconcileFailure)
        {
            //rolled back, so the snapshots are the ones the previous app version wrote; retried on the next app start, and no sync until then
            FailedUpgrades[Project.DbPath] = e;
            var (projectId, storedVersion) = await DescribeForErrorReport();
            //the names matter: AnalyticsErrorLoggerProvider reports the project id and the versions, but not the project's name
            logger.LogError(e,
                "Failed to reconcile model versions for project {Project} ({ProjectId}), from {StoredModelVersion} to {CurrentModelVersion}",
                Project.Name, projectId, storedVersion, services.GetRequiredService<IOptions<HarmonyConfig>>().Value.CurrentModelVersion);
        }
    }

    private async Task<(Guid? ProjectId, int? StoredModelVersion)> DescribeForErrorReport()
    {
        try
        {
            await using var dbContext = await DbContextFactory.CreateDbContextAsync();
            var projectId = await dbContext.ProjectData.Select(p => (Guid?)p.Id).FirstOrDefaultAsync();
            var stored = await services.GetRequiredService<DataModel>().GetLocalState<StoredModelVersion>("harmony:modelVersions");
            //Harmony treats nothing stored as version 0
            return (projectId, stored?.Version ?? 0);
        }
        catch (Exception e)
        {
            //the project still has to open, and the failure to report is the first one
            logger.LogWarning(e, "Failed to look up the model version of project {Project}", Project.Name);
            return (null, null);
        }
    }

    private record StoredModelVersion(int Version);

    public async Task SetProjectSyncOrigin(Uri? domain, Guid? id)
    {
        await using var dbContext = await DbContextFactory.CreateDbContextAsync();
        var originDomain = ProjectData.GetOriginDomain(domain);
        if (id is null)
        {
            await dbContext.Set<ProjectData>()
                .ExecuteUpdateAsync(calls => calls.SetProperty(p => p.OriginDomain, originDomain));
        }
        else
        {
            await dbContext.Set<ProjectData>()
                .ExecuteUpdateAsync(calls => calls.SetProperty(p => p.OriginDomain, originDomain)
                    .SetProperty(p => p.Id, id));
        }

        await RefreshProjectData();
    }

    internal async Task ChangeClientId(Guid clientId)
    {
        await using var dbContext = await DbContextFactory.CreateDbContextAsync();
        await dbContext.ProjectData.ExecuteUpdateAsync(calls => calls.SetProperty(p => p.ClientId, clientId));
        await RefreshProjectData();
    }

    /// <returns>true if it is another user</returns>
    public async Task<bool> UpdateLastUser(string? userName, string? userId)
    {
        if (userName is null && userId is null) return false;
        var isOther = userId != ProjectData.LastUserId;
        if (!isOther && userName == ProjectData.LastUserName) return false;
        await using var dbContext = await DbContextFactory.CreateDbContextAsync();
        await dbContext.ProjectData.ExecuteUpdateAsync(calls => calls
            .SetProperty(p => p.LastUserName, userName)
            .SetProperty(p => p.LastUserId, userId));
        await RefreshProjectData();
        return isOther;
    }

    /// <returns>true if the role changed</returns>
    public async Task<bool> UpdateUserRole(UserProjectRole role)
    {
        if (ProjectData.Role == role) return false;
        await using var dbContext = await DbContextFactory.CreateDbContextAsync();
        await dbContext.ProjectData.ExecuteUpdateAsync(calls => calls
            .SetProperty(p => p.Role, role));
        await RefreshProjectData();
        return true;
    }
}
