using FwDataMiniLcmBridge;
using FwDataMiniLcmBridge.Api;
using FwDataMiniLcmBridge.Media;
using FwLiteProjectSync.Tests.Fixtures;
using LcmCrdt;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using MiniLcm;
using MiniLcm.Models;
using MiniLcm.SyncHelpers;
using SIL.LCModel;
using SIL.LCModel.DomainServices;
using SIL.LCModel.Infrastructure;

namespace FwLiteProjectSync.Tests;

/// <summary>
/// Adding audio in a project where FieldWorks hides writing systems. On real files, which are saved and read again before every sync.
/// </summary>
public class HiddenWritingSystemSyncTests : IAsyncLifetime
{
    private const string Audio = "en-Zxxx-x-audio";
    private readonly SyncFixture _fixture = SyncFixture.Create("ws-hidden-" + Guid.NewGuid().ToString("N")[..8], mockFwProjectLoader: false);
    private readonly Guid _entryId = Guid.NewGuid();
    private ILangProject LangProject => _fixture.FwDataApi.Cache.LangProject;

    public async Task InitializeAsync()
    {
        // Recordings need an absolute path
        var config = _fixture.Services.GetRequiredService<IOptions<FwDataBridgeConfig>>().Value;
        config.ProjectsFolder = Path.GetFullPath(config.ProjectsFolder);
        await _fixture.InitializeAsync();
        await _fixture.FwDataApi.CreateWritingSystem(new()
        {
            Id = Guid.NewGuid(), Type = WritingSystemType.Vernacular, WsId = "fr", Name = "French", Abbreviation = "Fr", Font = "",
        });
        await _fixture.FwDataApi.CreateEntry(new() { Id = _entryId, LexemeForm = { ["en"] = "apple", ["fr"] = "pomme" } });
    }

    public Task DisposeAsync() => _fixture.DisposeAsync();

    private async Task Import()
    {
        await ReopenFieldWorks();
        await _fixture.SyncService.Import(_fixture.CrdtApi, _fixture.FwDataApi);
        await _fixture.RegenerateAndGetSnapshot();
    }

    private async Task<(int Crdt, int FwData)> Sync()
    {
        await ReopenFieldWorks();
        var snapshot = await _fixture.Services.GetRequiredService<ProjectSnapshotService>().GetProjectSnapshot(_fixture.FwDataApi.Project);
        var result = await _fixture.SyncService.Sync(_fixture.CrdtApi, _fixture.FwDataApi, snapshot!);
        await _fixture.RegenerateAndGetSnapshot();
        await ReopenFieldWorks();
        return (result.CrdtChanges, result.FwdataChanges);
    }

    private async Task ReopenFieldWorks()
    {
        var project = _fixture.FwDataApi.Project;
        var factory = _fixture.Services.GetRequiredService<FwDataFactory>();
        _fixture.FwDataApi.Save();
        await factory.CloseProjectAsync(project);
        _fixture.FwDataApi = factory.GetFwDataMiniLcmApi(project, false);
    }

    private void InFieldWorks(Action<LcmCache> change)
    {
        var cache = _fixture.FwDataApi.Cache;
        NonUndoableUnitOfWorkHelper.Do(cache.ActionHandlerAccessor, () => change(cache));
    }

    private void Hide(string code) => InFieldWorks(cache =>
        cache.ServiceLocator.WritingSystems.CurrentVernacularWritingSystems.Remove(cache.ServiceLocator.WritingSystemManager.Get(code)));

    private async Task Record()
    {
        // The sync leaves out a recording without a file
        var cache = _fixture.FwDataApi.Cache;
        var path = Path.Combine(cache.LangProject.LinkedFilesRootDir, FwDataMiniLcmApi.AudioVisualFolder, "apple.wav");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        await File.WriteAllTextAsync(path, "recording");
        var before = (await _fixture.CrdtApi.GetEntry(_entryId))!;
        var after = before.Copy();
        after.LexemeForm[Audio] = _fixture.Services.GetRequiredService<IMediaAdapter>().MediaUriFromPath(path, cache).ToString();
        await _fixture.CrdtApi.UpdateEntry(before, after);
    }

    private async Task<string> Recording(IMiniLcmApi api) => (await api.GetEntry(_entryId))!.LexemeForm[Audio];

    [Fact]
    public async Task AWritingSystemThatWasAlreadyHidden_StaysHiddenWhenAudioIsAdded()
    {
        Hide("fr");
        await Import();
        await _fixture.CrdtApi.TurnOnAudio(Audio);

        (await Sync()).Should().Be((0, 1));
        (await Sync()).Should().Be((0, 0));

        (LangProject.VernWss, LangProject.CurVernWss).Should().Be(($"en {Audio} fr", $"en {Audio}"));
        (await _fixture.FwDataApi.GetEntry(_entryId))!.LexemeForm["fr"].Should().Be("pomme");
    }

    [Fact]
    public async Task AWritingSystemThatIsHiddenAfterASync_StaysHiddenAndItsTextsAreStillSynced()
    {
        await Import();
        Hide("fr");

        (await Sync()).Should().Be((0, 0));
        LangProject.CurVernWss.Should().Be("en");
        (await _fixture.CrdtApi.GetEntry(_entryId))!.LexemeForm["fr"].Should().Be("pomme");

        var before = (await _fixture.CrdtApi.GetEntry(_entryId))!;
        var after = before.Copy();
        after.LexemeForm["fr"] = "pommes";
        await _fixture.CrdtApi.UpdateEntry(before, after);
        (await Sync()).Should().Be((0, 1));
        (await Sync()).Should().Be((0, 0));

        (LangProject.VernWss, LangProject.CurVernWss).Should().Be(("en fr", "en"));
        (await _fixture.FwDataApi.GetEntry(_entryId))!.LexemeForm["fr"].Should().Be("pommes");
        (await _fixture.CrdtApi.GetWritingSystems()).Vernacular.Select(ws => ws.WsId.Code).Should().Equal("en", "fr");

        InFieldWorks(cache => cache.ServiceLocator.WritingSystems.AddToCurrentVernacularWritingSystems(cache.ServiceLocator.WritingSystemManager.Get("fr")));
        (await Sync()).Should().Be((0, 0));
        LangProject.CurVernWss.Should().Be("en fr");
    }

    [Fact]
    public async Task AudioThatIsHiddenAfterASync_StaysHiddenAndKeepsItsRecordings()
    {
        await Import();
        await _fixture.CrdtApi.TurnOnAudio(Audio);
        await Sync();
        await Record();
        var recording = await Recording(_fixture.CrdtApi);
        await Sync();
        Hide(Audio);

        await Sync();
        (await Sync()).Should().Be((0, 0));

        LangProject.CurVernWss.Should().Be("en fr");
        (await Recording(_fixture.CrdtApi)).Should().Be(recording);
        (await Recording(_fixture.FwDataApi)).Should().Be(recording);
        File.ReadAllText(_fixture.FwDataApi.Project.FilePath).Should().Contain($"<AUni ws=\"{Audio}\">apple.wav</AUni>");
    }

    [Fact]
    public async Task AudioThatIsDeletedInFieldWorks_ComesBackEmpty()
    {
        await Import();
        await _fixture.CrdtApi.TurnOnAudio(Audio);
        await Record();
        await Sync();
        (await Recording(_fixture.FwDataApi)).Should().NotBeNullOrEmpty();
        InFieldWorks(cache => WritingSystemServices.DeleteWritingSystem(cache, cache.ServiceLocator.WritingSystemManager.Get(Audio)));

        await Sync();
        (await Sync()).Should().Be((0, 0));

        LangProject.CurVernWss.Should().Be($"en {Audio} fr");
        (await Recording(_fixture.CrdtApi)).Should().BeEmpty();
        (await _fixture.CrdtApi.GetEntry(_entryId))!.LexemeForm["en"].Should().Be("apple");
    }
}
