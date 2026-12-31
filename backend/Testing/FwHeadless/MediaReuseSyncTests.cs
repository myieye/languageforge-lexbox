using FluentAssertions;
using FwDataMiniLcmBridge;
using FwDataMiniLcmBridge.Api;
using FwDataMiniLcmBridge.Media;
using FwDataMiniLcmBridge.Tests.Fixtures;
using FwHeadless;
using FwHeadless.Controllers;
using FwHeadless.Media;
using FwHeadless.Routes;
using FwHeadless.Services;
using FwLiteProjectSync;
using LcmCrdt;
using LcmCrdt.MediaServer;
using LexCore.Entities;
using LexData;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MiniLcm;
using MiniLcm.Media;
using MiniLcm.Models;
using MiniLcm.Project;
using MiniLcm.SyncHelpers;
using Moq;
using SIL.Harmony;
using SIL.LCModel;
using SIL.LCModel.Infrastructure;
using Testing.Fixtures;
using MediaFile = LexCore.Entities.MediaFile;

namespace Testing.FwHeadless;

/// <summary>
/// A device adds a file that the project already has, so it gets the same id, and FieldWorks deletes that file.
/// Real are the FieldWorks project, the databases of the server and the devices, the merge, and the upload and download over HTTP.
/// Devices sync directly with FwHeadless's database. There is no Send/Receive: FieldWorks edits the server's project.
/// </summary>
[Collection(nameof(TestingServicesFixture))]
[Trait("Category", "RequiresDb")]
public class MediaReuseSyncTests(TestingServicesFixture testing) : IAsyncLifetime
{
    private const string AudioWs = "en-Zxxx-x-audio";
    private const string PhotoName = "photo.png";
    private const string RecordingName = "recording.wav";
    private static readonly byte[] Photo = [1, 2, 3];
    private static readonly byte[] Recording = [4, 5, 6];

    private readonly Guid _projectId = Guid.NewGuid();
    private readonly string _folder = Path.GetFullPath(Path.Combine(".", $"MediaReuse-{Guid.NewGuid():N}"));
    private readonly List<Device> _devices = [];
    private ServiceProvider _services = null!;
    private AsyncServiceScope _scope;
    private WebApplication _web = null!;
    private FwDataProject _fwDataProject = null!;
    private FwDataMiniLcmApi _fwData = null!;
    private IMiniLcmApi _serverCrdt = null!;

    private T Get<T>() where T : notnull => _scope.ServiceProvider.GetRequiredService<T>();
    private string PicturesFolder => Path.Combine(_fwData.Cache.LangProject.LinkedFilesRootDir, "Pictures");
    private string AudioFolder => Path.Combine(_fwData.Cache.LangProject.LinkedFilesRootDir, "AudioVisual");

    public async Task InitializeAsync()
    {
        _services = testing.ConfigureServices(s =>
        {
            s.AddFwHeadless().AddTestFwDataBridge().Configure<FwHeadlessConfig>(config =>
            {
                config.LexboxUrl = "http://localhost/";
                config.LexboxUsername = "admin";
                config.LexboxPassword = "pass";
                config.ProjectStorageRoot = _folder;
                config.MediaFileAuthority = "localhost";
            });
            s.RemoveAll<IMediaAdapter>();
            s.AddScoped<IMediaAdapter, LexboxFwDataMediaAdapter>();
            s.RemoveAll<ISendReceiveService>();
            s.AddSingleton(Mock.Of<ISendReceiveService>());
            s.Configure<LcmCrdtConfig>(c => c.EnableProjectDataFileCache = false);
        });
        _scope = _services.CreateAsyncScope();
        var db = Get<LexBoxDbContext>();
        db.Projects.Add(new Project
        {
            Id = _projectId, Name = "Media reuse", Code = "mr-" + _projectId.ToString("N")[..10], Type = ProjectType.FLEx,
            RetentionPolicy = RetentionPolicy.Test, IsConfidential = false, LastCommit = null, Organizations = [], Users = []
        });
        await db.SaveChangesAsync();

        var config = Get<IOptions<FwHeadlessConfig>>().Value;
        var code = await db.Projects.Where(p => p.Id == _projectId).Select(p => p.Code).SingleAsync();
        _fwDataProject = config.GetFwDataProject(code, _projectId);
        _services.GetRequiredService<MockFwProjectLoader>().NewProject(_fwDataProject, "en", "en");
        _fwData = Get<FwDataFactory>().GetFwDataMiniLcmApi(_fwDataProject, false);
        Directory.CreateDirectory(PicturesFolder);
        Directory.CreateDirectory(AudioFolder);
        await _fwData.CreateWritingSystem(new WritingSystem { Id = Guid.NewGuid(), WsId = AudioWs, Name = "audio", Abbreviation = "audio", Font = "Arial", Type = WritingSystemType.Vernacular });

        var crdtProject = await Get<CrdtProjectsService>().CreateProject(new("Media reuse", "server", Id: _projectId, Path: _folder, FwProjectId: _fwData.ProjectId));
        _serverCrdt = await _scope.ServiceProvider.OpenCrdtProject(crdtProject);

        var builder = WebApplication.CreateSlimBuilder();
        builder.Logging.ClearProviders();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        var headlessConfig = Get<IOptions<FwHeadlessConfig>>();
        builder.Services.AddSingleton(headlessConfig);
        builder.Services.AddScoped(_ => ActivatorUtilities.CreateInstance<LexBoxDbContext>(_services));
        builder.Services.AddScoped(services => new MediaFileService(services.GetRequiredService<LexBoxDbContext>(), headlessConfig, Mock.Of<ISendReceiveService>()));
        _web = builder.Build();
        _web.MapMediaFileRoutes();
        await _web.StartAsync();
    }

    public async Task DisposeAsync()
    {
        await _web.DisposeAsync();
        foreach (var device in _devices) await device.DisposeAsync();
        await Get<LexBoxDbContext>().Files.Where(f => f.ProjectId == _projectId).ExecuteDeleteAsync();
        await Get<LexBoxDbContext>().Projects.Where(p => p.Id == _projectId).ExecuteDeleteAsync();
        await _scope.DisposeAsync();
        await _services.DisposeAsync();
        try { Directory.Delete(_folder, true); } catch (IOException) { /* best effort */ }
    }

    /// <summary>What SyncWorker does, without the Send/Receive</summary>
    private async Task SyncServer(Func<Task>? betweenTheHalves = null, bool stopBeforeMerge = false)
    {
        Get<LexBoxDbContext>().ChangeTracker.Clear(); // each sync has its own
        var media = Get<MediaFileService>();
        var snapshots = Get<ProjectSnapshotService>();
        await media.SyncMediaFiles(_fwData.Cache);
        if (betweenTheHalves is not null) await betweenTheHalves();
        var lastMerge = await snapshots.GetProjectSnapshot(_fwDataProject);
        await media.SyncMediaFiles(_projectId, Get<LcmMediaService>(), new MediaInUse(_serverCrdt, _fwData, () => Task.FromResult(lastMerge)));
        if (stopBeforeMerge) return;
        if (lastMerge is not null) media.ForgetFilesThatPicturesLost(lastMerge, _fwData);
        var syncService = Get<CrdtFwdataProjectSyncService>();
        if (lastMerge is not null) await syncService.Sync(_serverCrdt, _fwData, lastMerge);
        else await syncService.Import(_serverCrdt, _fwData);
        await snapshots.RegenerateProjectSnapshot(_serverCrdt, _fwDataProject, keepBackup: false);
    }

    private sealed class Device(ServiceProvider services, AsyncServiceScope scope, IMiniLcmApi api, DataModel server) : IAsyncDisposable
    {
        public IMiniLcmApi Api => api;
        private LcmMediaService Media => scope.ServiceProvider.GetRequiredService<LcmMediaService>();

        public Task Restore(Guid entryId) => scope.ServiceProvider.GetRequiredService<EntryRestoreService>().RestoreEntry(entryId);

        /// <summary>In the order of SyncService</summary>
        public async Task Sync()
        {
            await Media.UploadPendingResources();
            (await scope.ServiceProvider.GetRequiredService<DataModel>().SyncWith(server)).IsSynced.Should().BeTrue();
        }

        public async Task<MediaUri> Add(string name, byte[] content)
        {
            var response = await api.SaveFile(new MemoryStream(content), new LcmFileMetadata(name, name == PhotoName ? "image/png" : "audio/wav"));
            return response.MediaUri!.Value;
        }

        public async Task<byte[]?> Load(MediaUri uri)
        {
            ReadFileResponse response;
            try { response = await api.GetFileStream(uri); }
            catch (Exception e) when (e.Message.StartsWith("Failed to download")) { return null; }
            if (response.Stream is null) return null;
            await using var stream = response.Stream;
            using var content = new MemoryStream();
            await stream.CopyToAsync(content);
            return content.ToArray();
        }

        public async ValueTask DisposeAsync()
        {
            await scope.DisposeAsync();
            await services.DisposeAsync();
        }
    }

    private async Task<Device> NewDevice()
    {
        var folder = Path.Combine(_folder, $"device-{_devices.Count}");
        Directory.CreateDirectory(folder);
        var services = new ServiceCollection()
            .AddSingleton<IConfiguration>(new ConfigurationManager())
            .AddLogging()
            .AddLcmCrdtClient()
            .AddSingleton<IServerHttpClientProvider>(new WebClientProvider(_web.Urls.Single()))
            .Configure<LcmCrdtConfig>(c =>
            {
                c.ProjectPath = folder;
                c.EnableProjectDataFileCache = false;
            })
            .BuildServiceProvider();
        var project = await services.GetRequiredService<CrdtProjectsService>().CreateProject(new("Media reuse", "device", Id: _projectId, Domain: new Uri("http://localhost")));
        var scope = services.CreateAsyncScope();
        var device = new Device(services, scope, await scope.ServiceProvider.OpenCrdtProject(project), Get<DataModel>());
        _devices.Add(device);
        await device.Sync();
        return device;
    }

    private sealed class WebClientProvider(string url) : IServerHttpClientProvider
    {
        public ValueTask<HttpClient> GetHttpClient() => new(new HttpClient { BaseAddress = new Uri(url) });
        public ValueTask<ConnectionStatus> ConnectionStatus(bool forceRefresh = false) => new(MiniLcm.Project.ConnectionStatus.Online);
    }

    public enum Kind { Picture, Recording, CaptionRecording }

    private static (string Name, byte[] Content) FileOf(Kind kind) => kind == Kind.Picture ? (PhotoName, Photo) : (RecordingName, Recording);
    private string FwFileOf(Kind kind) => kind == Kind.Picture ? Path.Combine(PicturesFolder, PhotoName) : Path.Combine(AudioFolder, RecordingName);

    /// <summary>In every case the word has a picture, whose caption may have the recording</summary>
    private static Entry Word(string text, Kind kind, MediaUri uri)
    {
        var picture = new Picture { Id = Guid.NewGuid(), MediaUri = kind == Kind.Picture ? uri : MediaUri.NotFound };
        if (kind == Kind.CaptionRecording) picture.Caption[AudioWs] = new RichString(uri.ToString(), AudioWs);
        var entry = new Entry
        {
            Id = Guid.NewGuid(), LexemeForm = { ["en"] = text },
            Senses = [new Sense { Id = Guid.NewGuid(), Gloss = { ["en"] = text }, Pictures = kind == Kind.Recording ? [] : [picture] }]
        };
        if (kind == Kind.Recording) entry.CitationForm[AudioWs] = uri.ToString();
        return entry;
    }

    private static async Task<MediaUri?> MediaOf(IMiniLcmReadApi api, Entry word, Kind kind)
    {
        if (await api.GetEntry(word.Id) is not { } entry) return null;
        var picture = entry.Senses[0].Pictures.SingleOrDefault();
        var uri = kind switch
        {
            Kind.Picture => picture?.MediaUri.ToString(),
            Kind.Recording => entry.CitationForm.Values.TryGetValue(AudioWs, out var recording) ? recording : null,
            _ => picture is not null && picture.Caption.TryGetValue(AudioWs, out var caption) ? caption.GetPlainText() : null
        };
        return uri is null ? null : new MediaUri(uri);
    }

    /// <summary>A FieldWorks user adds a word with a file, and everything is synced</summary>
    private async Task<(Entry Word, MediaUri Uri)> AddInFieldWorks(Kind kind)
    {
        await File.WriteAllBytesAsync(FwFileOf(kind), FileOf(kind).Content);
        await Get<MediaFileService>().SyncMediaFiles(_fwData.Cache); // a real FieldWorks needs no id to make the word
        var uri = Get<IMediaAdapter>().MediaUriFromPath(FwFileOf(kind), _fwData.Cache);
        uri.Should().NotBe(MediaUri.NotFound);
        var word = Word("from FieldWorks", kind, uri);
        await _fwData.CreateEntry(word.Copy());
        await SyncServer();
        (await MediaOf(_serverCrdt, word, kind)).Should().Be(uri);
        (await (await NewDevice()).Load(uri)).Should().Equal(FileOf(kind).Content);
        return (word, uri);
    }

    /// <summary>Adding the same file again gives the same id, because the device has loaded it</summary>
    private static async Task<Entry> ReuseOn(Device device, Kind kind, MediaUri uri)
    {
        var (name, content) = FileOf(kind);
        (await device.Load(uri)).Should().Equal(content);
        (await device.Add(name, content)).Should().Be(uri);
        var word = Word("from a device", kind, uri);
        await device.Api.CreateEntry(word.Copy());
        return word;
    }

    /// <summary>As FieldWorks does when nothing else in its project uses the file</summary>
    private async Task DeleteInFieldWorks(Entry word, Kind kind)
    {
        await _fwData.DeleteEntry(word.Id);
        DeleteFileInFieldWorks(kind);
    }

    private void DeleteFileInFieldWorks(Kind kind)
    {
        File.Delete(FwFileOf(kind));
        UndoableUnitOfWorkHelper.Do("Delete file", "Undo", _fwData.Cache.ActionHandlerAccessor, () =>
        {
            foreach (var file in _fwData.Cache.ServiceLocator.GetInstance<ICmFileRepository>().AllInstances().Where(f => !File.Exists(f.AbsoluteInternalPath)).ToArray())
                file.Delete();
        });
    }

    private async Task ShouldHaveTheFileEverywhere(Entry word, Kind kind, MediaUri uri)
    {
        (await MediaOf(_serverCrdt, word, kind)).Should().Be(uri);
        (await MediaOf(_fwData, word, kind)).Should().Be(uri);
        var path = Get<IMediaAdapter>().PathFromMediaUri(uri, _fwData.Cache);
        path.Should().NotBeNull();
        (await File.ReadAllBytesAsync(path!)).Should().Equal(FileOf(kind).Content);
        var newDevice = await NewDevice();
        (await MediaOf(newDevice.Api, word, kind)).Should().Be(uri);
        (await newDevice.Load(uri)).Should().Equal(FileOf(kind).Content, "somebody else must get it too");
    }

    private Task<MediaFile[]> Rows() => Get<LexBoxDbContext>().Files.AsNoTracking().Where(f => f.ProjectId == _projectId).ToArrayAsync();

    [Theory, ClassData(typeof(Kinds))]
    public async Task AFileThatWasReusedBeforeItsDeletionArrived_ComesBack(Kind kind)
    {
        var (word, uri) = await AddInFieldWorks(kind);
        var device = await NewDevice();
        var reusing = await ReuseOn(device, kind, uri);

        await DeleteInFieldWorks(word, kind);
        await SyncServer(); // nobody told the server yet, so it deletes the file for everybody
        (await Rows()).Should().BeEmpty();
        await device.Sync();
        await SyncServer();
        await device.Sync();
        await device.Sync();

        await ShouldHaveTheFileEverywhere(reusing, kind, uri);
        (await _serverCrdt.GetEntry(word.Id)).Should().BeNull("it was deleted in FieldWorks");
    }

    [Theory, ClassData(typeof(Kinds))]
    public async Task AFileThatWasReusedBeforeTheMergeThatDeletesIt_ComesBack(Kind kind)
    {
        var (word, uri) = await AddInFieldWorks(kind);
        var device = await NewDevice();
        var reusing = await ReuseOn(device, kind, uri);
        await device.Sync();

        await DeleteInFieldWorks(word, kind);
        await SyncServer();
        await device.Sync();
        await device.Sync();

        await ShouldHaveTheFileEverywhere(reusing, kind, uri);
        (await _serverCrdt.GetEntry(word.Id)).Should().BeNull();
    }

    /// <summary>FieldWorks deleted it before it received the word that uses it too</summary>
    [Theory, ClassData(typeof(Kinds))]
    public async Task AFileThatWasReusedAndMergedBeforeItsDeletion_ComesBack(Kind kind)
    {
        var (word, uri) = await AddInFieldWorks(kind);
        var device = await NewDevice();
        var reusing = await ReuseOn(device, kind, uri);
        await device.Sync();
        await SyncServer();

        await DeleteInFieldWorks(word, kind);
        await SyncServer();
        (await MediaOf(_serverCrdt, reusing, kind)).Should().Be(uri);
        await device.Sync();
        await device.Sync();

        await ShouldHaveTheFileEverywhere(reusing, kind, uri);
        await SyncServer();
        await ShouldHaveTheFileEverywhere(reusing, kind, uri);
    }

    [Theory, ClassData(typeof(Kinds))]
    public async Task AFileThatNothingUses_StaysDeleted(Kind kind)
    {
        var (word, uri) = await AddInFieldWorks(kind);
        var device = await NewDevice();
        (await device.Load(uri)).Should().NotBeNull();

        await DeleteInFieldWorks(word, kind);
        for (var i = 0; i < 2; i++)
        {
            await SyncServer();
            await device.Sync();
        }

        (await Rows()).Should().BeEmpty();
        File.Exists(FwFileOf(kind)).Should().BeFalse();
        (await _serverCrdt.GetEntry(word.Id)).Should().BeNull();
        (await Get<LcmMediaService>().AllResources()).Should().BeEmpty();
    }

    /// <summary>In a large project that takes seconds, and nearly every project has deleted files</summary>
    [Theory, ClassData(typeof(Kinds))]
    public async Task WhenNothingUsesTheDeletedFiles_ASyncDoesNotGoThroughAllWords(Kind kind)
    {
        var (word, _) = await AddInFieldWorks(kind);
        await _serverCrdt.CreateEntry(Word("another file", kind, new MediaUri(Guid.NewGuid(), "localhost")));
        await DeleteInFieldWorks(word, kind);
        await SyncServer();
        var words = new Mock<IMiniLcmReadApi>(MockBehavior.Strict);

        await Get<MediaFileService>().SyncMediaFiles(_projectId, Get<LcmMediaService>(), new MediaInUse(words.Object, _fwData, () => throw new InvalidOperationException()));

        (await Get<LcmMediaService>().DeletedResources()).Should().NotBeEmpty();
        words.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task ThePictureOfADeletedWordThatIsRestoredLater_ComesBack()
    {
        var (word, uri) = await AddInFieldWorks(Kind.Picture);
        var device = await NewDevice();
        (await device.Load(uri)).Should().NotBeNull();
        await DeleteInFieldWorks(word, Kind.Picture);
        await SyncServer();
        await device.Sync();
        (await device.Api.GetEntry(word.Id)).Should().BeNull();

        await device.Restore(word.Id);
        await device.Sync();
        await SyncServer();
        await device.Sync();
        await device.Sync();

        await ShouldHaveTheFileEverywhere(word, Kind.Picture, uri);
    }

    [Fact]
    public async Task AFileThatIsReusedAfterItsDeletionArrived_ComesBackOrIsNew()
    {
        var (word, uri) = await AddInFieldWorks(Kind.Picture);
        var device = await NewDevice();
        (await device.Load(uri)).Should().NotBeNull();
        await DeleteInFieldWorks(word, Kind.Picture);
        await SyncServer();
        await device.Sync();

        var newUri = await device.Add(PhotoName, Photo);
        var newWord = Word("later", Kind.Picture, newUri);
        await device.Api.CreateEntry(newWord.Copy());
        for (var i = 0; i < 2; i++)
        {
            await device.Sync();
            await SyncServer();
        }
        await device.Sync();

        await ShouldHaveTheFileEverywhere(newWord, Kind.Picture, newUri);
    }

    [Fact]
    public async Task TwoDevicesThatReusedAFile_BothKeepIt()
    {
        var (word, uri) = await AddInFieldWorks(Kind.Picture);
        var (first, second) = (await NewDevice(), await NewDevice());
        var words = new[] { await ReuseOn(first, Kind.Picture, uri), await ReuseOn(second, Kind.Picture, uri) };
        await DeleteInFieldWorks(word, Kind.Picture);
        await SyncServer();
        await first.Sync();
        await second.Sync();
        await SyncServer();
        await first.Sync();
        await second.Sync();
        await first.Sync();
        await second.Sync();
        await SyncServer();

        foreach (var reusing in words) await ShouldHaveTheFileEverywhere(reusing, Kind.Picture, uri);
        (await Rows()).Should().ContainSingle();
    }

    [Fact]
    public async Task AFileThatWasReplacedInFieldWorks_StaysReplacedThereAndIsKeptForTheOtherWord()
    {
        var (word, uri) = await AddInFieldWorks(Kind.Picture);
        var device = await NewDevice();
        var reusing = await ReuseOn(device, Kind.Picture, uri);
        var newFile = Path.Combine(PicturesFolder, "new.png");
        await File.WriteAllBytesAsync(newFile, [7, 8]);
        UndoableUnitOfWorkHelper.Do("Replace", "Undo", _fwData.Cache.ActionHandlerAccessor, () =>
            _fwData.Cache.ServiceLocator.GetInstance<ICmPictureRepository>().GetObject(word.Senses[0].Pictures[0].Id).UpdatePicture(newFile, null, "Local Pictures", 0));
        DeleteFileInFieldWorks(Kind.Picture);
        await SyncServer();
        await device.Sync();
        await SyncServer();
        await device.Sync();
        await device.Sync();

        await ShouldHaveTheFileEverywhere(reusing, Kind.Picture, uri);
        var replaced = (await MediaOf(_serverCrdt, word, Kind.Picture))!.Value;
        replaced.Should().NotBe(uri);
        (await MediaOf(_fwData, word, Kind.Picture)).Should().Be(replaced);
        (await device.Load(replaced)).Should().Equal([7, 8]);
    }

    /// <summary>The picture or caption is the same as at the last merge, only its word isn't</summary>
    [Theory, InlineData(Kind.Picture), InlineData(Kind.CaptionRecording)]
    public async Task AFileOfASenseThatWasMovedOutOfADeletedWord_ComesBack(Kind kind)
    {
        var (word, uri) = await AddInFieldWorks(kind);
        var target = new Entry { Id = Guid.NewGuid(), LexemeForm = { ["en"] = "target" } };
        await _fwData.CreateEntry(target.Copy());
        await SyncServer();
        var device = await NewDevice();
        (await device.Load(uri)).Should().NotBeNull();
        await device.Api.MoveSense(target.Id, word.Senses[0].Id, new BetweenPosition(null, null), MoveKind.Reparent);
        await device.Sync();

        await DeleteInFieldWorks(word, kind);
        await SyncServer();
        await device.Sync();
        await device.Sync();

        (await _serverCrdt.GetEntry(target.Id))!.Senses.Should().ContainSingle();
        await ShouldHaveTheFileEverywhere(target, kind, uri);
    }

    /// <summary>E.g. words are merged there</summary>
    [Fact]
    public async Task AFileWhoseOnlyUseIsMovedInFieldWorks_ComesBack()
    {
        var (word, uri) = await AddInFieldWorks(Kind.Recording);
        var device = await NewDevice();
        (await device.Load(uri)).Should().NotBeNull();
        var other = Word("other", Kind.Recording, uri);
        await _fwData.CreateEntry(other.Copy());

        await DeleteInFieldWorks(word, Kind.Recording);
        await SyncServer();
        await device.Sync();
        await device.Sync();

        await ShouldHaveTheFileEverywhere(other, Kind.Recording, uri);
    }

    /// <summary>Components and variants from FieldWorks have no id, and reading it fails an assertion</summary>
    [Fact]
    public async Task AFileThatAComplexFormInFieldWorksStillUses_ComesBack()
    {
        var (word, uri) = await AddInFieldWorks(Kind.Recording);
        var device = await NewDevice();
        (await device.Load(uri)).Should().NotBeNull();
        var component = await _fwData.CreateEntry(new Entry { Id = Guid.NewGuid(), LexemeForm = { ["en"] = "component" } });
        var complexForm = Word("complex form", Kind.Recording, uri);
        await _fwData.CreateEntry(complexForm.Copy());
        await _fwData.CreateComplexFormComponent(new ComplexFormComponent { ComplexFormEntryId = complexForm.Id, ComponentEntryId = component.Id });
        await _fwData.CreateVariant(new Variant { VariantEntryId = complexForm.Id, MainEntryId = component.Id });
        var inFieldWorks = (await _fwData.GetEntry(complexForm.Id))!;
        var link = inFieldWorks.Components.Should().ContainSingle().Subject;
        var variant = inFieldWorks.VariantOf.Should().ContainSingle().Subject;
        link.MaybeId.Should().BeNull();
        variant.MaybeId.Should().BeNull();
#if DEBUG
        FluentActions.Invoking(() => link.Id).Should().Throw<Exception>("otherwise this test shows nothing");
        FluentActions.Invoking(() => variant.Id).Should().Throw<Exception>("otherwise this test shows nothing");
#endif

        await DeleteInFieldWorks(word, Kind.Recording);
        await SyncServer();
        await device.Sync();
        await device.Sync();

        await ShouldHaveTheFileEverywhere(complexForm, Kind.Recording, uri);
        var onServer = (await _serverCrdt.GetEntry(complexForm.Id))!;
        onServer.Components.Should().ContainSingle();
        onServer.VariantOf.Should().ContainSingle();
    }

    [Theory, ClassData(typeof(Kinds))]
    public async Task WhenTheLastMergeIsUnknown_AFileInUseIsKept(Kind kind)
    {
        var (word, uri) = await AddInFieldWorks(kind);
        await DeleteInFieldWorks(word, kind);
        foreach (var snapshot in Directory.EnumerateFiles(_fwDataProject.ProjectsPath, "*_snapshot.json")) File.Delete(snapshot);

        await SyncServer(stopBeforeMerge: true);

        (await Rows()).Should().ContainSingle().Which.Id.Should().Be(uri.FileId);
        (await Get<LcmMediaService>().AllResources()).Should().ContainSingle().Which.Remote.Should().BeFalse();
    }

    [Theory, ClassData(typeof(Kinds))]
    public async Task AFileThatCameBack_CanBeDeletedAgain(Kind kind)
    {
        var (word, uri) = await AddInFieldWorks(kind);
        var device = await NewDevice();
        var reusing = await ReuseOn(device, kind, uri);
        await device.Sync();
        await DeleteInFieldWorks(word, kind);
        await SyncServer();
        await device.Sync();
        await device.Sync();
        await SyncServer();
        await ShouldHaveTheFileEverywhere(reusing, kind, uri);

        await _fwData.DeleteEntry(reusing.Id);
        File.Delete(Get<IMediaAdapter>().PathFromMediaUri(uri, _fwData.Cache)!);
        for (var i = 0; i < 2; i++)
        {
            await SyncServer();
            await device.Sync();
        }

        (await Rows()).Should().BeEmpty();
        (await Get<LcmMediaService>().AllResources()).Should().BeEmpty();
        Directory.EnumerateFiles(_fwData.Cache.LangProject.LinkedFilesRootDir, "*", SearchOption.AllDirectories).Should().BeEmpty();
    }

    /// <summary>While no device that has the file syncs, FieldWorks knows where it will be, as with any file that isn't uploaded yet</summary>
    [Fact]
    public async Task ADeviceWithoutTheFile_ChangesNothing()
    {
        var (word, uri) = await AddInFieldWorks(Kind.Picture);
        var device = await NewDevice();
        var reusing = await ReuseOn(device, Kind.Picture, uri);
        await device.Sync();
        var other = await NewDevice();
        await DeleteInFieldWorks(word, Kind.Picture);
        for (var i = 0; i < 2; i++)
        {
            await SyncServer();
            await other.Sync();
            await other.Sync();
        }
        (await other.Load(uri)).Should().BeNull();
        (await MediaOf(_fwData, reusing, Kind.Picture)).Should().Be(uri);
        (await Rows()).Should().ContainSingle().Which.Revision.Should().Be(0);

        await device.Sync();
        await device.Sync();

        await ShouldHaveTheFileEverywhere(reusing, Kind.Picture, uri);
        await other.Sync();
        (await other.Load(uri)).Should().Equal(Photo);
    }

    [Fact]
    public async Task AFileThatArrivesDuringASync_IsNotAskedForAgain()
    {
        var (word, uri) = await AddInFieldWorks(Kind.Picture);
        var device = await NewDevice();
        var reusing = await ReuseOn(device, Kind.Picture, uri);
        await device.Sync();
        await DeleteInFieldWorks(word, Kind.Picture);
        await SyncServer();
        await device.Sync();

        await SyncServer(betweenTheHalves: device.Sync);

        (await Get<LcmMediaService>().AllResources()).Should().ContainSingle().Which.Remote.Should().BeTrue();
        await ShouldHaveTheFileEverywhere(reusing, Kind.Picture, uri);
    }

    /// <summary>The merge fails, or a Harmony sync comes first, and the file arrives before the next merge or after it</summary>
    [Theory, InlineData(true), InlineData(false)]
    public async Task APictureThatLostItsFile_GetsItBackAlsoWhenAMergeStops(bool arrivesFirst)
    {
        var (word, uri) = await AddInFieldWorks(Kind.Picture);
        var device = await NewDevice();
        var reusing = await ReuseOn(device, Kind.Picture, uri);
        await device.Sync();
        await SyncServer();
        await DeleteInFieldWorks(word, Kind.Picture);

        await SyncServer(stopBeforeMerge: true);
        if (arrivesFirst)
        {
            await device.Sync();
            await device.Sync();
        }
        await SyncServer();
        await device.Sync();
        await device.Sync();

        await ShouldHaveTheFileEverywhere(reusing, Kind.Picture, uri);
    }

    /// <summary>The name is free again, so FieldWorks may give it to another file before the old one is uploaded</summary>
    [Theory]
    [InlineData(Kind.Picture, false, false)]
    [InlineData(Kind.Picture, true, false)]
    [InlineData(Kind.Picture, true, true)]
    [InlineData(Kind.Recording, false, false)]
    [InlineData(Kind.Recording, false, true)]
    public async Task ANewFileWithTheSameName_IsNotTakenForTheOldOneNorOverwritten(Kind kind, bool isMerged, bool uploadsFirst)
    {
        byte[] other = [9, 9, 9, 9];
        var (word, uri) = await AddInFieldWorks(kind);
        var device = await NewDevice();
        var reusing = await ReuseOn(device, kind, uri);
        await device.Sync();
        if (isMerged) await SyncServer();
        await DeleteInFieldWorks(word, kind);
        await SyncServer();
        await device.Sync();

        await File.WriteAllBytesAsync(FwFileOf(kind), other);
        if (uploadsFirst) await device.Sync();
        await SyncServer();
        await device.Sync();
        await device.Sync();
        await SyncServer();

        (await File.ReadAllBytesAsync(FwFileOf(kind))).Should().Equal(other);
        var otherUri = Get<IMediaAdapter>().MediaUriFromPath(FwFileOf(kind), _fwData.Cache);
        otherUri.Should().NotBe(uri).And.NotBe(MediaUri.NotFound);
        (await (await NewDevice()).Load(otherUri)).Should().Equal(other);
        await ShouldHaveTheFileEverywhere(reusing, kind, uri);
    }

    /// <summary>There FieldWorks itself shows the new file now. Both files are kept, and nothing is overwritten</summary>
    [Theory, InlineData(false), InlineData(true)]
    public async Task ANewFileAtAPathThatFieldWorksStillUses_IsUsedLikeInFieldWorks(bool uploadsFirst)
    {
        byte[] other = [9, 9, 9, 9];
        var (word, uri) = await AddInFieldWorks(Kind.Recording);
        var device = await NewDevice();
        (await device.Load(uri)).Should().NotBeNull();
        File.Delete(FwFileOf(Kind.Recording));
        await SyncServer();
        await device.Sync();

        await File.WriteAllBytesAsync(FwFileOf(Kind.Recording), other);
        if (uploadsFirst) await device.Sync();
        await SyncServer();
        await device.Sync();
        await device.Sync();
        await SyncServer();

        (await File.ReadAllBytesAsync(FwFileOf(Kind.Recording))).Should().Equal(other);
        var used = (await MediaOf(_serverCrdt, word, Kind.Recording))!.Value;
        used.Should().Be((await MediaOf(_fwData, word, Kind.Recording))!.Value).And.NotBe(uri);
        var newDevice = await NewDevice();
        (await newDevice.Load(used)).Should().Equal(other);
        (await newDevice.Load(uri)).Should().Equal(Recording);
    }

    [Fact]
    public async Task AnUploadedFileThatComesBackInFieldWorks_NeedsNoUpload()
    {
        await AddInFieldWorks(Kind.Picture);
        var device = await NewDevice();
        var uri = await device.Add(RecordingName, Recording);
        var word = Word("from a device", Kind.Recording, uri);
        await device.Api.CreateEntry(word.Copy());
        await device.Sync();
        await SyncServer();
        var path = Get<IMediaAdapter>().PathFromMediaUri(uri, _fwData.Cache)!;
        File.Delete(path);
        await SyncServer();
        (await (await NewDevice()).Load(uri)).Should().BeNull();

        await File.WriteAllBytesAsync(path, Recording);
        await SyncServer();

        await ShouldHaveTheFileEverywhere(word, Kind.Recording, uri);
    }

    [Fact]
    public async Task AFileTooLargeForAnUpload_IsNotAskedFor()
    {
        var (_, uri) = await AddInFieldWorks(Kind.Recording);
        var max = Get<IOptions<FwHeadlessConfig>>().Value.MaxUploadFileSizeBytes;
        var row = await Get<LexBoxDbContext>().Files.SingleAsync(f => f.Id == uri.FileId);
        row.Metadata = new global::LexCore.Entities.FileMetadata { SizeInBytes = max + 1, MimeType = "audio/wav" };
        await Get<LexBoxDbContext>().SaveChangesAsync();
        File.Delete(FwFileOf(Kind.Recording));

        await SyncServer();

        (await Get<LcmMediaService>().AllResources()).Should().BeEmpty();
    }

    [Fact]
    public async Task AFileThatComesBackInFieldWorks_NeedsNoUpload()
    {
        var (word, uri) = await AddInFieldWorks(Kind.Recording);
        File.Delete(FwFileOf(Kind.Recording));
        await SyncServer();
        (await MediaOf(_serverCrdt, word, Kind.Recording)).Should().Be(uri, "FieldWorks still has it");
        (await (await NewDevice()).Load(uri)).Should().BeNull();

        await File.WriteAllBytesAsync(FwFileOf(Kind.Recording), Recording);
        await SyncServer();

        await ShouldHaveTheFileEverywhere(word, Kind.Recording, (await MediaOf(_serverCrdt, word, Kind.Recording))!.Value);
    }

    private sealed class Kinds : TheoryData<Kind>
    {
        public Kinds() : base(Enum.GetValues<Kind>()) { }
    }
}
