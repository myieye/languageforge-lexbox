using System.Xml.Linq;
using FwDataMiniLcmBridge;
using FwDataMiniLcmBridge.LcmUtils;
using FwLiteProjectSync.Tests.Fixtures;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using MiniLcm;
using MiniLcm.Models;
using MiniLcm.SyncHelpers;
using SIL.LCModel;
using SIL.LCModel.Infrastructure;

namespace FwLiteProjectSync.Tests;

public class AudioWritingSystemSyncTests : IAsyncLifetime
{
    private readonly SyncFixture _fixture = SyncFixture.Create("audio-ws-" + Guid.NewGuid().ToString("N")[..8]);
    private ProjectSnapshotService Snapshots => _fixture.Services.GetRequiredService<ProjectSnapshotService>();
    private readonly Guid _entryId = Guid.NewGuid();

    public async Task InitializeAsync()
    {
        await _fixture.InitializeAsync();
        await _fixture.FwDataApi.CreateWritingSystem(new()
        {
            Id = Guid.NewGuid(), Type = WritingSystemType.Vernacular, WsId = "qaa-x-abc", Name = "Unlisted", Abbreviation = "Unl", Font = "Arial",
        });
        // FwData ignores the font of a new written one
        foreach (var ws in (await _fixture.FwDataApi.GetWritingSystems()).Vernacular)
        {
            var after = ws.Copy();
            after.Font = "Andika";
            await _fixture.FwDataApi.UpdateWritingSystem(ws, after, null);
        }
        await _fixture.FwDataApi.CreateEntry(new() { Id = _entryId, LexemeForm = { ["en"] = "apple" } });
        await _fixture.SyncService.Import(_fixture.CrdtApi, _fixture.FwDataApi);
        await RegenerateSnapshot();
    }

    public Task DisposeAsync() => _fixture.DisposeAsync();

    private Task RegenerateSnapshot() =>
        Snapshots.RegenerateProjectSnapshot(_fixture.CrdtApi, _fixture.FwDataApi.Project, keepBackup: false);

    private async Task<(int Crdt, int FwData)> Sync()
    {
        var snapshot = await Snapshots.GetProjectSnapshot(_fixture.FwDataApi.Project)
            ?? throw new InvalidOperationException("Expected snapshot to exist");
        var result = await _fixture.SyncService.Sync(_fixture.CrdtApi, _fixture.FwDataApi, snapshot);
        await RegenerateSnapshot();
        return (result.CrdtChanges, result.FwdataChanges);
    }

    private async Task AssertSameWritingSystems(params string[] audioIds)
    {
        var crdt = (await _fixture.CrdtApi.GetWritingSystems()).Vernacular;
        var fwData = (await _fixture.FwDataApi.GetWritingSystems()).Vernacular;
        // Only the sorting of texts is synced
        foreach (var ws in crdt.Concat(fwData).Where(ws => ws.IsAudio)) (ws.IcuCollationRules, ws.SystemCollationLocale) = (null, null);
        crdt.Should().BeEquivalentTo(fwData, options => options.WithStrictOrdering().Excluding(ws => ws.Order).Excluding(ws => ws.Exemplars));
        crdt.Where(ws => ws.IsAudio).Select(ws => ws.WsId.Code).Should().Equal(audioIds);
    }

    [Theory]
    [InlineData("en-Zxxx-x-audio")]
    [InlineData("qaa-Zxxx-x-abc-audio")]
    public async Task TurnedOnInFwLite_ArrivesCompleteAndSettles(string audioId)
    {
        await _fixture.CrdtApi.TurnOnAudio(audioId);

        (await Sync()).Should().Be((0, 1));
        await AssertSameWritingSystems(audioId);
        (await Sync()).Should().Be((0, 0));
        await AssertSameWritingSystems(audioId);
    }

    [Theory]
    [InlineData("en-Zxxx-x-audio")]
    [InlineData("qaa-Zxxx-x-abc-audio")]
    public async Task TurnedOnInFieldWorks_ArrivesCompleteAndSettles(string audioId)
    {
        await _fixture.FwDataApi.TurnOnAudio(audioId);

        (await Sync()).Should().Be((1, 0));
        await AssertSameWritingSystems(audioId);
        (await Sync()).Should().Be((0, 0));
    }

    [Fact]
    public async Task TurnedOnOnBothSides_IsOneWritingSystem()
    {
        await _fixture.FwDataApi.TurnOnAudio("en-Zxxx-x-audio");
        var lite = (await _fixture.CrdtApi.TurnOnAudio("en-Zxxx-x-audio")).Copy();
        var renamed = lite.Copy();
        renamed.Abbreviation = "Lite";
        await _fixture.CrdtApi.UpdateWritingSystem(lite, renamed);

        await Sync();
        await AssertSameWritingSystems("en-Zxxx-x-audio");
        (await Sync()).Should().Be((0, 0));
    }

    [Fact]
    public async Task TurnedOnOnBothSides_KeepsTheOrderOfFieldWorks()
    {
        var audio = AudioWritingSystems.FindMissing(await _fixture.FwDataApi.GetWritingSystems()).First();
        await _fixture.FwDataApi.CreateWritingSystem(audio, new BetweenPosition<WritingSystemId?>("en", "qaa-x-abc"));
        await _fixture.CrdtApi.TurnOnAudio(audio.WsId);

        await Sync();

        (await _fixture.FwDataApi.GetWritingSystems()).Vernacular.Select(ws => ws.WsId.Code)
            .Should().Equal("en", "en-Zxxx-x-audio", "qaa-x-abc");
        await AssertSameWritingSystems("en-Zxxx-x-audio");
        (await Sync()).Should().Be((0, 0));
    }

    [Theory]
    [InlineData(true)] // hidden in the vernacular list
    [InlineData(false)] // only in the analysis list
    public async Task FieldWorksKeepsTheAbbreviationItAlreadyHas(bool hidden)
    {
        var fwAudio = AudioWritingSystems.FindMissing(await _fixture.FwDataApi.GetWritingSystems()).First();
        fwAudio.Abbreviation = "Own";
        if (!hidden) fwAudio.Type = WritingSystemType.Analysis;
        await _fixture.FwDataApi.CreateWritingSystem(fwAudio);
        if (hidden) HideAudio();
        await _fixture.CrdtApi.TurnOnAudio(fwAudio.WsId);

        await Sync();
        (await _fixture.FwDataApi.GetWritingSystem(fwAudio.WsId, WritingSystemType.Vernacular))!.Abbreviation.Should().Be("Own");
        await Sync();
        await AssertSameWritingSystems("en-Zxxx-x-audio");
    }

    private void HideAudio()
    {
        var container = _fixture.FwDataApi.Cache.ServiceLocator.WritingSystems;
        UndoableUnitOfWorkHelper.DoUsingNewOrCurrentUOW("Hide", "Show", _fixture.FwDataApi.Cache.ActionHandlerAccessor, () =>
            container.CurrentVernacularWritingSystems.Remove(container.CurrentVernacularWritingSystems.Single(ws => ws.IsVoice)));
    }

    [Fact]
    public async Task HiddenInFieldWorks_IsShownAgain()
    {
        await _fixture.FwDataApi.TurnOnAudio("en-Zxxx-x-audio");
        var container = _fixture.FwDataApi.Cache.ServiceLocator.WritingSystems;
        HideAudio();
        await _fixture.CrdtApi.TurnOnAudio("en-Zxxx-x-audio");

        await Sync();
        await AssertSameWritingSystems("en-Zxxx-x-audio");
        container.VernacularWritingSystems.Count(ws => ws.IsVoice).Should().Be(1);
        (await Sync()).Should().Be((0, 0));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)] // removed from FieldWorks' full list too
    public async Task DefaultNoLongerShownInFieldWorks_DoesNotBecomeTheDefaultAgain(bool onlyHidden)
    {
        var cache = _fixture.FwDataApi.Cache;
        var container = cache.ServiceLocator.WritingSystems;
        UndoableUnitOfWorkHelper.DoUsingNewOrCurrentUOW("Hide", "Show", cache.ActionHandlerAccessor, () =>
        {
            var english = container.DefaultVernacularWritingSystem;
            container.CurrentVernacularWritingSystems.Remove(english);
            if (!onlyHidden) container.VernacularWritingSystems.Remove(english);
        });

        await Sync();
        cache.LangProject.CurVernWss.Should().Be(onlyHidden ? "qaa-x-abc" : "qaa-x-abc en");
        (await _fixture.CrdtApi.GetWritingSystems()).Vernacular.Select(ws => ws.WsId.Code).Should().Equal("qaa-x-abc", "en");
        (await Sync()).Should().Be((0, 0));
    }

    /// <summary>The same for the languages of glosses</summary>
    [Fact]
    public async Task HiddenAnalysisDefaultInFieldWorks_DoesNotBecomeTheDefault()
    {
        await _fixture.FwDataApi.CreateWritingSystem(new() { Id = Guid.NewGuid(), Type = WritingSystemType.Analysis, WsId = "fr", Name = "French", Abbreviation = "Fr", Font = "Arial" });
        await Sync();
        var cache = _fixture.FwDataApi.Cache;
        var container = cache.ServiceLocator.WritingSystems;
        UndoableUnitOfWorkHelper.DoUsingNewOrCurrentUOW("Hide", "Show", cache.ActionHandlerAccessor,
            () => container.CurrentAnalysisWritingSystems.Remove(container.DefaultAnalysisWritingSystem));

        (await Sync()).Crdt.Should().BePositive("the order changed");

        cache.LangProject.CurAnalysisWss.Should().Be("fr");
        (await _fixture.CrdtApi.GetWritingSystems()).Analysis[0].WsId.Code.Should().Be("fr");
        (await Sync()).Should().Be((0, 0));
    }

    [Fact]
    public async Task HiddenDefaultInFieldWorks_DoesNotBecomeTheDefault_WithSeveralOtherLanguages()
    {
        await _fixture.FwDataApi.CreateWritingSystem(new()
        {
            Id = Guid.NewGuid(), Type = WritingSystemType.Vernacular, WsId = "fr", Name = "French", Abbreviation = "Fr", Font = "Arial",
        });
        await Sync();
        var cache = _fixture.FwDataApi.Cache;
        UndoableUnitOfWorkHelper.DoUsingNewOrCurrentUOW("Hide", "Show", cache.ActionHandlerAccessor, () =>
        {
            var container = cache.ServiceLocator.WritingSystems;
            container.CurrentVernacularWritingSystems.Remove(container.DefaultVernacularWritingSystem);
        });
        var shown = cache.LangProject.CurVernWss.Split(' ');
        shown.Should().HaveCount(2);

        await Sync();

        (await _fixture.FwDataApi.GetWritingSystems()).Vernacular[0].WsId.Code.Should().Be(shown[0]);
        (await _fixture.CrdtApi.GetWritingSystems()).Vernacular[0].WsId.Code.Should().Be(shown[0]);
        (await Sync()).Should().Be((0, 0));
    }

    [Fact]
    public async Task PrivateLanguage_KeepsItsDetailsInASavedFieldWorksProject()
    {
        var folder = "audio-ws-saved-" + Guid.NewGuid().ToString("N")[..8];
        await using var services = new ServiceCollection().AddSyncServices(folder, mockFwProjectLoader: false).BuildServiceProvider();
        var project = new FwDataProject("saved", services.GetRequiredService<IOptions<FwDataBridgeConfig>>().Value.ProjectsFolder);
        Directory.CreateDirectory(project.ProjectsPath);
        services.GetRequiredService<IProjectLoader>().NewProject(project, "en", "en").Dispose();
        var factory = services.GetRequiredService<FwDataFactory>();
        WritingSystem created;
        using (var api = factory.GetFwDataMiniLcmApi(project, false))
        {
            await api.CreateWritingSystem(new()
            {
                Id = Guid.NewGuid(), Type = WritingSystemType.Vernacular, WsId = "qaa-x-abc", Name = "Unlisted", Abbreviation = "Unl", Font = "Arial",
            });
            created = await api.TurnOnAudio("qaa-Zxxx-x-abc-audio");
            api.Save();
        }
        await factory.CloseProjectAsync(project);

        using var reopened = factory.GetFwDataMiniLcmApi(project, false);
        var audio = (await reopened.GetWritingSystems()).Vernacular.Single(ws => ws.IsAudio);
        audio.Name.Should().Be("Unlisted");
        audio.Should().BeEquivalentTo(created, options => options.Excluding(ws => ws.Order));
        reopened.Cache.ServiceLocator.WritingSystems.CurrentVernacularWritingSystems.Single(ws => ws.IsVoice)
            .DisplayLabel.Should().Contain("Unlisted");
    }

    [Fact]
    public async Task ASavedProject_OnlyGainsTheAudioWritingSystem()
    {
        var folder = "audio-ws-files-" + Guid.NewGuid().ToString("N")[..8];
        await using var services = new ServiceCollection().AddSyncServices(folder, mockFwProjectLoader: false).BuildServiceProvider();
        var project = new FwDataProject("files", services.GetRequiredService<IOptions<FwDataBridgeConfig>>().Value.ProjectsFolder);
        Directory.CreateDirectory(project.ProjectsPath);
        services.GetRequiredService<IProjectLoader>().NewProject(project, "en", "en").Dispose();
        var factory = services.GetRequiredService<FwDataFactory>();
        async Task Edit(Func<IMiniLcmApi, Task> edit)
        {
            using (var api = factory.GetFwDataMiniLcmApi(project, false))
            {
                await edit(api);
                api.Save();
            }
            await factory.CloseProjectAsync(project);
        }
        await Edit(api => api.CreateWritingSystem(new()
        {
            Id = Guid.NewGuid(), Type = WritingSystemType.Vernacular, WsId = "fr", Name = "French", Abbreviation = "Fr", Font = "",
        }));
        var before = ReadProject();

        await Edit(api => api.TurnOnAudio("en-Zxxx-x-audio"));

        var after = ReadProject();
        after.WritingSystemFiles.Keys.Should().BeEquivalentTo([.. before.WritingSystemFiles.Keys, "en-Zxxx-x-audio.ldml"]);
        after.WritingSystemFiles.Remove("en-Zxxx-x-audio.ldml");
        after.WritingSystemFiles.Should().BeEquivalentTo(before.WritingSystemFiles);
        after.Lists.Should().Equal(before.Lists.Select(list => list.Replace("VernWss: en fr", "VernWss: en en-Zxxx-x-audio fr")));
        before.Lists.Should().Contain("CurVernWss: en fr").And.HaveCount(4);
        after.Others.Should().Be(before.Others);

        (string[] Lists, string Others, Dictionary<string, string> WritingSystemFiles) ReadProject()
        {
            var xml = XDocument.Load(project.FilePath);
            var lists = xml.Descendants()
                .Where(e => e.Name.LocalName is "VernWss" or "CurVernWss" or "AnalysisWss" or "CurAnalysisWss").ToArray();
            string[] values = [.. lists.Select(e => $"{e.Name.LocalName}: {e.Value.Trim()}")];
            foreach (var list in lists) list.Remove();
            foreach (var modified in xml.Descendants("DateModified").ToArray()) modified.Remove();
            return (values, string.Join('\n', xml.Root!.Elements().Select(e => e.ToString()).Order()),
                Directory.GetFiles(Path.Combine(Path.GetDirectoryName(project.FilePath)!, "WritingSystemStore"), "*.ldml")
                    .ToDictionary(file => Path.GetFileName(file), File.ReadAllText));
        }
    }

    [Fact]
    public async Task ASync_SavesNewAndChangedWritingSystemsBeforeTheProjectIsClosed()
    {
        // The server sends the files while the project is still open. Without its own file, FieldWorks makes up a writing system for the code.
        var fixture = SyncFixture.Create("audio-ws-open-" + Guid.NewGuid().ToString("N")[..8], mockFwProjectLoader: false);
        await fixture.InitializeAsync();
        try
        {
            await fixture.SyncService.Import(fixture.CrdtApi, fixture.FwDataApi);
            var snapshot = await fixture.RegenerateAndGetSnapshot();
            await fixture.CrdtApi.TurnOnAudio("en-Zxxx-x-audio");
            var english = (await fixture.CrdtApi.GetWritingSystem("en", WritingSystemType.Vernacular))!;
            var renamed = english.Copy();
            renamed.Abbreviation = "Renamed";
            await fixture.CrdtApi.UpdateWritingSystem(english, renamed);

            await fixture.SyncService.Sync(fixture.CrdtApi, fixture.FwDataApi, snapshot);

            var file = fixture.FwDataApi.Project.FilePath;
            var folder = Path.GetDirectoryName(file)!;
            var whileOpen = ReadAll(folder);
            whileOpen.Should().ContainKey("en-Zxxx-x-audio.ldml");
            whileOpen["LexiconSettings.plsx"].Should().Contain("Renamed");
            await fixture.Services.GetRequiredService<FwDataFactory>().CloseProjectAsync(fixture.FwDataApi.Project);
            ReadAll(folder).Should().BeEquivalentTo(whileOpen);
            File.ReadAllText(file).Should().Contain("<Uni>en en-Zxxx-x-audio</Uni>");
        }
        finally
        {
            await fixture.DisposeAsync();
        }

        static Dictionary<string, string> ReadAll(string folder) =>
            Directory.GetFiles(folder, "*", SearchOption.AllDirectories).Where(path => Path.GetExtension(path) is ".ldml" or ".plsx")
                .ToDictionary(path => Path.GetFileName(path), File.ReadAllText);
    }
}
