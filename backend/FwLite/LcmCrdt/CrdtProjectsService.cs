using System.Collections.Concurrent;
using SIL.Harmony.Config;
using System.Diagnostics;
using System.Text;
using System.Text.RegularExpressions;
using LcmCrdt.MediaServer;
using LcmCrdt.Utils;
using SIL.Harmony;
using MiniLcm.Import;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using LcmCrdt.Data;
using LcmCrdt.FullTextSearch;
using LcmCrdt.Project;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using MiniLcm.Project;

namespace LcmCrdt;

public partial class CrdtProjectsService(
    IServiceProvider provider,
    ILogger<CrdtProjectsService> logger,
    IOptions<LcmCrdtConfig> config,
    IMemoryCache memoryCache,
    ProjectDataCache projectDataCache,
    ProjectImporter projectImporter
) : IProjectProvider
{
    private static readonly Lock EnsureProjectDataCacheIsLoadedLock = new();
    public ProjectDataFormat DataFormat { get; } = ProjectDataFormat.Harmony;

    IEnumerable<IProjectIdentifier> IProjectProvider.ListProjects()
    {
        return ListProjects();
    }

    IProjectIdentifier? IProjectProvider.GetProject(string code)
    {
        return GetProject(code);
    }

    public async ValueTask<IMiniLcmApi> OpenProject(IProjectIdentifier project, IServiceProvider serviceProvider, bool saveChangesOnDispose = true)
    {
        if (project is not CrdtProject crdtProject) throw new ArgumentException("Project is not a crdt project");
        return await serviceProvider.OpenCrdtProject(crdtProject);
    }

    // A CRDT project holds nothing beyond its scope, which the caller disposes.
    ValueTask IProjectProvider.CloseProjectIfUnused(IProjectIdentifier project) => ValueTask.CompletedTask;

    private Task<ProjectData> EnsureProjectDataCacheIsLoaded(CrdtProject project)
    {
        if (project.Data is not null) return Task.FromResult(project.Data);
        lock (EnsureProjectDataCacheIsLoadedLock)
        {
            var task = memoryCache.GetOrCreate(
                           project.DbPath + "|EnsureDataLoaded",
                           _ => Exec(),
                           new MemoryCacheEntryOptions { AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(5) }
                       )
                       ?? throw new InvalidOperationException("Unable to get ensure project data cache is loaded");
            return task;
        }

        async Task<ProjectData> Exec()
        {
            await using var scope = provider.CreateAsyncScope();
            var scopedServices = scope.ServiceProvider;
            var currentProjectService = scopedServices.GetRequiredService<CurrentProjectService>();
            return await currentProjectService.SetupProjectContext(project);
        }
    }

    private async Task ExecInProject(CrdtProject project, Func<IServiceProvider, CurrentProjectService, Task> exec)
    {
        await using var scope = provider.CreateAsyncScope();
        var scopedServices = scope.ServiceProvider;
        var currentProjectService = scopedServices.GetRequiredService<CurrentProjectService>();
        await currentProjectService.SetupProjectContext(project);
        await exec(scopedServices, currentProjectService);
    }

    public async ValueTask EnsureProjectDataCacheIsLoaded()
    {
        var tasks = ListProjects().Where(p => p.Data is null).Select(EnsureProjectDataCacheIsLoaded).ToArray();
        if (tasks is []) return;
        await Task.WhenAll(tasks);
    }

    /// <returns>true if the user or the role changed</returns>
    public async ValueTask<bool> UpdateProjectServerInfo(CrdtProject project,
        string? userName,
        string? userId,
        UserProjectRole role)
    {
        if (project.Data?.LastUserName == userName && project.Data?.LastUserId == userId && project.Data?.Role == role) return false;
        var changed = false;
        await ExecInProject(project, async (scopedServices, currentProjectService) =>
        {
            changed = await currentProjectService.UpdateLastUser(userName, userId);
            changed |= await currentProjectService.UpdateUserRole(role);
        });
        return changed;
    }

    public IEnumerable<CrdtProject> ListProjects()
    {
        return EnumerateProjectDbFiles().Select(p => new CrdtProject(p.code, p.dbPath, projectDataCache));
    }

    public CrdtProject? GetProject(string code)
    {
        var match = EnumerateProjectDbFiles().FirstOrDefault(p => p.code == code);
        return match.dbPath is null ? null : new CrdtProject(code, match.dbPath, projectDataCache);
    }

    /// <summary>
    /// Finds projects in both layouts: <c>projects/{code}/{code}.sqlite</c> and the legacy flat <c>{code}.sqlite</c>.
    /// When a code exists in both, the project folder wins.
    /// </summary>
    private IEnumerable<(string code, string dbPath)> EnumerateProjectDbFiles()
    {
        var projectPath = config.Value.ProjectPath;
        var seenCodes = new HashSet<string>();
        var projectFoldersDir = Path.Combine(projectPath, LcmCrdtConfig.ProjectFoldersDirName);
        if (Directory.Exists(projectFoldersDir))
        {
            foreach (var dir in Directory.EnumerateDirectories(projectFoldersDir))
            {
                var code = Path.GetFileName(dir);
                var dbPath = LcmCrdtConfig.ProjectFolderDbPath(projectPath, code);
                if (File.Exists(dbPath) && !IsUnfinished(dbPath) && seenCodes.Add(code)) yield return (code, dbPath);
            }
        }

        foreach (var file in Directory.EnumerateFiles(projectPath, "*.sqlite"))
        {
            if (IsUnfinished(file)) continue;
            var code = Path.GetFileNameWithoutExtension(file);
            if (seenCodes.Add(code))
                yield return (code, file);
            else
                logger.LogWarning("Ignoring {DbPath}, project {Code} also exists in a project folder", SanitizeForLog(file), code);
        }
    }

    public CrdtProject? GetProject(Guid id)
    {
        return ListProjects().FirstOrDefault(p => p.Data?.Id == id);
    }

    public bool ProjectExists(string code)
    {
        return GetProject(code) is not null;
    }

    public async Task RegenerateHarmonySnapshotsAsync(string projectCode)
    {
        var stopwatch = Stopwatch.StartNew();
        logger.LogInformation("Regenerating Harmony snapshots for project {ProjectCode}", projectCode);

        var project = GetProject(projectCode) ?? throw new ArgumentException($"Project '{projectCode}' not found");

        await ExecInProject(project, async (services, _) =>
        {
            var dataModel = services.GetRequiredService<DataModel>();
            var dbContextFactory = services.GetRequiredService<IDbContextFactory<LcmCrdtDbContext>>();
            await using var dbContext = await dbContextFactory.CreateDbContextAsync();
            await dataModel.RegenerateSnapshots();
        });

        logger.LogInformation(
            "Finished regenerating Harmony snapshots for project {ProjectCode} in {ElapsedMs}ms",
            projectCode,
            stopwatch.ElapsedMilliseconds);
    }

    public async Task RegenerateEntrySearchTableAsync(string projectCode)
    {
        var stopwatch = Stopwatch.StartNew();
        logger.LogInformation("Regenerating entry search table for project {ProjectCode}", projectCode);

        var project = GetProject(projectCode) ?? throw new ArgumentException($"Project '{projectCode}' not found");

        await ExecInProject(project, async (services, _) =>
        {
            var dbContextFactory = services.GetRequiredService<IDbContextFactory<LcmCrdtDbContext>>();
            await using var dbContext = await dbContextFactory.CreateDbContextAsync();
            await EntrySearchService.RegenerateEntrySearchTable(dbContext);
        });

        logger.LogInformation(
            "Finished regenerating entry search table for project {ProjectCode} in {ElapsedMs}ms",
            projectCode,
            stopwatch.ElapsedMilliseconds);
    }

    public record CreateProjectRequest(
        string Name,
        string Code,
        Guid? Id = null,
        Uri? Domain = null,
        Func<IServiceProvider, CrdtProject, Task>? AfterCreate = null,
        string? Path = null,
        Guid? FwProjectId = null,
        string? AuthenticatedUser = null,
        string? AuthenticatedUserId = null,
        UserProjectRole? Role = null,
        // Exact db path to create the project at, used verbatim instead of computing "{Path}/{Code}.sqlite".
        // May be a sqlite URI (tests use an in-memory shared-cache db). Mutually exclusive with Path.
        string? DbPath = null,
        // Not listed until AfterCreate is done. If the app stops before that, the next project with this code replaces it.
        bool HideUntilFinished = false);

    public async Task<CrdtProject> CreateExampleProject(string name)
    {
        // Code must satisfy the lowercase-only ProjectCode rule; the display name keeps its casing.
        return await CreateProjectFromTemplate(
            new(name, name.ToLowerInvariant(), AfterCreate: ExampleProjectData.Seed, Role: UserProjectRole.Manager, AuthenticatedUser: "Example User", AuthenticatedUserId: "example-user"),
            vernacularWs: "de");
    }

    /// <summary>
    /// Creates a CRDT project pre-populated from the embedded template snapshot (a blank
    /// FieldWorks/liblcm project — system data only, no user entries), plus the requested vernacular WS
    /// and, if <paramref name="analysisWs"/> is a non-English code, that analysis WS too, before English (the
    /// template always ships English analysis, like FieldWorks). Runs through the normal <see cref="CreateProject"/>
    /// path, so identity (ClientId, per-project commit Ids) is minted by ordinary Harmony writes.
    /// </summary>
    public virtual async Task<CrdtProject> CreateProjectFromTemplate(
        CreateProjectRequest request,
        NewProjectLanguage vernacularWs,
        NewProjectLanguage? analysisWs = null,
        Func<WritingSystem, WritingSystem>? configureVernacular = null)
    {
        // Templated projects are created locally; this path has no way to associate one with a server
        // at creation time, so reject a Domain up front — the invariant holds where the project is born.
        if (request.Domain is not null)
        {
            throw new ArgumentException(
                "Templated projects can't be associated with a server at creation time — they're local-only.",
                nameof(request));
        }

        var callerAfterCreate = request.AfterCreate;
        return await CreateProject(request with
        {
            // nothing would ever add the rest of the template
            HideUntilFinished = request.DbPath is null,
            AfterCreate = async (provider, project) =>
            {
                var api = provider.GetRequiredService<IMiniLcmApi>();
                var jsonOptions = provider.GetRequiredService<IOptions<HarmonyConfig>>().Value.JsonSerializerOptions;
                var snapshot = ProjectTemplate.CreateNewSnapshot(jsonOptions, vernacularWs, analysisWs, configureVernacular);
                var commitMetadataInterceptor = provider.GetRequiredService<CommitMetadataInterceptor>();
                using (commitMetadataInterceptor.Intercept(CommitHelpers.StampAsTemplate))
                {
                    await projectImporter.ImportProject(api, snapshot);
                }
                if (callerAfterCreate is not null) await callerAfterCreate(provider, project);
            }
        });
    }

    public virtual async Task<CrdtProject> CreateProject(CreateProjectRequest request)
    {
        using var activity = LcmCrdtActivitySource.Value.StartActivity();
        activity?.SetTag("app.project_id", request.Id);
        if (!ProjectCode().IsMatch(request.Code))
        {
            var nameIsInvalid = $"Project code '{request.Code}' is invalid";
            activity?.SetStatus(ActivityStatusCode.Error, nameIsInvalid);
            throw new InvalidOperationException(nameIsInvalid);
        }

        if (request is { DbPath: not null, Path: not null })
        {
            var conflictingPaths = $"Only one of {nameof(request.DbPath)} and {nameof(request.Path)} may be specified";
            activity?.SetStatus(ActivityStatusCode.Error, conflictingPaths);
            throw new ArgumentException(conflictingPaths, nameof(request));
        }

        //poor man's sanitation
        var code = Path.GetFileName(request.Code);
        var sqliteFile = request switch
        {
            { DbPath: not null } => request.DbPath,
            { Path: not null } => Path.Combine(request.Path, $"{code}.sqlite"),
            _ when config.Value.UseProjectFolders => LcmCrdtConfig.ProjectFolderDbPath(config.Value.ProjectPath, code),
            _ => Path.Combine(config.Value.ProjectPath, $"{code}.sqlite")
        };
        // the default location must also check the other layout, otherwise the same code could exist twice
        var existsInOtherLayout = request is { DbPath: null, Path: null } && ProjectExists(code);
        var unfinishedMarker = sqliteFile + UnfinishedExtension;
        var leftUnfinished = !existsInOtherLayout && File.Exists(unfinishedMarker);
        if (!leftUnfinished && (File.Exists(sqliteFile) || existsInOtherLayout))
        {
            var alreadyExists = $"Project already exists at '{sqliteFile}'";
            activity?.SetStatus(ActivityStatusCode.Error, alreadyExists);
            throw new InvalidOperationException(alreadyExists);
        }

        if (request is { DbPath: null, Path: null } && config.Value.UseProjectFolders)
            Directory.CreateDirectory(Path.GetDirectoryName(sqliteFile)!);

        // Until the project is finished or deleted again
        await using var heldMarker = leftUnfinished || request.HideUntilFinished ? HoldMarker(unfinishedMarker, leftUnfinished, sqliteFile) : null;
        if (leftUnfinished)
        {
            await EnsureDeleteProject(sqliteFile);
            if (!request.HideUntilFinished) File.Delete(unfinishedMarker);
        }

        var crdtProject = new CrdtProject(code, sqliteFile);
        await using var serviceScope = provider.CreateAsyncScope();
        var currentProjectService = serviceScope.ServiceProvider.GetRequiredService<CurrentProjectService>();
        currentProjectService.SetupProjectContextForNewDb(crdtProject);
        await using var db = await serviceScope.ServiceProvider.GetRequiredService<IDbContextFactory<LcmCrdtDbContext>>().CreateDbContextAsync();
        try
        {
            var projectData = new ProjectData(request.Name,
                code,
                request.Id ?? Guid.NewGuid(),
                ProjectData.GetOriginDomain(request.Domain),
                Guid.NewGuid(), request.FwProjectId, request.AuthenticatedUser, request.AuthenticatedUserId, request.Role ?? UserProjectRole.Editor);
            crdtProject.Data = projectData;
            await LcmCrdtKernel.CreateDbFile(sqliteFile);
            await InitProjectDb(db, projectData);
            // Stores the current model versions while the db is empty, or the reconcile after AfterCreate rebuilds every snapshot it wrote
            await serviceScope.ServiceProvider.GetRequiredService<DataModel>().ReconcileModelVersions();
            await currentProjectService.RefreshProjectData();
            await (request.AfterCreate?.Invoke(serviceScope.ServiceProvider, crdtProject) ?? Task.CompletedTask);
            // Run EF migrate + FTS regenerate-if-missing (same path as opening an existing project).
            await currentProjectService.SetupProjectContext(crdtProject);
            if (request.HideUntilFinished) File.Delete(unfinishedMarker);
        }
        catch (Exception e)
        {
            logger.LogError(e, "Failed to create project {Project}, deleting database", crdtProject.Name);
            activity?.AddException(e);
            await db.Database.CloseConnectionAsync();
            try
            {
                await db.Database.EnsureDeletedAsync();
            }
            catch
            {
                _ = EnsureDeleteProject(sqliteFile, suppressException: true);
            }

            if (request.HideUntilFinished && !File.Exists(sqliteFile)) File.Delete(unfinishedMarker);
            throw;
        }

        return crdtProject;
    }

    /// <summary>
    /// Opens a throwaway copy of a project's database in its own scope and a temp dir
    /// </summary>
    public async Task<CrdtProjectCopy> OpenTempProjectCopy(CrdtProject source)
    {
        var tempDir = Path.Combine(Path.GetTempPath(), "FwLiteProjectCopies");
        Directory.CreateDirectory(tempDir);
        var tempPath = Path.Combine(tempDir, $"{source.Name}-{Guid.NewGuid():N}.sqlite");
        try
        {
            await CopyDb(source, tempPath);
            return await OpenCopy(new CrdtProject(source.Name, tempPath), () => EnsureDeleteProject(tempPath, suppressException: true));
        }
        catch
        {
            await EnsureDeleteProject(tempPath, suppressException: true);
            throw;
        }
    }

    /// <summary>
    /// Copies a project's database so that both can be written to and synced from then on.
    /// </summary>
    /// <param name="path">
    /// Where no file is. Forks that come one after the other should have the same path: Harmony's locks, for example, are kept for every path.
    /// </param>
    /// <param name="clientId">
    /// Must not be the source's: Harmony takes two databases with the same client id for one, and would leave out commits.
    /// May be the same for each fork, as long as the source has all commits of the earlier ones that were ever uploaded.
    /// </param>
    public async Task<CrdtProjectCopy> CreateFork(CrdtProject source, string path, Guid clientId)
    {
        // What is remembered of an earlier fork at the same path
        ReleaseDb(path);
        provider.GetRequiredService<SetupCollationInterceptor>().InvalidateWritingSystems(LcmCrdtKernel.DbConnectionString(path));

        await CopyDb(source, path);
        var fork = await OpenFork(new CrdtProject(source.Name, path));
        try
        {
            await fork.Services.GetRequiredService<CurrentProjectService>().ChangeClientId(clientId);
            return fork;
        }
        catch
        {
            await fork.DisposeAsync();
            throw;
        }
    }

    /// <summary>
    /// Opens a fork in its own scope. The file stays when the fork is closed.
    /// </summary>
    public Task<CrdtProjectCopy> OpenFork(CrdtProject fork)
    {
        // Opening would create an empty database
        if (!File.Exists(fork.DbPath)) throw new FileNotFoundException("The fork is missing", fork.DbPath);
        return OpenCopy(fork, () =>
        {
            ReleaseDb(fork.DbPath);
            return Task.CompletedTask;
        });
    }

    // The backup API, because the file alone may lack what is still in the -wal file
    private static async Task CopyDb(CrdtProject source, string path)
    {
        await using var sourceConnection = new SqliteConnection(LcmCrdtKernel.DbConnectionString(source.DbPath));
        await using var copyConnection = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = path, Pooling = false }.ConnectionString);
        await sourceConnection.OpenAsync();
        await copyConnection.OpenAsync();
        sourceConnection.BackupDatabase(copyConnection);
    }

    private async Task<CrdtProjectCopy> OpenCopy(CrdtProject copy, Func<Task> cleanup)
    {
        var scope = provider.CreateAsyncScope();
        try
        {
            // OpenCrdtProject is typed to the interface, but a CRDT project always resolves a CrdtMiniLcmApi.
            var api = (CrdtMiniLcmApi)await scope.ServiceProvider.OpenCrdtProject(copy);
            return new CrdtProjectCopy(api, scope, cleanup);
        }
        catch
        {
            await scope.DisposeAsync();
            throw;
        }
    }

    // Pooled connections keep the file open
    private static void ReleaseDb(string sqliteFile)
    {
        using var connection = new SqliteConnection(LcmCrdtKernel.DbConnectionString(sqliteFile));
        SqliteConnection.ClearPool(connection);
    }

    private Task EnsureDeleteProject(string sqliteFile, bool suppressException = false)
    {
        return Task.Run(async () =>
        {
            var safeSqliteFile = SanitizeForLog(sqliteFile);
            var counter = 0;
            var walFile = sqliteFile + "-wal";
            var shmFile = sqliteFile + "-shm";
            try
            {
                ReleaseDb(sqliteFile);
            }
            catch
            {
                //ignore, this is to ensure that all connections are closed
            }

            while ((File.Exists(sqliteFile) || File.Exists(walFile) || File.Exists(shmFile)) && counter < 10)
            {
                try
                {
                    if (File.Exists(walFile))
                        File.Delete(walFile);
                    if (File.Exists(shmFile))
                        File.Delete(shmFile);
                    if (File.Exists(sqliteFile))
                        File.Delete(sqliteFile);
                    return;
                }
                catch (IOException)
                {
                    counter++;
                    if (counter < 10)
                        await Task.Delay(1000);
                }
                catch (Exception exception)
                {
                    logger.LogError(exception, "Failed to delete sqlite file {SqliteFile}", safeSqliteFile);
                    if (!suppressException)
                        throw;
                    return;
                }
            }

            if (File.Exists(sqliteFile) || File.Exists(walFile) || File.Exists(shmFile))
            {
                logger.LogError("Failed to delete sqlite file {SqliteFile} after 10 attempts", safeSqliteFile);
                if (!suppressException)
                    throw new IOException($"Failed to delete sqlite file '{safeSqliteFile}' after 10 attempts");
            }
        });
    }

    private static string SanitizeForLog(string value) => value.ReplaceLineEndings(string.Empty);

    /// <param name="onDeleted">Called once the database is gone, even if deleting the media then fails</param>
    public async Task DeleteProject(string code, Action<CrdtProject>? onDeleted = null)
    {
        var project = GetProject(code) ?? throw new InvalidOperationException($"Project '{code}' not found");
        // db first: if it can't be deleted, the project stays usable with its not-yet-uploaded media
        await EnsureDeleteProject(project.DbPath);
        onDeleted?.Invoke(project);
        var projectResourceCachePath = config.Value.ProjectResourceCachePath(project.Name);
        if (Directory.Exists(projectResourceCachePath)) Directory.Delete(projectResourceCachePath, true);
        DeleteProjectFolderIfEmpty(project);
    }

    private void DeleteProjectFolderIfEmpty(CrdtProject project)
    {
        var projectFolder = Path.GetDirectoryName(LcmCrdtConfig.ProjectFolderDbPath(config.Value.ProjectPath, project.Name))!;
        // only the folder this layout owns, never the directory of a legacy flat project
        if (!string.Equals(Path.GetDirectoryName(Path.GetFullPath(project.DbPath)), Path.GetFullPath(projectFolder), StringComparison.OrdinalIgnoreCase)) return;
        if (!Directory.Exists(projectFolder) || Directory.EnumerateFileSystemEntries(projectFolder).Any()) return;
        try
        {
            Directory.Delete(projectFolder);
        }
        catch (IOException e)
        {
            logger.LogWarning(e, "Failed to delete empty project folder {ProjectFolder}", SanitizeForLog(projectFolder));
        }
    }

    private static async Task InitProjectDb(LcmCrdtDbContext db, ProjectData data)
    {
        await db.Database.MigrateAsync();
        db.ProjectData.Add(data);
        await db.SaveChangesAsync();
    }

    // Mirrors LexBox's server-side rule (LexCore.Entities.Project.ProjectCodeRegex). LexBox is the
    // source of truth — keep these in sync so a code valid here is also valid on the server.
    [GeneratedRegex(@"^[a-z\d][a-z-\d]*$")]
    public static partial Regex ProjectCode();

    internal const string UnfinishedExtension = ".unfinished";

    private static bool IsUnfinished(string dbPath) => File.Exists(dbPath + UnfinishedExtension);

    /// <summary>
    /// Keeps the marker open. A marker that nobody holds was left over when the app was stopped; one that is held belongs to
    /// another window or another running app, whose files must not be replaced.
    /// </summary>
    private static FileStream HoldMarker(string marker, bool leftUnfinished, string sqliteFile)
    {
        FileStream? held = null;
        try
        {
            // Only None locks the file on Linux and Mac. On Windows, None would also stop us from deleting it while it's open
            held = new FileStream(marker, leftUnfinished ? FileMode.Open : FileMode.CreateNew, FileAccess.ReadWrite,
                OperatingSystem.IsWindows() ? FileShare.Delete : FileShare.None);
            // The other one may have finished just now
            if (leftUnfinished ? File.Exists(marker) : !File.Exists(sqliteFile)) return held;
            if (!leftUnfinished) File.Delete(marker);
        }
        catch (IOException e)
        {
            throw new InvalidOperationException($"Project at '{sqliteFile}' is already being created", e);
        }
        held.Dispose();
        throw new InvalidOperationException($"Project already exists at '{sqliteFile}'");
    }

    private const int MaxCodeLengthFromName = 40;

    /// <summary>A code for a new project that no project on this device has, e.g. "sena-seh". Users don't see it, but it names the file.</summary>
    public string UnusedProjectCode(string name, WritingSystemId language)
    {
        var letters = new StringBuilder(name.Length);
        foreach (var c in name.Normalize(NormalizationForm.FormD).ToLowerInvariant())
        {
            if (char.IsAsciiLetterOrDigit(c)) letters.Append(c);
            else if (c is not (>= '\u0300' and <= '\u036F') && letters.Length > 0 && letters[^1] != '-') letters.Append('-');
            if (letters.Length == MaxCodeLengthFromName) break;
        }
        var fromName = letters.ToString().TrimEnd('-');
        // Names in other scripts leave nothing
        if (fromName.Length == 0) fromName = "dictionary";
        var code = $"{fromName}-{language.Code.ToLowerInvariant()}";
        var unused = code;
        for (var i = 2; ProjectExists(unused); i++) unused = $"{code}-{i}";
        return unused;
    }

    // Normalises an arbitrary name into a code satisfying ProjectCode(): lowercase, every other character
    // becomes '-', and leading '-' is trimmed so the first character is alphanumeric. FwData project names
    // (e.g. "Sena 3") routinely contain uppercase letters and spaces, which the code rule rejects.
    public static string SanitizeProjectCode(string name)
    {
        var sb = new StringBuilder(name.Length);
        foreach (var c in name.ToLowerInvariant())
            sb.Append(c is (>= 'a' and <= 'z') or (>= '0' and <= '9') or '-' ? c : '-');
        var code = sb.ToString().TrimStart('-');
        if (code.Length == 0)
            throw new ArgumentException($"Project name '{name}' has no usable characters for a project code", nameof(name));
        return code;
    }
}
