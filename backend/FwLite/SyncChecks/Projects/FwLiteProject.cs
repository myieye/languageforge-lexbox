using FwDataMiniLcmBridge.Api;
using FwLiteProjectSync;
using LcmCrdt;
using LexCore.Sync;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using MiniLcm;
using MiniLcm.Wrappers;
using SyncChecks.Checks;

namespace SyncChecks.Projects;

/// <summary>An FwLite project in a <see cref="Workspace"/>.</summary>
public class FwLiteProject(CrdtMiniLcmApi api, IServiceProvider services)
{
    private readonly ProjectSnapshotService _syncedStates = services.GetRequiredService<ProjectSnapshotService>();

    public CrdtMiniLcmApi Api => api;

    /// <summary>What the app edits through, for users</summary>
    public IMiniLcmApi UserApi { get; } = services.GetRequiredService<MiniLcmApiUserFacingWrappers>().Apply(api, api.Project);

    public Task<ProjectSnapshot> Read() => api.TakeProjectSnapshot();

    /// <summary>Saves the current state to the file that the next sync with <paramref name="flex"/> compares FLEx with.</summary>
    public async Task<ProjectSnapshot> SaveSyncedState(FlexProject flex)
    {
        await _syncedStates.RegenerateProjectSnapshot(api, flex.Project, keepBackup: false);
        return await Read();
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

    /// <summary>How many changes the project's history holds, by type.</summary>
    public async Task<IReadOnlyDictionary<string, int>> CountStoredChanges()
    {
        await using var connection = new SqliteConnection($"Data Source={api.Project.DbPath};Mode=ReadOnly");
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT json_extract(Change, '$.$type'), COUNT(*) FROM ChangeEntities GROUP BY 1";
        await using var reader = await command.ExecuteReaderAsync();
        var counts = new Dictionary<string, int>();
        while (await reader.ReadAsync()) counts.Add(reader.GetString(0), reader.GetInt32(1));
        return counts;
    }

    public IReadOnlyList<Finding> TakeLoggedErrors() => services.GetRequiredService<ErrorRecorder>().TakeErrors();
}
