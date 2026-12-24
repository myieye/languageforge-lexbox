using System.Text.Json;
using FwDataMiniLcmBridge;
using FwLiteProjectSync.Tests.Fixtures;
using LcmCrdt;
using Microsoft.Extensions.DependencyInjection;
using MiniLcm;
using MiniLcm.Exceptions;
using MiniLcm.Models;
using MiniLcm.Wrappers;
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
