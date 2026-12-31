using SIL.Harmony.Config;
using FwDataMiniLcmBridge;
using FwDataMiniLcmBridge.Api;
using FwDataMiniLcmBridge.LcmUtils;
using FwDataMiniLcmBridge.Tests.Fixtures;
using FwHeadless;
using FwHeadless.Media;
using FwHeadless.Routes;
using FwHeadless.Services;
using FwLiteProjectSync;
using LcmCrdt;
using LcmCrdt.RemoteSync;
using LexCore.Sync;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using MiniLcm;
using MiniLcm.Project;
using Moq;
using SIL.LCModel;
using static Testing.FwHeadless.Services.SyncStep;

namespace Testing.FwHeadless.Services;

internal enum SyncStep
{
    TestAuth,
    CheckBlocked,
    Clone,
    PreSendReceive,
    PostSendReceive,
    MediaSyncFwData,
    MediaSyncCrdt,
    GetSnapshot,
    Sync,
    Import,
    RegenerateSnapshot,
    StartPendingMerge,
    MarkSent,
    FinishPendingMerge,
    HarmonySync
}

internal sealed class SyncWorkerTestHarness : IDisposable
{
    public Guid ProjectId { get; } = Guid.NewGuid();
    public string ProjectCode { get; } = "test-project";

    public List<SyncStep> Steps { get; } = [];

    public Mock<ISendReceiveService> SendReceiveMock { get; } = new();
    public Mock<IProjectLookupService> ProjectLookupMock { get; } = new();
    public SyncHostedService SyncHostedService { get; } = new(null!, NullLogger<SyncHostedService>.Instance, new Microsoft.Extensions.Caching.Memory.MemoryCache(new Microsoft.Extensions.Caching.Memory.MemoryCacheOptions()));
    public Mock<ISyncJobStatusService> SyncJobStatusMock { get; } = new();
    public Mock<IProjectMetadataService> MetadataServiceMock { get; } = new();

    public Exception? SyncException { get; set; }

    /// <summary>What liblcm reports when it can't load all of an object</summary>
    public Exception? LoadError { get; set; }

    public FwHeadlessConfig Config { get; }

    public string ProjectFolder => Config.GetProjectFolder(ProjectCode, ProjectId);
    public FwDataProject FwDataProject => Config.GetFwDataProject(ProjectCode, ProjectId);

    /// <summary>Simulates liblcm failing to write the project when the merge saves it</summary>
    public string? SaveError { get; set; }

    /// <summary>Whether the merged project was closed, and thus completely written, at each Send/Receive after the merge</summary>
    public List<bool> ClosedAtPostSendReceive { get; } = [];

    private LcmCache? _mergedCache;
    private bool _didCrdtSyncOrImport;
    private bool _createFwDataFileAfterClone = true;

    public SyncWorkerTestHarness()
    {
        var projectStorageRoot = Path.Combine(Path.GetTempPath(), nameof(SyncWorkerTestHarness), Guid.NewGuid().ToString());
        Directory.CreateDirectory(projectStorageRoot);

        Config = new FwHeadlessConfig
        {
            LexboxUrl = "https://test.lexbox.com/",
            LexboxUsername = "test",
            LexboxPassword = "test",
            ProjectStorageRoot = projectStorageRoot,
            MediaFileAuthority = "media.test"
        };

        SetupDefaultMocks();
    }

    public void Dispose()
    {
        if (Directory.Exists(Config.ProjectStorageRoot))
        {
            try { Directory.Delete(Config.ProjectStorageRoot, true); } catch { }
        }
    }

    public void SetProjectCode(string? projectCode)
    {
        ProjectLookupMock
            .Setup(s => s.GetProjectCode(ProjectId))
            .ReturnsAsync(projectCode);
    }

    public void SetIsCrdtProject(bool isCrdtProject)
    {
        ProjectLookupMock
            .Setup(s => s.IsCrdtProject(ProjectId))
            .ReturnsAsync(isCrdtProject);
    }

    public void SetSyncBlockedInfo(SyncBlockedInfo? blockInfo)
    {
        MetadataServiceMock
            .Setup(s => s.GetSyncBlockedInfoAsync(ProjectId))
            .Callback(() => Steps.Add(CheckBlocked))
            .ReturnsAsync(blockInfo);
    }

    public void SetPendingCommitCount(int pendingCommitCount)
    {
        SendReceiveMock
            .Setup(s => s.PendingCommitCountIncoming(It.IsAny<FwDataProject>(), ProjectCode))
            .ReturnsAsync(pendingCommitCount);
        SendReceiveMock
            .Setup(s => s.PendingCommitCountBothWays(It.IsAny<FwDataProject>(), ProjectCode))
            .ReturnsAsync(pendingCommitCount);
    }

    public void SetCloneResult(SendReceiveHelpers.LfMergeBridgeResult result)
    {
        SendReceiveMock
            .Setup(s => s.Clone(It.IsAny<FwDataProject>(), ProjectCode))
            .Callback(() =>
            {
                Steps.Add(Clone);
                if (_createFwDataFileAfterClone) EnsureFwDataFileExists();
            })
            .ReturnsAsync(result);
    }

    public void SetSendReceiveResults(params SendReceiveHelpers.LfMergeBridgeResult[] results)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(results.Length);

        var seq = SendReceiveMock.SetupSequence(s => s.SendReceive(It.IsAny<FwDataProject>(), ProjectCode, It.IsAny<string?>()));
        foreach (var result in results)
        {
            var captured = result;
            seq = seq.Returns(() =>
            {
                RecordSendReceive();
                return Task.FromResult(captured);
            });
        }
    }

    public async Task<SyncJobResult> RunAsync(
        SyncResult syncResult,
        bool authSuccess = true,
        bool snapshotExists = true,
        bool setupFwDataProject = true,
        bool createFwDataFileBeforeSync = true,
        bool createFwDataFileAfterClone = true,
        bool onlyHarmony = false)
    {
        Steps.Clear();
        _didCrdtSyncOrImport = false;
        _createFwDataFileAfterClone = createFwDataFileAfterClone;

        using var sp = BuildServiceProvider(syncResult, authSuccess, snapshotExists);
        if (setupFwDataProject)
        {
            SetupFwDataProject(sp, createFwDataFileBeforeSync);
        }

        await using var scope = sp.CreateAsyncScope();
        var worker = ActivatorUtilities.CreateInstance<SyncWorker>(scope.ServiceProvider, ProjectId);
        return await worker.ExecuteSync(CancellationToken.None, onlyHarmony);
    }

    /// <summary>
    /// Runs the real /sync-harmony route handler on a request scope that already has the current
    /// project set, reproducing the ProjectContextFromIdService middleware that runs first in the
    /// FwHeadless pipeline. The handler must isolate the worker in its own scope so this doesn't
    /// collide in CurrentProjectService.SetupProjectContext.
    /// </summary>
    public async Task<Results<Ok, NotFound<string>, ProblemHttpResult>> RunHarmonyRouteWithPrePopulatedContextAsync()
    {
        Steps.Clear();
        _didCrdtSyncOrImport = false;
        _createFwDataFileAfterClone = true;

        ProjectLookupMock.Setup(s => s.ProjectExists(ProjectId)).ReturnsAsync(true);

        var sp = BuildServiceProvider(new SyncResult(0, 0));
        try
        {
            SetupFwDataProject(sp, createFile: true);

            await using var requestScope = sp.CreateAsyncScope();
            requestScope.ServiceProvider.GetRequiredService<CurrentProjectService>()
                .SetupProjectContextForNewDb(new CrdtProject("crdt", Config.GetCrdtFile(ProjectCode, ProjectId)));

            return await MergeRoutes.SyncHarmonyProject(
                ProjectId,
                ProjectLookupMock.Object,
                SyncHostedService,
                requestScope.ServiceProvider,
                CancellationToken.None);
        }
        finally
        {
            await sp.DisposeAsync();
        }
    }

    private void SetupDefaultMocks()
    {
        SetProjectCode(ProjectCode);
        SetIsCrdtProject(false);
        SetSyncBlockedInfo(null);
        SetPendingCommitCount(1);
        SetCloneResult(new SendReceiveHelpers.LfMergeBridgeResult("success"));

        SendReceiveMock
            .Setup(s => s.SendReceive(It.IsAny<FwDataProject>(), ProjectCode, It.IsAny<string?>()))
            .Callback(RecordSendReceive)
            .ReturnsAsync(new SendReceiveHelpers.LfMergeBridgeResult("success"));
    }

    private void RecordSendReceive()
    {
        Steps.Add(_didCrdtSyncOrImport ? PostSendReceive : PreSendReceive);
        if (_didCrdtSyncOrImport) ClosedAtPostSendReceive.Add(_mergedCache!.IsDisposed);
    }

    private void RecordMerge(SyncStep step, FwDataMiniLcmApi fwdataApi)
    {
        _didCrdtSyncOrImport = true;
        _mergedCache = fwdataApi.Cache;
        Steps.Add(step);
        if (SaveError is not null)
        {
            _mergedCache.ServiceLocator.GetInstance<ILcmUI>()
                .DisplayMessage(MessageType.Error, SaveError, LfLcmUi.SaveErrorCaption, null!);
        }
    }

    private void EnsureFwDataFileExists()
    {
        EnsureFwDataFileExists(FwDataProject);
    }

    public void EnsureFwDataFileExists(FwDataProject fwDataProject)
    {
        if (File.Exists(fwDataProject.FilePath)) return;
        Directory.CreateDirectory(fwDataProject.ProjectFolder);
        File.WriteAllText(fwDataProject.FilePath, "<languageproject />");
    }

    private ServiceProvider BuildServiceProvider(
        SyncResult syncResult,
        bool authSuccess = true,
        bool snapshotExists = true)
    {
        var services = new ServiceCollection();

        services.AddLogging();

        services.AddSingleton(Options.Create(Config));

        services.AddSingleton<ILogger<SyncWorker>>(NullLogger<SyncWorker>.Instance);
        services.AddSingleton(SendReceiveMock.Object);
        services.AddSingleton(ProjectLookupMock.Object);
        services.AddSingleton(SyncJobStatusMock.Object);
        services.AddSingleton(MetadataServiceMock.Object);

        services.AddMemoryCache();
        services.AddTestFwDataBridge(mockProjectLoader: true);

        // SyncWorker needs the CRDT registrations (and OpenCrdtProject extension).
        services.AddLcmCrdtClientCore();
        services.Configure<LcmCrdtConfig>(c => c.ProjectPath = Config.ProjectStorageRoot);

        // Register after AddLcmCrdtClientCore so our mocks win over any defaults.
        AddFakeLexboxConnection(services, Config, authSuccess, Steps.Add);
        AddFakeMedia(services, Config, ProjectId, SendReceiveMock.Object, Steps.Add);

        var syncService = new Mock<CrdtFwdataProjectSyncService>(
            MockBehavior.Strict,
            null!,
            NullLogger<CrdtFwdataProjectSyncService>.Instance,
            null!,
            null!,
            null!,
            null!);

        syncService
            .Setup(s => s.Sync(It.IsAny<IMiniLcmApi>(), It.IsAny<FwDataMiniLcmApi>(), It.IsAny<ProjectSnapshot>(), false, It.IsAny<Func<LexemeFormRecord, Task>?>()))
            .Returns(async (IMiniLcmApi _, FwDataMiniLcmApi fwdataApi, ProjectSnapshot _, bool _, Func<LexemeFormRecord, Task>? beforeSave) =>
            {
                if (SyncException is not null) throw SyncException;
                RecordMerge(Sync, fwdataApi);
                if (beforeSave is not null) await beforeSave(new([], [], []));
                if (syncResult.FwdataChanges > 0) File.SetLastWriteTimeUtc(fwdataApi.Project.FilePath, DateTime.UtcNow.AddSeconds(1));
                return syncResult;
            });

        syncService
            .Setup(s => s.Import(It.IsAny<IMiniLcmApi>(), It.IsAny<FwDataMiniLcmApi>(), false))
            .Callback((IMiniLcmApi _, FwDataMiniLcmApi fwdataApi, bool _) => RecordMerge(Import, fwdataApi))
            .ReturnsAsync(syncResult);

        services.AddSingleton(syncService.Object);

        var snapshotService = new Mock<ProjectSnapshotService>(MockBehavior.Strict, Options.Create(new HarmonyConfig()));
        snapshotService
            .Setup(s => s.GetProjectSnapshot(It.IsAny<FwDataProject>()))
            .Callback(() => Steps.Add(GetSnapshot))
            .ReturnsAsync(snapshotExists ? ProjectSnapshot.Empty : null);
        snapshotService
            .Setup(s => s.RegenerateProjectSnapshot(It.IsAny<IMiniLcmReadApi>(), It.IsAny<FwDataProject>(), false, It.IsAny<LexemeFormRecord?>()))
            .Callback(() => Steps.Add(RegenerateSnapshot))
            .Returns(Task.CompletedTask);
        services.AddSingleton(snapshotService.Object);

        var pendingMergeService = new Mock<PendingMergeService>(MockBehavior.Strict, snapshotService.Object, NullLogger<PendingMergeService>.Instance);
        pendingMergeService.Setup(s => s.DeleteUnrecorded(It.IsAny<FwDataProject>()));
        pendingMergeService.Setup(s => s.Get(It.IsAny<FwDataProject>())).ReturnsAsync((PendingMerge?)null);
        pendingMergeService.Setup(s => s.NewForkPath(It.IsAny<FwDataProject>())).CallBase();
        pendingMergeService
            .Setup(s => s.Start(It.IsAny<CrdtMiniLcmApi>(), It.IsAny<FwDataMiniLcmApi>(), It.IsAny<LexemeFormRecord>()))
            .Callback(() => Steps.Add(StartPendingMerge))
            .ReturnsAsync((CrdtMiniLcmApi _, FwDataMiniLcmApi fwdataApi, LexemeFormRecord _) =>
                new PendingMerge("0a1b2c3d", DateTimeOffset.UtcNow, File.GetLastWriteTimeUtc(fwdataApi.Project.FilePath)));
        pendingMergeService
            .Setup(s => s.MarkSent(It.IsAny<FwDataProject>(), It.IsAny<PendingMerge>()))
            .Callback(() => Steps.Add(MarkSent))
            .ReturnsAsync((FwDataProject _, PendingMerge pendingMerge) => pendingMerge with { Sent = true });
        pendingMergeService
            .Setup(s => s.Finish(It.IsAny<FwDataProject>()))
            .Callback(() => Steps.Add(FinishPendingMerge));
        services.AddSingleton(pendingMergeService.Object);

        services.AddSingleton<CrdtSyncService>(_ => new SpyCrdtSyncService(Steps));

        services.AddSingleton<LogSanitizerService>();
        services.AddSingleton<SafeLoggingProgress>();

        return services.BuildServiceProvider(validateScopes: true);
    }

    /// <summary>Lets SyncWorker believe that it can (or can't) log in to Lexbox</summary>
    internal static void AddFakeLexboxConnection(IServiceCollection services, FwHeadlessConfig config, bool authSuccess = true, Action<SyncStep>? onStep = null)
    {
        var httpClientFactory = new Mock<IHttpClientFactory>(MockBehavior.Strict);
        httpClientFactory
            .Setup(f => f.CreateClient(FwHeadlessKernel.LexboxHttpClientName))
            .Returns(new HttpClient { BaseAddress = new Uri(config.LexboxUrl) });
        services.AddSingleton(httpClientFactory.Object);

        var crdtHttpSyncService = new Mock<CrdtHttpSyncService>(MockBehavior.Strict, NullLogger<CrdtHttpSyncService>.Instance, new Mock<IRefitHttpServiceFactory>().Object, new Microsoft.Extensions.Caching.Memory.MemoryCache(new Microsoft.Extensions.Caching.Memory.MemoryCacheOptions()));
        crdtHttpSyncService
            .Setup(s => s.TestAuth(It.IsAny<HttpClient>()))
            .Callback(() => onStep?.Invoke(TestAuth))
            .ReturnsAsync(authSuccess);
        services.AddSingleton(crdtHttpSyncService.Object);
    }

    /// <summary>The real media sync pulls in extra infrastructure we don't want in unit tests</summary>
    internal static void AddFakeMedia(IServiceCollection services, FwHeadlessConfig config, Guid projectId, ISendReceiveService sendReceiveService, Action<SyncStep>? onStep = null)
    {
        var mediaFileService = new Mock<MediaFileService>(MockBehavior.Strict, null!, Options.Create(config), sendReceiveService);
        mediaFileService
            .Setup(s => s.SyncMediaFiles(It.IsAny<LcmCache>()))
            .Callback(() => onStep?.Invoke(MediaSyncFwData))
            .ReturnsAsync(new MediaFileService.MediaFileSyncResult([], []));
        mediaFileService
            .Setup(s => s.SyncMediaFiles(projectId, It.IsAny<LcmCrdt.MediaServer.LcmMediaService>(), It.IsAny<MediaInUse>()))
            .Callback(() => onStep?.Invoke(MediaSyncCrdt))
            .Returns(Task.CompletedTask);
        mediaFileService.Setup(s => s.ForgetFilesThatPicturesLost(It.IsAny<ProjectSnapshot>(), It.IsAny<FwDataMiniLcmApi>()));
        services.AddSingleton(mediaFileService.Object);

        // The sync asks LcmMediaService which files were never uploaded, but nothing here uploads or downloads
        services.AddSingleton(Mock.Of<IServerHttpClientProvider>());
    }

    private void SetupFwDataProject(ServiceProvider sp, bool createFile = true)
    {
        Directory.CreateDirectory(FwDataProject.ProjectFolder);
        if (createFile)
        {
            EnsureFwDataFileExists();
        }
        var cache = sp.GetRequiredService<MockFwProjectLoader>().NewProject(FwDataProject, analysisWs: "en", vernacularWs: "fr");
        if (LoadError is null) return;
        try
        {
            cache.ServiceLocator.GetInstance<ILcmUI>().ReportException(LoadError, true);
        }
        catch (UnreadableFwDataException) { }
    }

    private sealed class SpyCrdtSyncService(List<SyncStep> steps)
        : CrdtSyncService(null!, new Mock<IHttpClientFactory>().Object, null!, null!, NullLogger<CrdtSyncService>.Instance)
    {
        public override Task SyncHarmonyProject()
        {
            steps.Add(HarmonySync);
            return Task.CompletedTask;
        }
    }
}
