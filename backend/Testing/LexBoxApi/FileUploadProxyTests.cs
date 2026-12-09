using FluentAssertions;
using LexBoxApi.Proxies;
using LexCore.ServiceInterfaces;
using LexCore.Sync;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Moq;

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

    [Theory]
    [InlineData("POST", true, true)]
    [InlineData("POST", false, false)]
    [InlineData("GET", true, false)]
    public async Task ManagedProjectIdIsTheUploadsProjectWhenTheCallerManagesIt(string method, bool callerManages, bool expectProjectId)
    {
        var projectId = Guid.NewGuid();
        var permissionService = new Mock<IPermissionService>();
        permissionService.Setup(p => p.CanManageProjectNow(projectId)).ReturnsAsync(callerManages);
        var context = new DefaultHttpContext
        {
            RequestServices = new ServiceCollection().AddSingleton(permissionService.Object).BuildServiceProvider()
        };
        context.Request.Method = method;
        context.Request.QueryString = new QueryString($"?projectId={projectId}");

        var managedProjectId = await FileUploadProxy.ManagedProjectId(context);

        managedProjectId.Should().Be(expectProjectId ? projectId : null);
    }
}
