using System.Text.Json;
using System.Text.Json.Nodes;
using System.Xml.Linq;
using FwDataMiniLcmBridge;
using FwDataMiniLcmBridge.Api;
using FwDataMiniLcmBridge.LcmUtils;
using FwDataMiniLcmBridge.Media;
using FwDataMiniLcmBridge.Tests.Fixtures;
using FwHeadless;
using FwHeadless.Routes;
using FwHeadless.Services;
using FwLiteProjectSync;
using LcmCrdt;
using LexCore.Sync;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using MiniLcm;
using MiniLcm.Media;
using MiniLcm.Models;
using MiniLcm.Validators;
using Moq;
using SIL.Harmony;
using SIL.Harmony.Config;
using SIL.Harmony.Core;
using SIL.LCModel;
using SIL.LCModel.Core.Cellar;
using SIL.LCModel.DomainServices;
using SIL.LCModel.Infrastructure;

namespace Testing.FwHeadless.Services;

/// <summary>A project after its first sync, that every <see cref="SyncSimulation"/> starts from a copy of. Creating it takes seconds.</summary>
public sealed class SyncSimulationTemplate : IAsyncLifetime
{
    internal DirectoryInfo Folder { get; } = Directory.CreateTempSubdirectory("sync-simulation-template-");
    internal Guid ProjectId { get; } = Guid.NewGuid();
    internal string InitialFwData { get; private set; } = "";
    internal DirectoryInfo WritingSystems { get; private set; } = null!;
    internal SyncSimulation.Word LiteWord { get; private set; } = null!;
    internal SyncSimulation.Word FieldWorksWord { get; private set; } = null!;

    public async Task InitializeAsync()
    {
        await using (var services = new ServiceCollection().AddTestFwDataBridge(mockProjectLoader: false).BuildServiceProvider())
        {
            var project = new FwDataProject("fw", Folder.CreateSubdirectory("original").FullName);
            services.GetRequiredService<IProjectLoader>().NewProject(project, "en", "en").Dispose();
            var factory = services.GetRequiredService<FwDataFactory>();
            var api = factory.GetFwDataMiniLcmApi(project, false);
            var field = new FieldDescription(api.Cache)
            {
                Class = LexSenseTags.kClassId, Name = SyncSimulation.CustomField, Userlabel = SyncSimulation.CustomField, HelpString = "",
                Type = CellarPropertyType.String, WsSelector = WritingSystemServices.kwsAnal
            };
            NonUndoableUnitOfWorkHelper.Do(api.Cache.ActionHandlerAccessor, field.UpdateCustomField);
            await api.CreateWritingSystem(new WritingSystem { Id = Guid.NewGuid(), WsId = "fr", Name = "French", Abbreviation = "fr", Font = "Arial", Type = WritingSystemType.Analysis });
            LiteWord = await CreateWord(api);
            FieldWorksWord = await CreateWord(api);
            api.Save();
            await factory.CloseSavedProjectAsync(project);
            InitialFwData = await File.ReadAllTextAsync(project.FilePath);
            WritingSystems = new(Path.Combine(project.ProjectFolder, LcmFileHelper.ksWritingSystemsDir));
        }

        await using var simulation = new SyncSimulation(this, Folder.CreateSubdirectory("synced"));
        await simulation.CreateLexboxProject();
        (await simulation.Sync()).Status.Should().Be(SyncJobStatusEnum.Success);
    }

    private async Task<SyncSimulation.Word> CreateWord(IMiniLcmApi api)
    {
        var entry = await api.CreateEntry(new Entry
        {
            LexemeForm = { { "en", "word" } },
            Senses = [new Sense { Gloss = { { "en", SyncSimulation.InitialGloss } } }]
        });
        var word = new SyncSimulation.Word(entry.Id, entry.Senses.Single().Id);
        await SyncSimulation.SetCustomText(api, word, SyncSimulation.InitialGloss);
        return word;
    }

    public Task DisposeAsync()
    {
        Folder.Delete(recursive: true);
        return Task.CompletedTask;
    }

    /// <summary>The same project, but neither FwHeadless nor Lexbox has anything of it yet</summary>
    internal async Task<SyncSimulation> StartBeforeTheFirstSync()
    {
        var simulation = new SyncSimulation(this, Directory.CreateTempSubdirectory("sync-simulation-"));
        await simulation.CreateLexboxProject();
        return simulation;
    }

    internal async Task<SyncSimulation> StartSimulation(Action<IServiceCollection>? configureServices = null)
    {
        var folder = Directory.CreateTempSubdirectory("sync-simulation-");
        var synced = Path.Combine(Folder.FullName, "synced");
        foreach (var directory in Directory.GetDirectories(synced, "*", SearchOption.AllDirectories))
            Directory.CreateDirectory(Path.Combine(folder.FullName, Path.GetRelativePath(synced, directory)));
        foreach (var file in Directory.GetFiles(synced, "*", SearchOption.AllDirectories))
            File.Copy(file, Path.Combine(folder.FullName, Path.GetRelativePath(synced, file)));
        var simulation = new SyncSimulation(this, folder) { ConfigureServices = configureServices };
        // the copied folder belongs to a repository that this simulation's hub doesn't know yet
        simulation.Hub.CheckOut(simulation.FwDataProject);
        return simulation;
    }
}

/// <summary>Where FwHeadless can be killed outside of a Send/Receive, in the order of a sync</summary>
public enum CrashPoint
{
    /// <summary>Everything is merged into the CRDT, and nothing is recorded or saved to FwData</summary>
    BeforeRecordingTheMerge,
    BeforeSavingFwData,
    /// <summary>liblcm has renamed the old project file, but not the new one</summary>
    WhileReplacingFwData,
    AfterSendReceive,
    BeforeUpload,
    AfterUpload,
    BeforeReplacingTheSnapshot,
    AfterReplacingTheSnapshot,
}

/// <summary>
/// Runs the real <see cref="SyncWorker"/> with a real merge on real files: a sqlite database, a fwdata file and a snapshot.
/// Fake are the Send/Receive (<see cref="FakeHgHub"/>), Lexbox and FW Lite (together one more database), and media.
/// FW Lite users and FieldWorks users each have a word whose gloss they edit, and each edit writes the same text into a custom field.
/// </summary>
internal sealed class SyncSimulation(SyncSimulationTemplate template, DirectoryInfo folder) : IAsyncDisposable
{
    internal sealed record Word(Guid EntryId, Guid SenseId);

    /// <summary>The glosses of the two words at one place</summary>
    internal sealed record Glosses(string LiteWord, string FieldWorksWord);

    public const string InitialGloss = "zero";
    /// <summary>The gloss and the custom field</summary>
    public const int CommitsPerEdit = 2;
    public const string CustomField = "Speaker";
    public static readonly Guid CustomFieldId = CustomFieldDefinition.MakeId(CustomFieldClass.Sense, CustomFieldType.SingleText, CustomField);
    private const string ProjectCode = "test-project";

    private readonly CrdtProject _lexboxProject = new("lexbox", Path.Combine(folder.FullName, "lexbox.sqlite"));
    private ServiceProvider? _lexboxServices;
    private ServiceProvider? _fieldWorksServices;

    public FakeHgHub Hub { get; } = new(template.InitialFwData, template.WritingSystems);
    public Guid ProjectId => template.ProjectId;
    public Word LiteWord => template.LiteWord;
    public Word FieldWorksWord => template.FieldWorksWord;
    public FwDataProject FwDataProject => Config.GetFwDataProject(ProjectCode, ProjectId);
    private CrdtProject ServerProject => new("crdt", Config.GetCrdtFile(ProjectCode, ProjectId));
    public FwHeadlessConfig Config { get; } = new()
    {
        LexboxUrl = "https://test.lexbox.com/",
        LexboxUsername = "test",
        LexboxPassword = "test",
        ProjectStorageRoot = folder.FullName,
        MediaFileAuthority = "media.test"
    };

    /// <summary>Replaces services of FwHeadless</summary>
    public Action<IServiceCollection>? ConfigureServices { get; init; }

    /// <summary>Where the next sync that gets there is killed</summary>
    public CrashPoint? NextCrash { get; set; }

    public SyncHostedService SyncHostedService { get; } =
        new(null!, NullLogger<SyncHostedService>.Instance, new MemoryCache(new MemoryCacheOptions()));

    /// <summary>Kills the next first sync when it has imported everything and there is no snapshot yet</summary>
    public bool KillAfterImport { get; set; }

    /// <summary>Runs once, when a merge has compared everything and has written nothing down yet</summary>
    public Func<Task>? DuringNextMerge { get; set; }

    /// <summary>Merges say that they change nothing in FwData, even if they do</summary>
    public bool CountNoFwDataChanges { get; set; }

    public bool LexboxIsDown { get; set; }

    /// <summary>Lexbox hasn't replaced the repository yet</summary>
    public bool IsBeingReset { get; set; }

    /// <summary>How often files were compared, which deletes those that the FieldWorks project doesn't have</summary>
    public int MediaSyncs { get; private set; }

    /// <summary>The next upload of a merge works, and then Lexbox can't be reached</summary>
    public bool LoseLexboxAfterUpload { get; set; }

    /// <summary>The next merge isn't sent to Lexbox, and nobody notices</summary>
    public bool LoseNextUpload { get; set; }

    /// <summary>The next merge that our own database gets straight from the fork doesn't arrive, and nobody notices</summary>
    public bool LoseNextSyncWithFork { get; set; }

    /// <summary>Kills the next sync before or after it sets an outdated merge aside</summary>
    public bool? KillAfterSettingAside { get; set; }

    /// <summary>What the scheduler was asked to do, and whether it could start right then</summary>
    public List<bool> RequestedHarmonySyncs { get; } = [];

    /// <summary>Runs when a pending merge is finished or given up</summary>
    public Action? BeforeRemovingPendingMerge { get; set; }

    /// <summary>The Files table of Lexbox: ids with paths in the project folder</summary>
    public Dictionary<Guid, string> MediaFiles { get; } = [];

    private bool _killed;

    private void CrashAt(CrashPoint point)
    {
        // A killed process doesn't get to handle its exception
        if (_killed) throw new SimulatedCrashException();
        if (NextCrash != point) return;
        NextCrash = null;
        throw Kill();
    }

    /// <summary>For kills at other places than a <see cref="CrashPoint"/>: throw this there</summary>
    public SimulatedCrashException Kill()
    {
        _killed = true;
        return new SimulatedCrashException();
    }

    private ServiceProvider LexboxServices => _lexboxServices ??= BuildServices();

    public async ValueTask DisposeAsync()
    {
        Hub.Forget();
        if (_lexboxServices is not null) await _lexboxServices.DisposeAsync();
        if (_fieldWorksServices is not null) await _fieldWorksServices.DisposeAsync();
        // Pooled connections keep the files open. Release just those, because ClearAllPools breaks tests that run in parallel.
        foreach (var file in folder.EnumerateFiles("*.sqlite", SearchOption.AllDirectories))
        {
            await using var connection = new SqliteConnection($"Data Source={file.FullName}");
            SqliteConnection.ClearPool(connection);
        }
        // the template needs its files
        if (folder.Parent?.FullName != template.Folder.FullName) folder.Delete(recursive: true);
    }

    /// <summary>Another copy of what Lexbox has, that is edited on its own until it syncs. Whoever is served by <see cref="InLexbox"/> is the first one.</summary>
    public Task<CrdtProjectCopy> AddDevice() =>
        LexboxServices.GetRequiredService<CrdtProjectsService>().CreateFork(_lexboxProject, Path.Combine(folder.FullName, "device.sqlite"), Guid.NewGuid());

    public async Task CreateLexboxProject()
    {
        await LexboxServices.GetRequiredService<CrdtProjectsService>()
            .CreateProject(new("lexbox", "lexbox", Id: ProjectId, DbPath: _lexboxProject.DbPath));
    }

    /// <summary>Every sync gets its own services, as if FwHeadless had been restarted</summary>
    public async Task<SyncJobResult> Sync(bool onlyHarmony = false)
    {
        _killed = false;
        if (NextCrash == CrashPoint.WhileReplacingFwData)
        {
            Hub.BeforeNextSend += () =>
            {
                // left over from a sync that ended before it sent anything
                if (NextCrash != CrashPoint.WhileReplacingFwData) return;
                File.Move(FwDataProject.FilePath, Path.ChangeExtension(FwDataProject.FilePath, "tmp"));
                CrashAt(CrashPoint.WhileReplacingFwData);
            };
        }
        await using var services = BuildServices();
        await using var scope = services.CreateAsyncScope();
        try
        {
            return await ActivatorUtilities.CreateInstance<SyncWorker>(scope.ServiceProvider, ProjectId).ExecuteSync(CancellationToken.None, onlyHarmony);
        }
        finally
        {
            // A pending merge compares the time of the file
            if (!PendingMergeService.Exists(FwDataProject)) FakeHgHub.AgeFwDataFile(FwDataProject);
        }
    }

    /// <summary>Returns null if the sync was killed</summary>
    public async Task<SyncJobResult?> SyncUnlessKilled(bool onlyHarmony = false)
    {
        try
        {
            return await Sync(onlyHarmony);
        }
        catch (Exception e) when (e is SimulatedCrashException || _killed)
        {
            return null;
        }
    }

    public async Task<Results<Ok, NotFound<string>, ProblemHttpResult>> RegenerateSnapshot(bool discardPendingMerge = false, bool whileSyncing = false,
        bool preserveAllFieldWorksCommits = false, Guid? commitId = null)
    {
        _killed = false;
        await using var services = BuildServices();
        await using var scope = services.CreateAsyncScope();
        var projectContext = scope.ServiceProvider.GetRequiredService<CurrentProjectService>();
        await projectContext.SetupProjectContext(ServerProject);
        await using var dbContext = await scope.ServiceProvider.GetRequiredService<IDbContextFactory<LcmCrdtDbContext>>().CreateDbContextAsync();
        var lastCommit = (await dbContext.Set<Commit>().ToArrayAsync()).DefaultOrder().Last();
        if (whileSyncing) SyncHostedService.QueueJob(ProjectId);
        return await MergeRoutes.RegenerateProjectSnapshot(ProjectId,
            projectContext,
            scope.ServiceProvider.GetRequiredService<IProjectLookupService>(),
            scope.ServiceProvider.GetRequiredService<ProjectSnapshotService>(),
            scope.ServiceProvider.GetRequiredService<PendingMergeService>(),
            SyncHostedService,
            scope.ServiceProvider.GetRequiredService<IProjectMetadataService>(),
            scope.ServiceProvider.GetRequiredService<SnapshotAtCommitService>(),
            scope.ServiceProvider.GetRequiredService<CrdtProjectsService>(),
            scope.ServiceProvider.GetRequiredService<CrdtSyncService>(),
            FakeScheduler(),
            scope.ServiceProvider,
            Options.Create(Config),
            commitId ?? lastCommit.Id,
            preserveAllFieldWorksCommits: preserveAllFieldWorksCommits,
            discardPendingMerge: discardPendingMerge);
    }

    /// <summary>What Lexbox's project reset does here</summary>
    public async Task ResetProject()
    {
        await using var services = BuildServices();
        (await ActivatorUtilities.CreateInstance<ProjectDeletionService>(services, SyncHostedService).DeleteRepo(ProjectId)).Should().BeTrue();
    }

    /// <summary>As if a server from before custom fields had written it</summary>
    public async Task RemoveCustomFieldsFromSnapshot(bool ofPendingMerge = false)
    {
        var path = ofPendingMerge
            ? Path.Join(FwDataProject.ProjectsPath, "pending_merge", "snapshot.json")
            : Path.Join(FwDataProject.ProjectsPath, $"{FwDataProject.Name}_snapshot.json");
        var json = JsonNode.Parse(await File.ReadAllTextAsync(path))!.AsObject();
        json.Remove(nameof(ProjectSnapshot.CustomFieldDefinitions)).Should().BeTrue();
        foreach (var entry in json[nameof(ProjectSnapshot.Entries)]!.AsArray())
        {
            entry!.AsObject().Remove(nameof(Entry.CustomFields)).Should().BeTrue();
            foreach (var sense in entry[nameof(Entry.Senses)]!.AsArray())
            {
                sense!.AsObject().Remove(nameof(Sense.CustomFields)).Should().BeTrue();
                foreach (var example in sense[nameof(Sense.ExampleSentences)]!.AsArray()) example!.AsObject().Remove(nameof(ExampleSentence.CustomFields)).Should().BeTrue();
            }
        }
        await File.WriteAllTextAsync(path, json.ToJsonString());
    }

    /// <summary>What an admin does to a broken repository</summary>
    public void DeleteRepo() => Directory.Delete(FwDataProject.ProjectFolder, recursive: true);

    public Task EditInLite(string gloss) => EditInLite(LiteWord, gloss);

    public async Task EditInLite(Word word, string gloss)
    {
        await InLexbox(async (api, _) => await SetGloss(api, word, gloss));
    }

    private async Task SetGloss(IMiniLcmApi api, Word word, string gloss)
    {
        await api.UpdateSense(word.EntryId, word.SenseId, new UpdateObjectInput<Sense>().Set(s => s.Gloss["en"], gloss));
        await SetCustomText(api, word, gloss);
    }

    public static Task SetCustomText(IMiniLcmApi api, Word word, string text, string ws = "en") =>
        api.SetCustomFieldTexts<Sense>(word.EntryId, word.SenseId, [new(CustomFieldId, ws, new RichString(text, ws))]);

    private static string Gloss(Sense? sense) => Gloss(sense!.Gloss["en"], sense.CustomFields!.Texts.GetValueOrDefault(CustomFieldId)?.Single().Value.GetPlainText());

    /// <summary>No test expects them to differ</summary>
    private static string Gloss(string gloss, string? customText) => gloss == customText ? gloss : $"gloss '{gloss}' and custom field '{customText}'";

    /// <summary>An edit that reaches FwHeadless' own Harmony database at any time, e.g. through the lexicon API or a Harmony sync</summary>
    public async Task EditOnServer(string gloss)
    {
        await using var services = BuildServices();
        await using var scope = services.CreateAsyncScope();
        var api = await scope.ServiceProvider.OpenCrdtProject(ServerProject);
        await SetGloss(api, LiteWord, gloss);
    }

    /// <summary>Everything else keeps working: reading that database, and the fork</summary>
    public Task LetServerDatabaseRefuseCommits() =>
        ExecuteInServerDatabase("CREATE TRIGGER refuse BEFORE INSERT ON Commits BEGIN SELECT RAISE(ABORT, 'disk is full'); END");

    public Task LetServerDatabaseTakeCommits() => ExecuteInServerDatabase("DROP TRIGGER refuse");

    private async Task ExecuteInServerDatabase(string sql)
    {
        await using var connection = new SqliteConnection($"Data Source={ServerProject.DbPath}");
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        await command.ExecuteNonQueryAsync();
    }

    public void EditInFieldWorks(string gloss) => EditInFieldWorks(FieldWorksWord, gloss);

    public void EditInFieldWorks(Word word, string gloss) => Hub.EditInFieldWorks(fwdata =>
    {
        var document = XDocument.Parse(fwdata, LoadOptions.PreserveWhitespace);
        var (glossElement, customText) = GlossElements(document, word);
        glossElement.Value = gloss;
        customText.Value = gloss;
        return document.Declaration + Environment.NewLine + document;
    });

    private FwDataProject FieldWorksProject => new("fw", Path.Combine(folder.FullName, "fieldworks"));

    /// <summary>What a FieldWorks user has after a Send/Receive. To edit it as liblcm does, and then <see cref="SendFromFieldWorks"/>.</summary>
    public FwDataMiniLcmApi OpenInFieldWorks()
    {
        if (_fieldWorksServices is null)
        {
            var services = new ServiceCollection().AddTestFwDataBridge(mockProjectLoader: false);
            services.AddSingleton<IMediaAdapter>(new FilesTable(this));
            _fieldWorksServices = services.BuildServiceProvider();
        }
        Directory.CreateDirectory(FieldWorksProject.ProjectFolder);
        Hub.CopyWritingSystems(FieldWorksProject);
        File.WriteAllText(FieldWorksProject.FilePath, Hub.ServerFwData);
        return _fieldWorksServices.GetRequiredService<FwDataFactory>().GetFwDataMiniLcmApi(FieldWorksProject, false);
    }

    /// <summary>Closes the project too. Nobody else may have sent anything since <see cref="OpenInFieldWorks"/>.</summary>
    public async Task SendFromFieldWorks(FwDataMiniLcmApi api)
    {
        api.Save();
        await CloseInFieldWorks();
        var fwdata = await File.ReadAllTextAsync(FieldWorksProject.FilePath);
        Hub.EditInFieldWorks(_ => fwdata);
    }

    public Task CloseInFieldWorks() => _fieldWorksServices!.GetRequiredService<FwDataFactory>().CloseProjectAsync(FieldWorksProject);

    /// <summary>What <see cref="InLexbox"/> has, open for longer</summary>
    public async Task<(AsyncServiceScope Scope, CrdtMiniLcmApi Api)> OpenInLexbox()
    {
        var scope = LexboxServices.CreateAsyncScope();
        return (scope, (CrdtMiniLcmApi)await scope.ServiceProvider.OpenCrdtProject(_lexboxProject));
    }

    /// <summary>For the message of a test that finds too many</summary>
    public async Task<string> NewestChanges(int count)
    {
        var (scope, _) = await OpenInLexbox();
        await using var _scope = scope;
        await using var db = await scope.ServiceProvider.GetRequiredService<IDbContextFactory<LcmCrdtDbContext>>().CreateDbContextAsync();
        var options = scope.ServiceProvider.GetRequiredService<IOptions<HarmonyConfig>>().Value.JsonSerializerOptions;
        var commits = (await db.Set<Commit>().Include(c => c.ChangeEntities).ToArrayAsync()).DefaultOrder();
        return string.Join('\n', commits.SelectMany(c => c.ChangeEntities.Select(e => JsonSerializer.Serialize(e.Change, options))).TakeLast(count));
    }

    private HarmonySyncScheduler FakeScheduler()
    {
        var scheduler = new Mock<HarmonySyncScheduler>(null!, SyncHostedService, Options.Create(Config), null!, null!, null!,
            NullLogger<HarmonySyncScheduler>.Instance);
        scheduler.Setup(s => s.RequestSync(ProjectId)).Callback(() => RequestedHarmonySyncs.Add(!SyncHostedService.IsJobQueuedOrRunning(ProjectId)));
        return scheduler.Object;
    }

    /// <summary>Does what FwHeadless does when it starts, without anyone asking for a sync</summary>
    public async Task StartFwHeadless()
    {
        _killed = false;
        await using var services = BuildServices();
        using var service = new SyncHostedService(services, NullLogger<SyncHostedService>.Instance, new MemoryCache(new MemoryCacheOptions()));
        await service.StartAsync(CancellationToken.None);
        for (var i = 0; i < 100 && Directory.Exists(PendingMergeFolder); i++) await Task.Delay(20);
        await service.StopAsync(CancellationToken.None);
    }

    public Task InLite(Func<IMiniLcmApi, Task> action) => InLexbox((api, _) => action(api));

    public async Task<T> InLite<T>(Func<IMiniLcmApi, Task<T>> read)
    {
        T result = default!;
        await InLexbox(async (api, _) => result = await read(api));
        return result;
    }

    public string PendingMergeFolder => Path.GetDirectoryName(PendingMergeService.ForkPath(FwDataProject))!;
    public string SnapshotPath => Path.Join(FwDataProject.ProjectsPath, $"{FwDataProject.Name}_snapshot.json");

    public Glosses GlossesInFieldWorks() => ReadFwData(Hub.ServerFwData);
    public Glosses GlossesInFwDataFile() => ReadFwData(File.ReadAllText(FwDataProject.FilePath));

    public async Task<Glosses> GlossesInLite()
    {
        var glosses = new Glosses("", "");
        await InLexbox(async (api, _) => glosses = new Glosses(
            Gloss(await api.GetSense(LiteWord.EntryId, LiteWord.SenseId)),
            Gloss(await api.GetSense(FieldWorksWord.EntryId, FieldWorksWord.SenseId))));
        return glosses;
    }

    public async Task<ProjectSnapshot> Snapshot()
    {
        await using var scope = LexboxServices.CreateAsyncScope();
        return (await scope.ServiceProvider.GetRequiredService<ProjectSnapshotService>().GetProjectSnapshot(FwDataProject))!;
    }

    public async Task<Glosses> GlossesInSnapshot()
    {
        var snapshot = await Snapshot();
        string GlossOf(Word word) => Gloss(snapshot.Entries.Single(e => e.Id == word.EntryId).Senses.Single());
        return new(GlossOf(LiteWord), GlossOf(FieldWorksWord));
    }

    /// <summary>What Lexbox has, and so everyone who uses FW Lite</summary>
    public async Task<Commit[]> CommitsInLexbox()
    {
        await using var scope = LexboxServices.CreateAsyncScope();
        return await Commits(scope.ServiceProvider, _lexboxProject);
    }

    /// <summary>What is in the Harmony database that FwHeadless keeps</summary>
    public async Task<Commit[]> CommitsOnServer()
    {
        await using var services = BuildServices();
        await using var scope = services.CreateAsyncScope();
        return await Commits(scope.ServiceProvider, ServerProject);
    }

    /// <summary>The client id of the Harmony database that FwHeadless keeps</summary>
    public async Task<Guid> ServerClientId()
    {
        await using var services = BuildServices();
        await using var scope = services.CreateAsyncScope();
        return (await scope.ServiceProvider.GetRequiredService<CurrentProjectService>().SetupProjectContext(ServerProject)).ClientId;
    }

    private static async Task<Commit[]> Commits(IServiceProvider services, CrdtProject project)
    {
        await services.OpenCrdtProject(project);
        await using var dbContext = await services.GetRequiredService<IDbContextFactory<LcmCrdtDbContext>>().CreateDbContextAsync();
        return [.. (await dbContext.Set<Commit>().Include(c => c.ChangeEntities).AsNoTracking().ToArrayAsync()).DefaultOrder()];
    }

    /// <summary>All the places a finished sync should leave the same</summary>
    public async Task<Glosses[]> GlossesEverywhere() =>
        [await GlossesInLite(), GlossesInFieldWorks(), GlossesInFwDataFile(), await GlossesInSnapshot()];

    private Glosses ReadFwData(string fwdata)
    {
        var document = XDocument.Parse(fwdata);
        return new(GlossOf(LiteWord), GlossOf(FieldWorksWord));

        string GlossOf(Word word)
        {
            var (gloss, customText) = GlossElements(document, word);
            return Gloss(gloss.Value, customText.Value);
        }
    }

    private static (XElement Gloss, XElement CustomText) GlossElements(XDocument fwdata, Word word)
    {
        var sense = fwdata.Root!.Elements("rt").Single(rt => rt.Attribute("guid")!.Value == word.SenseId.ToString());
        return (sense.Element("Gloss")!.Elements("AUni").Single(uni => uni.Attribute("ws")!.Value == "en"),
            sense.Elements("Custom").Single(c => c.Attribute("name")!.Value == CustomField).Descendants("Run").Single());
    }

    public async Task InLexbox(Func<IMiniLcmApi, DataModel, Task> action)
    {
        await using var scope = LexboxServices.CreateAsyncScope();
        var api = await scope.ServiceProvider.OpenCrdtProject(_lexboxProject);
        await action(api, scope.ServiceProvider.GetRequiredService<DataModel>());
    }

    private ServiceProvider BuildServices()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton(Options.Create(Config));
        services.AddTestFwDataBridge(mockProjectLoader: false);
        services.AddLcmCrdtClientCore();
        services.Configure<LcmCrdtConfig>(c =>
        {
            c.ProjectPath = folder.FullName;
            c.ThrowOnModelVersionReconcileFailure = true;
        });
        services.AddFwLiteProjectSync();
        services.AddSingleton(this);
        services.AddSingleton<IMediaAdapter, FilesTable>();
        services.AddScoped<CrdtFwdataProjectSyncService, InterruptibleMerge>();
        services.AddScoped<PendingMergeService>(sp => new KillablePendingMerges(this, sp.GetRequiredService<ProjectSnapshotService>()));
        services.AddSingleton<ISendReceiveService>(Hub);
        services.AddSingleton(Mock.Of<ISyncJobStatusService>());
        services.AddSingleton<IProjectMetadataService, ProjectMetadataService>();
        services.AddSingleton(Mock.Of<IProjectLookupService>(s => s.GetProjectCode(ProjectId) == ValueTask.FromResult<string?>(ProjectCode)
            && s.IsBeingReset(ProjectId) == Task.FromResult(IsBeingReset)));
        SyncWorkerTestHarness.AddFakeLexboxConnection(services, Config);
        SyncWorkerTestHarness.AddFakeMedia(services, Config, ProjectId, Hub, _ => MediaSyncs++);
        services.AddScoped<CrdtSyncService>(sp => new FakeLexboxSync(this, sp.GetRequiredService<DataModel>(),
            isUpload: sp.GetRequiredService<CurrentProjectService>().Project.DbPath != ServerProject.DbPath));
        ConfigureServices?.Invoke(services);
        return services.BuildServiceProvider(validateScopes: true);
    }

    /// <param name="isUpload">Whether this is the fork of a merge, which only syncs to send the merge to Lexbox</param>
    private sealed class FakeLexboxSync(SyncSimulation simulation, DataModel dataModel, bool isUpload)
        : CrdtSyncService(null!, null!, null!, dataModel, NullLogger<CrdtSyncService>.Instance)
    {
        public override async Task SyncHarmonyProject()
        {
            if (isUpload) simulation.CrashAt(CrashPoint.BeforeUpload);
            if (simulation.LexboxIsDown) throw new HttpRequestException("Lexbox is down");
            if (isUpload && simulation.LoseNextUpload)
            {
                simulation.LoseNextUpload = false;
                return;
            }
            await simulation.InLexbox(async (_, lexbox) => (await dataModel.SyncWith(lexbox)).IsSynced.Should().BeTrue());
            if (isUpload) simulation.CrashAt(CrashPoint.AfterUpload);
            if (isUpload && simulation.LoseLexboxAfterUpload) simulation.LexboxIsDown = true;
        }

        public override Task SyncWithFork(DataModel fork)
        {
            if (simulation._killed) throw new SimulatedCrashException();
            if (!simulation.LoseNextSyncWithFork) return base.SyncWithFork(fork);
            simulation.LoseNextSyncWithFork = false;
            return Task.CompletedTask;
        }

    }

    /// <summary>Like LexboxFwDataMediaAdapter</summary>
    private sealed class FilesTable(SyncSimulation simulation) : IMediaAdapter
    {
        public MediaUri MediaUriFromPath(string path, LcmCache cache)
        {
            var relativePath = Path.GetRelativePath(cache.ProjectId.ProjectFolder, path).Replace('\\', '/');
            var id = simulation.MediaFiles.FirstOrDefault(f => f.Value == relativePath).Key;
            return id == default ? MediaUri.NotFound : new MediaUri(id, simulation.Config.MediaFileAuthority);
        }

        public string? PathFromMediaUri(MediaUri mediaUri, LcmCache cache) =>
            simulation.MediaFiles.TryGetValue(mediaUri.FileId, out var path) ? Path.Join(cache.ProjectId.ProjectFolder, path) : null;
    }

    private sealed class InterruptibleMerge(SyncSimulation simulation, MiniLcmImport import, ILogger<CrdtFwdataProjectSyncService> logger,
        MiniLcmApiValidationWrapperFactory validation, CrdtProjectsService projects, FwDataFactory factory, IOptions<FwLiteProjectSyncConfig> config)
        : CrdtFwdataProjectSyncService(import, logger, validation, projects, factory, config)
    {
        public override async Task<SyncResult> Import(IMiniLcmApi crdtApi, FwDataMiniLcmApi fwdataApi, bool dryRun = false)
        {
            var result = await base.Import(crdtApi, fwdataApi, dryRun);
            if (!simulation.KillAfterImport) return result;
            simulation.KillAfterImport = false;
            simulation._killed = true;
            throw new SimulatedCrashException();
        }

        public override async Task<SyncResult> Sync(IMiniLcmApi crdtApi, FwDataMiniLcmApi fwdataApi, ProjectSnapshot projectSnapshot, bool dryRun = false,
            Func<LexemeFormRecord, Task>? beforeSave = null)
        {
            var result = await base.Sync(crdtApi, fwdataApi, projectSnapshot, dryRun, async lexemeForms =>
            {
                if (simulation.DuringNextMerge is { } action)
                {
                    simulation.DuringNextMerge = null;
                    await action();
                }
                simulation.CrashAt(CrashPoint.BeforeRecordingTheMerge);
                if (beforeSave is not null) await beforeSave(lexemeForms);
            });
            return simulation.CountNoFwDataChanges ? result with { FwdataChanges = 0 } : result;
        }
    }

    private sealed class KillablePendingMerges(SyncSimulation simulation, ProjectSnapshotService snapshots) : PendingMergeService(snapshots, NullLogger<PendingMergeService>.Instance)
    {
        public override async Task<PendingMerge> Start(CrdtMiniLcmApi fork, FwDataMiniLcmApi fwdataApi, LexemeFormRecord lexemeForms)
        {
            var pendingMerge = await base.Start(fork, fwdataApi, lexemeForms);
            simulation.CrashAt(CrashPoint.BeforeSavingFwData);
            return pendingMerge;
        }

        public override Task<PendingMerge> MarkSent(FwDataProject project, PendingMerge pendingMerge)
        {
            simulation.CrashAt(CrashPoint.AfterSendReceive);
            return base.MarkSent(project, pendingMerge);
        }

        public override void Finish(FwDataProject project)
        {
            simulation.CrashAt(CrashPoint.BeforeReplacingTheSnapshot);
            base.Finish(project);
        }

        public override void DeleteUnrecorded(FwDataProject project)
        {
            if (simulation._killed) throw new SimulatedCrashException();
            base.DeleteUnrecorded(project);
        }

        public override void SetAside(FwDataProject project, PendingMerge pendingMerge)
        {
            var killAfter = simulation.KillAfterSettingAside;
            simulation.KillAfterSettingAside = null;
            if (killAfter is not false) base.SetAside(project, pendingMerge);
            if (killAfter is null) return;
            simulation._killed = true;
            throw new SimulatedCrashException();
        }

        protected override void Remove(FwDataProject project)
        {
            simulation.BeforeRemovingPendingMerge?.Invoke();
            simulation.CrashAt(CrashPoint.AfterReplacingTheSnapshot);
            base.Remove(project);
        }
    }
}
