using FluentAssertions;
using LexBoxApi.Proxies;
using LexCore.Sync;
using Microsoft.AspNetCore.Http;

namespace Testing.LexBoxApi;

public class FileUploadProxyTests
{
    private static async Task<HttpRequestMessage> Transform(Guid? managedProjectId)
    {
        var context = new DefaultHttpContext();
        context.Request.Method = HttpMethods.Put;
        context.Request.Path = $"/api/media/{Guid.NewGuid()}";
        context.Request.Headers[MediaFileApi.ManagedProjectHeader] = Guid.NewGuid().ToString();
        var proxyRequest = new HttpRequestMessage();
        await new FileUploadProxy.ManagedProjectHeaderTransformer(managedProjectId)
            .TransformRequestAsync(context, proxyRequest, "http://fw-headless:8081/", CancellationToken.None);
        return proxyRequest;
    }

    [Fact]
    public async Task ForwardedRequestNamesOnlyTheProjectLexboxFoundTheCallerManages()
    {
        var managedProjectId = Guid.NewGuid();

        var proxyRequest = await Transform(managedProjectId);

        proxyRequest.Headers.GetValues(MediaFileApi.ManagedProjectHeader).Should().Equal(managedProjectId.ToString());
    }

    [Fact]
    public async Task ForwardedRequestDropsTheCallersManagedProject()
    {
        var proxyRequest = await Transform(null);

        proxyRequest.Headers.Contains(MediaFileApi.ManagedProjectHeader).Should().BeFalse();
    }
}
