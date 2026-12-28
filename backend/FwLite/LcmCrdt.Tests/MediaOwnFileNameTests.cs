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

/// <summary>
/// A picture whose file is gone from this device keeps its file name. If another one took the name, its content would
/// be shown for the first, and uploaded for everybody.
/// </summary>
public class MediaOwnFileNameTests : IAsyncLifetime
{
    private readonly FakeServer _server = new();
    private readonly MiniLcmApiFixture _fixture;

    public MediaOwnFileNameTests()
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

    private async Task<HarmonyResource<LcmFileMetadata>> Save(string content, string fileName = "photo.jpg")
    {
        var (resource, newResource) = await MediaService.SaveFile(new MemoryStream(Encoding.UTF8.GetBytes(content)),
            new LcmFileMetadata(fileName, "image/jpeg"));
        newResource.Should().BeTrue();
        return resource;
    }

    private async Task<HarmonyResource<LcmFileMetadata>> SaveAndLoseTheFile(string fileName = "photo.jpg")
    {
        var lost = await Save("lost", fileName);
        File.Delete(lost.LocalPath!);
        return lost;
    }

    private async Task<string> Read(Guid id)
    {
        var file = await MediaService.GetFileStream(id);
        file.Result.Should().Be(ReadFileResult.Success);
        using var reader = new StreamReader(file.Stream!);
        return await reader.ReadToEndAsync();
    }

    private async Task ShouldStillBeLost(Guid id) =>
        await FluentActions.Awaiting(() => MediaService.GetFileStream(id)).Should().ThrowAsync<FileNotFoundException>();

    [Theory]
    [InlineData("photo.jpg", "photo.jpg")]
    [InlineData("\u00fc.jpg", "u\u0308.jpg")]
    [InlineData("photo.jpg", "PHOTO.JPG")]
    public async Task ANewPicture_DoesNotTakeTheNameOfOneWhoseFileIsMissing(string lostName, string newName)
    {
        var lost = await SaveAndLoseTheFile(lostName);

        var added = await Save("new", newName);

        await ShouldStillBeLost(lost.Id);
        (await Read(added.Id)).Should().Be("new");
        // the same file on Windows and macOS
        added.LocalPath.Should().NotBeEquivalentTo(lost.LocalPath);
        added.Metadata!.Filename.Should().Be(newName);
    }

    [Theory]
    [InlineData("photo.jpg", "photo.jpg")]
    [InlineData("photo.jpg", "PHOTO.JPG")]
    public async Task TheSameNewPictureTwice_IsStoredOnce(string lostName, string newName)
    {
        await SaveAndLoseTheFile(lostName);
        var added = await Save("new", newName);

        var (again, newResource) = await MediaService.SaveFile(new MemoryStream("new"u8.ToArray()), new LcmFileMetadata(newName, "image/jpeg"));

        newResource.Should().BeFalse();
        again.Id.Should().Be(added.Id);
    }

    [Fact]
    public async Task APictureThatAnotherDeviceDeleted_GetsANewIdWhenAddedAgain()
    {
        var deleted = await Save("photo");
        await _fixture.DataModel.AddChange(Guid.NewGuid(), new DeleteRemoteResourceChange<LcmFileMetadata>(deleted.Id));

        var added = await Save("photo");

        added.Id.Should().NotBe(deleted.Id);
        (await Read(added.Id)).Should().Be("photo");
    }

    [Fact]
    public async Task ANewPicture_IsNotUploadedAsTheOneWhoseFileIsMissing()
    {
        var lost = await SaveAndLoseTheFile();
        await Save("new");

        _server.Status = ConnectionStatus.Online;
        // the missing file makes it fail
        try { await MediaService.UploadPendingResources(); } catch (FileNotFoundException) { }

        _server.Uploaded.Should().NotContainKey(lost.Id);
    }

    [Fact]
    public async Task ADownload_DoesNotTakeTheNameOfAPictureWhoseFileIsMissing()
    {
        var onLexbox = await Save("on Lexbox", "other.jpg");
        _server.Status = ConnectionStatus.Online;
        await MediaService.UploadPendingResources();
        await _fixture.DataModel.AddChange(Guid.NewGuid(), new CreateRemoteResourceChange<LcmFileMetadata>(
            _server.Download.Id, _server.Download.Id.ToString("N"), new LcmFileMetadata("photo.jpg", "image/jpeg")));
        _server.Status = ConnectionStatus.Offline;
        var lost = await SaveAndLoseTheFile();
        _server.Status = ConnectionStatus.Online;

        (await Read(_server.Download.Id)).Should().Be("downloaded");

        await ShouldStillBeLost(lost.Id);
        (await Read(onLexbox.Id)).Should().Be("on Lexbox");
    }

    [Fact]
    public async Task AFileFromAnotherDevice_DoesNotTakeTheNameOfAPictureWhoseFileIsMissing()
    {
        var received = Guid.NewGuid();
        await _fixture.DataModel.AddChange(Guid.NewGuid(),
            new CreateRemoteResourcePendingUploadChange<LcmFileMetadata>(received, new LcmFileMetadata("photo.jpg", "image/jpeg")));
        var lost = await SaveAndLoseTheFile();

        (await MediaService.AddLocalCopy(received, new MemoryStream("received"u8.ToArray()), "photo.jpg")).Should().BeTrue();

        await ShouldStillBeLost(lost.Id);
        (await Read(received)).Should().Be("received");
    }

    [Fact]
    public async Task AMissingFileThatComesBack_GetsItsOwnNameBack()
    {
        var lost = await SaveAndLoseTheFile();

        (await MediaService.AddLocalCopy(lost.Id, new MemoryStream("lost"u8.ToArray()), "photo.jpg")).Should().BeTrue();

        (await _fixture.GetService<ResourceService<LcmFileMetadata>>().GetLocalResource(lost.Id))!.LocalPath.Should().Be(lost.LocalPath);
        var (again, isNew) = await MediaService.SaveFile(new MemoryStream("lost"u8.ToArray()), new LcmFileMetadata("photo.jpg", "image/jpeg"));
        (again.Id, isNew).Should().Be((lost.Id, false));
    }

    private class FakeServer : IServerHttpClientProvider, IRefitHttpServiceFactory, IMediaServerClient
    {
        public ConnectionStatus Status { get; set; } = ConnectionStatus.Offline;
        public (Guid Id, string Content) Download { get; } = (Guid.NewGuid(), "downloaded");
        public Dictionary<Guid, string> Uploaded { get; } = [];

        public ValueTask<HttpClient> GetHttpClient() => ValueTask.FromResult(new HttpClient());
        ValueTask<ConnectionStatus> IServerHttpClientProvider.ConnectionStatus(bool forceRefresh) => ValueTask.FromResult(Status);
        public T Service<T>(HttpClient client) => (T)(object)this;

        public async Task<MediaUploadFileResponse> UploadFile(MultipartItem file, Guid projectId, string fileId,
            string? author = null, string? filename = null)
        {
            Uploaded[Guid.Parse(fileId)] = await File.ReadAllTextAsync(((FileInfoPart)file).Value.FullName);
            return new MediaUploadFileResponse(Guid.Parse(fileId), null);
        }

        public Task<LcmFileMetadata> GetFileMetadata(Guid fileId) => throw new NotSupportedException();

        public Task<HttpResponseMessage> DownloadFile(Guid fileId)
        {
            fileId.Should().Be(Download.Id);
            var content = new StringContent(Download.Content);
            content.Headers.ContentDisposition = new("attachment") { FileName = "photo.jpg" };
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = content });
        }
    }
}
