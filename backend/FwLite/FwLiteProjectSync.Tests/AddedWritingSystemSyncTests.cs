using System.Text.Json;
using FwDataMiniLcmBridge;
using FwLiteProjectSync.Tests.Fixtures;
using LcmCrdt;
using Microsoft.Extensions.DependencyInjection;
using MiniLcm;
using MiniLcm.Exceptions;
using MiniLcm.Models;
using MiniLcm.SyncHelpers;
using MiniLcm.Wrappers;
using SIL.WritingSystems;

namespace FwLiteProjectSync.Tests;

public class AddedWritingSystemSyncTests : IAsyncLifetime
{
    private readonly SyncFixture _fixture = SyncFixture.Create("added-ws-" + Guid.NewGuid().ToString("N")[..8]);
    private ProjectSnapshotService Snapshots => _fixture.Services.GetRequiredService<ProjectSnapshotService>();

    public async Task InitializeAsync()
    {
        await _fixture.InitializeAsync();
        await _fixture.FwDataApi.CreateWritingSystem(Create("fr", "Fr"));
        await _fixture.FwDataApi.CreateEntry(new() { LexemeForm = { ["en"] = "apple" } });
        await _fixture.SyncService.Import(_fixture.CrdtApi, _fixture.FwDataApi);
        await RegenerateSnapshot();
    }

    public Task DisposeAsync() => _fixture.DisposeAsync();

    // FieldWorks' own font for a new one, because sync doesn't pass on the font
    private static WritingSystem Create(string wsId, string abbreviation, WritingSystemType type = WritingSystemType.Vernacular) => new()
    {
        Id = Guid.NewGuid(), Type = type, WsId = wsId, Name = "Name", Abbreviation = abbreviation, Font = "Charis SIL",
    };

    private Task RegenerateSnapshot() =>
        Snapshots.RegenerateProjectSnapshot(_fixture.CrdtApi, _fixture.FwDataApi.Project, keepBackup: false);

    /// <param name="stops">The sync stops after writing to both sides, so the next one still starts from the old synced state.</param>
    private async Task<(int Crdt, int FwData)> Sync(bool stops = false)
    {
        var snapshot = await Snapshots.GetProjectSnapshot(_fixture.FwDataApi.Project)
            ?? throw new InvalidOperationException("Expected snapshot to exist");
        var result = await _fixture.SyncService.Sync(_fixture.CrdtApi, _fixture.FwDataApi, snapshot);
        if (!stops) await RegenerateSnapshot();
        return (result.CrdtChanges, result.FwdataChanges);
    }

    private async Task<WritingSystem[]> AssertSameWritingSystems()
    {
        var crdt = await _fixture.CrdtApi.GetWritingSystems();
        var fwData = await _fixture.FwDataApi.GetWritingSystems();
        crdt.Should().BeEquivalentTo(fwData, options => options.WithStrictOrdering()
            .For(w => w.Vernacular).Exclude(ws => ws.Order).For(w => w.Vernacular).Exclude(ws => ws.Exemplars)
            .For(w => w.Vernacular).Exclude(ws => ws.Font).For(w => w.Analysis).Exclude(ws => ws.Font)
            .For(w => w.Analysis).Exclude(ws => ws.Order).For(w => w.Analysis).Exclude(ws => ws.Exemplars));
        return crdt.Vernacular;
    }

    [Theory]
    [InlineData("de", true, WritingSystemType.Vernacular)]
    [InlineData("de", false, WritingSystemType.Vernacular)]
    [InlineData("de", true, WritingSystemType.Analysis)]
    [InlineData("de", false, WritingSystemType.Analysis)]
    [InlineData("qaa-x-new", true, WritingSystemType.Vernacular)]
    [InlineData("qaa-x-new", false, WritingSystemType.Vernacular)]
    public async Task ASyncThatStopped_CanBeRetried(string wsId, bool inFwLite, WritingSystemType type)
    {
        IMiniLcmApi api = inFwLite ? _fixture.CrdtApi : _fixture.FwDataApi;
        await api.CreateWritingSystem(Create(wsId, "New", type), new BetweenPosition<WritingSystemId?>("en", null));

        await Sync(stops: true);
        var before = await AssertSameWritingSystems();
        (await Sync()).FwData.Should().Be(0);

        (await AssertSameWritingSystems()).Should().BeEquivalentTo(before, options => options.WithStrictOrdering().Excluding(ws => ws.Font));
        (await Sync()).Should().Be((0, 0));
    }

    [Fact]
    public async Task ANewPrivateLanguage_KeepsItsNameInBothProjects()
    {
        await _fixture.CrdtApi.CreateWritingSystem(Create("qaa-x-new", "New"));

        await Sync();
        await ReopenFieldWorks();
        await Sync();

        (await AssertSameWritingSystems()).Single(ws => ws.WsId == "qaa-x-new").Name.Should().Be("Name");
    }

    [Fact]
    public async Task ANameThatIsOnlyTheCode_IsNotWrittenToFieldWorks()
    {
        var ws = Create("qaa-x-new", "New");
        ws.Name = "qaa-x-new";
        await _fixture.FwDataApi.CreateWritingSystem(ws);

        var created = _fixture.FwDataApi.Cache.ServiceLocator.WritingSystems.CurrentVernacularWritingSystems.Single(w => w.Id == "qaa-x-new");
        created.LanguageName.Should().BeNullOrEmpty();
    }

    [Fact]
    public async Task ALanguageFieldWorksHasInTheOtherList_KeepsItsNameAndAbbreviation()
    {
        await _fixture.FwDataApi.CreateWritingSystem(Create("qaa-x-new", "New", WritingSystemType.Analysis));
        await Sync();
        var vernacular = Create("qaa-x-new", "Other");
        vernacular.Name = "Other";
        await _fixture.CrdtApi.CreateWritingSystem(vernacular);

        await Sync();
        await Sync();

        await AssertSameWritingSystems();
        var analysis = (await _fixture.FwDataApi.GetWritingSystem("qaa-x-new", WritingSystemType.Analysis))!;
        (analysis.Name, analysis.Abbreviation).Should().Be(("Name", "New"));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ANameThatFieldWorksDoesNotHave_ComesFromFwLite(bool addedOnBothSides)
    {
        await _fixture.CrdtApi.CreateWritingSystem(Create("qaa-x-new", "New"));
        // earlier versions didn't write the name of a new one
        if (!addedOnBothSides) await RegenerateSnapshot();
        var nameless = Create("qaa-x-new", "New");
        nameless.Name = "";
        await _fixture.FwDataApi.CreateWritingSystem(nameless);

        await Sync();

        (await AssertSameWritingSystems()).Single(ws => ws.WsId == "qaa-x-new").Name.Should().Be("Name");
        (await Sync()).Should().Be((0, 0));
    }

    [Fact]
    public async Task MovedLaterInFwLite_HasTheSamePlaceInFieldWorks()
    {
        await _fixture.FwDataApi.CreateWritingSystem(Create("de", "De"));
        await _fixture.FwDataApi.CreateWritingSystem(Create("es", "Es"));
        await Sync();

        await _fixture.CrdtApi.MoveWritingSystem("fr", WritingSystemType.Vernacular, new BetweenPosition<WritingSystemId?>("de", "es"));
        await Sync();

        (await AssertSameWritingSystems()).Select(ws => ws.WsId.Code).Should().Equal("en", "de", "fr", "es");
        (await Sync()).Should().Be((0, 0));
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
        (await _fixture.FwDataApi.GetWritingSystems()).Vernacular.Select(ws => ws.WsId.Code).Should().Equal("en", "fr", "pt-BR");
        await AssertSameWritingSystems();
        (await Sync()).Should().Be((0, 0));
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
    [InlineData("qaa-x-New", "qaa-x-new", WritingSystemType.Vernacular)]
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
        var snapshot = await Snapshots.GetProjectSnapshot(_fixture.FwDataApi.Project);

        for (var i = 0; i < 2; i++)
        {
            var sync = () => _fixture.SyncService.Sync(_fixture.CrdtApi, _fixture.FwDataApi, snapshot!, dryRun: i == 0);
            (await sync.Should().ThrowAsync<WritingSystemCodeException>()).WithMessage($"*'{liteCode}'*'{fwCode ?? "pt-BR"}'*changed nothing*");
        }

        await ReopenFieldWorks();
        (await File.ReadAllTextAsync(_fixture.FwDataApi.Project.FilePath)).Should().Be(fwBefore).And.Contain("from FieldWorks");
        (await CrdtContent()).Should().Be(crdtBefore).And.Contain("from Lite");
    }

    /// <summary>FieldWorks decides about its details and its place.</summary>
    [Theory]
    [InlineData(WritingSystemType.Vernacular, "fr")]
    [InlineData(WritingSystemType.Analysis, "es")]
    public async Task AddedOnBothSides_IsOneWritingSystem(WritingSystemType type, string last)
    {
        if (type == WritingSystemType.Analysis)
        {
            await _fixture.FwDataApi.CreateWritingSystem(Create(last, "Es", type));
            await Sync();
        }
        await _fixture.FwDataApi.CreateWritingSystem(Create("de", "Fw", type), new BetweenPosition<WritingSystemId?>("en", last));
        await _fixture.CrdtApi.CreateWritingSystem(Create("de", "Lite", type));

        await Sync();
        await ReopenFieldWorks();

        await AssertSameWritingSystems();
        var crdt = await _fixture.CrdtApi.GetWritingSystems();
        (type == WritingSystemType.Vernacular ? crdt.Vernacular : crdt.Analysis).Select(ws => ws.WsId.Code).Should().Equal("en", "de", last);
        (await _fixture.CrdtApi.GetWritingSystem("de", type))!.Abbreviation.Should().Be("Fw");
        (await Sync()).Should().Be((0, 0));
    }

    [Fact]
    public void StandardCapitals_AreWhatFieldWorksUses()
    {
        string[] codes = ["PT-br", "ZH-hans", "es-419", "EN-zxxx-X-AUDIO", "en-FONIPA-x-Emic", "QAA-x-Kal", "en-us-x-Py", "qaa-qaaa-qm-x-Foo-ETIC", "sl-ROZAJ-1994", "x-Foo",
            .. StandardSubtags.RegisteredScripts.Select(s => $"QAA-{s.Code.ToLowerInvariant()}-x-new"),
            .. StandardSubtags.RegisteredRegions.Select(r => $"EN-{r.Code.ToLowerInvariant()}"),
            .. StandardSubtags.CommonPrivateUseVariants.Select(v => $"seh-zxxx-X-{v.Code.ToUpperInvariant()}")];

        codes.Select(code => new WritingSystemId(code).WithStandardCapitals().Code).Should().Equal(codes.Select(IetfLanguageTag.Canonicalize));
    }
}
