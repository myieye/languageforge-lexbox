using System.Text.Json;
using FwDataMiniLcmBridge.Api;
using FwLiteProjectSync;
using LcmCrdt;
using LexCore.Sync;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using MiniLcm;
using MiniLcm.Wrappers;
using SIL.Harmony;
using SIL.Harmony.Config;
using SIL.Harmony.Core;
using SyncChecks.Checks;

namespace SyncChecks.Projects;

/// <summary>An FwLite project in a <see cref="Workspace"/>.</summary>
public class FwLiteProject(CrdtMiniLcmApi api, IServiceProvider services)
{
    private readonly ProjectSnapshotService _syncedStates = services.GetRequiredService<ProjectSnapshotService>();

    public CrdtMiniLcmApi Api => api;

    /// <summary>What the app edits through, for users</summary>
    public IMiniLcmApi UserApi { get; } = services.GetRequiredService<MiniLcmApiUserFacingWrappers>().Apply(api, api.Project);

    /// <summary>What the app edits a FieldWorks project through that isn't synced</summary>
    public IMiniLcmApi UserApiOf(FwDataMiniLcmApi flexApi) => services.GetRequiredService<MiniLcmApiUserFacingWrappers>().Apply(flexApi, flexApi.Project);

    /// <summary>Brings back a deleted or merged entry, like the button in the app.</summary>
    public Task RestoreEntry(Guid id) => services.GetRequiredService<EntryRestoreService>().RestoreEntry(id);

    /// <summary>Comments need an author.</summary>
    public Task SetUser(string name) => services.GetRequiredService<CurrentProjectService>().UpdateLastUser(name, name);

    /// <summary>Gives an entry, sense or example the values of its first version again, like the button in the history.</summary>
    public async Task RestoreFirstVersion(Guid id)
    {
        var first = (await services.GetRequiredService<HistoryService>().GetHistory(id))[0].CommitId;
        var service = services.GetRequiredService<VersionRestoreService>();
        var restore = (await service.GetVersionRestores(first, id)).Restore ?? throw new InvalidOperationException("It has the values of its first version");
        if (!await service.RestoreVersion(first, id, undo: false, restore.CurrentSnapshotId)) throw new InvalidOperationException("It wasn't restored");
    }

    public Task<ProjectSnapshot> Read() => api.TakeProjectSnapshot();

    /// <summary>Saves the current state to the file that the next sync with <paramref name="flex"/> compares FLEx with.</summary>
    public Task SaveSyncedState(FlexProject flex) => _syncedStates.RegenerateProjectSnapshot(api, flex.Project, keepBackup: false);

    /// <summary>Makes the synced state again as it was at an earlier commit, like an admin does to repair a project.</summary>
    public async Task RestoreSyncedState(FlexProject flex, Guid commitId)
    {
        if (!await _syncedStates.RegenerateProjectSnapshotAtCommit(services.GetRequiredService<SnapshotAtCommitService>(), flex.Project, commitId))
            throw new InvalidOperationException("The project doesn't have the commit");
    }

    public async Task<ProjectSnapshot> ReadSyncedState(FlexProject flex) =>
        await _syncedStates.GetProjectSnapshot(flex.Project) ?? throw new InvalidOperationException("The projects have never been synced");

    /// <summary>Only the sync itself. Scenarios use <see cref="SyncStep"/>, which also does what belongs before and after it.</summary>
    public async Task<SyncResult> Sync(FwDataMiniLcmApi flexApi)
    {
        var syncedState = await _syncedStates.GetProjectSnapshot(flexApi.Project);
        var service = services.GetRequiredService<CrdtFwdataProjectSyncService>();
        return syncedState is null ? await service.Import(api, flexApi) : await service.Sync(api, flexApi, syncedState);
    }

    /// <summary>Copies the database as it is now.</summary>
    public async Task CopyTo(string path)
    {
        await using var connection = new SqliteConnection($"Data Source={api.Project.DbPath}");
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = "VACUUM INTO $path";
        command.Parameters.AddWithValue("$path", path);
        await command.ExecuteNonQueryAsync();
    }

    /// <summary>A change of the sorting rules of a writing system, and of nothing else.</summary>
    public const string SortingRulesChange = "jsonPatch:WritingSystem (sorting rules)";

    /// <summary>How many changes the project's history holds, by type.</summary>
    public async Task<IReadOnlyDictionary<string, int>> CountStoredChanges()
    {
        await using var connection = new SqliteConnection($"Data Source={api.Project.DbPath};Mode=ReadOnly");
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT CASE WHEN json_extract(Change, '$.$type') = 'jsonPatch:WritingSystem' AND NOT EXISTS (
                SELECT 1 FROM json_each(Change, '$.PatchDocument') WHERE json_extract(value, '$.path') NOT IN ('/IcuCollationRules', '/SystemCollationLocale'))
                THEN $sortingRules ELSE json_extract(Change, '$.$type') END, COUNT(*) FROM ChangeEntities GROUP BY 1
            """;
        command.Parameters.AddWithValue("$sortingRules", SortingRulesChange);
        await using var reader = await command.ExecuteReaderAsync();
        var counts = new Dictionary<string, int>();
        while (await reader.ReadAsync()) counts.Add(reader.GetString(0), reader.GetInt32(1));
        return counts;
    }

    /// <summary>Makes the project's data again from its history.</summary>
    public Task ReplayHistory() => services.GetRequiredService<DataModel>().RegenerateSnapshots();

    /// <summary>Gets commits from Lexbox.</summary>
    /// <param name="json">An array of commits as Lexbox sends them</param>
    public async Task ReceiveCommits(string json)
    {
        var commits = JsonSerializer.Deserialize<Commit[]>(json, SyncJsonOptions) ?? [];
        await ((ISyncable)services.GetRequiredService<DataModel>()).AddRangeFromSync(commits);
    }

    /// <summary>The commits that a Lexbox with this state doesn't have, as the app sends them.</summary>
    public async Task<string> CommitsMissingFrom(SyncState lexbox)
    {
        var changes = await services.GetRequiredService<DataModel>().GetChanges(lexbox);
        return JsonSerializer.Serialize(changes.MissingFromClient, SyncJsonOptions);
    }

    public Task<SyncState> ReadSyncState() => services.GetRequiredService<DataModel>().GetSyncState();

    private JsonSerializerOptions SyncJsonOptions => services.GetRequiredService<IOptions<HarmonyConfig>>().Value.MakeLcmCrdtSyncJsonOptions();

    public IReadOnlyList<Finding> TakeLoggedErrors() => services.GetRequiredService<ErrorRecorder>().TakeErrors();
}
