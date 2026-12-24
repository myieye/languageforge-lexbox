using System.Reflection;
using FwLiteProjectSync.Tests.Fixtures;
using LexCore.Sync;
using MiniLcm.Models;
using SIL.LCModel;

namespace FwLiteProjectSync.Tests;

public class SyncSaveTests : IAsyncLifetime
{
    private readonly SyncFixture _fixture = SyncFixture.Create(nameof(SyncSaveTests), nameof(SyncSaveTests) + Guid.NewGuid().ToString("N"));

    public async Task InitializeAsync()
    {
        await _fixture.InitializeAsync();
        _fixture.DeleteSyncSnapshot();
        await _fixture.SyncService.Import(_fixture.CrdtApi, _fixture.FwDataApi);
    }

    public Task DisposeAsync() => _fixture.DisposeAsync();

    private System.Timers.Timer AutoSaveTimer()
    {
        var undoStackManager = _fixture.FwDataApi.Cache.ServiceLocator.GetInstance<IUndoStackManager>();
        var timer = undoStackManager.GetType().GetField("m_saveTimer", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(undoStackManager);
        return (System.Timers.Timer)timer!;
    }

    [Fact]
    public async Task BeforeSave_GetsTheResultWhileNothingIsSaved()
    {
        var snapshot = await _fixture.RegenerateAndGetSnapshot();
        var entry = await _fixture.CrdtApi.CreateEntry(new Entry { LexemeForm = { { "en", "new" } } });
        SyncResult? resultBeforeSave = null;
        var unsaved = false;
        var autoSave = true;
        // the import has stopped it already, but usually a project is loaded anew for each sync
        AutoSaveTimer().Start();

        var result = await _fixture.SyncService.Sync(_fixture.CrdtApi, _fixture.FwDataApi, snapshot, beforeSave: async merged =>
        {
            resultBeforeSave = merged;
            (await _fixture.FwDataApi.GetEntry(entry.Id)).Should().NotBeNull("the merge should be done");
            unsaved = _fixture.FwDataApi.Cache.ServiceLocator.GetInstance<IUndoStackManager>().HasUnsavedChanges;
            autoSave = AutoSaveTimer().Enabled;
        });

        resultBeforeSave.Should().Be(result);
        result.FwdataChanges.Should().Be(1);
        unsaved.Should().BeTrue();
        // it could save half of a merge
        autoSave.Should().BeFalse();
        _fixture.FwDataApi.Cache.ServiceLocator.GetInstance<IUndoStackManager>().HasUnsavedChanges.Should().BeFalse();
    }
}
