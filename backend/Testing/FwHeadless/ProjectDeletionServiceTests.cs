using FwHeadless;
using FwHeadless.Services;
using FwLiteProjectSync;
using LcmCrdt;
using LexCore.Exceptions;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;

namespace Testing.FwHeadless;

/// <summary>
/// Unit tests for ProjectDeletionService which handles deletion of FwHeadless project data.
/// </summary>
public class ProjectDeletionServiceTests : IDisposable
{
    private readonly FwHeadlessConfig _config;
    private readonly string _projectCode;
    private readonly Guid _projectId;
    private readonly string _projectFolder;
    private readonly string _crdtFile;
    private readonly string _fwDataFolder;
    private readonly ProjectDeletionService _deletionService;
    private readonly TestProjectLookupService _projectLookupService;
    private readonly TestSyncHostedService _syncHostedService;
    private readonly Mock<ISendReceiveService> _sendReceiveService = new();
    private readonly ProjectMetadataService _metadataService;

    public ProjectDeletionServiceTests()
    {
        _projectCode = "test-" + Guid.NewGuid().ToString("N")[..8];
        _projectId = Guid.NewGuid();

        var tempRoot = Path.Combine(Path.GetTempPath(), $"ProjectDeletionTests-{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempRoot);

        _config = new FwHeadlessConfig
        {
            ProjectStorageRoot = tempRoot,
            LexboxUrl = "http://localhost/",
            LexboxUsername = "test",
            LexboxPassword = "test",
            MediaFileAuthority = "localhost"
        };

        _projectFolder = _config.GetProjectFolder(_projectCode, _projectId);
        _crdtFile = _config.GetCrdtFile(_projectCode, _projectId);
        _fwDataFolder = _config.GetFwDataProject(_projectCode, _projectId).ProjectFolder;

        _projectLookupService = new TestProjectLookupService();
        _syncHostedService = new TestSyncHostedService();

        _metadataService = new ProjectMetadataService(Options.Create(_config), NullLogger<ProjectMetadataService>.Instance);

        _deletionService = new ProjectDeletionService(
            Options.Create(_config),
            _projectLookupService,
            _syncHostedService,
            _sendReceiveService.Object,
            _metadataService,
            NullLogger<ProjectDeletionService>.Instance);
    }

    public void Dispose()
    {
        if (Directory.Exists(_config.ProjectStorageRoot))
        {
            Directory.Delete(_config.ProjectStorageRoot, true);
        }
    }

    private void CreateFullProjectStructure()
    {
        Directory.CreateDirectory(_projectFolder);
        Directory.CreateDirectory(_fwDataFolder);
        File.WriteAllText(_crdtFile, "fake crdt content");
        File.WriteAllText(Path.Combine(_fwDataFolder, "test.fwdata"), "fake fwdata");
    }

    [Fact]
    public async Task DeleteRepo_OnlyDeletesFwDataFolder_PreservesCrdtAndProjectFolder()
    {
        // Arrange
        _projectLookupService.RegisterProject(_projectId, _projectCode);
        CreateFullProjectStructure();

        // Act
        var result = await _deletionService.DeleteRepo(_projectId);

        // Assert
        result.Should().BeTrue();
        Directory.Exists(_projectFolder).Should().BeTrue("project folder should still exist");
        File.Exists(_crdtFile).Should().BeTrue("CRDT file should still exist");
        Directory.Exists(_fwDataFolder).Should().BeFalse("FwData folder should be deleted");
    }

    private void SetSharedHeads(params string[] commits) =>
        _sendReceiveService.Setup(s => s.GetSharedHeads(It.Is<FwDataMiniLcmBridge.FwDataProject>(p => p.ProjectFolder == _fwDataFolder))).ReturnsAsync(commits);

    private void CreateSyncedProject()
    {
        _projectLookupService.RegisterProject(_projectId, _projectCode);
        CreateFullProjectStructure();
        File.WriteAllText(Path.Combine(_projectFolder, "fw_snapshot.json"), "fake snapshot");
        ProjectSnapshotService.HasSyncedSuccessfully(_config.GetFwDataProject(_projectCode, _projectId)).Should().BeTrue();
    }

    [Fact]
    public async Task DeleteRepo_RemembersTheLastCommits_OfTheFirstResetSinceAMerge()
    {
        CreateSyncedProject();
        SetSharedHeads("synced");
        await _deletionService.DeleteRepo(_projectId);
        SetSharedHeads("older backup");
        await _deletionService.DeleteRepo(_projectId);

        (await _metadataService.GetRepoResetAsync(_projectId))!.LastCommits.Should().Equal("synced");
    }

    [Fact]
    public async Task DeleteRepo_WhenTheRepoIsBroken_StillDeletesIt_AndRemembersThatTheLastCommitsAreUnknown()
    {
        CreateSyncedProject();
        _sendReceiveService.Setup(s => s.GetSharedHeads(It.IsAny<FwDataMiniLcmBridge.FwDataProject>())).ThrowsAsync(new InvalidOperationException("hg failed"));

        (await _deletionService.DeleteRepo(_projectId)).Should().BeTrue();

        Directory.Exists(_fwDataFolder).Should().BeFalse();
        (await _metadataService.GetRepoResetAsync(_projectId))!.LastCommits.Should().BeEmpty();
    }

    [Fact]
    public async Task DeleteRepo_LetsNoSyncStart_BetweenTheRecordAndTheDeletion()
    {
        CreateSyncedProject();
        // It would find the repo that is about to be deleted, and remove the record
        IDisposable? sync = null;
        _sendReceiveService.Setup(s => s.GetSharedHeads(It.IsAny<FwDataMiniLcmBridge.FwDataProject>()))
            .Callback(() => sync = _syncHostedService.TryReserve(_projectId)).ReturnsAsync(["synced"]);

        await _deletionService.DeleteRepo(_projectId);

        sync.Should().BeNull();
        _syncHostedService.TryReserve(_projectId).Should().NotBeNull("the reset is over");
    }

    [Fact]
    public async Task DeleteRepo_WhenNothingWasEverMerged_RemembersNothing()
    {
        _projectLookupService.RegisterProject(_projectId, _projectCode);
        CreateFullProjectStructure();
        SetSharedHeads("cloned");

        await _deletionService.DeleteRepo(_projectId);

        (await _metadataService.GetRepoResetAsync(_projectId)).Should().BeNull();
    }

    [Fact]
    public async Task DeleteProject_DeletesEverything()
    {
        // Arrange
        _projectLookupService.RegisterProject(_projectId, _projectCode);
        CreateFullProjectStructure();

        // Act
        var result = await _deletionService.DeleteProject(_projectId);

        // Assert
        result.Should().BeTrue();
        Directory.Exists(_projectFolder).Should().BeFalse("entire project folder should be deleted");
    }

    /// <summary>Connections stay open for a while after a sync</summary>
    [Fact]
    public async Task DeleteProject_NextDatabaseIsNew()
    {
        _projectLookupService.RegisterProject(_projectId, _projectCode);
        Directory.CreateDirectory(_projectFolder);
        CreateTable();

        await _deletionService.DeleteProject(_projectId);

        Directory.CreateDirectory(_projectFolder);
        this.Invoking(_ => CreateTable()).Should().NotThrow();

        void CreateTable()
        {
            // The connection never creates it
            if (!File.Exists(_crdtFile)) File.Create(_crdtFile).Dispose();
            using var connection = new SqliteConnection(LcmCrdtKernel.DbConnectionString(_crdtFile));
            connection.Open();
            using var command = connection.CreateCommand();
            command.CommandText = "CREATE TABLE Commits (Id TEXT)";
            command.ExecuteNonQuery();
        }
    }

    [Fact]
    public async Task DeleteRepo_WhenProjectNotFound_ReturnsFalse()
    {
        var result = await _deletionService.DeleteRepo(_projectId);

        result.Should().BeFalse();
    }

    [Fact]
    public async Task DeleteProject_WhenProjectNotFound_ReturnsFalse()
    {
        var result = await _deletionService.DeleteProject(_projectId);

        result.Should().BeFalse();
    }

    [Fact]
    public async Task DeleteRepo_WhenSyncRunning_ThrowsProjectSyncInProgressException()
    {
        _projectLookupService.RegisterProject(_projectId, _projectCode);
        _syncHostedService.SetJobQueuedOrRunning(_projectId, true);

        await Assert.ThrowsAsync<ProjectSyncInProgressException>(() => _deletionService.DeleteRepo(_projectId));
    }

    [Fact]
    public async Task DeleteProject_WhenSyncRunning_ThrowsProjectSyncInProgressException()
    {
        _projectLookupService.RegisterProject(_projectId, _projectCode);
        _syncHostedService.SetJobQueuedOrRunning(_projectId, true);

        await Assert.ThrowsAsync<ProjectSyncInProgressException>(() => _deletionService.DeleteProject(_projectId));
    }

    [Fact]
    public async Task DeleteRepo_WhenFolderDoesNotExist_StillReturnsTrue()
    {
        _projectLookupService.RegisterProject(_projectId, _projectCode);

        var result = await _deletionService.DeleteRepo(_projectId);

        result.Should().BeTrue();
    }

    // Test helper classes
    private class TestProjectLookupService() : ProjectLookupService(null!)
    {
        private readonly Dictionary<Guid, string> _projects = [];

        public void RegisterProject(Guid id, string code) => _projects[id] = code;

        public override ValueTask<string?> GetProjectCode(Guid projectId) =>
            ValueTask.FromResult(_projects.TryGetValue(projectId, out var code) ? code : null);
    }

    private class TestSyncHostedService(IServiceProvider? services = null, ILogger<SyncHostedService>? logger = null, IMemoryCache? memoryCache = null)
        : SyncHostedService(services ?? null!, logger ?? null!, memoryCache ?? null!)
    {
        private readonly HashSet<Guid> _queuedOrRunning = [];

        public void SetJobQueuedOrRunning(Guid projectId, bool isQueuedOrRunning)
        {
            if (isQueuedOrRunning)
                _queuedOrRunning.Add(projectId);
            else
                _queuedOrRunning.Remove(projectId);
        }

        public override bool IsJobQueuedOrRunning(Guid projectId)
        {
            return _queuedOrRunning.Contains(projectId);
        }
    }
}
