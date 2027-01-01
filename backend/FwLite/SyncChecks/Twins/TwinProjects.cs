using LcmCrdt;
using Microsoft.Data.Sqlite;
using MiniLcm.Models;
using SIL.IO;
using SIL.LCModel;
using SIL.LCModel.Core.KernelInterfaces;
using SIL.LCModel.Infrastructure;
using SyncChecks.Projects;
using static SyncChecks.Twins.TwinObjects;

namespace SyncChecks.Twins;

/// <summary>
/// The same small project twice, in FieldWorks and in FwLite. Both are made once and go back to the start for each plan:
/// liblcm undoes everything, and the FwLite database gets its first content again. Opening new projects would take a second for each plan.
/// </summary>
public sealed class TwinProjects : IAsyncDisposable
{
    public static readonly string[] VernacularWritingSystems = ["seh", "ar", "fr"];
    public static readonly string[] AnalysisWritingSystems = ["en", "pt"];

    private readonly Workspace _workspace = new();
    private readonly SqliteConnection _start = new("Data Source=:memory:");
    private string FlexStart => Path.Combine(_workspace.Folder, "twins-at-the-start");
    private FlexProject _flex = null!;
    private FwDataMiniLcmBridge.Api.FwDataMiniLcmApi? _flexApi;
    private FwLiteProject _fwLite = null!;

    /// <summary>liblcm saves before it merges, and then can't undo what was before. The project then has to be read again from its first files, which takes a while.</summary>
    public bool CannotBeUndone { get; set; }
    public int Reopened { get; private set; }

    /// <summary>What the app edits a FieldWorks project through</summary>
    public IMiniLcmApi Flex { get; private set; } = null!;
    /// <summary>What the app edits an FwLite project through</summary>
    public IMiniLcmApi FwLite => _fwLite.UserApi;
    public LcmCache Cache => _flexApi!.Cache;
    public FwLiteProject FwLiteProject => _fwLite;

    public static async Task<TwinProjects> Create()
    {
        var twins = new TwinProjects();
        twins._flex = await twins._workspace.AddGeneratedProject("twins", AnalysisWritingSystems, VernacularWritingSystems, cache =>
        {
            // The 1,800 of the template would take most of the time
            NonUndoableUnitOfWorkHelper.Do(cache.ActionHandlerAccessor, () => cache.LangProject.SemanticDomainListOA.PossibilitiesOS.Clear());
            cache.ActionHandlerAccessor.Commit();
        });
        using (var api = twins._flex.Open())
        {
            await CreateLists(api);
            api.Save();
        }
        await twins._flex.CloseAndWaitUntilWritten();
        twins._fwLite = await twins._workspace.Import(twins._flex, "twins");
        DirectoryHelper.Copy(twins._flex.Project.ProjectFolder, twins.FlexStart);
        await twins._start.OpenAsync();
        await using (var database = await twins.OpenDatabase()) database.BackupDatabase(twins._start);
        await twins.Reset();
        return twins;
    }

    private static async Task CreateLists(IMiniLcmApi api)
    {
        foreach (var name in new[] { "p1", "p2" }) await api.CreatePartOfSpeech(new PartOfSpeech { Id = Id(name), Name = { ["en"] = name } });
        foreach (var name in new[] { "d1", "d2", "d3" }) await api.CreateSemanticDomain(new SemanticDomain { Id = Id(name), Name = { ["en"] = name }, Code = name[1..], Abbreviation = { ["en"] = name[1..] } });
        foreach (var name in new[] { "t1", "t2" }) await api.CreateComplexFormType(new ComplexFormType { Id = Id(name), Name = new() { ["en"] = name } });
        foreach (var name in new[] { "b1", "b2" }) await api.CreatePublication(new Publication { Id = Id(name), Name = { ["en"] = name } });
    }

    public async Task Reset()
    {
        _flexApi ??= Open();
        var actions = _flexApi.Cache.ActionHandlerAccessor;
        while (actions.CanUndo())
        {
            if (actions.Undo() != UndoResult.kuresSuccess) throw new InvalidOperationException("liblcm could not undo");
        }
        _flexApi.Dispose();
        if (CannotBeUndone || _flexApi.Cache.ServiceLocator.GetInstance<ILexEntryRepository>().Count > 0)
        {
            Reopened++;
            CannotBeUndone = false;
            await _flex.CloseAndWaitUntilWritten();
            Directory.Delete(_flex.Project.ProjectFolder, true);
            DirectoryHelper.Copy(FlexStart, _flex.Project.ProjectFolder);
        }
        // Opened anew, because the factory closes a project that nobody has asked for in half an hour
        _flexApi = Open();
        Flex = _fwLite.UserApiOf(_flexApi);
        await using var database = await OpenDatabase();
        _start.BackupDatabase(database);
    }

    private FwDataMiniLcmBridge.Api.FwDataMiniLcmApi Open()
    {
        var api = _flex.Open();
        // After a save liblcm can't undo any more
        api.StopAutoSave();
        return api;
    }

    private async Task<SqliteConnection> OpenDatabase()
    {
        var connection = new SqliteConnection($"Data Source={_fwLite.Api.Project.DbPath}");
        await connection.OpenAsync();
        return connection;
    }

    public async Task<long> CountFwLiteChanges()
    {
        await using var database = await OpenDatabase();
        await using var command = database.CreateCommand();
        command.CommandText = "SELECT COUNT(*) FROM ChangeEntities";
        return (long)(await command.ExecuteScalarAsync())!;
    }

    public async ValueTask DisposeAsync()
    {
        _flexApi?.Dispose();
        await _start.DisposeAsync();
        await _workspace.DisposeAsync();
    }
}
