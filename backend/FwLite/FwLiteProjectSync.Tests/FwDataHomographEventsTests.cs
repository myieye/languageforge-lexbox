using FwLiteProjectSync.Tests.Fixtures;
using FwLiteShared.Events;
using FwLiteShared.Services;
using Microsoft.Extensions.Logging.Abstractions;
using MiniLcm;
using MiniLcm.Models;

namespace FwLiteProjectSync.Tests;

/// <summary>
/// FieldWorks renumbers the other words with the same headword on its own, so an edit has to report them too.
/// </summary>
public class FwDataHomographEventsTests(SyncFixture fixture) : IClassFixture<SyncFixture>, IDisposable
{
    private readonly GlobalEventBus _globalBus = new(NullLogger<GlobalEventBus>.Instance);
    private readonly string _headword = $"bank-{Guid.NewGuid():N}";

    private IMiniLcmApi FwData => fixture.FwDataApi;

    public void Dispose() => _globalBus.Dispose();

    private async Task<Guid[]> ReportedBy(Func<IMiniLcmApi, Task> write)
    {
        var bus = new ProjectEventBus(_globalBus, NullLogger<ProjectEventBus>.Instance);
        var changes = new List<EntriesChangedEvent>();
        using (bus.OnEntriesChanged(fixture.FwDataApi.Project).Subscribe(changes.Add))
        {
            await write(new MiniLcmApiNotifyWrapperFactory(bus).Create(FwData, fixture.FwDataApi.Project));
        }
        return changes.Should().ContainSingle().Subject.ChangedEntryIds;
    }

    private async Task<Entry[]> CreateHomographs(int count)
    {
        var ids = new List<Guid>();
        for (var i = 0; i < count; i++)
        {
            ids.Add((await FwData.CreateEntry(new() { LexemeForm = { ["en"] = _headword } })).Id);
        }
        return [.. await Task.WhenAll(ids.Select(async id => (await FwData.GetEntry(id))!))];
    }

    private async Task<int[]> Numbers(params Entry[] entries) =>
        await Task.WhenAll(entries.Select(async e => (await FwData.GetEntry(e.Id))!.HomographNumber));

    private static Entry Renamed(Entry entry, string headword)
    {
        var renamed = entry.Copy();
        renamed.LexemeForm["en"] = headword;
        return renamed;
    }

    [Fact]
    public async Task Create_ReportsTheRenumberedWord()
    {
        var first = (await CreateHomographs(1)).Single();
        var second = new Entry { Id = Guid.NewGuid(), LexemeForm = { ["en"] = _headword } };

        var reported = await ReportedBy(api => api.CreateEntry(second));

        (await Numbers(first, second)).Should().Equal(1, 2);
        reported.Should().BeEquivalentTo([first.Id, second.Id]);
    }

    [Fact]
    public async Task Delete_ReportsTheRenumberedWords()
    {
        var entries = await CreateHomographs(3);

        var reported = await ReportedBy(api => api.DeleteEntry(entries[0].Id));

        (await Numbers(entries[1], entries[2])).Should().Equal(1, 2);
        reported.Should().BeEquivalentTo([entries[1].Id, entries[2].Id]);
    }

    [Fact]
    public async Task Rename_ReportsTheWordsItLeaves()
    {
        var entries = await CreateHomographs(3);

        var reported = await ReportedBy(api => api.UpdateEntry(entries[0], Renamed(entries[0], _headword + "-new")));

        (await Numbers(entries)).Should().Equal(0, 1, 2);
        reported.Should().BeEquivalentTo(entries.Select(e => e.Id));
    }

    [Fact]
    public async Task Rename_ReportsTheWordItJoins()
    {
        var existing = (await CreateHomographs(1)).Single();
        var renamed = await FwData.CreateEntry(new() { LexemeForm = { ["en"] = _headword + "-old" } });

        var reported = await ReportedBy(api => api.UpdateEntry(renamed, Renamed(renamed, _headword)));

        (await Numbers(existing, renamed)).Should().Equal(1, 2);
        reported.Should().BeEquivalentTo([existing.Id, renamed.Id]);
    }

    [Fact]
    public async Task ChangingTheMorphType_ReportsTheRenumberedWord()
    {
        var entries = await CreateHomographs(2);

        var reported = await ReportedBy(api => api.UpdateEntry(entries[1], entries[1] with { MorphType = MorphTypeKind.BoundRoot }));

        (await Numbers(entries)).Should().Equal(0, 0);
        reported.Should().BeEquivalentTo(entries.Select(e => e.Id));
    }

    [Fact]
    public async Task AnEditThatRenumbersNothing_ReportsOnlyTheEditedWord()
    {
        var entries = await CreateHomographs(2);
        var after = entries[0].Copy();
        after.LiteralMeaning["en"] = new RichString("money house", "en");

        var reported = await ReportedBy(api => api.UpdateEntry(entries[0], after));

        reported.Should().Equal(entries[0].Id);
    }
}
