using FwDataMiniLcmBridge.Api;
using FwLiteProjectSync.Tests.Fixtures;
using LcmCrdt;
using LexCore.Sync;
using MiniLcm;
using MiniLcm.Models;
using MiniLcm.SyncHelpers;
using SIL.LCModel;
using SIL.LCModel.Infrastructure;

namespace FwLiteProjectSync.Tests;

public class MoveSubsenseSyncTests : IAsyncLifetime
{
    private readonly SyncFixture _fixture = new();
    private FwDataMiniLcmApi FwDataApi => _fixture.FwDataApi;
    private CrdtMiniLcmApi CrdtApi => _fixture.CrdtApi;

    public Task InitializeAsync() => _fixture.InitializeAsync();
    public Task DisposeAsync() => _fixture.DisposeAsync();

    [Fact]
    [Trait("Category", "Integration")]
    public async Task ParentMovedBetweenItsSubsensesInCrdt_GetsItsFieldWorksPlaceBack()
    {
        var entry = await CreateEntryWithSenseTree([-1, 0, 0]);
        await _fixture.SyncService.Import(CrdtApi, FwDataApi);
        var snapshot = await _fixture.RegenerateAndGetSnapshot();
        var ids = entry.Senses.Select(s => s.Id).ToArray();

        await CrdtApi.MoveSense(entry.Id, ids[0], new BetweenPosition(ids[1], ids[2]));
        await SyncUntilQuiet(snapshot);

        (await CrdtApi.GetEntry(entry.Id))!.Senses.Select(s => s.Id).Should().Equal(ids);
        FwDataApi.EntriesRepository.GetObject(entry.Id).SensesOS.Should().ContainSingle()
            .Which.SensesOS.Select(s => s.Guid).Should().Equal(ids[1], ids[2]);
    }

    [Fact]
    [Trait("Category", "Integration")]
    public async Task ParentDeletedInCrdt_KeepsASenseThatWasMovedBetweenItsSubsenses()
    {
        var entry = await CreateEntryWithSenseTree([-1, 0, 0, -1]);
        await _fixture.SyncService.Import(CrdtApi, FwDataApi);
        var snapshot = await _fixture.RegenerateAndGetSnapshot();
        var ids = entry.Senses.Select(s => s.Id).ToArray();

        await CrdtApi.MoveSense(entry.Id, ids[3], new BetweenPosition(ids[1], ids[2]));
        await CrdtApi.DeleteSense(entry.Id, ids[0]);
        await SyncUntilQuiet(snapshot);

        Guid[] expected = [ids[1], ids[3], ids[2]];
        (await CrdtApi.GetEntry(entry.Id))!.Senses.Select(s => s.Id).Should().Equal(expected);
        (await FwDataApi.GetEntry(entry.Id))!.Senses.Select(s => s.Id).Should().Equal(expected);
    }

    [Fact]
    [Trait("Category", "Integration")]
    public async Task RandomSenseMovesInCrdt_Converge()
    {
        var entries = new List<Entry>();
        for (var seed = 0; seed < 40; seed++) entries.Add(await CreateEntryWithRandomSenseTree(new Random(seed)));
        await _fixture.SyncService.Import(CrdtApi, FwDataApi);
        var snapshot = await _fixture.RegenerateAndGetSnapshot();

        for (var seed = 0; seed < entries.Count; seed++)
        {
            var random = new Random(seed);
            var senses = entries[seed].Senses.Select(s => s.Id).ToList();
            for (var i = 0; i < 4; i++) await MoveRandomSense(random, entries[seed].Id, senses);
        }

        await SyncUntilQuiet(snapshot);

        for (var seed = 0; seed < entries.Count; seed++)
        {
            var crdtSenses = (await CrdtApi.GetEntry(entries[seed].Id))!.Senses;
            (await FwDataApi.GetEntry(entries[seed].Id))!.Senses.Select(s => s.Id).Should().Equal(crdtSenses.Select(s => s.Id), $"seed {seed}");
            crdtSenses.Select(DescribeContent).Should().BeEquivalentTo(entries[seed].Senses.Select(DescribeContent), $"seed {seed}");
        }

        static string DescribeContent(Sense sense) => $"{sense.Id} {sense.Gloss["en"]} {string.Join(",", sense.ExampleSentences.Select(e => e.Id))}";
    }

    /// <summary>
    /// FieldWorks keeps subsenses with their parent, so the first sync can leave the two sides in a different order.
    /// The second one brings FieldWorks' order to the CRDT side and the third has nothing left to do.
    /// </summary>
    private async Task SyncUntilQuiet(ProjectSnapshot snapshot)
    {
        await Sync(snapshot);
        (await Sync(await _fixture.RegenerateAndGetSnapshot())).FwdataChanges.Should().Be(0);
        (await Sync(await _fixture.RegenerateAndGetSnapshot())).Should().Be(new SyncResult(0, 0));
    }

    // a sense inside itself makes LCM loop forever without ever awaiting, so xunit's own timeout wouldn't fire
    private Task<SyncResult> Sync(ProjectSnapshot snapshot)
    {
        return Task.Run(() => _fixture.SyncService.Sync(CrdtApi, FwDataApi, snapshot)).WaitAsync(TimeSpan.FromMinutes(2));
    }

    private async Task MoveRandomSense(Random random, Guid entryId, List<Guid> senses)
    {
        var senseId = senses[random.Next(senses.Count)];
        senses.Remove(senseId);
        var index = random.Next(senses.Count + 1);
        var between = new BetweenPosition(index == 0 ? null : senses[index - 1], index == senses.Count ? null : senses[index]);
        senses.Insert(index, senseId);
        await CrdtApi.MoveSense(entryId, senseId, between);
    }

    private Task<Entry> CreateEntryWithRandomSenseTree(Random random)
    {
        return CreateEntryWithSenseTree([.. Enumerable.Range(0, random.Next(2, 8)).Select(i => random.Next(-1, i))]);
    }

    /// <param name="parents">for each sense the index of its parent, or -1</param>
    private async Task<Entry> CreateEntryWithSenseTree(int[] parents)
    {
        var entry = await FwDataApi.CreateEntry(new Entry { LexemeForm = { { "en", "entry" } } });
        UndoableUnitOfWorkHelper.DoUsingNewOrCurrentUOW("Add senses",
            "Remove senses",
            FwDataApi.Cache.ServiceLocator.ActionHandler,
            () =>
            {
                var lexEntry = FwDataApi.EntriesRepository.GetObject(entry.Id);
                var senses = new List<ILexSense>();
                foreach (var parent in parents)
                {
                    var sense = FwDataApi.Cache.ServiceLocator.GetInstance<ILexSenseFactory>().Create(Guid.NewGuid());
                    (parent < 0 ? lexEntry.SensesOS : senses[parent].SensesOS).Add(sense);
                    sense.Gloss.set_String(FwDataApi.Cache.DefaultAnalWs, $"sense {senses.Count}");
                    senses.Add(sense);
                    var example = FwDataApi.Cache.ServiceLocator.GetInstance<ILexExampleSentenceFactory>().Create();
                    sense.ExamplesOS.Add(example);
                    example.Example.set_String(FwDataApi.Cache.DefaultVernWs, $"example {senses.Count}");
                }
            });
        return (await FwDataApi.GetEntry(entry.Id))!;
    }
}
