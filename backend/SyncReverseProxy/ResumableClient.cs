using System.Net;
using System.Text;
using Microsoft.Net.Http.Headers;

namespace LexSyncReverseProxy;

/// <summary>
/// Answers that make Chorus' resumable client (HgResumeTransport) stop instead of retrying forever.
/// </summary>
public static class ResumableClient
{
    private const string ProjectGone = "This project doesn't exist on the server.";

    public static bool IsPushChunk(HttpRequest request) => request.Path.StartsWithSegments("/api/v03/pushBundleChunk");
    private static bool IsPullChunk(HttpRequest request) => request.Path.StartsWithSegments("/api/v03/pullBundleChunk");

    /// <returns>false if hgresume's answer is fine to pass on</returns>
    public static async Task<bool> StopIfProjectIsGone(HttpContext context, HttpResponseMessage hgResumeResponse)
    {
        if (!IsProjectGone(hgResumeResponse)) return false;

        if (IsPushChunk(context.Request))
        {
            await StopPush(context, ProjectGone);
            return true;
        }

        if (IsPullChunk(context.Request))
        {
            // Not a 503: the client would take that as a finished clone of an empty project
            context.Response.StatusCode = StatusCodes.Status401Unauthorized;
            context.Response.Headers["X-HgR-Note"] = ProjectGone;
            return true;
        }

        return false;
    }

    public static async Task StopPush(HttpContext context, string message)
    {
        // An answer that arrives while the client is still sending can look like a lost connection to it, which it retries
        await context.Request.Body.CopyToAsync(Stream.Null, context.RequestAborted);

        var body = Encoding.UTF8.GetBytes(message);
        context.Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
        context.Response.Headers.Remove(HeaderNames.WWWAuthenticate);
        context.Response.ContentType = "text/plain; charset=utf-8";
        // Older clients read a response without a length as empty, and then retry
        context.Response.ContentLength = body.Length;
        await context.Response.Body.WriteAsync(body, context.RequestAborted);
    }

    private static bool IsProjectGone(HttpResponseMessage response)
    {
        return response.StatusCode == HttpStatusCode.NotFound ||
               response.StatusCode == HttpStatusCode.BadRequest &&
               response.Headers.TryGetValues("X-HgR-Status", out var status) &&
               status.Contains("UNKNOWNID");
    }
}
