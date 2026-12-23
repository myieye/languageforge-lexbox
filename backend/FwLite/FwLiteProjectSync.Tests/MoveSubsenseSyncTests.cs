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

public class MoveSubsenseSyncTests(SyncFixture fixture) : IClassFixture<SyncFixture>
{
    private FwDataMiniLcmApi FwDataApi => fixture.FwDataApi;
    private CrdtMiniLcmApi CrdtApi => fixture.CrdtApi;

    [Fact]
    [Trait("Category", "Integration")]
    public async Task RandomSenseMovesInCrdt_SyncToFwData()
    {
        // consecutive entries are a pair that senses are moved between
        var entries = new List<Entry>();
        for (var seed = 0; seed < 40; seed++) entries.Add(await CreateEntryWithRandomSenseTree(new Random(seed)));
        // the parent below its own first subsense
        var parentBelowSubsense = await CreateEntryWithSenseTree([-1, 0, 0]);
        await fixture.SyncService.Import(CrdtApi, FwDataApi);
        var snapshot = await fixture.RegenerateAndGetSnapshot();

        var senses = parentBelowSubsense.Senses;
        await CrdtApi.MoveSense(parentBelowSubsense.Id, senses[0].Id, new BetweenPosition(senses[1].Id, senses[2].Id));
        var expected = new Dictionary<Guid, List<Guid>>
        {
            [parentBelowSubsense.Id] = [senses[1].Id, senses[0].Id, senses[2].Id]
        };
        foreach (var entry in entries) expected[entry.Id] = [.. entry.Senses.Select(s => s.Id)];
        for (var seed = 0; seed < entries.Count; seed++)
        {
            var random = new Random(seed);
            for (var i = 0; i < 3; i++)
            {
                var toOtherEntry = random.Next(4) == 0;
                await MoveRandomSense(random, expected, entries[seed].Id, entries[toOtherEntry ? seed ^ 1 : seed].Id);
            }
        }

        await Sync(snapshot);

        var secondSync = await Sync(await fixture.RegenerateAndGetSnapshot());
        secondSync.CrdtChanges.Should().Be(0);
        secondSync.FwdataChanges.Should().Be(0);
        foreach (var (entryId, senseIds) in expected)
        {
            (await FwDataApi.GetEntry(entryId))!.Senses.Select(s => s.Id).Should().Equal(senseIds);
            (await CrdtApi.GetEntry(entryId))!.Senses.Select(s => s.Id).Should().Equal(senseIds);
        }
    }

    // a sense inside itself makes LCM loop forever without ever awaiting, so xunit's own timeout wouldn't fire
    private Task<SyncResult> Sync(ProjectSnapshot snapshot)
    {
        return Task.Run(() => fixture.SyncService.Sync(CrdtApi, FwDataApi, snapshot)).WaitAsync(TimeSpan.FromMinutes(2));
    }

    private async Task MoveRandomSense(Random random, Dictionary<Guid, List<Guid>> senses, Guid fromEntryId, Guid toEntryId)
    {
        var from = senses[fromEntryId];
        var to = senses[toEntryId];
        if (from.Count == 0) return;
        var senseId = from[random.Next(from.Count)];
        from.Remove(senseId);
        var index = random.Next(to.Count + 1);
        var between = new BetweenPosition(index == 0 ? null : to[index - 1], index == to.Count ? null : to[index]);
        to.Insert(index, senseId);
        await CrdtApi.MoveSense(toEntryId, senseId, between, fromEntryId == toEntryId ? MoveKind.Reorder : MoveKind.Reparent);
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
                }
            });
        return (await FwDataApi.GetEntry(entry.Id))!;
    }
}
