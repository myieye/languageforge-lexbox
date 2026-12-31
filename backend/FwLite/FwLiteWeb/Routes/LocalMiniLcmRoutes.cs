using System.Diagnostics.CodeAnalysis;
using FwLiteShared.Services;
using FwLiteShared.Sync;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.OpenApi;
using MiniLcm;
using MiniLcm.Models;
using MiniLcm.Project;
using MiniLcm.Wrappers;
using MiniLcmWeb;
using System.Text.Json.Nodes;

namespace FwLiteWeb.Routes;

/// <summary>
/// Maps the shared MiniLcm routes for local projects, addressed by data format and code.
/// </summary>
public static class LocalMiniLcmRoutes
{
    public static IEndpointConventionBuilder MapLocalMiniLcmRoutes(this IEndpointRouteBuilder app, [StringSyntax("route")] string prefix)
    {
        return app.MapMiniLcmRoutes(prefix + "/{projectType}/{projectCode}", ResolveProject)
            .AddEndpointFilter(TriggerSyncAfterWrite)
            .AddEndpointFilter(SaveInOrder)
            .AddOpenApiOperationTransformer((operation, _, _) =>
            {
                operation.Parameters?.Add(new OpenApiParameter()
                {
                    Name = "projectType",
                    In = ParameterLocation.Path,
                    Required = true,
                    Schema = new OpenApiSchema()
                    {
                        Enum =
                        [
                            JsonValue.Create(ProjectDataFormat.FwData.ToString()),
                            JsonValue.Create(ProjectDataFormat.Harmony.ToString())
                        ],
                        Type = JsonSchemaType.String
                    },
                });
                operation.Parameters?.Add(new OpenApiParameter()
                {
                    Name = "projectCode",
                    In = ParameterLocation.Path,
                    Required = true
                });
                return Task.CompletedTask;
            });
    }

    // The UI's writes sync through MiniLcmJsInvokable.OnDataChanged, which these routes don't use.
    private static async ValueTask<object?> TriggerSyncAfterWrite(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        var result = await next(context);
        var httpContext = context.HttpContext;
        if (HttpMethods.IsGet(httpContext.Request.Method) || IsRefused(httpContext, result)) return result;
        var project = httpContext.Features.GetRequiredFeature<IProjectIdentifier>();
        if (project.DataFormat != ProjectDataFormat.Harmony) return result;

        try
        {
            httpContext.RequestServices.GetRequiredService<IBackgroundSyncService>().TriggerSync(project);
        }
        catch (Exception e)
        {
            // The write is saved, so an error would only make the caller try it again. The next sync takes it along.
            httpContext.RequestServices.GetRequiredService<ILogger<IBackgroundSyncService>>()
                .LogWarning(e, "Could not start a sync after a write through the API");
        }
        return result;
    }

    // liblcm takes one edit at a time, so an edit waits for those from the windows, and they for it. CRDT projects don't need that.
    private static async ValueTask<object?> SaveInOrder(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        var httpContext = context.HttpContext;
        if (HttpMethods.IsGet(httpContext.Request.Method) || httpContext.Features.Get<IMiniLcmSaveApi>() is not { } saveApi) return await next(context);
        var project = httpContext.Features.GetRequiredFeature<IProjectIdentifier>();
        return await httpContext.RequestServices.GetRequiredService<ProjectSaveQueue>().Run(project, async () =>
        {
            try
            {
                return await next(context);
            }
            finally
            {
                saveApi.Save();
            }
        });
    }

    private static bool IsRefused(HttpContext context, object? result)
    {
        while (result is INestedHttpResult nested) result = nested.Result;
        // An unreadable body only sets the status on the response
        return context.Response.StatusCode >= 400 || result is IStatusCodeHttpResult { StatusCode: >= 400 };
    }

    private static async ValueTask<MiniLcmApiResolution> ResolveProject(HttpContext context)
    {
        var typeString = context.Request.RouteValues.GetValueOrDefault("projectType")?.ToString();
        if (!Enum.TryParse<ProjectDataFormat>(typeString, out var type) || !Enum.IsDefined(type))
        {
            return MiniLcmApiResolution.Failed(Results.Problem($"Invalid project type '{typeString}'",
                statusCode: StatusCodes.Status400BadRequest));
        }

        var projectCode = context.Request.RouteValues.GetValueOrDefault("projectCode")?.ToString();
        if (string.IsNullOrWhiteSpace(projectCode))
        {
            return MiniLcmApiResolution.Failed(Results.Problem("Project code is required",
                statusCode: StatusCodes.Status400BadRequest));
        }

        var services = context.RequestServices;
        var projectProvider = services.GetServices<IProjectProvider>().FirstOrDefault(p => p.DataFormat == type)
            ?? throw new InvalidOperationException($"No project provider found for {type}");

        var project = projectProvider.GetProject(projectCode);
        if (project is null)
        {
            return MiniLcmApiResolution.Failed(Results.Problem($"Project {projectCode} not found",
                statusCode: StatusCodes.Status404NotFound));
        }

        context.Features.Set(project);
        // SaveInOrder saves. On dispose it would be at the same time as an edit from a window, and after reading too.
        var api = await projectProvider.OpenProject(project, services, saveChangesOnDispose: false);
        if (api is IMiniLcmSaveApi saveApi) context.Features.Set(saveApi);
        context.Response.RegisterForDispose(api);
        var userFacingWrappers = services.GetRequiredService<MiniLcmApiUserFacingWrappers>();
        var notifyWrapper = services.GetRequiredService<MiniLcmApiNotifyWrapperFactory>();
        return MiniLcmApiResolution.Resolved(userFacingWrappers.Apply(api, project, notifyWrapper));
    }
}
