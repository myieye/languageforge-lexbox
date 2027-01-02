using System.Net;
using System.Net.Sockets;
using System.Text;
using FluentAssertions;
using FwHeadless;
using FwHeadless.Routes;
using LexBoxApi.Proxies;
using LexCore.Config;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Testing.FwHeadless;

/// <summary>Real servers and connections: the proxy of LexBoxApi in front of FwHeadless's rule, as when an upload comes in</summary>
public class MediaUploadLimitTests : IAsyncLifetime
{
    private const int LimitInBytes = 10240 * 1024;
    private WebApplication _fwHeadless = null!;
    private WebApplication _lexbox = null!;

    public async Task InitializeAsync()
    {
        _fwHeadless = await Start(maxRequestBodySize: 30_000_000, services =>
        {
            services.AddProblemDetails();
            services.AddSingleton(Options.Create(new FwHeadlessConfig
            {
                LexboxUrl = "http://localhost/", LexboxUsername = "", LexboxPassword = "", ProjectStorageRoot = "", MediaFileAuthority = ""
            }));
        }, app =>
        {
            app.UseMediaUploadLimit();
            app.MapPost(MediaFileRoutes.RootRoute, ([FromForm] IFormFile file) => file.Length).DisableAntiforgery();
        });
        _lexbox = await Start(maxRequestBodySize: null, services =>
        {
            services.AddHttpForwarder();
            services.AddSingleton(new HttpMessageInvoker(new SocketsHttpHandler { UseProxy = false, AllowAutoRedirect = false }));
            services.AddSingleton(Options.Create(new MediaFileConfig { FwHeadlessUrl = Url(_fwHeadless) }));
            services.AddAuthorization(options =>
            {
                foreach (var policy in new[] { FileUploadProxy.UserCanUploadMediaFilesPolicy, FileUploadProxy.UserCanDownloadMediaFilesPolicy, FileUploadProxy.UserCanListMediaFilesPolicy })
                    options.AddPolicy(policy, p => p.RequireAssertion(_ => true));
            });
        }, app =>
        {
            app.UseAuthorization();
            app.MapFileUploadProxy();
        });
    }

    public async Task DisposeAsync()
    {
        await _lexbox.DisposeAsync();
        await _fwHeadless.DisposeAsync();
    }

    [Theory]
    [InlineData(LimitInBytes + 1)]
    [InlineData(25 * 1024 * 1024)]
    [InlineData(40 * 1024 * 1024)] // more than Kestrel's own limit
    [InlineData(120 * 1024 * 1024)]
    public async Task ATooLargeUpload_IsReadToTheEndAndGetsTheWholeAnswer(int size)
    {
        var answer = await SendAll(_lexbox, size, size);

        answer.Should().StartWith("HTTP/1.1 413 ").And.Contain($"Max upload size is {LimitInBytes} bytes");
    }

    [Fact]
    public async Task AnUploadWithinTheLimit_GetsThrough()
    {
        (await SendAll(_lexbox, LimitInBytes, LimitInBytes)).Should().StartWith("HTTP/1.1 200 ");
    }

    [Fact]
    public async Task AnAbsurdlyLargeUpload_IsRefusedWithoutReadingIt()
    {
        (await SendAll(_fwHeadless, MediaUploadLimit.MaxDiscardedBytes + 1, 0)).Should().StartWith("HTTP/1.1 413 ");
    }

    /// <summary>Like nginx, it doesn't look at the answer before everything is sent. It fails when the server hangs up meanwhile</summary>
    private static async Task<string> SendAll(WebApplication server, long contentLength, int sent)
    {
        using var client = new TcpClient();
        await client.ConnectAsync(IPAddress.Loopback, new Uri(Url(server)).Port);
        await using var stream = client.GetStream();
        var start = "--b\r\nContent-Disposition: form-data; name=\"file\"; filename=\"a.wav\"\r\n\r\n"u8.ToArray();
        var end = "\r\n--b--\r\n"u8.ToArray();
        await stream.WriteAsync(Encoding.ASCII.GetBytes($"POST {MediaFileRoutes.RootRoute}/ HTTP/1.1\r\nHost: localhost\r\nConnection: close\r\n"
            + $"Content-Type: multipart/form-data; boundary=b\r\nContent-Length: {contentLength}\r\n\r\n"));
        if (sent > 0)
        {
            await stream.WriteAsync(start);
            await stream.WriteAsync(new byte[sent - start.Length - end.Length]);
            await stream.WriteAsync(end);
        }
        using var reader = new StreamReader(stream);
        return await reader.ReadToEndAsync().WaitAsync(TimeSpan.FromSeconds(60));
    }

    private static async Task<WebApplication> Start(long? maxRequestBodySize, Action<IServiceCollection> addServices, Action<WebApplication> configure)
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.Logging.ClearProviders();
        // LexBoxApi has none, FwHeadless has Kestrel's default
        builder.WebHost.ConfigureKestrel(o => o.Limits.MaxRequestBodySize = maxRequestBodySize);
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        addServices(builder.Services);
        var app = builder.Build();
        configure(app);
        await app.StartAsync();
        return app;
    }

    private static string Url(WebApplication app) => app.Urls.Single() + "/";
}
