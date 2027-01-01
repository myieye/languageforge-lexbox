using System.Collections.Concurrent;
using FwDataMiniLcmBridge.Api;
using FwDataMiniLcmBridge.LcmUtils;
using FwDataMiniLcmBridge.Tests.Fixtures;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using MiniLcm.Models;
using MiniLcm.Project;
using SIL.LCModel;

namespace FwDataMiniLcmBridge.Tests;

public class FwDataFactorySaveTests : IDisposable
{
    private readonly ServiceProvider _services;
    private readonly FwDataFactory _factory;
    private readonly FwDataProject _project;
    private readonly Listener _listener = new();

    private class Listener : ISaveFailureListener
    {
        public readonly ConcurrentQueue<string> NotSaved = [];

        public void SaveFailed(MiniLcm.Models.IProjectIdentifier project)
        {
            NotSaved.Enqueue(project.Name);
            throw new InvalidOperationException("must not hang liblcm");
        }
    }
    // liblcm writes here first, so a folder with this name makes every save fail
    private string SaveBlocker => Path.ChangeExtension(_project.FilePath, "tmp");

    public FwDataFactorySaveTests()
    {
        // The real loader: only a project on disk is written by liblcm
        _services = new ServiceCollection()
            .AddTestFwDataBridge(mockProjectLoader: false)
            .AddSingleton<ISaveFailureListener>(_listener)
            .PostConfigure<FwDataBridgeConfig>(config => config.TemplatesFolder = Path.GetFullPath("Templates"))
            .BuildServiceProvider();
        var projectsFolder = _services.GetRequiredService<IOptions<FwDataBridgeConfig>>().Value.ProjectsFolder;
        Directory.CreateDirectory(projectsFolder);
        _project = new FwDataProject($"factory-save-test_{Guid.NewGuid()}", projectsFolder);
        _services.GetRequiredService<IProjectLoader>().NewProject(_project, "en", "en").Dispose();
        _factory = _services.GetRequiredService<FwDataFactory>();
    }

    public void Dispose()
    {
        _services.Dispose();
        if (Directory.Exists(_project.ProjectFolder))
            Directory.Delete(_project.ProjectFolder, true);
    }

    private static async Task<Guid> SaveNewEntry(FwDataMiniLcmApi api, string lexeme)
    {
        var entry = await api.CreateEntry(new Entry { LexemeForm = { { "en", lexeme } } });
        api.Save();
        return entry.Id;
    }

    // A folder in place of the file makes liblcm fail to save the writing systems, which it does first when it closes a project
    private void BlockWritingSystemSave()
    {
        var file = Path.Combine(_project.ProjectFolder, LcmFileHelper.ksWritingSystemsDir, "en.ldml");
        File.Exists(file).Should().BeTrue();
        File.Delete(file);
        Directory.CreateDirectory(file);
    }

    // Lets liblcm finish its queued writes without closing the project
    private static async Task WaitForSaveError(FwDataMiniLcmApi api)
    {
        var ui = (LfLcmUi)api.Cache.ServiceLocator.GetInstance<ILcmUI>();
        for (var i = 0; ui.SaveError is null && i < 300; i++) await Task.Delay(100);
        ui.SaveError.Should().NotBeNull();
    }

    /// <summary>
    /// Two windows, or a window and the local REST API, share the loaded project. Closing one saves it, and that can come in the middle of an edit in the other one, on another thread.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ClosingASecondWindow_DoesNotBreakASaveOfTheFirst(bool secondOneSaves)
    {
        using var first = _factory.GetFwDataMiniLcmApi(_project, true);
        var second = _factory.GetFwDataMiniLcmApi(_project, secondOneSaves);
        var id = await SaveNewEntry(first, "before");
        (await second.GetEntry(id)).Should().NotBeNull();
        using var isEditing = new ManualResetEventSlim();
        var close = Task.Factory.StartNew(() =>
        {
            isEditing.Wait();
            second.Dispose();
        }, TaskCreationOptions.LongRunning);

        var edit = Task.Factory.StartNew(() => first.Cache.DoUsingNewOrCurrentUOW("Update", "Revert", () =>
        {
            var entry = first.EntriesRepository.GetObject(id);
            entry.LexemeFormOA.Form.set_String(first.Cache.DefaultVernWs, "after");
            isEditing.Set();
            // Long enough for a close that doesn't wait
            close.Wait(500).Should().Be(!secondOneSaves, "only a save has to wait for this edit");
        }), TaskCreationOptions.LongRunning);

        await edit;
        await close;
        first.Save();
        (await first.GetEntry(id))!.LexemeForm["en"].Should().Be("after");
        await _factory.CloseSavedProjectAsync(_project);
        (await File.ReadAllTextAsync(_project.FilePath)).Should().Contain("after");
    }

    [Fact]
    public async Task CloseSavedProject_HasWrittenTheFileWhenItReturns()
    {
        var api = _factory.GetFwDataMiniLcmApi(_project, false);
        var lcmCache = api.Cache;
        var id = await SaveNewEntry(api, "saved");

        await _factory.CloseSavedProjectAsync(_project);

        lcmCache.IsDisposed.Should().BeTrue();
        (await File.ReadAllTextAsync(_project.FilePath)).Should().Contain(id.ToString());
    }

    [Fact]
    public async Task CloseSavedProject_ThrowsWhenTheFileCantBeWritten()
    {
        var api = _factory.GetFwDataMiniLcmApi(_project, false);
        Directory.CreateDirectory(SaveBlocker);
        var id = await SaveNewEntry(api, "lost");

        var act = () => _factory.CloseSavedProjectAsync(_project);

        await act.Should().ThrowAsync<FwDataSaveException>();
        (await File.ReadAllTextAsync(_project.FilePath)).Should().NotContain(id.ToString());
    }

    /// <summary>The edit was answered by then. When a window closes, or the app quits, nobody waits for an answer at all</summary>
    [Theory]
    [InlineData("edit")]
    [InlineData("the window closes")]
    [InlineData("the app quits")]
    public async Task TheUserHearsOfAFailedSave(string savedWhen)
    {
        using var api = _factory.GetFwDataMiniLcmApi(_project, true);
        await SaveNewEntry(api, "saved");
        await _factory.CloseSavedProjectAsync(_project);
        _listener.NotSaved.Should().BeEmpty();
        var window = _factory.GetFwDataMiniLcmApi(_project, true);
        Directory.CreateDirectory(SaveBlocker);
        await window.CreateEntry(new Entry { LexemeForm = { { "en", "lost" } } });

        if (savedWhen == "edit") window.Save();
        else if (savedWhen == "the window closes") window.Dispose();
        else
        {
            // As the app does after each edit. The file isn't written by then
            window.Save();
            await _factory.StopAsync(default);
        }

        for (var i = 0; _listener.NotSaved.IsEmpty && i < 300; i++) await Task.Delay(100);
        _listener.NotSaved.Should().Equal(_project.Name);
    }

    /// <summary>The words are in the file by then</summary>
    [Fact]
    public async Task WhenOnlyTheWritingSystemsCantBeSaved_TheUserIsntToldThatChangesAreLost()
    {
        using var api = _factory.GetFwDataMiniLcmApi(_project, true);
        var id = await SaveNewEntry(api, "saved");
        BlockWritingSystemSave();

        await _factory.CloseProjectAsync(_project);

        (await File.ReadAllTextAsync(_project.FilePath)).Should().Contain(id.ToString());
        _listener.NotSaved.Should().BeEmpty();
    }

    /// <summary>What the message says: an edit that couldn't be saved isn't saved with a later one either, unless the project is closed and it is made again</summary>
    [Fact]
    public async Task WhenALaterSaveWorks_TheUserHeardOnce_AndTheFirstEditIsLost()
    {
        using var api = _factory.GetFwDataMiniLcmApi(_project, true);
        await SaveNewEntry(api, "first");
        await _factory.CloseSavedProjectAsync(_project);
        var window = _factory.GetFwDataMiniLcmApi(_project, true);
        Directory.CreateDirectory(SaveBlocker);
        var lost = await SaveNewEntry(window, "lost");
        await WaitForSaveError(window);
        Directory.Delete(SaveBlocker);
        var later = await SaveNewEntry(window, "later");
        await _factory.CloseProjectAsync(_project);

        var file = await File.ReadAllTextAsync(_project.FilePath);
        file.Should().Contain(later.ToString()).And.NotContain(lost.ToString());
        _listener.NotSaved.Should().ContainSingle();
    }

    [Fact]
    public async Task CloseSavedProject_ThrowsWhenSomeoneElseChangedTheFile()
    {
        var api = _factory.GetFwDataMiniLcmApi(_project, false);
        _ = api.Cache;
        File.SetLastWriteTimeUtc(_project.FilePath, DateTime.UtcNow.AddMinutes(1));
        await SaveNewEntry(api, "lost");

        var act = () => _factory.CloseSavedProjectAsync(_project);

        await act.Should().ThrowAsync<FwDataSaveException>();
    }

    [Fact]
    public async Task CloseSavedProject_ThrowsWhenOnlyAnEarlierSaveFailed()
    {
        // liblcm doesn't write the changes of a failed save again, so a later save that works doesn't make up for it
        var api = _factory.GetFwDataMiniLcmApi(_project, false);
        Directory.CreateDirectory(SaveBlocker);
        var lost = await SaveNewEntry(api, "lost");
        await WaitForSaveError(api);
        Directory.Delete(SaveBlocker);
        var saved = await SaveNewEntry(api, "saved");

        var act = () => _factory.CloseSavedProjectAsync(_project);

        await act.Should().ThrowAsync<FwDataSaveException>();
        (await File.ReadAllTextAsync(_project.FilePath)).Should().Contain(saved.ToString()).And.NotContain(lost.ToString());
    }

    [Fact]
    public async Task CloseSavedProject_FinishesClosingWhenTheWritingSystemsCantBeSaved()
    {
        var api = _factory.GetFwDataMiniLcmApi(_project, false);
        var lcmCache = api.Cache;
        BlockWritingSystemSave();
        var id = await SaveNewEntry(api, "saved");

        var act = () => _factory.CloseSavedProjectAsync(_project);

        await act.Should().ThrowAsync<FwDataSaveException>();
        lcmCache.IsDisposed.Should().BeTrue();
        File.Exists(_project.FilePath + ".lock").Should().BeFalse("FieldWorks can't open the project while it's locked");
        (await File.ReadAllTextAsync(_project.FilePath)).Should().Contain(id.ToString());
    }

    [Fact]
    public async Task CloseSavedProject_ReportsTheFailedSaveWhenTheWritingSystemsCantBeSavedEither()
    {
        var api = _factory.GetFwDataMiniLcmApi(_project, false);
        var ui = (LfLcmUi)api.Cache.ServiceLocator.GetInstance<ILcmUI>();
        BlockWritingSystemSave();
        Directory.CreateDirectory(SaveBlocker);
        await SaveNewEntry(api, "lost");
        await WaitForSaveError(api);
        var saveError = ui.SaveError!;

        var act = () => _factory.CloseSavedProjectAsync(_project);

        (await act.Should().ThrowAsync<FwDataSaveException>()).Which.Message.Should().Contain(saveError);
    }

    [Fact]
    public async Task CloseSavedProject_ReportsASaveThatFailsWhileClosingRatherThanTheWritingSystems()
    {
        var api = _factory.GetFwDataMiniLcmApi(_project, false);
        _ = api.Cache;
        BlockWritingSystemSave();
        Directory.CreateDirectory(SaveBlocker);
        // Still queued when closing starts
        await SaveNewEntry(api, "lost");

        var act = () => _factory.CloseSavedProjectAsync(_project);

        (await act.Should().ThrowAsync<FwDataSaveException>()).Which.Message.Should().NotContain("writing systems");
    }

    [Fact]
    public async Task AfterAFailedSave_TheProjectLoadsAndSavesAgain()
    {
        Directory.CreateDirectory(SaveBlocker);
        var lost = await SaveNewEntry(_factory.GetFwDataMiniLcmApi(_project, false), "lost");
        await FluentActions.Awaiting(() => _factory.CloseSavedProjectAsync(_project)).Should().ThrowAsync<FwDataSaveException>();
        Directory.Delete(SaveBlocker);

        var api = _factory.GetFwDataMiniLcmApi(_project, false);
        (await api.GetEntry(lost)).Should().BeNull();
        var saved = await SaveNewEntry(api, "saved");
        await _factory.CloseSavedProjectAsync(_project);

        (await File.ReadAllTextAsync(_project.FilePath)).Should().Contain(saved.ToString());
    }

    [Fact]
    public async Task CloseSavedProject_ThrowsWhenTheProjectIsAlreadyClosed()
    {
        // Whoever closed it may have done so before the last changes were saved
        await SaveNewEntry(_factory.GetFwDataMiniLcmApi(_project, false), "saved");
        await _factory.CloseProjectAsync(_project);

        var act = () => _factory.CloseSavedProjectAsync(_project);

        await act.Should().ThrowAsync<FwDataSaveException>();
    }

    private sealed record Stopping(CancellationToken ApplicationStopping) : IHostApplicationLifetime
    {
        public CancellationToken ApplicationStarted => CancellationToken.None;
        public CancellationToken ApplicationStopped => CancellationToken.None;
        public void StopApplication() { }
    }

    [Fact]
    public async Task CloseSavedProject_AlsoClosesWhileShuttingDown()
    {
        // Told to stop, but the projects are closed after the syncs have ended. Then none can be opened any more
        using var stopping = new CancellationTokenSource();
        using var factory = ActivatorUtilities.CreateInstance<FwDataFactory>(_services,
            new Stopping(stopping.Token));
        await stopping.CancelAsync();
        var api = factory.GetFwDataMiniLcmApi(_project, false);
        var lcmCache = api.Cache;
        var id = await SaveNewEntry(api, "saved");

        await factory.CloseSavedProjectAsync(_project);

        lcmCache.IsDisposed.Should().BeTrue();
        (await File.ReadAllTextAsync(_project.FilePath)).Should().Contain(id.ToString());
    }

    [Fact]
    public async Task CloseProject_DoesNotThrowWhenTheFileCantBeWritten()
    {
        // The desktop app closes a project this way before it opens FieldWorks
        var api = _factory.GetFwDataMiniLcmApi(_project, false);
        Directory.CreateDirectory(SaveBlocker);
        var lcmCache = api.Cache;
        await SaveNewEntry(api, "lost");

        await _factory.CloseProjectAsync(_project);

        lcmCache.IsDisposed.Should().BeTrue();
    }

    [Fact]
    public async Task CloseSavedProject_ThrowsWhenAConflictingSaveDroppedTheChanges()
    {
        var api = _factory.GetFwDataMiniLcmApi(_project, false);
        api.Cache.ServiceLocator.GetInstance<ILcmUI>().ConflictingSave();

        var act = () => _factory.CloseSavedProjectAsync(_project);

        await act.Should().ThrowAsync<FwDataSaveException>();
    }

    [Fact]
    public async Task CloseSavedProject_IgnoresErrorsThatAreNotAboutSaving()
    {
        var api = _factory.GetFwDataMiniLcmApi(_project, false);
        api.Cache.ServiceLocator.GetInstance<ILcmUI>().DisplayMessage(MessageType.Error, "Bad data", "Error", null!);

        await _factory.CloseSavedProjectAsync(_project);
    }
}
