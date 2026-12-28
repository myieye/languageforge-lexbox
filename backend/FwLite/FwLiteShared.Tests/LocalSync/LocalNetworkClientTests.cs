using System.Net;
using System.Net.Sockets;
using System.Text;
using FwLiteShared.LocalSync.Hosting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting.Internal;

namespace FwLiteShared.Tests.LocalSync;

/// <summary>Text and files for a device nearby go straight to it, never out of the local network.</summary>
public class LocalNetworkClientTests
{
    public static TheoryData<string> Clients => [LocalSyncJoiner.HttpClientName, LocalSyncJoiner.MediaHttpClientName];

    private static ServiceProvider Services() => new ServiceCollection()
        .AddSingleton<IConfiguration>(new ConfigurationBuilder().Build())
        .AddFwLiteShared(new HostingEnvironment { EnvironmentName = "Development" })
        .BuildServiceProvider();

    [Theory]
    [MemberData(nameof(Clients))]
    public async Task ARedirect_IsNotFollowed(string name)
    {
        await using var services = Services();
        using var nearby = new TcpListener(IPAddress.Loopback, 0);
        nearby.Start();
        using var elsewhere = new TcpListener(IPAddress.Loopback, 0);
        elsewhere.Start();
        var answer = Task.Run(async () =>
        {
            using var connection = await nearby.AcceptTcpClientAsync();
            _ = await connection.GetStream().ReadAsync(new byte[4096]);
            await connection.GetStream().WriteAsync(Encoding.ASCII.GetBytes(
                $"HTTP/1.1 307 Temporary Redirect\r\nLocation: http://{elsewhere.LocalEndpoint}/\r\nContent-Length: 0\r\nConnection: close\r\n\r\n"));
        });
        using var client = services.GetRequiredService<IHttpClientFactory>().CreateClient(name);
        client.Timeout = TimeSpan.FromSeconds(5);

        using var response = await client.PutAsync($"http://{nearby.LocalEndpoint}/", new ByteArrayContent([1, 2, 3]));

        await answer;
        response.StatusCode.Should().Be(HttpStatusCode.TemporaryRedirect);
        elsewhere.Pending().Should().BeFalse();
    }

    [Theory]
    [MemberData(nameof(Clients))]
    public void AProxy_IsNotUsed(string name)
    {
        using var services = Services();

        var handler = services.GetRequiredService<IHttpMessageHandlerFactory>().CreateHandler(name);
        while (handler is DelegatingHandler { InnerHandler: { } inner }) handler = inner;

        handler.Should().BeOfType<SocketsHttpHandler>().Which.UseProxy.Should().BeFalse();
    }
}
