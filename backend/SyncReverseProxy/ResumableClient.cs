using System.Net;
using System.Text;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Net.Http.Headers;

namespace LexSyncReverseProxy;

/// <summary>
/// Answers that make Chorus' resumable client (HgResumeTransport) stop instead of retrying forever.
/// </summary>
public static class ResumableClient
{
    private const string RepoMissing = "The server can't find the data of this project. Please try again later, and ask for help if it keeps happening.";
    // A project reset swaps the repo's folder, so it can be missing for a moment. Until then the client may retry
    private static readonly TimeSpan MissingRepoGracePeriod = TimeSpan.FromMinutes(1);

    public static bool IsPushChunk(HttpRequest request) => request.Path.StartsWithSegments("/api/v03/pushBundleChunk");
    private static bool IsPullChunk(HttpRequest request) => request.Path.StartsWithSegments("/api/v03/pullBundleChunk");

    /// <returns>false if hgresume's answer is fine to pass on</returns>
    public static async Task<bool> StopIfRepoStaysMissing(HttpContext context, HttpResponseMessage hgResumeResponse)
    {
        var isPush = IsPushChunk(context.Request);
        if (!isPush && !IsPullChunk(context.Request)) return false;

        var cache = context.RequestServices.GetRequiredService<IMemoryCache>();
        var missingSinceKey = $"HgRepoMissingSince|{context.Request.GetProjectCode()}";
        if (!IsRepoMissing(hgResumeResponse))
        {
            cache.Remove(missingSinceKey);
            return false;
        }
        if (!IsPastGracePeriod(context, cache, missingSinceKey)) return false;

        if (isPush)
        {
            await StopPush(context, RepoMissing);
            return true;
        }

        // Not a 503: the client would take that as a finished clone of an empty project
        context.Response.StatusCode = StatusCodes.Status401Unauthorized;
        context.Response.Headers["X-HgR-Note"] = RepoMissing;
        return true;
    }

    /// <param name="reason">Shown to the user after "Server temporarily unavailable:"</param>
    public static async Task StopPush(HttpContext context, string reason)
    {
        // An answer that arrives while the client is still sending can look like a lost connection to it, which it retries
        await context.Request.Body.CopyToAsync(Stream.Null, context.RequestAborted);

        // Chorus still ends with "Done" after this, which looks as if everything was sent
        var body = Encoding.UTF8.GetBytes($"Your changes were not sent. {reason}");
        context.Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
        context.Response.Headers.Remove(HeaderNames.WWWAuthenticate);
        context.Response.ContentType = "text/plain; charset=utf-8";
        // Older clients read a response without a length as empty, and then retry
        context.Response.ContentLength = body.Length;
        await context.Response.Body.WriteAsync(body, context.RequestAborted);
    }

    private static bool IsPastGracePeriod(HttpContext context, IMemoryCache cache, string missingSinceKey)
    {
        var now = (context.RequestServices.GetService<TimeProvider>() ?? TimeProvider.System).GetUtcNow();
        var missingSince = cache.GetOrCreate(missingSinceKey, entry =>
        {
            // Longer than the client's pause between two requests, which is its timeout of 30 seconds at most
            entry.SlidingExpiration = MissingRepoGracePeriod;
            return now;
        });
        return now - missingSince >= MissingRepoGracePeriod;
    }

    private static bool IsRepoMissing(HttpResponseMessage response)
    {
        return response.StatusCode == HttpStatusCode.NotFound ||
               response.StatusCode == HttpStatusCode.BadRequest &&
               response.Headers.TryGetValues("X-HgR-Status", out var status) &&
               status.Contains("UNKNOWNID");
    }
}
