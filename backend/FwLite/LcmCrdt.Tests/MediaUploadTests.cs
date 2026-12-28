using System.Net;
using System.Text;
using LcmCrdt.MediaServer;
using LcmCrdt.RemoteSync;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using MiniLcm.Media;
using MiniLcm.Project;
using Refit;
using SIL.Harmony.Resource;

namespace LcmCrdt.Tests;

/// <summary>What is uploaded reaches everybody, and nobody uploads that file again.</summary>
public class MediaUploadTests : IAsyncLifetime
{
    private readonly FakeServer _server = new();
    private readonly MiniLcmApiFixture _fixture;

    public MediaUploadTests()
    {
        _fixture = MiniLcmApiFixture.Create(configureServices: services =>
        {
            services.RemoveAll<IServerHttpClientProvider>();
            services.AddSingleton<IServerHttpClientProvider>(_server);
            services.RemoveAll<IRefitHttpServiceFactory>();
            services.AddSingleton<IRefitHttpServiceFactory>(_server);
        });
    }

    public Task InitializeAsync() => _fixture.InitializeAsync();
    public Task DisposeAsync() => _fixture.DisposeAsync();

    private LcmMediaService MediaService => _fixture.GetService<LcmMediaService>();

    private async Task<HarmonyResource<LcmFileMetadata>> Save(string content)
    {
        _server.Status = ConnectionStatus.Offline;
        var saved = (await MediaService.SaveFile(new MemoryStream(Encoding.UTF8.GetBytes(content)), new LcmFileMetadata("story.wav", "audio/wav"))).resource;
        _server.Status = ConnectionStatus.Online;
        return saved;
    }

    private async Task<Guid[]> Pending() =>
        [.. (await _fixture.GetService<ResourceService<LcmFileMetadata>>().ListResourcesPendingUpload()).Select(r => r.Id)];

    [Fact]
    public async Task ADamagedOrMissingFile_IsNotUploaded_ButTheOthersAre()
    {
        var damaged = await Save("the first story");
        var missing = await Save("the second story");
        var good = await Save("the third story");
        await File.WriteAllTextAsync(damaged.LocalPath!, "the first");
        File.Delete(missing.LocalPath!);

        await MediaService.UploadPendingResources();

        _server.Uploaded.Should().Equal(new Dictionary<Guid, string> { [good.Id] = "the third story" });
        (await Pending()).Should().BeEquivalentTo([damaged.Id, missing.Id]);
    }

    [Fact]
    public async Task AFileThatANearbyDeviceRepairsDuringTheUpload_IsUploadedRepaired()
    {
        var contents = new Dictionary<Guid, string>();
        foreach (var content in new[] { "the first story", "the second story" }) contents[(await Save(content)).Id] = content;
        // the one that is listed first, so it's only repaired in time if damaged files wait for the others
        var damaged = (await Pending())[0];
        var path = (await _fixture.GetService<ResourceService<LcmFileMetadata>>().GetLocalResource(damaged))!.LocalPath;
        await File.WriteAllTextAsync(path, "the");
        _server.BeforeFirstUpload = async () =>
            (await MediaService.AddLocalCopy(damaged, new MemoryStream(Encoding.UTF8.GetBytes(contents[damaged])), "story.wav")).Should().BeTrue();

        await MediaService.UploadPendingResources();

        _server.Uploaded.Should().BeEquivalentTo(contents);
        (await Pending()).Should().BeEmpty();
    }

    [Fact]
    public async Task AFileThatTheServerRefuses_DoesNotStopTheOthers()
    {
        for (var i = 0; i < 4; i++) await Save($"story {i}");
        _server.Failures.Enqueue(new InvalidDataException("refused"));

        var upload = () => MediaService.UploadPendingResources();

        await upload.Should().ThrowAsync<InvalidDataException>();
        _server.Uploaded.Should().HaveCount(3);
        (await Pending()).Should().ContainSingle().Which.Should().Be(_server.Attempts[0]);
        await upload.Should().NotThrowAsync();
        (await Pending()).Should().BeEmpty();
    }

    [Fact]
    public async Task TwoFilesThatTheServerRefuses_AreBothReported()
    {
        for (var i = 0; i < 4; i++) await Save($"story {i}");
        _server.Failures.Enqueue(new InvalidDataException("first"));
        _server.Failures.Enqueue(new InvalidDataException("second"));

        var upload = () => MediaService.UploadPendingResources();

        (await upload.Should().ThrowAsync<AggregateException>()).Which.InnerExceptions.Select(e => e.Message).Should().Equal("first", "second");
        (await Pending()).Should().BeEquivalentTo(_server.Attempts[..2]);
    }

    [Theory]
    [InlineData(1, "unreachable")]
    [InlineData(2, "timeout", "timeout")]
    [InlineData(2, "gateway timeout", "timeout")]
    [InlineData(4, "timeout")]
    public async Task WhenTheServerIsGoneOrTooSlow_TheOtherFilesAreNotTried(int attempts, params string[] failures)
    {
        for (var i = 0; i < 4; i++) await Save($"story {i}");
        foreach (var failure in failures) _server.Failures.Enqueue(await RefitFailure(failure));

        var upload = () => MediaService.UploadPendingResources();

        await upload.Should().ThrowAsync<Exception>();
        _server.Attempts.Should().HaveCount(attempts);
        (await Pending()).Should().HaveCount(4 - attempts + failures.Length);
    }

    [Fact]
    public async Task FilesThatAlwaysTimeOut_DoNotKeepTheOthersFromEverBeingUploaded()
    {
        for (var i = 0; i < 4; i++) await Save($"story {i}");
        _server.TooBig = (await Pending())[..2];

        for (var i = 0; i < 100 && _server.Uploaded.Count < 2; i++)
        {
            try { await MediaService.UploadPendingResources(); } catch (Exception) { }
        }

        _server.Uploaded.Should().HaveCount(2);
    }

    /// <summary>What the real client throws, which can wrap the original error.</summary>
    private static async Task<Exception> RefitFailure(string kind)
    {
        using var client = new HttpClient(new FailingHandler(kind switch
        {
            "timeout" => Task.FromException<HttpResponseMessage>(new TaskCanceledException("timeout", new TimeoutException())),
            "unreachable" => Task.FromException<HttpResponseMessage>(new HttpRequestException(HttpRequestError.ConnectionError)),
            "gateway timeout" => Task.FromResult(new HttpResponseMessage(HttpStatusCode.GatewayTimeout) { RequestMessage = new HttpRequestMessage() }),
            _ => throw new ArgumentOutOfRangeException(nameof(kind)),
        })) { BaseAddress = new Uri("http://localhost") };
        var call = () => RestService.For<IMediaServerClient>(client).GetFileMetadata(Guid.NewGuid());
        return (await call.Should().ThrowAsync<Exception>()).Which;
    }

    private class FailingHandler(Task<HttpResponseMessage> answer) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) => answer;
    }

    private class FakeServer : IServerHttpClientProvider, IRefitHttpServiceFactory, IMediaServerClient
    {
        public ConnectionStatus Status { get; set; }
        public Func<Task>? BeforeFirstUpload { get; set; }
        /// <summary>One for each upload, until there are none left.</summary>
        public Queue<Exception> Failures { get; } = [];
        /// <summary>These always time out.</summary>
        public Guid[] TooBig { get; set; } = [];
        public List<Guid> Attempts { get; } = [];
        public Dictionary<Guid, string> Uploaded { get; } = [];

        public ValueTask<HttpClient> GetHttpClient() => ValueTask.FromResult(new HttpClient());
        ValueTask<ConnectionStatus> IServerHttpClientProvider.ConnectionStatus(bool forceRefresh) => ValueTask.FromResult(Status);
        public T Service<T>(HttpClient client) => (T)(object)this;

        public async Task<MediaUploadFileResponse> UploadFile(MultipartItem file, Guid projectId, string fileId,
            string? author = null, string? filename = null)
        {
            Attempts.Add(Guid.Parse(fileId));
            if (Failures.TryDequeue(out var failure)) throw failure;
            if (TooBig.Contains(Guid.Parse(fileId))) throw new TaskCanceledException();
            if (Uploaded.Count == 0 && BeforeFirstUpload is not null) await BeforeFirstUpload();
            Uploaded[Guid.Parse(fileId)] = await File.ReadAllTextAsync(((FileInfoPart)file).Value.FullName);
            return new MediaUploadFileResponse(Guid.Parse(fileId), null);
        }

        public Task<LcmFileMetadata> GetFileMetadata(Guid fileId) => throw new NotSupportedException();
        public Task<HttpResponseMessage> DownloadFile(Guid fileId) => throw new NotSupportedException();
    }
}
