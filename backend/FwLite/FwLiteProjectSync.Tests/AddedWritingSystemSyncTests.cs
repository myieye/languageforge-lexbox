using FwLiteProjectSync.Tests.Fixtures;
using Microsoft.Extensions.DependencyInjection;
using MiniLcm;
using MiniLcm.Exceptions;
using MiniLcm.Models;
using MiniLcm.SyncHelpers;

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

    [Fact]
    public async Task FwLiteRefusesACodeThatOnlyDiffersInCapitals()
    {
        await _fixture.CrdtApi.CreateWritingSystem(Create("pt-br", "First"));

        var create = () => _fixture.CrdtApi.CreateWritingSystem(Create("pt-BR", "Second"));

        await create.Should().ThrowAsync<DuplicateObjectException>();
    }

    /// <summary>FieldWorks decides about its details and its place.</summary>
    [Theory]
    [InlineData("de", "de")]
    [InlineData("pt-BR", "pt-br")]
    public async Task AddedOnBothSides_IsOneWritingSystem(string fwCode, string liteCode)
    {
        await _fixture.FwDataApi.CreateWritingSystem(Create(fwCode, "Fw"), new BetweenPosition<WritingSystemId?>("en", "fr"));
        await _fixture.CrdtApi.CreateWritingSystem(Create(liteCode, "Lite"));

        await Sync();

        var crdt = (await _fixture.CrdtApi.GetWritingSystems()).Vernacular;
        crdt.Select(ws => (ws.WsId.Code, ws.Abbreviation)).Should().HaveCount(3).And.HaveElementAt(1, (liteCode, "Fw"));
        (await _fixture.FwDataApi.GetWritingSystems()).Vernacular.Select(ws => ws.WsId.Code).Should().Equal("en", fwCode, "fr");
        (await Sync()).Should().Be((0, 0));
    }
}
