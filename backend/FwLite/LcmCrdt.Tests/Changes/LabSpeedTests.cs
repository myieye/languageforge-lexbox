using System.Diagnostics;
using MiniLcm.SyncHelpers;
using Xunit.Abstractions;

namespace LcmCrdt.Tests.Changes;

/// <summary>The experiment's measurement (test 9). Prints times, asserts nothing about them</summary>
[Trait("Category", "Performance")]
public class LabSpeedTests(ITestOutputHelper output)
{
    [Fact]
    public async Task Measure()
    {
        var device = MiniLcmApiFixture.Create();
        await device.InitializeAsync();
        await using var _ = device;
        const int count = 20_000;
        // 100 links into the first entry's sense group, the rest spread
        var ids = Enumerable.Range(0, count).Select(_ => (Entry: Guid.NewGuid(), Sense: Guid.NewGuid())).ToArray();
        var entries = ids.Select((id, i) =>
        {
            var entry = new Entry { Id = id.Entry, LexemeForm = { { "en", "w" + i } }, Senses = [new Sense { Id = id.Sense, Gloss = { { "en", "g" + i } } }] };
            if (i < 15_000) return entry;
            var main = i < 15_050 ? 0 : i - 14_000;
            return entry with { VariantOf = [new Variant { Id = Guid.NewGuid(), VariantEntryId = id.Entry, MainEntryId = ids[main].Entry, MainSenseId = ids[main].Sense }] };
        });
        await Time("create", () => device.Api.BulkCreateEntries(entries.ToAsyncEnumerable()));
        (await device.Api.GetEntry(ids[0].Entry))!.Variants.Should().HaveCount(50);
        for (var run = 0; run < 3; run++)
        {
            await Time("list of all entries", async () => (await device.Api.GetAllEntries().CountAsync()).Should().Be(count));
            await Time("first 100 entries x 20", async () =>
            {
                for (var i = 0; i < 20; i++) await device.Api.GetEntries(new QueryOptions(Count: 100, Offset: i * 100)).CountAsync();
            });
            await Time("entry with 50 incoming x 50", async () =>
            {
                for (var i = 0; i < 50; i++) await device.Api.GetEntry(ids[0].Entry);
            });
            await Time("entry without links x 50", async () =>
            {
                for (var i = 0; i < 50; i++) await device.Api.GetEntry(ids[200 + i].Entry);
            });
        }
        await Time("500 sense moves", async () =>
        {
            for (var i = 0; i < 500; i++)
                await device.Api.MoveSense(ids[i + 6000].Entry, ids[i + 1050].Sense, new BetweenPosition(null, null), MoveKind.Reparent);
        });
        await Time("move of the sense with 50 links x 10", async () =>
        {
            for (var i = 0; i < 10; i++) await device.Api.MoveSense(ids[i + 7000].Entry, ids[0].Sense, new BetweenPosition(null, null), MoveKind.Reparent);
        });
        await Time("full replay", () => device.DataModel.RegenerateSnapshots());
        (await device.Api.GetEntry(ids[7009].Entry))!.Variants.Should().HaveCount(50);
    }

    private async Task Time(string what, Func<Task> action)
    {
        var watch = Stopwatch.StartNew();
        await action();
        output.WriteLine($"LAB {what}: {watch.ElapsedMilliseconds} ms");
    }
}
