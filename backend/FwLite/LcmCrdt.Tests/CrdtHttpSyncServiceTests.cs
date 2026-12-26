using System.Globalization;
using System.Net;
using System.Text.Json;
using LcmCrdt.RemoteSync;
using LcmCrdt.Utils;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;
using Refit;
using SIL.Harmony;
using SIL.Harmony.Core;

namespace LcmCrdt.Tests;

public class CrdtHttpSyncServiceTests
{
    private const string Authority = "lexbox.org";

    private sealed class StubSyncHttp(Func<HttpStatusCode> status, ApiResponse<ChangesResult<Commit>>? changes = null) : ISyncHttp
    {
        public int HealthCheckCalls { get; private set; }

        public Task<HttpResponseMessage> HealthCheck()
        {
            HealthCheckCalls++;
            return Task.FromResult(new HttpResponseMessage(status()));
        }

        Task ISyncHttp.AddRange(Guid id, IEnumerable<Commit> commits, Guid? clientId) => throw new NotSupportedException();
        Task<SyncState> ISyncHttp.GetSyncState(Guid id) => throw new NotSupportedException();
        Task<ApiResponse<ChangesResult<Commit>>> ISyncHttp.GetChanges(Guid id, SyncState otherHeads, string appVersion) =>
            changes is null ? throw new NotSupportedException() : Task.FromResult(changes);
    }

    private static CrdtHttpSyncService NewService(IMemoryCache cache) =>
        new(NullLogger<CrdtHttpSyncService>.Instance, refitFactory: null!, cache);

    [Fact]
    public async Task FailedHealthCheck_IsCached_UntilInvalidated()
    {
        var serverHealthy = false;
        var http = new StubSyncHttp(() => serverHealthy ? HttpStatusCode.OK : HttpStatusCode.ServiceUnavailable);
        using var cache = new MemoryCache(new MemoryCacheOptions());
        var service = NewService(cache);

        (await service.ShouldSync(http, Authority)).Should().BeFalse();
        // The server recovers, but the failed verdict is cached, so a second call must not re-probe.
        serverHealthy = true;
        (await service.ShouldSync(http, Authority)).Should().BeFalse("a failed health check is cached");
        http.HealthCheckCalls.Should().Be(1, "the cached verdict short-circuits the probe");

        // A recovery signal drops the stale verdict so the next sync re-probes instead of being locked out.
        CrdtHttpSyncService.InvalidateServerHealth(cache, Authority);
        (await service.ShouldSync(http, Authority)).Should().BeTrue();
        http.HealthCheckCalls.Should().Be(2);
    }

    private sealed class RecordingHandler : HttpMessageHandler
    {
        public List<HttpRequestMessage> Requests { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests.Add(request);
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("""{"missingFromClient": [], "serverSyncState": {"clientHeads": {}}}""", System.Text.Encoding.UTF8, "application/json")
            });
        }
    }

    [Fact]
    public async Task ADownload_SaysWhichAppVersionAsks()
    {
        var handler = new RecordingHandler();
        var http = new RefitHttpServiceFactory(new RefitSettings(new SystemTextJsonContentSerializer(TestJsonOptions.Sync())))
            .Service<ISyncHttp>(new HttpClient(handler) { BaseAddress = new Uri("https://" + Authority) });
        using var cache = new MemoryCache(new MemoryCacheOptions());
        ISyncable syncable = new CrdtProjectSync(http, Guid.NewGuid(), Guid.NewGuid(), NewService(cache), Authority);

        await syncable.GetChanges(new SyncState(new Dictionary<Guid, long>()));

        var version = handler.Requests.Should().ContainSingle().Which.Headers.GetValues("FwLite-App-Version").Should().ContainSingle().Subject;
        version.Should().NotBeEmpty().And.NotContain("+");
        AppVersion.Version.Should().StartWith(version);
    }

    private static async Task<CrdtSyncException> DownloadFailure(HttpStatusCode status, Exception? cause = null)
    {
        var response = new HttpResponseMessage(status);
        var request = new HttpRequestMessage(HttpMethod.Post, "https://" + Authority);
        var settings = new RefitSettings();
        var error = await ApiException.Create("The request failed.", request, HttpMethod.Post, response, settings, cause);
        var http = new StubSyncHttp(() => HttpStatusCode.OK, new ApiResponse<ChangesResult<Commit>>(response, null, settings, error));
        using var cache = new MemoryCache(new MemoryCacheOptions());
        ISyncable syncable = new CrdtProjectSync(http, Guid.NewGuid(), Guid.NewGuid(), NewService(cache), Authority);

        var download = () => syncable.GetChanges(new SyncState(new Dictionary<Guid, long>()));

        return (await download.Should().ThrowAsync<CrdtSyncException>()).Which;
    }

    [Fact]
    public async Task AChangeThatCantBeRead_IsReportedAsLikelyOutOfDate()
    {
        var failure = await DownloadFailure(HttpStatusCode.OK, new JsonException("unknown enum value"));

        failure.Message.Should().Contain("likely out of date");
        failure.InnerException.Should().BeOfType<JsonException>();
    }

    [Fact]
    public async Task AServerError_IsReportedWithItsStatus_NotAsOutOfDate()
    {
        var failure = await DownloadFailure((HttpStatusCode)520);

        failure.Message.Should().NotContain("out of date").And.Contain("520");
        failure.InnerException.Should().BeOfType<ApiException>().Which.StatusCode.Should().Be((HttpStatusCode)520);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("2026-01-02T03:04:05Z")]
    public async Task DownloadedCommits_GetThisSyncsDate_NotTheServersDate(string? date)
    {
        DateTimeOffset? syncDate = date is null ? null : DateTimeOffset.Parse(date, CultureInfo.InvariantCulture);
        var commit = JsonSerializer.Deserialize<Commit>("""
            {
              "id": "0d3c0b0e-3f0c-4b5e-9d52-5a3f0f0f0001",
              "clientId": "0d3c0b0e-3f0c-4b5e-9d52-5a3f0f0f0002",
              "hybridDateTime": {"dateTime": "2026-01-01T00:00:00Z", "counter": 0},
              "metadata": {"extraMetadata": {}},
              "changeEntities": []
            }
            """, TestJsonOptions.Sync())!;
        commit.SetSyncDate(DateTimeOffset.UnixEpoch);
        var state = new SyncState(new Dictionary<Guid, long>());
        var response = new ApiResponse<ChangesResult<Commit>>(new HttpResponseMessage(HttpStatusCode.OK),
            new ChangesResult<Commit>([commit], state), new RefitSettings());
        using var cache = new MemoryCache(new MemoryCacheOptions());
        ISyncable syncable = new CrdtProjectSync(new StubSyncHttp(() => HttpStatusCode.OK, response), Guid.NewGuid(), Guid.NewGuid(),
            NewService(cache), Authority, syncDate);

        var changes = await syncable.GetChanges(state);

        changes.MissingFromClient.Should().ContainSingle().Which.SyncDate().Should().Be(syncDate);
    }
}
