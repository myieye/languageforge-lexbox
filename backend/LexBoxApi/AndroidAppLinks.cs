using LexBoxApi.Config;
using Microsoft.Extensions.Options;

namespace LexBoxApi;

/// <summary>
/// Lets Android open <c>/open/{project id}</c> in the FieldWorks Lite app.
/// See https://developer.android.com/training/app-links/configure-assetlinks
/// </summary>
public static class AndroidAppLinks
{
    public static void MapAndroidAppLinks(this IEndpointRouteBuilder builder)
    {
        builder.MapGet("/.well-known/assetlinks.json", (IOptions<ProjectLinksConfig> options) =>
        {
            var config = options.Value;
            if (!config.Enabled || config.AndroidCertFingerprints is []) return Results.NotFound();
            // a dictionary, because the names of the fields are Google's
            return Results.Json(new[]
            {
                new Dictionary<string, object>
                {
                    ["relation"] = new[] { "delegate_permission/common.handle_all_urls" },
                    ["target"] = new Dictionary<string, object>
                    {
                        ["namespace"] = "android_app",
                        ["package_name"] = config.AndroidPackageName,
                        ["sha256_cert_fingerprints"] = config.AndroidCertFingerprints
                    }
                }
            });
        }).AllowAnonymous();
    }
}
