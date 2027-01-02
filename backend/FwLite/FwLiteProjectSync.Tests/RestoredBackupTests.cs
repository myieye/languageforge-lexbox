using FwDataMiniLcmBridge;
using FwDataMiniLcmBridge.LcmUtils;
using FwLiteProjectSync.Tests.Fixtures;
using LcmCrdt;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using MiniLcm;
using MiniLcm.Models;

namespace FwLiteProjectSync.Tests;

/// <summary>
/// Resetting a project on Lexbox replaces the FieldWorks project, but keeps the Harmony database and the snapshot.
/// The merge can't tell a word that the restored backup doesn't have yet from one that was deleted in FieldWorks.
/// That's why a reset may only be followed by a merge if the backup has everything from the last one.
/// </summary>
public class RestoredBackupTests : IAsyncLifetime
{
    private readonly string _projectFolder = $"{nameof(RestoredBackupTests)}-{Guid.NewGuid():N}";
    private readonly Guid _oldWord = Guid.NewGuid();
    private readonly Guid _newWord = Guid.NewGuid();
    private readonly ServiceProvider _rootServiceProvider;
    private readonly AsyncServiceScope _scope;
    private FwDataProject _fwDataProject = null!;
    private CrdtMiniLcmApi _crdtApi = null!;

    private string BackupFile(string name) => Path.Combine(_projectFolder, $"{name}.fwdata");
    private IServiceProvider Services => _scope.ServiceProvider;
    private FwDataFactory FwDataFactory => Services.GetRequiredService<FwDataFactory>();
    private ProjectSnapshotService SnapshotService => Services.GetRequiredService<ProjectSnapshotService>();

    public RestoredBackupTests()
    {
        _rootServiceProvider = new ServiceCollection()
            .AddSyncServices(_projectFolder, mockFwProjectLoader: false)
            .BuildServiceProvider();
        _scope = _rootServiceProvider.CreateAsyncScope();
    }

    /// <summary>
    /// Backup "empty" is from before the first sync, "old" from before the last one, and "same" from right after it.
    /// </summary>
    public async Task InitializeAsync()
    {
        var fwDataConfig = Services.GetRequiredService<IOptions<FwDataBridgeConfig>>().Value;
        fwDataConfig.TemplatesFolder = Path.Combine(AppContext.BaseDirectory, "Templates");
        Directory.CreateDirectory(fwDataConfig.ProjectsFolder);
        Directory.CreateDirectory(Services.GetRequiredService<IOptions<LcmCrdtConfig>>().Value.ProjectPath);
        _fwDataProject = new FwDataProject("fw", fwDataConfig.ProjectsFolder);
        Services.GetRequiredService<IProjectLoader>().NewProject(_fwDataProject, ["en"], ["en"], uiWs: "en").Dispose();
        await Backup("empty");
        using (var fwDataApi = FwDataFactory.GetFwDataMiniLcmApi(_fwDataProject, saveOnDispose: true))
        {
            await fwDataApi.CreateEntry(Word(_oldWord, "old"));
            var crdtProject = await Services.GetRequiredService<CrdtProjectsService>()
                .CreateProject(new("restored-backup", "restored-backup", FwProjectId: fwDataApi.ProjectId));
            _crdtApi = (CrdtMiniLcmApi)await Services.OpenCrdtProject(crdtProject);
        }
        await Merge();
        await Backup("old");

        await _crdtApi.CreateEntry(Word(_newWord, "new"));
        await _crdtApi.UpdateEntry(Word(_oldWord, "old"), Word(_oldWord, "edited"));
        await Merge();
        await Backup("same");
        (await FwDataWords()).Should().BeEquivalentTo("edited", "new");
    }

    public async Task DisposeAsync()
    {
        await FwDataFactory.CloseProjectAsync(_fwDataProject);
        await _scope.DisposeAsync();
        await _rootServiceProvider.DisposeAsync();
        if (Directory.Exists(_projectFolder)) Directory.Delete(_projectFolder, true);
    }

    [Theory]
    [InlineData("old", "old")]
    [InlineData("empty")]
    public async Task OlderBackup_LooksAsIfNewerWordsWereDeletedInFieldWorks(string backup, params string[] wordsInBackup)
    {
        await Restore(backup);
        await Merge();

        (await CrdtWords()).Should().BeEquivalentTo(wordsInBackup);
        (await FwDataWords()).Should().BeEquivalentTo(wordsInBackup);
    }

    [Fact]
    public async Task OlderBackup_WithoutTheSnapshot_LosesNewerWordsOneMergeLater()
    {
        await Restore("old");
        File.Delete(ProjectSnapshotService.SnapshotPath(_fwDataProject));

        await Merge();
        (await CrdtWords()).Should().BeEquivalentTo("edited", "new");
        (await FwDataWords()).Should().BeEquivalentTo("old");

        await Merge();
        (await CrdtWords()).Should().BeEquivalentTo("old");
    }

    [Fact]
    public async Task OlderBackup_WithTheSnapshotOfThatTime_GetsNewerWordsBack()
    {
        var snapshotFile = ProjectSnapshotService.SnapshotPath(_fwDataProject);
        await Restore("old");
        File.Copy($"{BackupFile("old")}.json", snapshotFile, overwrite: true);
        await Merge();

        (await CrdtWords()).Should().BeEquivalentTo("edited", "new");
        (await FwDataWords()).Should().BeEquivalentTo("edited", "new");
    }

    [Fact]
    public async Task SameBackup_LosesNothing()
    {
        await _crdtApi.CreateEntry(Word(Guid.NewGuid(), "added after the backup"));
        await Restore("same");
        await Merge();

        (await CrdtWords()).Should().BeEquivalentTo("edited", "new", "added after the backup");
        (await FwDataWords()).Should().BeEquivalentTo("edited", "new", "added after the backup");
    }

    [Fact]
    public async Task NewerBackup_LosesNothing()
    {
        using (var fwDataApi = FwDataFactory.GetFwDataMiniLcmApi(_fwDataProject, saveOnDispose: true))
        {
            await fwDataApi.CreateEntry(Word(Guid.NewGuid(), "newer"));
        }
        await Backup("newer");
        await Restore("newer");
        await Merge();

        (await CrdtWords()).Should().BeEquivalentTo("edited", "new", "newer");
        (await FwDataWords()).Should().BeEquivalentTo("edited", "new", "newer");
    }

    private static Entry Word(Guid id, string word) => new() { Id = id, LexemeForm = { { "en", word } } };

    // What FwHeadless does with the two projects in a sync
    private async Task Merge()
    {
        using (var fwDataApi = FwDataFactory.GetFwDataMiniLcmApi(_fwDataProject, saveOnDispose: true))
        {
            var syncService = Services.GetRequiredService<CrdtFwdataProjectSyncService>();
            var snapshot = await SnapshotService.GetProjectSnapshot(_fwDataProject);
            if (snapshot is null) await syncService.Import(_crdtApi, fwDataApi);
            else await syncService.Sync(_crdtApi, fwDataApi, snapshot);
            await SnapshotService.RegenerateProjectSnapshot(_crdtApi, _fwDataProject, keepBackup: false);
        }
        await FwDataFactory.CloseProjectAsync(_fwDataProject);
    }

    private async Task Backup(string name)
    {
        await FwDataFactory.CloseProjectAsync(_fwDataProject);
        File.Copy(_fwDataProject.FilePath, BackupFile(name));
        var snapshotFile = ProjectSnapshotService.SnapshotPath(_fwDataProject);
        if (File.Exists(snapshotFile)) File.Copy(snapshotFile, $"{BackupFile(name)}.json");
    }

    private async Task Restore(string name)
    {
        await FwDataFactory.CloseProjectAsync(_fwDataProject);
        File.Copy(BackupFile(name), _fwDataProject.FilePath, overwrite: true);
    }

    private async Task<string[]> CrdtWords() => await _crdtApi.GetAllEntries().Select(e => e.LexemeForm["en"]).ToArrayAsync();

    private async Task<string[]> FwDataWords()
    {
        using var fwDataApi = FwDataFactory.GetFwDataMiniLcmApi(_fwDataProject, saveOnDispose: false);
        return await fwDataApi.GetAllEntries().Select(e => e.LexemeForm["en"]).ToArrayAsync();
    }
}
