using Microsoft.Extensions.Options;

namespace FwLiteWeb;

/// <summary>
/// The API has no login, so without this any website open in the user's browser could use it. Leaving out CORS headers
/// isn't enough: that only hides the answer, while form posts, images and websockets still do their work.
/// Programs that aren't browsers (the Paratext extension calls from Node) send neither header and are let through.
/// A website whose name points to this machine looks like our own page here; the AllowedHosts setting refuses it.
/// </summary>
public static class OtherSiteGuard
{
    private const string OAuthCallbackPath = "/api/auth/oauth-callback";

    public static void UseOtherSiteGuard(this WebApplication app)
    {
        if (app.Services.GetRequiredService<IOptions<FwLiteWebConfig>>().Value.CorsAllowAny) return;

        app.Use(async (context, next) =>
        {
            if (!IsFromOtherSite(context.Request))
            {
                await next(context);
                return;
            }

            app.Logger.LogWarning("Refused a request from another website");
            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            await context.Response.WriteAsync("FieldWorks Lite doesn't accept requests from other websites.");
        });
    }

    private static bool IsFromOtherSite(HttpRequest request)
    {
        // Lexbox sends the browser back here after signing in
        if (request.Path == OAuthCallbackPath) return false;

        var origin = request.Headers.Origin.ToString();
        if (origin.Length > 0)
        {
            // Without the scheme, so that it also works behind an https proxy
            return !Uri.TryCreate(origin, UriKind.Absolute, out var uri)
                   || !string.Equals(uri.Authority, request.Host.Value, StringComparison.OrdinalIgnoreCase);
        }

        // Browsers leave out Origin for most GET requests, but not Sec-Fetch-Site ("none" is the user's own doing)
        if (request.Headers["Sec-Fetch-Site"].ToString() is "" or "same-origin" or "none") return false;
        // Opening the app from a link or in a frame, as Paratext does, is fine
        var opensPage = request.Headers["Sec-Fetch-Mode"] == "navigate" && !request.Path.StartsWithSegments("/api");
        return !opensPage;
    }
}
