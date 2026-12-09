using System.Diagnostics;
using Yarp.ReverseProxy.Forwarder;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using LexBoxApi.Auth.Attributes;
using LexBoxApi.Auth.Requirements;
using Microsoft.Extensions.Options;
using LexCore.Config;
using LexCore.ServiceInterfaces;
using LexCore.Sync;
using LexSyncReverseProxy;

namespace LexBoxApi.Proxies;

public static class FileUploadProxy
{
    public const string UserCanUploadMediaFilesPolicy = "UserCanUploadMediaFiles";
    public const string UserCanDownloadMediaFilesPolicy = "UserCanDownloadMediaFiles";
    public const string UserCanListMediaFilesPolicy = "UserCanListMediaFiles";

    public static void AddFileUploadProxy(this IServiceCollection services)
    {
        services.AddSingleton<IAuthorizationHandler, MediaFileRequirementHandler>();
        services.AddHttpContextAccessor();
        services.AddMemoryCache();
        services.AddForwarder();
    }

    public static IEndpointConventionBuilder MapFileUploadProxy(this IEndpointRouteBuilder app)
    {

        var authorizeForUploadAttribute = new AuthorizeAttribute
        {
            Policy = UserCanUploadMediaFilesPolicy
        };

        var authorizeForDownloadAttribute = new AuthorizeAttribute
        {
            Policy = UserCanDownloadMediaFilesPolicy
        };

        var authorizeForListAttribute = new AuthorizeAttribute
        {
            Policy = UserCanListMediaFilesPolicy
        };

        var group = app.MapGroup("/api/media");

        group.Map("/list/{projectId:guid}/{**catch-all}",
            Forward).RequireAuthorization(authorizeForListAttribute);

        //media upload/download
        group.MapGet("/{fileId:guid}",
            Forward).RequireAuthorization(authorizeForDownloadAttribute);
        group.MapPut("/{fileId:guid}",
            Forward).RequireAuthorization(authorizeForUploadAttribute);
        group.MapPost("/",
            Forward).RequireAuthorization(authorizeForUploadAttribute);
        group.MapDelete("/{fileId:guid}",
            Forward).RequireAuthorization(authorizeForUploadAttribute);

        //metadata requests
        group.MapGet("/metadata/{fileId:guid}",
            Forward).RequireAuthorization(authorizeForDownloadAttribute);

        return group;
    }

    private static async Task Forward(HttpContext context)
    {
        Activity.Current?.AddTag("app.file_upload", true);
        var httpClient = context.RequestServices.GetRequiredService<HttpMessageInvoker>();
        var forwarder = context.RequestServices.GetRequiredService<IHttpForwarder>();
        var mediaFileConfig = context.RequestServices.GetRequiredService<IOptions<MediaFileConfig>>();

        var destinationPrefix = mediaFileConfig.Value.FwHeadlessUrl;
        var transformer = new ManagedProjectHeaderTransformer(await ManagedProjectId(context));

        var error = await forwarder.SendAsync(context, destinationPrefix, httpClient, ForwarderRequestConfig.Empty, transformer);
        if (context.Response.StatusCode == 502 && error.HasFlag(ForwarderError.RequestBodyDestination))
        {
            // FwHeadless will close the request early with a 413 if it determines the content-type is too large,
            // but IHttpForwarder rewrites the status code to 502 if that happens. This is not a Bad Gateway error,
            // so we really want a 413 in this specific case.
            context.Response.StatusCode = 413;
        }
    }

    /// <summary>FwHeadless only lets managers replace or delete a plugin's file, and only writes need to know.</summary>
    internal static async ValueTask<Guid?> ManagedProjectId(HttpContext context)
    {
        if (HttpMethods.IsGet(context.Request.Method)) return null;
        var projectId = await MediaFileRequirementHandler.GetProjectId(context.Request);
        if (projectId is null) return null;
        var permissionService = context.RequestServices.GetRequiredService<IPermissionService>();
        return await permissionService.CanManageProjectNow(projectId.Value) ? projectId : null;
    }

    internal sealed class ManagedProjectHeaderTransformer(Guid? managedProjectId) : HttpTransformer
    {
        public override async ValueTask TransformRequestAsync(HttpContext httpContext,
            HttpRequestMessage proxyRequest,
            string destinationPrefix,
            CancellationToken cancellationToken)
        {
            // what the forwarder does without a transformer: X-Forwarded-* headers and the destination's Host
            await Default.TransformRequestAsync(httpContext, proxyRequest, destinationPrefix, cancellationToken);
            proxyRequest.Headers.Remove(MediaFileApi.ManagedProjectHeader);
            if (managedProjectId is not null)
                proxyRequest.Headers.Add(MediaFileApi.ManagedProjectHeader, managedProjectId.Value.ToString());
        }
    }
}
