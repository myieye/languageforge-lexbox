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
        await Save("the first story");
        var damaged = await Save("the second story");
        await File.WriteAllTextAsync(damaged.LocalPath!, "the second");
        _server.BeforeFirstUpload = async () =>
            (await MediaService.AddLocalCopy(damaged.Id, new MemoryStream("the second story"u8.ToArray()), "story.wav")).Should().BeTrue();

        await MediaService.UploadPendingResources();

        _server.Uploaded.Should().HaveCount(2);
        _server.Uploaded[damaged.Id].Should().Be("the second story");
        (await Pending()).Should().BeEmpty();
    }

    [Fact]
    public async Task AFileThatTheServerRefuses_DoesntStopTheOthers()
    {
        var refused = await Save("the first story");
        var others = new[] { await Save("the second story"), await Save("the third story"), await Save("the fourth story") };
        _server.Refused = refused.Id;

        var upload = () => MediaService.UploadPendingResources();

        await upload.Should().ThrowAsync<InvalidDataException>();
        _server.Uploaded.Keys.Should().BeEquivalentTo(others.Select(r => r.Id));
        (await Pending()).Should().Equal(refused.Id);
    }

    private class FakeServer : IServerHttpClientProvider, IRefitHttpServiceFactory, IMediaServerClient
    {
        public ConnectionStatus Status { get; set; }
        public Func<Task>? BeforeFirstUpload { get; set; }
        public Guid? Refused { get; set; }
        public Dictionary<Guid, string> Uploaded { get; } = [];

        public ValueTask<HttpClient> GetHttpClient() => ValueTask.FromResult(new HttpClient());
        ValueTask<ConnectionStatus> IServerHttpClientProvider.ConnectionStatus(bool forceRefresh) => ValueTask.FromResult(Status);
        public T Service<T>(HttpClient client) => (T)(object)this;

        public async Task<MediaUploadFileResponse> UploadFile(MultipartItem file, Guid projectId, string fileId,
            string? author = null, string? filename = null)
        {
            if (Guid.Parse(fileId) == Refused) throw new InvalidDataException("refused");
            if (Uploaded.Count == 0 && BeforeFirstUpload is not null) await BeforeFirstUpload();
            Uploaded[Guid.Parse(fileId)] = await File.ReadAllTextAsync(((FileInfoPart)file).Value.FullName);
            return new MediaUploadFileResponse(Guid.Parse(fileId), null);
        }

        public Task<LcmFileMetadata> GetFileMetadata(Guid fileId) => throw new NotSupportedException();
        public Task<HttpResponseMessage> DownloadFile(Guid fileId) => throw new NotSupportedException();
    }
}
