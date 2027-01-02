using System.Text.Json;
using System.Xml.Linq;
using FwDataMiniLcmBridge;
using FwDataMiniLcmBridge.Api;
using FwLiteProjectSync.Tests.Fixtures;
using FwLiteShared.Analytics;
using LcmCrdt;
using Microsoft.Extensions.DependencyInjection;
using MiniLcm;
using MiniLcm.Exceptions;
using MiniLcm.Models;
using MiniLcm.Wrappers;
using SIL.LCModel.Infrastructure;
using SIL.WritingSystems;

namespace FwLiteProjectSync.Tests;

/// <summary>FieldWorks changes the capitals of a code when it reads its files, so these tests use real ones.</summary>
public class WritingSystemCodeSyncTests : IAsyncLifetime
{
    private readonly SyncFixture _fixture = SyncFixture.Create("ws-code-" + Guid.NewGuid().ToString("N")[..8], mockFwProjectLoader: false);

    public async Task InitializeAsync()
    {
        await _fixture.InitializeAsync();
        await _fixture.SyncService.Import(_fixture.CrdtApi, _fixture.FwDataApi);
        await _fixture.RegenerateAndGetSnapshot();
    }

    public Task DisposeAsync() => _fixture.DisposeAsync();

    private static WritingSystem Create(string wsId, string abbreviation, WritingSystemType type = WritingSystemType.Vernacular) => new()
    {
        Id = Guid.NewGuid(), Type = type, WsId = wsId, Name = "Name", Abbreviation = abbreviation, Font = "Charis SIL",
    };

    private Task<ProjectSnapshot?> GetSnapshot() =>
        _fixture.Services.GetRequiredService<ProjectSnapshotService>().GetProjectSnapshot(_fixture.FwDataApi.Project);

    private async Task Sync()
    {
        await _fixture.SyncService.Sync(_fixture.CrdtApi, _fixture.FwDataApi, (await GetSnapshot())!);
        await _fixture.RegenerateAndGetSnapshot();
    }

    /// <summary>The API that the app, the web API and plugins use.</summary>
    private IMiniLcmApi UserApi => _fixture.Services.GetRequiredService<MiniLcmApiUserFacingWrappers>().Apply(_fixture.CrdtApi, _fixture.CrdtApi.Project);

    [Theory]
    [InlineData(WritingSystemType.Vernacular)]
    [InlineData(WritingSystemType.Analysis)]
    public async Task FwLiteRefusesACodeThatOnlyDiffersInCapitals(WritingSystemType type)
    {
        await _fixture.CrdtApi.CreateWritingSystem(Create("pt-br", "First"));

        var create = () => UserApi.CreateWritingSystem(Create("pt-BR", "Second", type));

        await create.Should().ThrowAsync<DuplicateObjectException>();
    }

    [Fact]
    public async Task ACodeWithUnusualCapitals_IsTheSameInBothProjects()
    {
        var created = await UserApi.CreateWritingSystem(Create("PT-br", "New"));
        await UserApi.CreateWritingSystem(Create("pt-br", "New", WritingSystemType.Analysis));
        await _fixture.CrdtApi.CreateEntry(new() { LexemeForm = { ["en"] = "a", ["pt-BR"] = "text" } });

        await Sync();
        await ReopenFieldWorks();

        created.WsId.Code.Should().Be("pt-BR");
        (await _fixture.FwDataApi.GetWritingSystems()).Vernacular.Select(ws => ws.WsId.Code).Should().Equal("en", "pt-BR");
        var crdt = await _fixture.CrdtApi.GetWritingSystems();
        crdt.Vernacular.Concat(crdt.Analysis).Select(ws => ws.WsId.Code).Should().Equal("en", "pt-BR", "en", "pt-BR");
        File.ReadAllText(_fixture.FwDataApi.Project.FilePath).Should().Contain("<AUni ws=\"pt-BR\">text</AUni>");
    }

    /// <summary>Saves, and reads the files again.</summary>
    private async Task ReopenFieldWorks()
    {
        var project = _fixture.FwDataApi.Project;
        var factory = _fixture.Services.GetRequiredService<FwDataFactory>();
        _fixture.FwDataApi.Save();
        await factory.CloseProjectAsync(project);
        _fixture.FwDataApi = factory.GetFwDataMiniLcmApi(project, false);
    }

    private async Task<string> CrdtContent() => JsonSerializer.Serialize(await _fixture.CrdtApi.TakeProjectSnapshot());

    /// <summary>Versions before the check could create such projects.</summary>
    [Theory]
    [InlineData("pt-BR", "pt-br", WritingSystemType.Vernacular)]
    [InlineData("pt-BR", "pt-br", WritingSystemType.Analysis)]
    [InlineData("qaa-x-Cap", "qaa-x-cap", WritingSystemType.Vernacular)]
    [InlineData(null, "pt-br", WritingSystemType.Vernacular)]
    public async Task ACodeThatIsSpelledDifferently_StopsTheSyncBeforeItChangesAnything(string? fwCode, string liteCode, WritingSystemType liteType)
    {
        if (fwCode is not null) await _fixture.FwDataApi.CreateWritingSystem(Create(fwCode, "Fw"));
        // both sides have something to sync, before and after the writing systems
        await _fixture.FwDataApi.CreateWritingSystem(Create("de", "De"));
        await _fixture.FwDataApi.CreateEntry(new() { LexemeForm = { ["en"] = "b", [fwCode ?? "de"] = "from FieldWorks" } });
        await _fixture.CrdtApi.CreateWritingSystem(Create(liteCode, "Lite", liteType));
        await _fixture.CrdtApi.CreateWritingSystem(Create("es", "Es"));
        await _fixture.CrdtApi.CreateEntry(new() { LexemeForm = { ["en"] = "c", [liteCode] = "from Lite" } });
        await ReopenFieldWorks();
        var fwBefore = await File.ReadAllTextAsync(_fixture.FwDataApi.Project.FilePath);
        var crdtBefore = await CrdtContent();
        var snapshot = await GetSnapshot();

        for (var i = 0; i < 2; i++)
        {
            var sync = () => _fixture.SyncService.Sync(_fixture.CrdtApi, _fixture.FwDataApi, snapshot!, dryRun: i == 0);
            (await sync.Should().ThrowAsync<WritingSystemCodeException>()).WithMessage($"*'{liteCode}'*'{fwCode ?? "pt-BR"}'*changed nothing*");
        }

        await ReopenFieldWorks();
        (await File.ReadAllTextAsync(_fixture.FwDataApi.Project.FilePath)).Should().Be(fwBefore).And.Contain("from FieldWorks");
        (await CrdtContent()).Should().Be(crdtBefore).And.Contain("from Lite");
    }

    /// <summary>The text of a hidden writing system is still there, and FieldWorks finds it with other capitals too.</summary>
    [Fact]
    public async Task ACodeThatIsSpelledDifferently_StillStopsTheSync_WhenFieldWorksHidIt()
    {
        var entryId = (await _fixture.FwDataApi.CreateEntry(new() { LexemeForm = { ["en"] = "a" } })).Id;
        await Sync();
        // What versions before the check made of a pt-br from FW Lite
        await _fixture.CrdtApi.CreateWritingSystem(Create("pt-br", "Lite"));
        await _fixture.RegenerateAndGetSnapshot();
        await _fixture.FwDataApi.CreateWritingSystem(Create("pt-BR", "Fw"));
        await SetText(_fixture.FwDataApi, "pt-BR", "from FieldWorks");
        HideInFieldWorks("pt-BR");
        await ReopenFieldWorks();
        await SetText(_fixture.CrdtApi, "pt-br", "from Lite");

        await FluentActions.Awaiting(Sync).Should().ThrowAsync<WritingSystemCodeException>();

        (await _fixture.FwDataApi.GetEntry(entryId))!.LexemeForm["pt-BR"].Should().Be("from FieldWorks");

        async Task SetText(IMiniLcmApi api, string code, string text)
        {
            var before = (await api.GetEntry(entryId))!;
            var after = before.Copy();
            after.LexemeForm[code] = text;
            await api.UpdateEntry(before, after);
        }
    }

    /// <summary>Old projects can have a code that FieldWorks would shorten today, here to es.</summary>
    [Fact]
    public async Task AnOldCodeThatFieldWorksReplaced_DoesNotStopTheSync()
    {
        await _fixture.FwDataApi.CreateWritingSystem(Create("es", "Es"));
        var entryId = (await _fixture.FwDataApi.CreateEntry(new() { LexemeForm = { ["en"] = "a", ["es"] = "text" } })).Id;
        await EditFieldWorksFiles("es", "es-Latn");
        await Sync();
        (await _fixture.CrdtApi.GetWritingSystems()).Vernacular.Select(ws => ws.WsId.Code).Should().Equal("en", "es-Latn");
        (await _fixture.CrdtApi.GetEntry(entryId))!.LexemeForm["es-Latn"].Should().Be("text");

        await EditFieldWorksFiles("es-Latn", "es-x-new");
        for (var i = 0; i < 2; i++)
        {
            await Sync();
            await ReopenFieldWorks();

            (await _fixture.FwDataApi.GetWritingSystems()).Vernacular.Select(ws => ws.WsId.Code).Should().Equal("en", "es-x-new");
            foreach (var api in new IMiniLcmApi[] { _fixture.FwDataApi, _fixture.CrdtApi })
                (await api.GetEntry(entryId))!.LexemeForm.Values.Should().BeEquivalentTo(new Dictionary<WritingSystemId, string> { ["en"] = "a", ["es-x-new"] = "text" });
        }

        // Text that was typed in it meanwhile has no place in FieldWorks, and must not end up in another writing system there
        await _fixture.CrdtApi.CreateEntry(new() { LexemeForm = { ["en"] = "b", ["es-Latn"] = "typed later" } });
        (await FluentActions.Awaiting(Sync).Should().ThrowAsync<CreateObjectException>()).WithInnerException<NotFoundException>().WithMessage("*es-Latn*");
        File.ReadAllText(_fixture.FwDataApi.Project.FilePath).Should().NotContain("typed later");
    }

    /// <summary>Private codes have no usual capitals, so only FieldWorks' own lists tell.</summary>
    [Fact]
    public async Task APrivateCodeThatFieldWorksHidWithOtherCapitals_StopsTheSyncBeforeItChangesAnything()
    {
        await _fixture.FwDataApi.CreateWritingSystem(Create("qaa-x-Cap", "Fw"));
        HideInFieldWorks("qaa-x-Cap");
        await ReopenFieldWorks();
        await _fixture.FwDataApi.CreateEntry(new() { LexemeForm = { ["en"] = "from FieldWorks" } });
        await _fixture.CrdtApi.CreateWritingSystem(Create("qaa-x-cap", "Lite"));
        var crdtBefore = await CrdtContent();

        (await FluentActions.Awaiting(Sync).Should().ThrowAsync<WritingSystemCodeException>()).WithMessage("*'qaa-x-cap'*'qaa-x-Cap'*");

        (await CrdtContent()).Should().Be(crdtBefore);
    }

    [Fact]
    public async Task ACodeThatFieldWorksWouldShorten_StopsTheSync_WhenFieldWorksNeverHadIt()
    {
        await _fixture.CrdtApi.CreateWritingSystem(Create("es-Latn", "Lite"));

        (await FluentActions.Awaiting(Sync).Should().ThrowAsync<WritingSystemCodeException>()).WithMessage("*'es-Latn'*'es'*");
    }

    /// <summary>FieldWorks reads an old code from its settings file as it is, and only shortens it when it makes a new one.</summary>
    [Fact]
    public async Task ACodeThatFieldWorksWouldShorten_IsAdded_WhenItsSettingsAreInTheProject()
    {
        await _fixture.FwDataApi.CreateWritingSystem(Create("es", "Es"));
        await EditFieldWorksFiles("es", "es-Latn");
        RemoveInFieldWorks("es-Latn");
        await ReopenFieldWorks();
        (await _fixture.FwDataApi.GetWritingSystems()).Vernacular.Select(ws => ws.WsId.Code).Should().Equal("en");
        await _fixture.CrdtApi.CreateWritingSystem(Create("es-Latn", "Lite"));
        var entryId = (await _fixture.CrdtApi.CreateEntry(new() { LexemeForm = { ["en"] = "a", ["es-Latn"] = "text" } })).Id;

        await Sync();
        await ReopenFieldWorks();

        foreach (var api in new IMiniLcmApi[] { _fixture.FwDataApi, _fixture.CrdtApi })
        {
            (await api.GetWritingSystems()).Vernacular.Select(ws => ws.WsId.Code).Should().Equal("en", "es-Latn");
            (await api.GetEntry(entryId))!.LexemeForm["es-Latn"].Should().Be("text");
        }
        // FieldWorks' own settings for it only reach FW Lite with the second sync, as for any writing system added in FW Lite
        var fw = await Get(_fixture.FwDataApi);
        var second = await _fixture.SyncService.Sync(_fixture.CrdtApi, _fixture.FwDataApi, (await GetSnapshot())!);
        second.FwdataChanges.Should().Be(0);
        await _fixture.RegenerateAndGetSnapshot();
        foreach (var api in new IMiniLcmApi[] { _fixture.FwDataApi, _fixture.CrdtApi })
            (await Get(api)).Should().BeEquivalentTo(fw, options => options.Excluding(ws => ws.Id).Excluding(ws => ws.MaybeId).Excluding(ws => ws.Order)
                .Excluding(ws => ws.Exemplars)); // never synced
        var third = await _fixture.SyncService.Sync(_fixture.CrdtApi, _fixture.FwDataApi, (await GetSnapshot())!);
        (third.CrdtChanges, third.FwdataChanges).Should().Be((0, 0));

        static async Task<WritingSystem> Get(IMiniLcmApi api) => (await api.GetWritingSystem("es-Latn", WritingSystemType.Vernacular))!;
    }

    [Fact]
    public async Task ACodeThatIsSpelledDifferently_StillStopsTheSync_WhenOnlyItsSettingsAreInTheProject()
    {
        await _fixture.FwDataApi.CreateWritingSystem(Create("pt-BR", "Fw"));
        RemoveInFieldWorks("pt-BR");
        await ReopenFieldWorks();
        await _fixture.CrdtApi.CreateWritingSystem(Create("pt-br", "Lite"));

        (await FluentActions.Awaiting(Sync).Should().ThrowAsync<WritingSystemCodeException>()).WithMessage("*'pt-br'*'pt-BR'*");
    }

    [Fact]
    public async Task AnOrdinaryCodeThatFieldWorksRemoved_IsAddedBack()
    {
        await _fixture.FwDataApi.CreateWritingSystem(Create("de", "De"));
        await Sync();
        RemoveInFieldWorks("de");
        await ReopenFieldWorks();
        (await _fixture.FwDataApi.GetWritingSystems()).Vernacular.Select(ws => ws.WsId.Code).Should().Equal("en");

        await Sync();

        (await _fixture.FwDataApi.GetWritingSystems()).Vernacular.Select(ws => ws.WsId.Code).Should().Equal("en", "de");
    }

    [Fact]
    public async Task AnotherFont_IsTheOnlyDefaultInTheFile()
    {
        await _fixture.FwDataApi.CreateWritingSystem(Create("qaa-x-font", "Font"));
        await SetFont("Charis SIL");
        await SetFont("Andika");
        await ReopenFieldWorks();

        var file = XDocument.Load(Path.Combine(_fixture.FwDataApi.Project.ProjectFolder, "WritingSystemStore", "qaa-x-font.ldml"));
        file.Descendants().Where(e => e.Name.LocalName == "font").Select(e => (e.Attribute("name")!.Value, e.Attribute("types")?.Value))
            .Should().Equal(("Andika", "default"));

        Task SetFont(string font) =>
            _fixture.FwDataApi.UpdateWritingSystem("qaa-x-font", WritingSystemType.Vernacular, new UpdateObjectInput<WritingSystem>().Set(ws => ws.Font, font));
    }

    /// <summary>Renames a writing system in the files, as FieldWorks does when a user replaces one with another.</summary>
    private async Task EditFieldWorksFiles(string code, string newCode)
    {
        var project = _fixture.FwDataApi.Project;
        var factory = _fixture.Services.GetRequiredService<FwDataFactory>();
        _fixture.FwDataApi.Save();
        await factory.CloseProjectAsync(project);

        var file = await File.ReadAllTextAsync(project.FilePath);
        file = file.Replace($"ws=\"{code}\"", $"ws=\"{newCode}\"").Replace($"<Uni>en {code}</Uni>", $"<Uni>en {newCode}</Uni>");
        await File.WriteAllTextAsync(project.FilePath, file);
        var ldmls = Path.Combine(project.ProjectFolder, "WritingSystemStore");
        var ldml = XDocument.Load(Path.Combine(ldmls, $"{code}.ldml"));
        File.Delete(Path.Combine(ldmls, $"{code}.ldml"));
        var identity = ldml.Root!.Element("identity")!;
        identity.Elements().Where(e => e.Name.LocalName is "script" or "variant" or "special").Remove();
        identity.Element("language")!.SetAttributeValue("type", "es");
        if (newCode == "es-Latn") identity.Element("language")!.AddAfterSelf(new XElement("script", new XAttribute("type", "Latn")));
        else identity.Element("language")!.AddAfterSelf(new XElement("variant", new XAttribute("type", "x-new")));
        var newFile = Path.Combine(ldmls, $"{newCode}.ldml");
        ldml.Save(newFile);

        _fixture.FwDataApi = factory.GetFwDataMiniLcmApi(project, false);
        (await _fixture.FwDataApi.GetWritingSystems()).Vernacular.Select(ws => ws.WsId.Code).Should().Equal("en", newCode);
        // liblcm renames a file whose content has another code, and then looks for the code in the SLDR, online
        File.Exists(newFile).Should().BeTrue();
    }

    private void RemoveInFieldWorks(string code)
    {
        var cache = _fixture.FwDataApi.Cache;
        NonUndoableUnitOfWorkHelper.Do(cache.ActionHandlerAccessor, () =>
        {
            var all = cache.ServiceLocator.WritingSystems;
            var ws = all.VernacularWritingSystems.Single(ws => ws.Id == code);
            all.CurrentVernacularWritingSystems.Remove(ws);
            all.VernacularWritingSystems.Remove(ws);
        });
    }

    private void HideInFieldWorks(string code)
    {
        var cache = _fixture.FwDataApi.Cache;
        NonUndoableUnitOfWorkHelper.Do(cache.ActionHandlerAccessor, () =>
        {
            var current = cache.ServiceLocator.WritingSystems.CurrentVernacularWritingSystems;
            current.Remove(current.Single(ws => ws.Id == code));
        });
    }

    /// <summary>liblcm can't always make up for a missing file. Here it takes the listed es-Latn for es, and doesn't find es-Latn.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AWritingSystemWhoseFileIsMissing_StopsTheSyncBeforeItChangesAnything(bool hidden)
    {
        await _fixture.FwDataApi.CreateWritingSystem(Create("es", "Es"));
        var entryId = (await _fixture.FwDataApi.CreateEntry(new() { LexemeForm = { ["en"] = "a", ["es"] = "text" } })).Id;
        await EditFieldWorksFiles("es", "es-Latn");
        await Sync();
        await _fixture.CrdtApi.CreateEntry(new() { LexemeForm = { ["en"] = "from Lite" } });
        if (hidden) HideInFieldWorks("es-Latn");
        _fixture.FwDataApi.Save();
        var project = _fixture.FwDataApi.Project;
        var factory = _fixture.Services.GetRequiredService<FwDataFactory>();
        await factory.CloseProjectAsync(project);
        var file = Path.Combine(project.ProjectFolder, "WritingSystemStore", "es-Latn.ldml");
        File.Move(file, file + ".bad");
        _fixture.FwDataApi = factory.GetFwDataMiniLcmApi(project, false);
        // One that nobody sees doesn't keep the project from being read
        if (hidden) (await _fixture.FwDataApi.GetWritingSystems()).Vernacular.Select(ws => ws.WsId.Code).Should().Equal("en");
        var fwBefore = await File.ReadAllTextAsync(project.FilePath);
        var crdtBefore = await CrdtContent();

        (await FluentActions.Awaiting(Sync).Should().ThrowAsync<MissingWritingSystemException>()).WithMessage("*'es-Latn'*");

        await factory.CloseProjectAsync(project);
        (await File.ReadAllTextAsync(project.FilePath)).Should().Be(fwBefore);
        (await CrdtContent()).Should().Be(crdtBefore);

        File.Move(file + ".bad", file);
        _fixture.FwDataApi = factory.GetFwDataMiniLcmApi(project, false);
        await Sync();
        foreach (var api in new IMiniLcmApi[] { _fixture.FwDataApi, _fixture.CrdtApi })
            (await api.GetEntry(entryId))!.LexemeForm["es-Latn"].Should().Be("text");
    }

    /// <summary>A code can tell which project it is. Analytics only leaves out what is quoted.</summary>
    [Fact]
    public void WritingSystemErrors_DoNotSendCodesToAnalytics()
    {
        foreach (var error in new Exception[] { new MissingWritingSystemException("qaa-x-secret"), new WritingSystemCodeException("qaa-x-secret", "qaa-x-Secret") })
            ErrorScrubber.ScrubMessage(error.Message).Should().NotContainEquivalentOf("secret").And.Contain("<redacted>");
    }

    [Fact]
    public async Task ANewPrivateLanguage_KeepsItsNameInTheFiles()
    {
        await _fixture.CrdtApi.CreateWritingSystem(Create("qaa-x-new", "New"));

        await Sync();
        await ReopenFieldWorks();
        await Sync();

        (await _fixture.FwDataApi.GetWritingSystem("qaa-x-new", WritingSystemType.Vernacular))!.Name.Should().Be("Name");
        (await _fixture.CrdtApi.GetWritingSystem("qaa-x-new", WritingSystemType.Vernacular))!.Name.Should().Be("Name");
    }

    [Fact]
    public void StandardCapitals_AreWhatFieldWorksUses()
    {
        string[] codes = ["PT-br", "ZH-hans", "es-419", "EN-zxxx-X-AUDIO", "en-FONIPA-x-Emic", "QAA-x-Kal", "en-us-x-Py", "sl-ROZAJ-1994", "x-Foo",
            .. StandardSubtags.RegisteredScripts.Select(s => $"QAA-{s.Code.ToLowerInvariant()}-x-new"),
            .. StandardSubtags.RegisteredRegions.Select(r => $"EN-{r.Code.ToLowerInvariant()}"),
            .. StandardSubtags.CommonPrivateUseVariants.Select(v => $"seh-zxxx-X-{v.Code.ToUpperInvariant()}")];

        codes.Select(code => new WritingSystemId(code).WithStandardCapitals().Code).Should().Equal(codes.Select(IetfLanguageTag.Canonicalize));
    }
}
