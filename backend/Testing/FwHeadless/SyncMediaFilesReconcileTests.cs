using FwHeadless;
using FwHeadless.Media;
using FwHeadless.Services;
using LcmCrdt;
using LcmCrdt.Changes;
using LcmCrdt.MediaServer;
using LexCore.Entities;
using LexData;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using MiniLcm;
using MiniLcm.Media;
using MiniLcm.Models;
using MiniLcm.Project;
using SIL.Harmony;
using SIL.Harmony.Changes;
using SIL.Harmony.Core;
using SIL.Harmony.Resource;
using Testing.Fixtures;
using MediaFile = LexCore.Entities.MediaFile;

namespace Testing.FwHeadless;

/// <summary>
/// Reconcile-delete regression tests for <see cref="MediaFileService.SyncMediaFiles(System.Guid, LcmMediaService)"/>.
///
/// The reconcile loop deletes every Harmony CRDT resource that has no matching lexbox <c>Files</c> row.
/// A file created in FwLite but not yet uploaded also has no <c>Files</c> row. Deleting that pending
/// resource is data loss: <see cref="LcmMediaService.DeleteResource"/> emits a *synced*
/// <c>DeleteRemoteResourceChange</c> that propagates back to the client still physically holding the
/// un-uploaded bytes and permanently removes it from the client's automatic re-upload set.
///
/// reconcile no longer merely skips a pending (<c>Remote == false</c>) resource — when
/// the resource carries usable metadata (a non-empty filename) it CREATES a pending <c>Files</c> row that
/// reserves the anticipated path (<c>Revision == 0</c>), so the media reference resolves and the
/// normal sync writes the anticipated path into FwData. So:
///   - a pending resource WITH metadata → a pending <c>Files</c> row is created and the resource SURVIVES, and
///   - a resource with <c>RemoteId != null</c> (<c>Remote == true</c>) but no <c>Files</c> row (a genuine
///     orphan left behind after the file was removed on the server) is STILL deleted.
/// </summary>
[Collection(nameof(TestingServicesFixture))]
[Trait("Category", "RequiresDb")]
public class SyncMediaFilesReconcileTests : IAsyncLifetime
{
    // ü as one code point, and as u + combining diaeresis
    private const string Nfc = "\u00fc";
    private const string Nfd = "u\u0308";

    private readonly MediaFileService _lexboxMediaService;
    private readonly LexBoxDbContext _dbContext;
    private readonly Guid _projectId = Guid.NewGuid();
    private readonly string _crdtProjectPath;
    private ServiceProvider _crdtServices = null!;
    private AsyncServiceScope _crdtScope;
    private DataModel _dataModel = null!;
    private LcmMediaService _lcmMediaService = null!;
    private Guid _clientId;

    public SyncMediaFilesReconcileTests(TestingServicesFixture testing)
    {
        var services = testing.ConfigureServices(s => s.AddFwHeadless().Configure<FwHeadlessConfig>(config =>
        {
            config.LexboxUrl = "http://localhost/";
            config.LexboxUsername = "admin";
            config.LexboxPassword = "pass";
            config.ProjectStorageRoot = Path.GetFullPath(Path.Combine(".", $"SyncMediaFilesReconcileTests-{Guid.NewGuid():N}"));
            config.MediaFileAuthority = "localhost";
        }));
        var config = services.GetRequiredService<IOptions<FwHeadlessConfig>>();
        Directory.CreateDirectory(config.Value.ProjectStorageRoot);

        _dbContext = services.GetDbContext();
        _lexboxMediaService = new MediaFileService(_dbContext, config, services.GetRequiredService<ISendReceiveService>());

        _crdtProjectPath = Path.GetFullPath(Path.Combine(".", $"SyncMediaFilesReconcileTests-crdt-{Guid.NewGuid():N}"));
        Directory.CreateDirectory(_crdtProjectPath);
    }

    public async Task InitializeAsync()
    {
        _crdtServices = new ServiceCollection()
            .AddSingleton<IConfiguration>(new ConfigurationManager())
            .AddLogging()
            .AddLcmCrdtClient()
            .AddSingleton<IServerHttpClientProvider, OfflineHttpClientProvider>()
            .Configure<LcmCrdtConfig>(c =>
            {
                c.ProjectPath = _crdtProjectPath;
                c.EnableProjectDataFileCache = false;
            })
            .BuildServiceProvider();

        var projectsService = _crdtServices.GetRequiredService<CrdtProjectsService>();
        var crdtProject = await projectsService.CreateProject(new("Reconcile Test", "reconcile-test", Id: _projectId));

        _crdtScope = _crdtServices.CreateAsyncScope();
        await _crdtScope.ServiceProvider.OpenCrdtProject(crdtProject);
        _dataModel = _crdtScope.ServiceProvider.GetRequiredService<DataModel>();
        _lcmMediaService = _crdtScope.ServiceProvider.GetRequiredService<LcmMediaService>();
        _clientId = _crdtScope.ServiceProvider.GetRequiredService<CurrentProjectService>().ProjectData.ClientId;

        // A pending Files row references the lexbox Projects table, so seed a project row for _projectId
        // (the reconcile creating that row is exactly what this suite exercises).
        _dbContext.Projects.Add(new Project
        {
            Id = _projectId,
            Name = "Reconcile Test",
            Code = "rct-" + _projectId.ToString("N")[..10],
            Type = ProjectType.FLEx,
            RetentionPolicy = RetentionPolicy.Test,
            IsConfidential = false,
            LastCommit = null,
            Organizations = [],
            Users = [],
        });
        await _dbContext.SaveChangesAsync();
    }

    public async Task DisposeAsync()
    {
        // Clean up the lexbox rows this test created (Files first, then the project they reference).
        _dbContext.Files.RemoveRange(_dbContext.Files.Where(f => f.ProjectId == _projectId));
        var project = await _dbContext.Projects.FindAsync(_projectId);
        if (project is not null) _dbContext.Projects.Remove(project);
        await _dbContext.SaveChangesAsync();

        await _crdtScope.DisposeAsync();
        await _crdtServices.DisposeAsync();
        SafeDeleteDirectory(_crdtProjectPath);
    }

    private static void SafeDeleteDirectory(string path)
    {
        try { if (Directory.Exists(path)) Directory.Delete(path, true); } catch { /* best effort cleanup */ }
    }

    /// <summary>
    /// Seed a not-yet-uploaded (pending) resource: RemoteId == null, so Remote == false. When
    /// <paramref name="filename"/> is provided the resource also carries metadata (a filename),
    /// then a pending Files row can be created.
    /// </summary>
    private async Task<Guid> SeedPendingResource(string? filename = "pending-upload.wav")
    {
        return await SeedPendingResource(filename is not null ? new LcmFileMetadata(filename, "audio/wav") : null);
    }

    private async Task<Guid> SeedPendingResource(LcmFileMetadata? metadata)
    {
        var id = Guid.NewGuid();
        await _dataModel.AddChange(_clientId, new CreateRemoteResourcePendingUploadChange<LcmFileMetadata>(id, metadata));
        return id;
    }

    /// <summary>Seed an uploaded resource: RemoteId != null, so Remote == true. With no Files row it is a genuine orphan.</summary>
    private async Task<Guid> SeedUploadedResource()
    {
        var id = Guid.NewGuid();
        await _dataModel.AddChange(_clientId, new CreateRemoteResourceChange<LcmFileMetadata>(id, id.ToString("N")));
        return id;
    }

    private async Task<HarmonyResource<LcmFileMetadata>[]> CurrentCrdtResources()
    {
        return await _lcmMediaService.AllResources();
    }

    [Fact]
    public async Task SyncMediaFiles_CreatesPendingFilesRowForNeverUploadedResource()
    {
        // a not-yet-uploaded resource with usable metadata gets a pending Files row (so its media
        // reference resolves) and the resource itself survives reconcile.
        var pendingId = await SeedPendingResource();

        var before = await CurrentCrdtResources();
        before.Should().ContainSingle(r => r.Id == pendingId)
            .Which.Remote.Should().BeFalse("a not-yet-uploaded resource has a null RemoteId");
        _dbContext.Files.Should().NotContain(f => f.Id == pendingId, "guard: no Files row exists before reconcile");

        await _lexboxMediaService.SyncMediaFiles(_projectId, _lcmMediaService, NothingInUse);

        var after = await CurrentCrdtResources();
        after.Should().ContainSingle(r => r.Id == pendingId,
            "the not-yet-uploaded resource must survive reconcile so its reference can heal after a later upload");

        var pendingRow = _dbContext.Files.SingleOrDefault(f => f.Id == pendingId);
        pendingRow.Should().NotBeNull("a pending Files row should have been created");
        pendingRow.Revision.Should().Be(0, "revision 0 marks a reservation for a binary that hasn't been uploaded yet");
        pendingRow.ProjectId.Should().Be(_projectId);
        pendingRow.Filename.Should().EndWith("pending-upload.wav", "the anticipated path embeds the resource's filename");
    }

    [Fact]
    public async Task SyncMediaFiles_ReservesPendingHtmlUnderPlugins()
    {
        // The server files text/html under Plugins; the reservation must land there too, or the later upload is rejected as a move.
        var pendingId = await SeedPendingResource(new LcmFileMetadata("plugin-abc123.html", "text/html"));

        await _lexboxMediaService.SyncMediaFiles(_projectId, _lcmMediaService, NothingInUse);

        var pendingRow = _dbContext.Files.Single(f => f.Id == pendingId);
        pendingRow.Revision.Should().Be(0);
        MediaFilePath.Normalize(pendingRow.Filename).Should().Be($"LinkedFiles/Plugins/{pendingId}/plugin-abc123.html");
    }

    [Fact]
    public async Task SyncMediaFiles_ReservesPendingPathAsNfc()
    {
        var pendingId = await SeedPendingResource($"{Nfd}.wav");

        await _lexboxMediaService.SyncMediaFiles(_projectId, _lcmMediaService, NothingInUse);

        MediaFilePath.Normalize(_dbContext.Files.Single(f => f.Id == pendingId).Filename)
            .Should().Be($"LinkedFiles/AudioVisual/{pendingId}/{Nfc}.wav");
    }

    [Fact]
    public async Task SyncMediaFiles_LeavesResourceWithoutMetadataUntouched()
    {
        // Without usable metadata (no filename) we can't reserve a path, so the resource is left as-is: no
        // Files row is created and the resource still survives (the old skip behavior).
        var pendingId = await SeedPendingResource(filename: null);

        await _lexboxMediaService.SyncMediaFiles(_projectId, _lcmMediaService, NothingInUse);

        var after = await CurrentCrdtResources();
        after.Select(r => r.Id).Should().Contain(pendingId, "a pending resource is never deleted by reconcile");
        _dbContext.Files.Should().NotContain(f => f.Id == pendingId,
            "without a filename there is no anticipated path to reserve, so no pending Files row is created");
    }

    [Fact]
    public async Task SyncMediaFiles_DeletesUploadedResourceWithNoDbFile()
    {
        var orphanId = await SeedUploadedResource();

        var before = await CurrentCrdtResources();
        before.Should().ContainSingle(r => r.Id == orphanId)
            .Which.Remote.Should().BeTrue("an uploaded resource has a non-null RemoteId");

        await _lexboxMediaService.SyncMediaFiles(_projectId, _lcmMediaService, NothingInUse);

        var after = await CurrentCrdtResources();
        after.Select(r => r.Id).Should().NotContain(orphanId,
            "an uploaded resource (RemoteId != null) with no matching Files row is a genuine orphan and is still deleted by reconcile");
    }

    [Fact]
    public async Task SyncMediaFiles_DeletesRowAndResourceOfAnUnusedFileThatWasDeletedInHg()
    {
        var fileId = await SeedUploadedResource();
        _dbContext.Files.Add(new MediaFile { Id = fileId, ProjectId = _projectId, Filename = "LinkedFiles/Pictures/a.png", Revision = 0 });
        await _dbContext.SaveChangesAsync();

        await _lexboxMediaService.SyncMediaFiles(_projectId, _lcmMediaService, NothingInUse);

        (await CurrentCrdtResources()).Should().BeEmpty();
        _dbContext.Files.Where(f => f.ProjectId == _projectId).Should().BeEmpty();
    }

    [Fact]
    public async Task SyncMediaFiles_AsksForTheFileOfAPluginAgain()
    {
        var fileId = Guid.NewGuid();
        await _dataModel.AddChange(_clientId, new CreateRemoteResourceChange<LcmFileMetadata>(fileId, fileId.ToString("N"),
            new LcmFileMetadata($"LinkedFiles/Plugins/{fileId}/plugin.html", "text/html", SizeInBytes: 5)));
        var api = _crdtScope.ServiceProvider.GetRequiredService<IMiniLcmApi>();
        await _dataModel.AddChange(_clientId, new CreatePluginChange(Guid.NewGuid(), new Plugin { Id = Guid.NewGuid(), Name = "Plugin", MediaUri = new MediaUri(fileId, "localhost") }));
        var mediaInUse = new MediaInUse(api, null!, () => Task.FromResult<ProjectSnapshot?>(null));

        await _lexboxMediaService.SyncMediaFiles(_projectId, _lcmMediaService, mediaInUse);

        var resource = (await CurrentCrdtResources()).Should().ContainSingle().Subject;
        resource.Remote.Should().BeFalse("a device that has the file must upload it again");
        resource.Metadata!.Filename.Should().Be("plugin.html");
        _dbContext.Files.Single(f => f.Id == fileId).Revision.Should().Be(0);

        var commits = await CountCommits();
        await _lexboxMediaService.SyncMediaFiles(_projectId, _lcmMediaService, mediaInUse);
        (await CountCommits()).Should().Be(commits, "asking once is enough");
    }

    private async Task<int> CountCommits() => (await _dataModel.GetChanges(new SyncState(new Dictionary<Guid, long>()))).MissingFromClient.Length;

    [Fact]
    public async Task SyncMediaFiles_CreatesPendingRowButStillDeletesOrphan()
    {
        // Proves the reconcile is selective in a single pass: it reserves a pending Files row for the
        // not-yet-uploaded resource (which survives) without disabling orphan cleanup wholesale.
        var pendingId = await SeedPendingResource();
        var orphanId = await SeedUploadedResource();

        var before = (await CurrentCrdtResources()).Select(r => r.Id).ToArray();
        before.Should().Contain(pendingId).And.Contain(orphanId);

        await _lexboxMediaService.SyncMediaFiles(_projectId, _lcmMediaService, NothingInUse);

        var after = (await CurrentCrdtResources()).Select(r => r.Id).ToArray();
        after.Should().NotContain(orphanId, "the uploaded resource with no Files row is a genuine orphan and is cleaned up");
        after.Should().Contain(pendingId, "the not-yet-uploaded resource must survive so its reference can heal after a later upload");

        var pendingRow = _dbContext.Files.SingleOrDefault(f => f.Id == pendingId);
        pendingRow.Should().NotBeNull("the pending resource gets a reserved Files row");
        pendingRow!.Revision.Should().Be(0);
        _dbContext.Files.Should().NotContain(f => f.Id == orphanId, "the orphan never had a Files row and none is created");
    }

    [Fact]
    public async Task SyncMediaFiles_ReclaimsPendingRowWhoseResourceIsGone()
    {
        // A pending Files row (Revision == 0) reserves the anticipated path of a not-yet-uploaded resource.
        // If that resource later disappears, the row is orphaned: the pre-guard reconcile would hit
        // AddExistingRemoteResource and throw FileNotFoundException (a pending row has no binary on disk).
        // The guard instead reclaims the orphaned row, tying the reserved row's lifetime to its resource.
        var id = await SeedPendingResource();

        // First reconcile creates the pending reservation via the real create path.
        await _lexboxMediaService.SyncMediaFiles(_projectId, _lcmMediaService, NothingInUse);
        var pendingRow = _dbContext.Files.SingleOrDefault(f => f.Id == id);
        pendingRow.Should().NotBeNull("the reconcile reserves a pending Files row for the not-yet-uploaded resource");
        pendingRow!.Revision.Should().Be(0, "the reserved row is pending until its binary is uploaded");

        // Step 3 simulates a resource deletion that NO current production path performs — it is what issue
        // #2607's future media GC will do. We delete the Harmony resource ourselves to orphan the pending row.
        await _lcmMediaService.DeleteResource(id);
        (await CurrentCrdtResources()).Select(r => r.Id).Should().NotContain(id,
            "we deleted the Harmony resource ourselves to orphan the pending row");

        // Second reconcile must NOT throw: the Files row is deleted instead.
        await _lexboxMediaService.SyncMediaFiles(_projectId, _lcmMediaService, NothingInUse);

        _dbContext.Files.Should().NotContain(f => f.Id == id,
            "the orphaned pending row is reclaimed once its reserving resource is gone");
    }

    private static readonly MediaInUse NothingInUse = new NoMediaInUse();

    private sealed class NoMediaInUse() : MediaInUse(null!, null!, null!)
    {
        public override Task<(HashSet<Guid> InUse, HashSet<Guid> InFieldWorks)> Find(HashSet<Guid> missingFiles) => Task.FromResult<(HashSet<Guid>, HashSet<Guid>)>(([], []));
    }

    private sealed class OfflineHttpClientProvider : IServerHttpClientProvider
    {
        public ValueTask<HttpClient> GetHttpClient() => throw new NotImplementedException();

        public ValueTask<ConnectionStatus> ConnectionStatus(bool forceRefresh = false) =>
            ValueTask.FromResult(MiniLcm.Project.ConnectionStatus.Offline);
    }
}
