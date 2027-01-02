using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.WebUtilities;

namespace LexBoxApi.Services.Email;

/// <summary>
/// The page that the link in a verification email leads to.
/// </summary>
public static class VerifiedEmailPage
{
    // a longer address could make the link in the email too long to open
    private const int MaxReturnToLength = 1000;

    public static string Url(bool changedEmail, string? returnTo)
    {
        var page = $"/user?emailResult={(changedEmail ? "changedEmail" : "verifiedEmail")}";
        return IsPage(returnTo) ? QueryHelpers.AddQueryString(page, "returnTo", returnTo) : page;
    }

    /// <summary>
    /// Only pages of the website. An app's login (/api/oauth) can't be resumed from an email.
    /// </summary>
    private static bool IsPage([System.Diagnostics.CodeAnalysis.NotNullWhen(true)] string? url)
    {
        if (!RedirectHttpResult.IsLocalUrl(url) || !url.StartsWith('/') || url.Length > MaxReturnToLength) return false;
        // compares the path that the request will really have: browsers resolve "/x/../api", the server decodes "/%61pi"
        if (!Uri.TryCreate("http://localhost" + url, UriKind.Absolute, out var uri)) return false;
        var path = Uri.UnescapeDataString(uri.AbsolutePath);
        return !path.StartsWith("//", StringComparison.Ordinal) &&
               !path.StartsWith("/api/", StringComparison.OrdinalIgnoreCase);
    }
}
