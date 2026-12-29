using FwLiteProjectSync.Tests.Fixtures;
using Microsoft.Extensions.DependencyInjection;
using MiniLcm.Models;
using MiniLcm;
using SIL.LCModel.Core.KernelInterfaces;

namespace FwLiteProjectSync.Tests;

public class WritingSystemSyncTests : IClassFixture<SyncFixture>, IAsyncLifetime
{

    private readonly SyncFixture _fixture;
    private readonly CrdtFwdataProjectSyncService _syncService;
    private readonly ProjectSnapshotService _snapshotService;

    public WritingSystemSyncTests(SyncFixture fixture)
    {
        _fixture = fixture;
        _syncService = _fixture.SyncService;
        _snapshotService = _fixture.Services.GetRequiredService<ProjectSnapshotService>();
    }

    public async Task InitializeAsync()
    {
        _fixture.DeleteSyncSnapshot();
        await _fixture.FwDataApi.CreateEntry(new Entry()
        {
            Id = Guid.NewGuid(),
            LexemeForm = { { "en", "Pineapple" } },
        });
        // the fixture is shared between tests, so only create "fr" once
        if (await _fixture.FwDataApi.GetWritingSystem("fr", WritingSystemType.Vernacular) is null)
        {
            await _fixture.FwDataApi.CreateWritingSystem(new WritingSystem()
            {
                Id = Guid.NewGuid(),
                Type = WritingSystemType.Vernacular,
                WsId = new WritingSystemId("fr"),
                Name = "French",
                Abbreviation = "fr",
                Font = "Arial"
            });
        }
        await _syncService.Import(_fixture.CrdtApi, _fixture.FwDataApi);
        await _snapshotService.RegenerateProjectSnapshot(_fixture.CrdtApi, _fixture.FwDataApi.Project, keepBackup: false);
    }

    public async Task DisposeAsync()
    {
        await foreach (var entry in _fixture.FwDataApi.GetAllEntries())
        {
            await _fixture.FwDataApi.DeleteEntry(entry.Id);
        }

        foreach (var entry in await _fixture.CrdtApi.GetAllEntries().ToArrayAsync())
        {
            await _fixture.CrdtApi.DeleteEntry(entry.Id);
        }

        // the fixture is shared, so undo the abbreviation edits made by the shared-WS tests below
        await ResetAbbreviations(_fixture.FwDataApi);
        await ResetAbbreviations(_fixture.CrdtApi);
    }

    private static readonly Dictionary<string, string> OriginalAbbreviations = new() { ["en"] = "Eng", ["fr"] = "fr" };

    private static async Task ResetAbbreviations(IMiniLcmApi api)
    {
        foreach (var (wsId, abbreviation) in OriginalAbbreviations)
        {
            foreach (var type in new[] { WritingSystemType.Vernacular, WritingSystemType.Analysis })
            {
                var ws = await api.GetWritingSystem(wsId, type);
                if (ws is null || ws.Abbreviation == abbreviation) continue;
                var after = ws.Copy();
                after.Abbreviation = abbreviation;
                await api.UpdateWritingSystem(ws, after);
            }
        }
    }

    [Fact]
    public async Task SyncWs_UpdatesOrder()
    {
        var fwVernacularWSs = (await _fixture.FwDataApi.GetWritingSystems())!.Vernacular;
        var crdtVernacularWSs = (await _fixture.CrdtApi.GetWritingSystems())!.Vernacular;
        fwVernacularWSs.Should().HaveCount(2);
        crdtVernacularWSs.Should().HaveCount(2);
        fwVernacularWSs.Should().BeEquivalentTo(crdtVernacularWSs, options => options.WithStrictOrdering().Excluding(ws => ws.Order));
        var en = await _fixture.CrdtApi.GetWritingSystem("en", WritingSystemType.Vernacular);
        var fr = await _fixture.CrdtApi.GetWritingSystem("fr", WritingSystemType.Vernacular);
        en.Should().NotBeNull();
        fr.Should().NotBeNull();
        fwVernacularWSs.Should().BeEquivalentTo([en, fr], options => options.WithStrictOrdering().Excluding(ws => ws.Order));

        // act - move fr before en
        await _fixture.FwDataApi.MoveWritingSystem("fr", WritingSystemType.Vernacular, new(null, "en"));
        var updatedFwVernacularWSs = (await _fixture.FwDataApi.GetWritingSystems())!.Vernacular;
        updatedFwVernacularWSs.Should().BeEquivalentTo([fr, en], options => options.WithStrictOrdering().Excluding(ws => ws.Order));
        var projectSnapshot = await GetSnapshot();
        await _syncService.Sync(_fixture.CrdtApi, _fixture.FwDataApi, projectSnapshot);

        // assert
        var updatedCrdtVernacularWSs = (await _fixture.CrdtApi.GetWritingSystems())!.Vernacular;
        updatedCrdtVernacularWSs.Should().BeEquivalentTo(updatedFwVernacularWSs, options => options.WithStrictOrdering().Excluding(ws => ws.Order));
    }

    // In FLEx a writing system code has ONE definition shared by the vernacular and analysis lists,
    // while the CRDT stores a separate row per (code, type). After a single sync, both sides agree on every row
    // of a code that is in both lists.

    [Fact]
    public async Task SyncWs_EditingAnalysisAbbreviation_KeepsSharedWsConsistent()
    {
        // "en" is both a vernacular and an analysis WS in the fixture project
        var crdtAnalysisEn = await _fixture.CrdtApi.GetWritingSystem("en", WritingSystemType.Analysis);
        crdtAnalysisEn.Should().NotBeNull();

        // act: FwLite user edits only the analysis "en"
        var after = crdtAnalysisEn.Copy();
        after.Abbreviation = "Ana";
        await _fixture.CrdtApi.UpdateWritingSystem(crdtAnalysisEn, after);
        await _syncService.Sync(_fixture.CrdtApi, _fixture.FwDataApi, await GetSnapshot());

        // assert: the edit reached FLEx, and crdt and fwdata agree on both "en" rows
        var fwAnalysisEn = await _fixture.FwDataApi.GetWritingSystem("en", WritingSystemType.Analysis);
        fwAnalysisEn!.Abbreviation.Should().Be("Ana");
        await AssertWritingSystemsInSync("en");
    }

    [Fact]
    public async Task SyncWs_ConflictingEditsOnSharedWs_KeepsSharedWsConsistent()
    {
        var crdtAnalysisEn = await _fixture.CrdtApi.GetWritingSystem("en", WritingSystemType.Analysis);
        var crdtVernacularEn = await _fixture.CrdtApi.GetWritingSystem("en", WritingSystemType.Vernacular);

        // act: FwLite user edits both rows with different values
        var vernacularAfter = crdtVernacularEn!.Copy();
        vernacularAfter.Abbreviation = "Ver";
        await _fixture.CrdtApi.UpdateWritingSystem(crdtVernacularEn, vernacularAfter);
        var analysisAfter = crdtAnalysisEn!.Copy();
        analysisAfter.Abbreviation = "Ana";
        await _fixture.CrdtApi.UpdateWritingSystem(crdtAnalysisEn, analysisAfter);
        await _syncService.Sync(_fixture.CrdtApi, _fixture.FwDataApi, await GetSnapshot());

        // assert: whichever value wins, crdt and fwdata must agree on both "en" rows after one sync
        var fwVernacularEn = await _fixture.FwDataApi.GetWritingSystem("en", WritingSystemType.Vernacular);
        fwVernacularEn!.Abbreviation.Should().BeOneOf("Ver", "Ana");
        await AssertWritingSystemsInSync("en");
    }

    [Fact]
    public async Task SyncWs_CreatingAnalysisWsThatExistsAsVernacular_KeepsSharedWsConsistent()
    {
        // "fr" exists only as a vernacular WS (abbreviation "fr")
        var fwVernacularFr = await _fixture.FwDataApi.GetWritingSystem("fr", WritingSystemType.Vernacular);
        fwVernacularFr!.Abbreviation.Should().Be("fr");

        // act: FwLite user adds "fr" as an analysis WS with a different abbreviation
        await _fixture.CrdtApi.CreateWritingSystem(new WritingSystem
        {
            Id = Guid.NewGuid(),
            Type = WritingSystemType.Analysis,
            WsId = "fr",
            Name = "French",
            Abbreviation = "FRA",
            Font = "Arial"
        });
        await _syncService.Sync(_fixture.CrdtApi, _fixture.FwDataApi, await GetSnapshot());

        // assert: the analysis WS exists in FLEx, and crdt and fwdata agree on both "fr" rows
        var fwAnalysisFr = await _fixture.FwDataApi.GetWritingSystem("fr", WritingSystemType.Analysis);
        fwAnalysisFr.Should().NotBeNull();
        await AssertWritingSystemsInSync("fr");
    }

    /// <summary>FieldWorks picks its own font for a new one</summary>
    [Theory]
    [InlineData("pt", "Portuguese")]
    [InlineData("qaa-x-made", "Made")]
    [InlineData("fr-Zxxx-x-audio", "French")]
    public async Task SyncWs_CreatedInFwLite_LeavesNothingForTheNextSync(string code, string name)
    {
        var order = (await _fixture.CrdtApi.GetWritingSystems()).Vernacular.Select(ws => ws.WsId.Code).ToArray();
        await _fixture.CrdtApi.CreateWritingSystem(new WritingSystem
        {
            Id = Guid.NewGuid(),
            Type = WritingSystemType.Vernacular,
            WsId = code,
            Name = name,
            Abbreviation = "New",
            Font = "Some font"
        }, new(order[0], order[1]));

        await _syncService.Sync(_fixture.CrdtApi, _fixture.FwDataApi, await GetSnapshot());

        await AssertNothingLeftToSync();
        var crdt = (await _fixture.CrdtApi.GetWritingSystems()).Vernacular;
        var fwdata = (await _fixture.FwDataApi.GetWritingSystems()).Vernacular;
        crdt.Select(ws => ws.WsId.Code).Should().Equal([order[0], code, .. order[1..]]);
        crdt.Select(ws => (ws.WsId, ws.Font, ws.Abbreviation)).Should().Equal(fwdata.Select(ws => (ws.WsId, ws.Font, ws.Abbreviation)));
        crdt.Single(ws => ws.WsId == code).Name.Should().Be(name);
        crdt.Single(ws => ws.WsId == code).Abbreviation.Should().Be("New");
    }

    [Fact]
    public async Task SyncWs_EditThatArrivesDuringTheSync_IsNotOverwritten()
    {
        var entry = await _fixture.CrdtApi.GetAllEntries().FirstAsync();
        await _fixture.CrdtApi.UpdateEntry(entry.Id, new UpdateObjectInput<Entry>().Set(e => e.LexemeForm["en"], "Edited"));
        // Entries are synced after the writing systems
        var onWrite = new OnWrite(async () =>
        {
            await _fixture.CrdtApi.UpdateWritingSystem("en", WritingSystemType.Analysis, new UpdateObjectInput<WritingSystem>().Set(ws => ws.Abbreviation, "Late"));
        });
        _fixture.FwDataApi.Cache.DomainDataByFlid.AddNotification(onWrite);

        try
        {
            await _syncService.Sync(_fixture.CrdtApi, _fixture.FwDataApi, await GetSnapshot());
        }
        finally
        {
            _fixture.FwDataApi.Cache.DomainDataByFlid.RemoveNotification(onWrite);
        }

        onWrite.WasCalled.Should().BeTrue();
        (await _fixture.CrdtApi.GetWritingSystem("en", WritingSystemType.Analysis))!.Abbreviation.Should().Be("Late");
    }

    private class OnWrite(Func<Task> action) : IVwNotifyChange
    {
        public bool WasCalled { get; private set; }

        public void PropChanged(int hvo, int tag, int ivMin, int cvIns, int cvDel)
        {
            if (WasCalled) return;
            WasCalled = true;
            Task.Run(action).GetAwaiter().GetResult();
        }
    }

    [Fact]
    public async Task SyncWs_DryRun_ChangesNeitherSide()
    {
        await _fixture.CrdtApi.UpdateWritingSystem("en", WritingSystemType.Analysis, new UpdateObjectInput<WritingSystem>().Set(ws => ws.Abbreviation, "Ana"));
        var crdt = await _fixture.CrdtApi.GetWritingSystems();
        var fwdata = await _fixture.FwDataApi.GetWritingSystems();

        var result = await _syncService.SyncDryRun(_fixture.CrdtApi, _fixture.FwDataApi, await GetSnapshot());

        (result.CrdtChanges, result.FwdataChanges).Should().Be((0, 1));
        (await _fixture.CrdtApi.GetWritingSystems()).Should().BeEquivalentTo(crdt);
        (await _fixture.FwDataApi.GetWritingSystems()).Should().BeEquivalentTo(fwdata);
    }

    private async Task AssertWritingSystemsInSync(WritingSystemId wsId)
    {
        await AssertNothingLeftToSync();
        foreach (var type in new[] { WritingSystemType.Vernacular, WritingSystemType.Analysis })
        {
            var fwWs = await _fixture.FwDataApi.GetWritingSystem(wsId, type);
            var crdtWs = await _fixture.CrdtApi.GetWritingSystem(wsId, type);
            fwWs.Should().NotBeNull();
            crdtWs.Should().NotBeNull();
            crdtWs.Abbreviation.Should().Be(fwWs.Abbreviation, $"{type} {wsId} abbreviation should match fwdata after sync");
            crdtWs.Font.Should().Be(fwWs.Font, $"{type} {wsId} font should match fwdata after sync");
        }
    }

    private async Task AssertNothingLeftToSync()
    {
        await _snapshotService.RegenerateProjectSnapshot(_fixture.CrdtApi, _fixture.FwDataApi.Project, keepBackup: false);
        var next = await _syncService.SyncDryRun(_fixture.CrdtApi, _fixture.FwDataApi, await GetSnapshot());
        (next.CrdtChanges, next.FwdataChanges).Should().Be((0, 0));
    }

    private async Task<ProjectSnapshot> GetSnapshot()
    {
        return await _snapshotService.GetProjectSnapshot(_fixture.FwDataApi.Project)
            ?? throw new InvalidOperationException("Expected snapshot to exist");
    }
}
