using LcmCrdt;
using LcmCrdt.Project;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;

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
