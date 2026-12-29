using System.Globalization;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.Extensions.Options;

namespace FwHeadless.Routes;

public static class MediaUploadLimit
{
    /// <summary>
    /// How much of a refused upload is read. Only a bound on wasted work: what is allowed is
    /// <see cref="FwHeadlessConfig.MaxUploadFileSizeKb"/>. Above this, the answer can still get lost.
    /// </summary>
    public const long MaxDiscardedBytes = 512 * 1024 * 1024;

    /// <summary>
    /// Refuses uploads that are too large, after reading them to the end. If the answer comes while a proxy is still
    /// sending, nginx can cut the answer off, and the client sees a broken connection instead of the reason.
    /// Must run before anything reads the form, because Kestrel then answers early for more than its own 30 MB.
    /// </summary>
    public static IApplicationBuilder UseMediaUploadLimit(this IApplicationBuilder app)
    {
        return app.Use(async (context, next) =>
        {
            var maxSize = context.RequestServices.GetRequiredService<IOptions<FwHeadlessConfig>>().Value.MaxUploadFileSizeBytes;
            if (context.Request.ContentLength is not { } size || size <= maxSize
                || !context.Request.Path.StartsWithSegments(MediaFileRoutes.RootRoute))
            {
                await next(context);
                return;
            }

            if (size <= MaxDiscardedBytes)
            {
                if (context.Features.Get<IHttpMaxRequestBodySizeFeature>() is { IsReadOnly: false } kestrelLimit)
                    kestrelLimit.MaxRequestBodySize = size;
                await context.Request.Body.CopyToAsync(Stream.Null, context.RequestAborted);
            }
            await TooLarge(maxSize).ExecuteAsync(context);
        });
    }

    public static ProblemHttpResult TooLarge(long maxSize) => TypedResults.Problem(statusCode: StatusCodes.Status413PayloadTooLarge,
        detail: $"Max upload size is {maxSize.ToString(NumberFormatInfo.InvariantInfo)} bytes, try reducing image quality or downsampling audio");
}
