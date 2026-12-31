using FwLiteProjectSync.Tests.Fixtures;
using LcmCrdt;
using LcmCrdt.Tests;
using Microsoft.Extensions.DependencyInjection;
using MiniLcm;
using MiniLcm.Models;
using MiniLcm.SyncHelpers;
using SIL.Harmony;

namespace FwLiteProjectSync.Tests;

/// <summary>
/// FieldWorks deletes a word, somebody restores it, and only then arrives what somebody else had put into it. FwHeadless brings that back itself,
/// see <see cref="EntryRestoreService.RestoreEverybodysLateParts"/>. Here something else happens around that sync.
/// </summary>
public class RestoredPartsRepairTests(SyncFixture fixture) : IClassFixture<SyncFixture>, IAsyncLifetime
{
    private readonly Dictionary<string, Guid> _ids = [];
    private MiniLcmApiFixture _restorer = null!, _mover = null!;
    private ProjectSnapshot _snapshot = null!;

    private IMiniLcmApi FwData => fixture.FwDataApi;
    private CrdtMiniLcmApi Crdt => fixture.CrdtApi;
    private DataModel Server => fixture.Services.GetRequiredService<DataModel>();

    public Task InitializeAsync()
    {
        fixture.DeleteSyncSnapshot();
        return Task.CompletedTask;
    }

    public async Task DisposeAsync()
    {
        foreach (var device in new[] { _restorer, _mover }.Where(d => d is not null)) await device.DisposeAsync();
        foreach (var entry in await FwData.GetAllEntries().ToArrayAsync()) await FwData.DeleteEntry(entry.Id);
        foreach (var entry in await Crdt.GetAllEntries().ToArrayAsync()) await Crdt.DeleteEntry(entry.Id);
        fixture.DeleteSyncSnapshot();
    }

    public enum Then
    {
        Nothing, KilledAfterTheRepair, KilledAndAppRepairs, SnapshotWasNotSaved, AppRepairsAtTheSameTime, BothAppsRepairAtTheSameTime,
        DeletedAgainBefore, DeletedAgainAfter, DeletedAndRestoredAgain, PartDeletedBefore, PartDeletionArrivesAfter, PartDeletedAfter,
        PartDeletedInFieldWorks, PartDeletedInFieldWorksAfter, MovedOnMeanwhile, MovedOnAfter, OldPlaceDeletedInFieldWorks, DeletedAgainInFieldWorks,
    }

    // An example and a new sense do the same as a sense, but take their time
    private static readonly string[] Parts = Environment.GetEnvironmentVariable("RESTORED_PARTS") == "all" ? ["sense", "link", "example", "new sense"] : ["sense", "link"];

    public static IEnumerable<object[]> Cases() =>
        from part in Parts from then in Enum.GetValues<Then>() select new object[] { part, then };

    [Theory]
    [MemberData(nameof(Cases))]
    public async Task BothSidesAreTheSame(string part, Then then)
    {
        await FwData.CreateEntry(Word("From", Sense("first"), Sense("moved", "example")));
        await FwData.CreateEntry(Word("Into", Sense("own", "other")));
        await FwData.CreateEntry(Word("Third", Sense("third")));
        await fixture.SyncService.Import(Crdt, fixture.FwDataApi);
        await SaveSnapshot();
        _restorer = await AddDevice();
        _mover = await AddDevice();
        ComplexFormComponent? link = null;
        switch (part)
        {
            case "sense": await _mover.Api.MoveSense(Id("Into"), Id("moved"), new(Id("own"), null), MoveKind.Reparent); break;
            case "example": await _mover.Api.MoveExampleSentence(Id("Into"), Id("own"), Id("example"), new(Id("other"), null), MoveKind.Reparent); break;
            case "new sense": await _mover.Api.CreateSense(Id("Into"), Sense("new", "new-example"), new(Id("own"), null)); break;
            case "link": link = await _mover.Api.CreateComplexFormComponent(new() { ComplexFormEntryId = Id("Third"), ComponentEntryId = Id("Into") }); break;
        }
        await FwData.DeleteEntry(Id("Into"));
        await Sync();
        await SyncDevices(_restorer);
        await Repair(_restorer).RestoreEntry(Id("Into"));
        await SyncDevices(_restorer, _mover);

        switch (then)
        {
            case Then.Nothing: await Sync(); break;
            case Then.KilledAfterTheRepair:
                await Crdt.RestoreEverybodysLateParts();
                await Sync();
                break;
            case Then.KilledAndAppRepairs:
                await Crdt.RestoreEverybodysLateParts();
                await Repair(_mover).RestoreLateParts();
                await SyncDevices(_mover);
                await Sync();
                break;
            case Then.SnapshotWasNotSaved:
                var old = _snapshot;
                await Sync();
                _snapshot = old;
                break;
            case Then.AppRepairsAtTheSameTime:
                await Repair(_mover).RestoreLateParts();
                await Sync();
                await SyncDevices(_mover);
                break;
            case Then.BothAppsRepairAtTheSameTime:
                await SyncDevices(_restorer);
                await Repair(_mover).RestoreLateParts();
                await Repair(_restorer).RestoreLateParts();
                await Sync();
                await SyncDevices(_restorer, _mover);
                break;
            case Then.DeletedAgainBefore:
                await _restorer.Api.DeleteEntry(Id("Into"));
                await SyncDevices(_restorer);
                await Sync();
                break;
            case Then.DeletedAgainAfter:
                await Sync();
                await _restorer.Api.DeleteEntry(Id("Into"));
                await SyncDevices(_restorer);
                break;
            case Then.DeletedAndRestoredAgain:
                await _restorer.Api.DeleteEntry(Id("Into"));
                await Repair(_restorer).RestoreEntry(Id("Into"));
                await SyncDevices(_restorer);
                await Sync();
                break;
            case Then.PartDeletedBefore:
                await Repair(_mover).RestoreLateParts();
                await DeletePart(_mover.Api);
                await SyncDevices(_mover);
                await Sync();
                break;
            case Then.PartDeletionArrivesAfter:
                await Repair(_mover).RestoreLateParts();
                await DeletePart(_mover.Api);
                await Sync();
                await SyncDevices(_mover);
                break;
            case Then.PartDeletedAfter:
                await Sync();
                await SyncDevices(_mover);
                await DeletePart(_mover.Api);
                await SyncDevices(_mover);
                break;
            case Then.PartDeletedInFieldWorks:
                if (part is "sense" or "example") await DeletePart(FwData, inOldPlace: true);
                await Sync();
                break;
            case Then.PartDeletedInFieldWorksAfter:
                await Sync();
                await DeletePart(FwData);
                break;
            case Then.MovedOnMeanwhile:
                await Repair(_mover).RestoreLateParts();
                await MoveOn();
                await Sync();
                await SyncDevices(_mover);
                break;
            case Then.MovedOnAfter:
                await Sync();
                await SyncDevices(_mover);
                await MoveOn();
                await SyncDevices(_mover);
                break;
            case Then.OldPlaceDeletedInFieldWorks:
                await FwData.DeleteEntry(Id("From"));
                await Sync();
                break;
            case Then.DeletedAgainInFieldWorks:
                await Sync();
                await FwData.DeleteEntry(Id("Into"));
                break;
        }
        await Sync();
        await SyncDevices(_restorer, _mover);
        foreach (var device in new[] { _restorer, _mover }) await Repair(device).RestoreLateParts();
        await SyncDevices(_restorer, _mover, _restorer);
        var commits = _mover.DbContext.Set<Commit>().Count();
        var last = await Sync();
        await SyncDevices(_restorer, _mover);

        var result = await Show(FwData);
        result.Should().Be(Expected(part, then));
        _mover.DbContext.Set<Commit>().Count().Should().Be(commits, "nothing is left to bring back");
        (await Show(Crdt)).Should().Be(result);
        (await Show(_restorer.Api)).Should().Be(result);
        (await Show(_mover.Api)).Should().Be(result);
        last.Should().Be((0, 0));

        async Task MoveOn()
        {
            if (part is "sense" or "new sense") await _mover.Api.MoveSense(Id("Third"), Id(part == "sense" ? "moved" : "new"), new(null, null), MoveKind.Reparent);
            if (part is "example") await _mover.Api.MoveExampleSentence(Id("Third"), Id("third"), Id("example"), new(null, null), MoveKind.Reparent);
        }

        Task DeletePart(IMiniLcmApi api, bool inOldPlace = false) => part switch
        {
            "sense" => api.DeleteSense(Id(inOldPlace ? "From" : "Into"), Id("moved")),
            "new sense" => api.DeleteSense(Id("Into"), Id("new")),
            "example" => inOldPlace ? api.DeleteExampleSentence(Id("From"), Id("moved"), Id("example")) : api.DeleteExampleSentence(Id("Into"), Id("own"), Id("example")),
            _ => api.DeleteComplexFormComponent(link!),
        };
    }

    private static string Expected(string part, Then then)
    {
        var from = then is Then.OldPlaceDeletedInFieldWorks ? null : part switch { "sense" => "From(first)", "example" => "From(first moved)", _ => "From(first moved:example)" };
        // FieldWorks never had what is new in FW Lite
        var isDeleted = then is Then.PartDeletedBefore or Then.PartDeletedAfter or Then.PartDeletedInFieldWorksAfter || (then is Then.PartDeletedInFieldWorks && part is ("sense" or "example"));
        var isMovedOn = then is Then.MovedOnAfter && part != "link";
        // Two known limits: a delete or a move that arrives after the repair, which didn't know it, is undone by it
        var isThere = !isDeleted && !isMovedOn;
        var into = then is Then.DeletedAgainBefore or Then.DeletedAgainAfter or Then.DeletedAgainInFieldWorks ? null : !isThere ? "Into(own:other)" : part switch
        {
            "sense" => "Into(own:other moved:example)",
            "example" => "Into(own:other:example)",
            "new sense" => "Into(own:other new:new-example)",
            _ => "Into(own:other)",
        };
        var third = (part, isMovedOn, isThere && into is not null) switch
        {
            ("sense", true, _) => "Third(third moved:example)",
            ("example", true, _) => "Third(third:example)",
            ("new sense", true, _) => "Third(third new:new-example)",
            ("link", _, true) => "Third(third)>Into",
            _ => "Third(third)",
        };
        return string.Join(' ', new[] { from, into, third }.OfType<string>());
    }

    private static EntryRestoreService Repair(MiniLcmApiFixture device) => device.GetService<EntryRestoreService>();

    private async Task<MiniLcmApiFixture> AddDevice()
    {
        var device = MiniLcmApiFixture.Create(seedWs: false);
        await device.InitializeAsync();
        await device.DataModel.SyncWith(Server);
        return device;
    }

    private async Task SyncDevices(params MiniLcmApiFixture[] devices)
    {
        foreach (var device in devices) await device.DataModel.SyncWith(Server);
    }

    private async Task SaveSnapshot() => _snapshot = await fixture.RegenerateAndGetSnapshot();

    private async Task<(int, int)> Sync()
    {
        var result = await fixture.SyncService.Sync(Crdt, fixture.FwDataApi, _snapshot);
        await SaveSnapshot();
        return (result.CrdtChanges, result.FwdataChanges);
    }

    private Guid Id(string name)
    {
        if (!_ids.TryGetValue(name, out var id)) _ids[name] = id = Guid.NewGuid();
        return id;
    }

    private Entry Word(string name, params Sense[] senses) => new() { Id = Id(name), LexemeForm = { ["en"] = name }, Senses = [.. senses] };

    private Sense Sense(string name, params string[] examples) => new()
    {
        Id = Id(name),
        Gloss = { ["en"] = name },
        ExampleSentences = [.. examples.Select(e => new ExampleSentence { Id = Id(e), Sentence = { ["en"] = new RichString(e, "en") } })],
    };

    private static async Task<string> Show(IMiniLcmApi api)
    {
        var words = (await api.GetAllEntries().ToArrayAsync()).OrderBy(e => e.LexemeForm["en"], StringComparer.Ordinal);
        return string.Join(' ', words.Select(e =>
            $"{e.LexemeForm["en"]}({string.Join(' ', e.Senses.Select(s => string.Join(':', s.ExampleSentences.Select(x => x.Sentence["en"].GetPlainText()).Prepend(s.Gloss["en"]))))}){string.Concat(e.Components.Select(c => ">" + c.ComponentHeadword))}"));
    }
}
