using System.Security.AccessControl;
using System.Text;
using System.Web;
using FwLiteShared.Auth;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.Extensions.Options;

namespace FwLiteWeb.Routes;

public static class AuthRoutes
{
    public const string CallbackRoute = "AuthRoutes_Callback";
    public static IEndpointConventionBuilder MapAuthRoutes(this WebApplication app)
    {
        var group = app.MapGroup("/api/auth");
        group.MapGet("/servers", (AuthService authService) => authService.Servers());
        group.MapGet("/login/{authority}",
            async (AuthService authService, string authority, IOptions<AuthConfig> options, string? returnUrl) =>
            {
                if (options.Value.SystemWebViewLogin)
                {
                    throw new NotSupportedException("System web view login is not supported for this endpoint");
                }

                return Results.Redirect(await authService.SignInWebApp(options.Value.GetServerByAuthority(authority), SafeReturnUrl(returnUrl)));
            });
        //separate from /login/{authority}, which redirects the caller's browser. Here the server opens the
        //system's default browser itself
        group.MapGet("/login-web-view/{authority}",
            // cancellation binds to HttpContext.RequestAborted, so an abandoned sign-in is cancelled, not left running.
            async (AuthService authService, string authority, IOptions<AuthConfig> options, CancellationToken cancellation) =>
            {
                if (!options.Value.SystemWebViewLogin)
                {
                    throw new NotSupportedException("System web view login is not enabled for this server");
                }

                return await authService.SignInWebView(options.Value.GetServerByAuthority(authority), cancellation);
            });
        group.MapGet("/oauth-callback",
            async (OAuthService oAuthService, HttpContext context) =>
            {
                var uriBuilder = new UriBuilder(context.Request.Scheme,
                    context.Request.Host.Host,
                    context.Request.Host.Port ?? 80,
                    context.Request.Path);
                uriBuilder.Query = context.Request.QueryString.ToUriComponent();

                var (_, returnUrl) = await oAuthService.FinishLoginRequest(uriBuilder.Uri);
                return Results.Redirect(returnUrl);
            }).WithName(CallbackRoute);
        group.MapGet("/me/{authority}",
            async (AuthService authService, string authority, IOptions<AuthConfig> options) =>
            {
                return new { name = await authService.GetLoggedInName(options.Value.GetServerByAuthority(authority)) };
            });
        group.MapGet("/logout/{authority}",
            async (AuthService authService, string authority, IOptions<AuthConfig> options) =>
            {
                await authService.Logout(options.Value.GetServerByAuthority(authority));
                return Results.Redirect("/");
            });
        return group;
    }

    //only pages of this app: a login link must not lead to another site, nor back into the login.
    //ASCII, because the redirect after the login would fail otherwise; a browser's own addresses are
    public static string SafeReturnUrl(string? returnUrl)
    {
        return RedirectHttpResult.IsLocalUrl(returnUrl) && Ascii.IsValid(returnUrl) && returnUrl.StartsWith('/') && !IsApiUrl(returnUrl)
            ? returnUrl
            : "/";
    }

    //compares the path that the request will really have: browsers resolve "/x/../api" and "/x\..\api", the server decodes "/%61pi"
    private static bool IsApiUrl(string localUrl)
    {
        return !Uri.TryCreate("http://localhost" + localUrl, UriKind.Absolute, out var uri)
            || Uri.UnescapeDataString(uri.AbsolutePath).StartsWith("/api/", StringComparison.OrdinalIgnoreCase);
    }
}
