using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Headers;
using LcmCrdt.Changes;
using LcmCrdt.MediaServer;
using LcmCrdt.MiniLcmImp;
using LcmCrdt.RemoteSync;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Time.Testing;
using MiniLcm.Media;
using MiniLcm.Project;
using Refit;
using SIL.Harmony.Changes;
using SIL.Harmony.Resource;

namespace LcmCrdt.Tests;

public class PluginFileDownloadTests : IAsyncLifetime
{
    private readonly FakeMediaServerClient _server = new();
    private readonly MiniLcmApiFixture _fixture;

    public PluginFileDownloadTests()
    {
        _fixture = MiniLcmApiFixture.Create(configureServices: services =>
        {
            services.RemoveAll<IServerHttpClientProvider>();
            services.AddSingleton<IServerHttpClientProvider, OnlineHttpClientProvider>();
            services.RemoveAll<IRefitHttpServiceFactory>();
            services.AddSingleton<IRefitHttpServiceFactory>(new FakeMediaServerFactory(_server));
        });
    }

    public async Task InitializeAsync() => await _fixture.InitializeAsync();
    public async Task DisposeAsync() => await _fixture.DisposeAsync();

    private CrdtPluginApi PluginApi => _fixture.GetService<CrdtPluginApi>();
    private LcmMediaService MediaService => _fixture.GetService<LcmMediaService>();
    private Guid ClientId => _fixture.GetService<CurrentProjectService>().ProjectData.ClientId;

    /// <summary>A plugin added on another device: its file is on the server but not on this device.</summary>
    private async Task<Plugin> AddSyncedPlugin(string html)
    {
        var plugin = new Plugin { Id = Guid.NewGuid(), Name = "Synced", MediaUri = await AddServerFile(html) };
        await _fixture.DataModel.AddChange(ClientId, new CreatePluginChange(plugin.Id, plugin));
        return plugin;
    }

    private async Task<MediaUri> AddServerFile(string html)
    {
        var fileId = Guid.NewGuid();
        _server.Files[fileId] = html;
        await _fixture.DataModel.AddChange(ClientId,
            new CreateRemoteResourceChange<LcmFileMetadata>(fileId, fileId.ToString("N")));
        return new MediaUri(fileId, "test.lexbox.org");
    }

    private async Task<string?> CachedHtml(MediaUri mediaUri)
    {
        var file = await MediaService.GetFileStream(mediaUri.FileId, downloadIfMissing: false);
        if (file.Stream is null) return null;
        using var reader = new StreamReader(file.Stream);
        return await reader.ReadToEndAsync();
    }

    [Fact]
    public async Task DownloadMissingFiles_DownloadsTheFileOfASyncedPlugin()
    {
        var plugin = await AddSyncedPlugin("<p>synced</p>");

        await PluginApi.DownloadMissingFiles();

        (await CachedHtml(plugin.MediaUri)).Should().Be("<p>synced</p>");
    }

    [Fact]
    public async Task DownloadMissingFiles_SkipsFilesAlreadyOnThisDevice()
    {
        var plugin = await AddSyncedPlugin("<p>synced</p>");
        await PluginApi.DownloadMissingFiles();

        await PluginApi.DownloadMissingFiles();

        _server.Requests.Should().Equal(plugin.MediaUri.FileId);
    }

    [Fact]
    public async Task DownloadMissingFiles_KeepsGoingAfterAFileFails()
    {
        var missingOnServer = new[] { await AddSyncedPlugin("<p>missing 1</p>"), await AddSyncedPlugin("<p>missing 2</p>") };
        foreach (var missing in missingOnServer) _server.Files.TryRemove(missing.MediaUri.FileId, out _);
        var plugin = await AddSyncedPlugin("<p>synced</p>");

        await PluginApi.DownloadMissingFiles();

        // both failures were tried, whatever the order
        _server.Requests.Should().Contain(missingOnServer.Select(p => p.MediaUri.FileId));
        (await CachedHtml(plugin.MediaUri)).Should().Be("<p>synced</p>");
    }

    [Fact]
    public async Task DownloadIfMissing_LeavesNoUnobservedExceptionWhenItFails()
    {
        var fileId = (await AddServerFile("<p>missing</p>")).FileId;
        _server.Files.TryRemove(fileId, out _);
        var unobserved = new ConcurrentQueue<Exception>();
        EventHandler<UnobservedTaskExceptionEventArgs> onUnobserved = (_, e) => unobserved.Enqueue(e.Exception);
        TaskScheduler.UnobservedTaskException += onUnobserved;
        try
        {
            var download = () => MediaService.DownloadIfMissing(fileId);
            await download.Should().ThrowAsync<Exception>();
            GC.Collect();
            GC.WaitForPendingFinalizers();
        }
        finally
        {
            TaskScheduler.UnobservedTaskException -= onUnobserved;
        }

        // the app logs unobserved exceptions as errors, which are reported to Mixpanel
        unobserved.Should().NotContain(e => e.ToString().Contains(fileId.ToString()));
    }

    [Fact]
    public async Task DownloadIfMissing_SkipsAFileNotOnTheServerYet()
    {
        var fileId = Guid.NewGuid();
        await _fixture.DataModel.AddChange(ClientId, new CreateRemoteResourcePendingUploadChange<LcmFileMetadata>(fileId));

        await MediaService.DownloadIfMissing(fileId);

        _server.Requests.Should().BeEmpty();
    }

    [Fact]
    public async Task DownloadMissingFiles_DownloadsTheNewFileOfAnEditedPlugin()
    {
        var plugin = await AddSyncedPlugin("<p>v1</p>");
        var edited = plugin with { MediaUri = await AddServerFile("<p>v2</p>") };
        await _fixture.DataModel.AddChange(ClientId, new EditPluginChange(plugin.Id, edited));

        await PluginApi.DownloadMissingFiles();

        _server.Requests.Should().Equal(edited.MediaUri.FileId);
        (await CachedHtml(edited.MediaUri)).Should().Be("<p>v2</p>");
    }

    [Fact]
    public async Task DownloadMissingFiles_SkipsDeletedPlugins()
    {
        var plugin = await AddSyncedPlugin("<p>deleted</p>");
        await _fixture.DataModel.AddChange(ClientId, new DeleteChange<Plugin>(plugin.Id));

        await PluginApi.DownloadMissingFiles();

        _server.Requests.Should().BeEmpty();
    }

    [Fact]
    public async Task DownloadMissingFiles_WaitsBeforeRetryingAFailedFile()
    {
        var time = new FakeTimeProvider(DateTimeOffset.UtcNow);
        var pluginApi = ActivatorUtilities.CreateInstance<CrdtPluginApi>(_fixture.GetService<IServiceProvider>(), time);
        var plugin = await AddSyncedPlugin("<p>synced</p>");
        _server.Files.TryRemove(plugin.MediaUri.FileId, out var html);
        await pluginApi.DownloadMissingFiles();

        await pluginApi.DownloadMissingFiles();
        _server.Requests.Should().ContainSingle();

        _server.Files[plugin.MediaUri.FileId] = html!;
        time.Advance(CrdtPluginApi.RetryFailedDownloadAfter);
        await pluginApi.DownloadMissingFiles();
        (await CachedHtml(plugin.MediaUri)).Should().Be("<p>synced</p>");
    }

    [Fact]
    public async Task DownloadMissingFiles_SharesTheDownloadWithAPluginOpenedMeanwhile() =>
        await AssertDownloadMissingFilesSharesTheDownloadWith(async fileId => (await MediaService.GetFileStream(fileId)).Stream!.Dispose());

    [Fact]
    public async Task DownloadMissingFiles_SharesTheDownloadWithTheMediaManager() =>
        await AssertDownloadMissingFilesSharesTheDownloadWith(fileId => MediaService.DownloadResources([fileId]));

    private async Task AssertDownloadMissingFilesSharesTheDownloadWith(Func<Guid, Task> download)
    {
        var plugin = await AddSyncedPlugin("<p>synced</p>");
        var release = new TaskCompletionSource();
        _server.Hold = release.Task;
        try
        {
            var downloadMissing = PluginApi.DownloadMissingFiles();
            (await _server.WaitForRequest(TimeSpan.FromSeconds(10))).Should().BeTrue();

            var other = download(plugin.MediaUri.FileId);
            // a second download reaches the server right away; sharing the first one never does
            (await _server.WaitForRequest(TimeSpan.FromMilliseconds(500))).Should().BeFalse();
            release.SetResult();
            await other;
            await downloadMissing;
        }
        finally
        {
            release.TrySetResult();
        }

        _server.Requests.Should().ContainSingle();
        (await CachedHtml(plugin.MediaUri)).Should().Be("<p>synced</p>");
    }

    private class OnlineHttpClientProvider : IServerHttpClientProvider
    {
        public ValueTask<HttpClient> GetHttpClient() => ValueTask.FromResult(new HttpClient());
        public ValueTask<ConnectionStatus> ConnectionStatus(bool forceRefresh = false) =>
            ValueTask.FromResult(MiniLcm.Project.ConnectionStatus.Online);
    }

    private class FakeMediaServerFactory(FakeMediaServerClient client) : IRefitHttpServiceFactory
    {
        public T Service<T>(HttpClient _)
        {
            if (typeof(T) != typeof(IMediaServerClient)) throw new NotSupportedException(typeof(T).Name);
            return (T)(object)client;
        }
    }

    private class FakeMediaServerClient : IMediaServerClient
    {
        private readonly SemaphoreSlim _requestsReceived = new(0);
        public ConcurrentDictionary<Guid, string> Files { get; } = new();
        public ConcurrentQueue<Guid> Requests { get; } = new();
        public Task Hold { get; set; } = Task.CompletedTask;

        public async Task<bool> WaitForRequest(TimeSpan timeout) => await _requestsReceived.WaitAsync(timeout);

        public async Task<HttpResponseMessage> DownloadFile(Guid fileId)
        {
            Requests.Enqueue(fileId);
            _requestsReceived.Release();
            await Hold;
            if (!Files.TryGetValue(fileId, out var html)) return new HttpResponseMessage(HttpStatusCode.NotFound);
            var content = new StringContent(html);
            content.Headers.ContentDisposition = new ContentDispositionHeaderValue("attachment") { FileName = $"{fileId:N}.html" };
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = content };
        }

        public Task<MediaUploadFileResponse> UploadFile(MultipartItem file, Guid projectId, string fileId,
            string? author = null, string? filename = null) => throw new NotSupportedException();
        public Task<LcmFileMetadata> GetFileMetadata(Guid fileId) => throw new NotSupportedException();
    }
}
