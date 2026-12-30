using SIL.LCModel.Core.Cellar;
using SIL.LCModel;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Xml.Linq;
using FluentAssertions.Execution;
using FwDataMiniLcmBridge.Api;
using FwLiteProjectSync.Tests.Fixtures;
using LcmCrdt;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using MiniLcm;
using MiniLcm.Import;
using MiniLcm.Models;
using SIL.Harmony.Db;

namespace FwLiteProjectSync.Tests;

[Trait("Category", "Integration")]
// Slow: every test here syncs the sample project (65-123 s each); the PR tier skips Category=Slow
// and the slow-tests job or develop runs them.
[Trait("Category", "Slow")]
[Collection(Sena3Collection.Name)]
public class Sena3SyncTests : IAsyncLifetime
{
    private readonly Sena3Fixture _fixture;
    private CrdtFwdataProjectSyncService _syncService = null!;
    private CrdtMiniLcmApi _crdtApi = null!;
    private FwDataMiniLcmApi _fwDataApi = null!;
    private TestProject _project = null!;
    private ProjectSnapshotService _snapshotService = null!;
    private static readonly JsonSerializerOptions IndentedDefaultJsonOptions = new()
    {
        WriteIndented = true,
    };


    public Sena3SyncTests(Sena3Fixture fixture)
    {
        _fixture = fixture;
    }

    public async Task InitializeAsync()
    {
        _project = await _fixture.SetupProjects();
        _crdtApi = _project.CrdtApi;
        _fwDataApi = _project.FwDataApi;
        var services = _project.Services;
        _syncService = services.GetRequiredService<CrdtFwdataProjectSyncService>();
        _snapshotService = services.GetRequiredService<ProjectSnapshotService>();
        _fwDataApi.EntryCount.Should().BeGreaterThan(100, "project should be loaded and have entries");
    }

    public Task DisposeAsync()
    {
        _project.Dispose();
        return Task.CompletedTask;
    }

    private void ShouldAllBeEquivalentTo(Dictionary<Guid, Entry> crdtEntries, Dictionary<Guid, Entry> fwdataEntries)
    {
        crdtEntries.Keys.Except(fwdataEntries.Keys).Should().BeEmpty("there should be no entries in CRDT that are not in FwData");
        fwdataEntries.Keys.Except(crdtEntries.Keys).Should().BeEmpty("there should be no entries in FwData that are not in CRDT");
        crdtEntries.Keys.Should().BeEquivalentTo(fwdataEntries.Keys);
        using (new AssertionScope())
        {
            foreach (var crdtEntry in crdtEntries.Values)
            {
                var fwdataEntry = fwdataEntries[crdtEntry.Id];
                crdtEntry.Should().BeEquivalentTo(fwdataEntry,
                    SyncTests.SyncExclusions,
                    $"CRDT entry {crdtEntry.Id} was synced with FwData");
            }
        }
    }

    private async Task<ProjectSnapshot> PrepareToSync()
    {
        // crdt needs a default vernacular WS in order to be readable/syncable
        var fwdataWritingSystems = await _fwDataApi.GetWritingSystems();
        await _crdtApi.CreateWritingSystem(fwdataWritingSystems.Vernacular.First());

        //by default the first sync is an import, this will skip that so that the sync will actually sync data
        var snapshot = await _crdtApi.TakeProjectSnapshot();
        await ProjectSnapshotService.SaveProjectSnapshot(_fwDataApi.Project, snapshot);
        return await _snapshotService.GetProjectSnapshot(_fwDataApi.Project)
            ?? throw new InvalidOperationException("Expected snapshot to exist after saving");
    }

    //this lets us query entries when there is no writing system
    private async Task WorkaroundMissingWritingSystems()
    {
        //must have at least one writing system to query for entries
        await _crdtApi.CreateWritingSystem((await _fwDataApi.GetWritingSystems()).Vernacular.First());

    }

    [Fact]
    [Trait("Category", "Integration")]
    public async Task DryRunImport_MakesNoChanges()
    {
        await WorkaroundMissingWritingSystems();
        // the dry run switches it on, and custom texts may not change either
        _fwDataApi.ReadCustomFieldValues = true;

        var crdtSnapshotBefore = await _crdtApi.TakeProjectSnapshot();
        crdtSnapshotBefore.Entries.Should().BeEmpty();
        var fwdataSnapshotBefore = await _fwDataApi.TakeProjectSnapshot();

        await _syncService.ImportDryRun(_crdtApi, _fwDataApi);

        var crdtSnapshotAfter = await _crdtApi.TakeProjectSnapshot();
        var fwdataSnapshotAfter = await _fwDataApi.TakeProjectSnapshot();

        crdtSnapshotAfter.Should().BeEquivalentTo(crdtSnapshotBefore);
        fwdataSnapshotAfter.Should().BeEquivalentTo(fwdataSnapshotBefore);
    }

    [Fact]
    [Trait("Category", "Integration")]
    public async Task DryRunImport_MakesTheSameChangesAsImport()
    {
        var dryRunImportResult = await _syncService.ImportDryRun(_crdtApi, _fwDataApi);
        var importResult = await _syncService.Import(_crdtApi, _fwDataApi);
        dryRunImportResult.Should().BeEquivalentTo(importResult);
    }

    [Fact]
    [Trait("Category", "Integration")]
    public async Task DryRunSync_MakesNoChanges()
    {
        var projectSnapshot = await PrepareToSync();
        _fwDataApi.ReadCustomFieldValues = true;

        var crdtSnapshotBefore = await _crdtApi.TakeProjectSnapshot();
        crdtSnapshotBefore.Entries.Should().BeEmpty();
        var fwdataSnapshotBefore = await _fwDataApi.TakeProjectSnapshot();

        await _syncService.SyncDryRun(_crdtApi, _fwDataApi, projectSnapshot);

        var crdtSnapshotAfter = await _crdtApi.TakeProjectSnapshot();
        var fwdataSnapshotAfter = await _fwDataApi.TakeProjectSnapshot();

        crdtSnapshotAfter.Should().BeEquivalentTo(crdtSnapshotBefore);
        fwdataSnapshotAfter.Should().BeEquivalentTo(fwdataSnapshotBefore);
    }

    [Fact]
    [Trait("Category", "Integration")]
    public async Task DryRunSync_MakesTheSameChangesAsSync()
    {
        var projectSnapshot = await PrepareToSync();

        var dryRunSyncResult = await _syncService.SyncDryRun(_crdtApi, _fwDataApi, projectSnapshot);
        var syncResult = await _syncService.Sync(_crdtApi, _fwDataApi, projectSnapshot);
        dryRunSyncResult.CrdtChanges.Should().Be(syncResult.CrdtChanges);
        // the CRDT side ran against a throwaway copy, so a dry run sync back to fwdata also reflects a real sync
        dryRunSyncResult.FwdataChanges.Should().Be(syncResult.FwdataChanges);
    }

    [Fact]
    [Trait("Category", "Integration")]
    public async Task FirstSena3SyncJustDoesAnImport()
    {
        _fwDataApi.EntryCount.Should().BeGreaterThan(1000,
            "projects with less than 1000 entries don't trip over the default query limit");

        var snapshot = await _snapshotService.GetProjectSnapshot(_fwDataApi.Project);
        snapshot.Should().BeNull("no snapshot should exist before the first import/sync");
        var results = await _syncService.Import(_crdtApi, _fwDataApi);
        results.FwdataChanges.Should().Be(0);
        results.CrdtChanges.Should().BeGreaterThanOrEqualTo(_fwDataApi.EntryCount);

        var crdtEntries = await _crdtApi.GetAllEntries().ToDictionaryAsync(e => e.Id);
        var fwdataEntries = await _fwDataApi.GetAllEntries().ToDictionaryAsync(e => e.Id);
        fwdataEntries.Count.Should().Be(_fwDataApi.EntryCount);
        ShouldAllBeEquivalentTo(crdtEntries, fwdataEntries);
        SyncTests.AssertSnapshotsAreEquivalent(
            await _fwDataApi.TakeProjectSnapshot(),
            await _crdtApi.TakeProjectSnapshot()
        );
    }

    [Fact]
    [Trait("Category", "Integration")]
    public async Task SyncWithoutImport_CrdtShouldMatchFwdata()
    {
        var projectSnapshot = await PrepareToSync();

        var results = await _syncService.Sync(_crdtApi, _fwDataApi, projectSnapshot);
        results.FwdataChanges.Should().Be(0);
        results.CrdtChanges.Should().BeGreaterThan(_fwDataApi.EntryCount);

        var crdtEntries = await _crdtApi.GetAllEntries().ToDictionaryAsync(e => e.Id);
        var fwdataEntries = await _fwDataApi.GetAllEntries().ToDictionaryAsync(e => e.Id);
        fwdataEntries.Count.Should().Be(_fwDataApi.EntryCount);
        ShouldAllBeEquivalentTo(crdtEntries, fwdataEntries);
        SyncTests.AssertSnapshotsAreEquivalent(
            await _fwDataApi.TakeProjectSnapshot(),
            await _crdtApi.TakeProjectSnapshot()
        );
    }

    [Fact]
    [Trait("Category", "Integration")]
    public async Task SecondSena3SyncDoesNothing()
    {
        await _syncService.Import(_crdtApi, _fwDataApi);
        await _snapshotService.RegenerateProjectSnapshot(_crdtApi, _fwDataApi.Project, keepBackup: false);
        var projectSnapshot = await _snapshotService.GetProjectSnapshot(_fwDataApi.Project)
            ?? throw new InvalidOperationException("Expected snapshot to exist after regeneration");
        _fwDataApi.Save();
        var fileBefore = await File.ReadAllBytesAsync(_fwDataApi.Project.FilePath);
        var commitsBefore = await CountCommits();
        var secondSync = await _syncService.Sync(_crdtApi, _fwDataApi, projectSnapshot);
        secondSync.CrdtChanges.Should().Be(0);
        secondSync.FwdataChanges.Should().Be(0);
        _fwDataApi.Save();
        (await File.ReadAllBytesAsync(_fwDataApi.Project.FilePath)).AsSpan().SequenceEqual(fileBefore).Should().BeTrue("the FieldWorks file is the same");
        (await CountCommits()).Should().Be(commitsBefore);

        async Task<int> CountCommits()
        {
            await using var dbContext = await _project.Services.GetRequiredService<IDbContextFactory<LcmCrdtDbContext>>().CreateDbContextAsync();
            return await ((ICrdtDbContext)dbContext).Commits.CountAsync();
        }
    }

    /// <summary>The project was imported by a server from before custom fields</summary>
    [Fact]
    [Trait("Category", "Integration")]
    public async Task FirstSyncOfCustomFields_BringsAllTextsAndLeavesFieldWorksAlone()
    {
        _fwDataApi.ReadCustomFieldValues = false;
        var oldImport = await _fwDataApi.TakeProjectSnapshot() with { CustomFieldDefinitions = null };
        oldImport.Entries.Should().OnlyContain(e => e.CustomFields == null, "an old server didn't know them");
        await _project.Services.GetRequiredService<ProjectImporter>().ImportProject(_crdtApi, oldImport);
        var oldSnapshot = await _crdtApi.TakeProjectSnapshot() with { CustomFieldDefinitions = null };
        foreach (var obj in oldSnapshot.Entries.SelectMany(WithCustomFields)) obj.CustomFields = null;
        await ProjectSnapshotService.SaveProjectSnapshot(_fwDataApi.Project, oldSnapshot);
        _fwDataApi.Save();
        var fileBefore = await File.ReadAllBytesAsync(_fwDataApi.Project.FilePath);

        var firstSync = await _syncService.Sync(_crdtApi, _fwDataApi, (await _snapshotService.GetProjectSnapshot(_fwDataApi.Project))!);

        firstSync.FwdataChanges.Should().Be(0);
        (await _crdtApi.GetCustomFieldDefinitions().CountAsync()).Should().Be(3);
        var texts = await CustomTexts(_crdtApi);
        texts.Should().HaveCount(611).And.BeEquivalentTo(await CustomTexts(_fwDataApi));
        (await File.ReadAllBytesAsync(_fwDataApi.Project.FilePath)).AsSpan().SequenceEqual(fileBefore).Should().BeTrue("the FieldWorks file is the same");

        await _snapshotService.RegenerateProjectSnapshot(_crdtApi, _fwDataApi.Project, keepBackup: false);
        var secondSync = await _syncService.Sync(_crdtApi, _fwDataApi, (await _snapshotService.GetProjectSnapshot(_fwDataApi.Project))!);
        (secondSync.CrdtChanges, secondSync.FwdataChanges).Should().Be((0, 0));
        // counts what the file has, whatever our own reading makes of it
        XDocument.Load(_fwDataApi.Project.FilePath).Descendants("Custom").Count(c => c.Descendants("Run").Any()).Should().Be(611);

        static IEnumerable<IHasCustomFields> WithCustomFields(Entry entry) =>
            [entry, .. entry.Senses, .. entry.Senses.SelectMany(s => s.ExampleSentences)];
        static async Task<string[]> CustomTexts(IMiniLcmReadApi api) => await api.GetAllEntries().SelectMany(WithCustomFields)
            .SelectMany(o => o.CustomFields!.Texts.SelectMany(f => f.Value.Select(t => $"{((IObjectWithId)o).Id} {f.Key} {t.Key} {t.Value.GetPlainText()}"))).ToArrayAsync();
    }

    /// <summary>Numbers, dates and list items on every sense, in fields added to the real project after its first sync</summary>
    [Fact]
    public async Task ValuesOfNewFieldsOnEverySense_ArriveOnce_AndLeaveFieldWorksAlone()
    {
        await _syncService.Import(_crdtApi, _fwDataApi);
        await _snapshotService.RegenerateProjectSnapshot(_crdtApi, _fwDataApi.Project, keepBackup: false);
        var cache = _fwDataApi.Cache;
        var data = (SIL.LCModel.Application.ISilDataAccessManaged)cache.DomainDataByFlid;
        var domains = cache.LangProject.LexDbOA.DomainTypesOA;
        var items = domains.ReallyReallyAllPossibilities.ToArray();
        SIL.LCModel.Infrastructure.NonUndoableUnitOfWorkHelper.Do(cache.ActionHandlerAccessor, () =>
        {
            int Add(string name, CellarPropertyType type, bool list)
            {
                var field = new FieldDescription(cache)
                {
                    Class = LexSenseTags.kClassId, Name = name, Userlabel = name, HelpString = "", Type = type,
                    DstCls = list ? CmPossibilityTags.kClassId : 0, ListRootId = list ? domains.Guid : default
                };
                field.UpdateCustomField();
                return field.Id;
            }
            var (number, date, one, many) = (Add("n", CellarPropertyType.Integer, false), Add("d", CellarPropertyType.GenDate, false), Add("i", CellarPropertyType.ReferenceAtomic, true), Add("s", CellarPropertyType.ReferenceCollection, true));
            foreach (var (sense, i) in cache.ServiceLocator.GetInstance<ILexSenseRepository>().AllInstances().ToArray().Select((s, i) => (s, i)))
            {
                data.SetInt(sense.Hvo, number, i + 1);
                data.SetGenDate(sense.Hvo, date, new GenDate(195002032));
                data.SetObjProp(sense.Hvo, one, items[i % items.Length].Hvo);
                data.Replace(sense.Hvo, many, 0, 0, [items[i % items.Length].Hvo, items[(i + 1) % items.Length].Hvo], 2);
            }
        });
        _fwDataApi.Save();
        // liblcm writes the file on another thread
        for (var i = 0; i < 100 && !(await File.ReadAllTextAsync(_fwDataApi.Project.FilePath)).Contains("name=\"d\" type=\"GenDate\""); i++) await Task.Delay(100);
        var fileBefore = await File.ReadAllBytesAsync(_fwDataApi.Project.FilePath);
        long Size() => new FileInfo(_project.CrdtProject.DbPath).Length + (File.Exists(_project.CrdtProject.DbPath + "-wal") ? new FileInfo(_project.CrdtProject.DbPath + "-wal").Length : 0);
        var size = Size();

        async Task<(int CrdtChanges, int FwdataChanges)> Sync()
        {
            var watch = System.Diagnostics.Stopwatch.StartNew();
            var result = await _syncService.Sync(_crdtApi, _fwDataApi, (await _snapshotService.GetProjectSnapshot(_fwDataApi.Project))!);
            Console.WriteLine($"CFV sync {watch.Elapsed.TotalSeconds:F1}s crdt={result.CrdtChanges} fwdata={result.FwdataChanges} db {size / 1024} KB to {Size() / 1024} KB");
            await _snapshotService.RegenerateProjectSnapshot(_crdtApi, _fwDataApi.Project, keepBackup: false);
            return (result.CrdtChanges, result.FwdataChanges);
        }
        var senses = cache.ServiceLocator.GetInstance<ILexSenseRepository>().Count;
        Console.WriteLine($"CFV {senses} senses, {items.Length} items, {(await _crdtApi.GetAllEntries().CountAsync())} entries");
        var first = await Sync();
        // four fields, the items and four values for each sense
        (first.CrdtChanges, first.FwdataChanges).Should().Be((4 + items.Length + 4 * senses, 0));
        var second = await Sync();
        (second.CrdtChanges, second.FwdataChanges).Should().Be((0, 0));
        (await File.ReadAllBytesAsync(_fwDataApi.Project.FilePath)).AsSpan().SequenceEqual(fileBefore).Should().BeTrue("the FieldWorks file is the same");
        var watch = System.Diagnostics.Stopwatch.StartNew();
        await _fwDataApi.GetListItems();
        _fwDataApi.GetCustomFieldNumbersAndItems().Count.Should().Be(senses);
        Console.WriteLine($"CFV reading FieldWorks {watch.ElapsedMilliseconds} ms");
    }

    /// <summary>
    /// This test maintains a "live" sena-3 crdt db and fw-headless snapshot
    /// that walks through model changes and their sync result as they are made to the project.
    /// By keeping both the db and snapshot in the repo we can observe and verify
    /// the effects of any data changes over time (whether from serialization, new fields etc.)
    /// </summary>
    [Fact]
    [Trait("Category", "Integration")]
    [Trait("Category", "Verified")]
    public async Task LiveSena3Sync()
    {
        // arrange - put "live" crdt db and fw-headless snapshot in place
        // we just ignore the crdt db that was created by the fixture and
        // put in a copy of the "live" db in the same directory
        var liveCrdtProject = new CrdtProject("sena-3-live",
        Path.Join(Path.GetDirectoryName(_project.CrdtProject.DbPath), "sena-3-live.sqlite"));
        File.Copy(
            RelativePath("sena-3-live.verified.sqlite"),
            liveCrdtProject.DbPath,
            overwrite: true);
        File.Copy(
            RelativePath("sena-3-live_snapshot.verified.txt"),
            ProjectSnapshotService.SnapshotPath(_project.FwDataProject),
            overwrite: true);
        await using var liveScope = _project.Services.CreateAsyncScope();
        var liveCrdtApi = await liveScope.ServiceProvider.OpenCrdtProject(liveCrdtProject);

        // The default fonts used for writing systems in our Sena 3 project differ when opened on
        // Windows versus Linux. So, we standardize them to Charis SIL (which is the default on Linux).
        // Otherwise, the snapshot verification isn't consistent.
        await PatchAllWsFontsWithCharisSIL(_fwDataApi);

        // act
        var projectSnapshot = await _snapshotService.GetProjectSnapshot(_fwDataApi.Project)
            ?? throw new InvalidOperationException("Expected snapshot to exist");
        var result = await _syncService.Sync(liveCrdtApi, _fwDataApi, projectSnapshot);
        await _snapshotService.RegenerateProjectSnapshot(liveCrdtApi, _fwDataApi.Project, keepBackup: false);

        // assert
        // the file as saved, not a loaded snapshot: a field lost on load must not also vanish from the fixture
        await using var savedSnapshot = File.OpenRead(ProjectSnapshotService.SnapshotPath(_project.FwDataProject));
        var savedSnapshotJson = await JsonNode.ParseAsync(savedSnapshot)
            ?? throw new InvalidOperationException("Expected snapshot to exist");
        Exception? verifyException = null;
        var throwAnyVerifyException = () => { if (verifyException is not null) throw verifyException; };
        try
        {
            await Verify(savedSnapshotJson.ToJsonString(IndentedDefaultJsonOptions))
            .UseStrictJson()
            .UseFileName("sena-3-live_snapshot");
        }
        catch (Exception ex)
        {
            verifyException = ex;
        }

        if (result.CrdtChanges > 0)
        {
            // copy the updated "live" crdt db to a file for inspection,
            // so the developer doesn't need to go find it and can decide if the changes are acceptable.
            var dbContext = await liveScope.ServiceProvider.GetRequiredService<IDbContextFactory<LcmCrdtDbContext>>().CreateDbContextAsync();
            BackupDatabase(dbContext, RelativePath("sena-3-live.received.sqlite"));
        }

        // updating the db and snapshot should always be done atomically
        using (new AssertionScope())
        {
            result.CrdtChanges.Should().Be(0, "otherwise the live crdt db has changed and needs developer approval");
            throwAnyVerifyException.Should().NotThrow("otherwise the fw-headless snapshot has changed and needs developer approval");
        }

        result.FwdataChanges.Should().Be(0);
    }

    private async Task PatchAllWsFontsWithCharisSIL(FwDataMiniLcmApi fwDataApi)
    {
        var writingSystems = await fwDataApi.GetWritingSystems();

        // Patch all Analysis writing systems
        foreach (var ws in writingSystems.Analysis)
        {
            await fwDataApi.UpdateWritingSystem(ws.WsId, WritingSystemType.Analysis,
                new UpdateObjectInput<WritingSystem>().Set(w => w.Font, "Charis SIL"));
        }

        // Patch all Vernacular writing systems
        foreach (var ws in writingSystems.Vernacular)
        {
            await fwDataApi.UpdateWritingSystem(ws.WsId, WritingSystemType.Vernacular,
                new UpdateObjectInput<WritingSystem>().Set(w => w.Font, "Charis SIL"));
        }
    }

    private static string RelativePath(string name, [CallerFilePath] string sourceFile = "")
    {
        return Path.Combine(
            Path.GetDirectoryName(sourceFile) ??
            throw new InvalidOperationException("Could not get directory of source file"),
            name);
    }

    private static void BackupDatabase(DbContext sourceContext, string destinationPath)
    {
        var source = (SqliteConnection)sourceContext.Database.GetDbConnection();
        if (source.State != System.Data.ConnectionState.Open)
            source.Open();

        using var destination = new SqliteConnection($"Data Source={destinationPath}");
        destination.Open();

        source.BackupDatabase(destination);
        source.Close();
    }
}
