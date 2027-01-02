using System.Diagnostics.CodeAnalysis;
using System.Web;
using FwLiteShared.Auth;

namespace FwLiteShared.Projects;

/// <summary>
/// A request from outside the app to open a project, as in <c>https://lexbox.org/open/{project id}</c>.
/// Any app or web page can send one, so it holds nothing but a known server and an id.
/// </summary>
public record OpenProjectRequest(LexboxServer Server, Guid ProjectId)
{
    private const string PathStart = "/open/";
    private const int MaxLinkLength = 1000;
    /// <summary>The parameter of the Google Play referrer that holds the link.</summary>
    public const string ReferrerParameter = "open";

    public string Link => $"https://{Server.Id}{PathStart}{ProjectId:D}";

    public static bool TryParse(string? link, IEnumerable<LexboxServer> servers, [NotNullWhen(true)] out OpenProjectRequest? request)
    {
        request = null;
        if (link is null || link.Length > MaxLinkLength) return false;
        if (!Uri.TryCreate(link, UriKind.Absolute, out var uri)) return false;
        if (uri.Scheme != Uri.UriSchemeHttps || uri.UserInfo.Length > 0) return false;
        if (!uri.AbsolutePath.StartsWith(PathStart, StringComparison.Ordinal)) return false;
        if (!Guid.TryParseExact(uri.AbsolutePath[PathStart.Length..], "D", out var projectId) || projectId == Guid.Empty) return false;
        var server = servers.FirstOrDefault(s => s.Id == uri.Authority);
        if (server is null) return false;
        request = new OpenProjectRequest(server, projectId);
        return true;
    }

    /// <summary>Finds the link in what Google Play passes on when someone installs the app from an open project page.</summary>
    public static string? GetLinkFromReferrer(string? referrer)
    {
        if (referrer is null || referrer.Length > MaxLinkLength) return null;
        return HttpUtility.ParseQueryString(referrer)[ReferrerParameter];
    }
}
