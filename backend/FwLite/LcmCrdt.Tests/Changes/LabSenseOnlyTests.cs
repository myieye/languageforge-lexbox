using LcmCrdt.Changes;
using LcmCrdt.Changes.Entries;
using LcmCrdt.Tests.Utils;
using MiniLcm.SyncHelpers;
using SIL.Harmony;
using SIL.Harmony.Changes;

namespace LcmCrdt.Tests.Changes;

/// <summary>The experiment's own tests: variant links that store only the sense</summary>
public class LabSenseOnlyTests
{
    private sealed record Setup(TwoDevices Devices, Entry Variant, Entry[] Mains, Guid[] Senses, Guid[] Types) : IAsyncDisposable
    {
        public static async Task<Setup> Create()
        {
            var devices = await TwoDevices.Create();
            var api = devices.First.Api;
            var variant = await api.CreateEntry(new() { LexemeForm = { { "en", "variant" } } });
            List<Entry> mains = [];
            for (var i = 0; i < 3; i++)
                mains.Add(await api.CreateEntry(new() { LexemeForm = { { "en", "main" + i } }, Senses = [new Sense { Gloss = { { "en", "s" + i } } }] }));
            List<Guid> types = [];
            for (var i = 0; i < 3; i++) types.Add((await api.CreateVariantType(new() { Id = Guid.NewGuid(), Name = new() { { "en", "t" + i } } })).Id);
            await devices.Sync();
            return new(devices, variant, [.. mains], [.. mains.Select(m => m.Senses.Single().Id)], [.. types]);
        }

        public ValueTask DisposeAsync() => Devices.DisposeAsync();

        /// <summary>What the API shows, from both ends</summary>
        public static async Task<string[]> Shown(MiniLcmApiFixture device)
        {
            var entries = await device.Api.GetAllEntries().ToArrayAsync();
            var from = entries.SelectMany(e => e.VariantOf).Select(Text).Order().ToArray();
            entries.SelectMany(e => e.Variants).Select(Text).Order().Should().Equal(from, "both ends show the same links");
            var owners = entries.SelectMany(e => e.Senses.Select(s => (s.Id, EntryId: e.Id))).ToDictionary(s => s.Id, s => s.EntryId);
            foreach (var link in entries.SelectMany(e => e.VariantOf).Where(v => v.MainSenseId is not null))
                link.MainEntryId.Should().Be(owners[link.MainSenseId!.Value]);
            return from;
        }

        private static string Text(Variant v) =>
            $"{v.VariantEntryId}>{v.MainEntryId}/{v.MainSenseId} {v.MainHeadword} {string.Join(',', v.Types.Select(t => t.Id).Order())} {v.HideMinorEntry}";
    }

    /// <summary>Every order of the commits by time, and each of them arriving in two orders</summary>
    private static async Task<string[][]> InEveryOrder(int count, Func<Setup, IChange[]> changes, Func<Setup, Task> prepare)
    {
        List<string[]> results = [];
        foreach (var order in Permutations([.. Enumerable.Range(0, count)]))
        {
            await using var s = await Setup.Create();
            await prepare(s);
            await s.Devices.Sync();
            var all = changes(s);
            var time = DateTimeOffset.UtcNow;
            Commit[] commits = [.. order.Select((i, minute) => SyncedCommit.Create(time.AddMinutes(minute + 1), all[i]))];
            foreach (var commit in commits) await ((ISyncable)s.Devices.First.DataModel).AddRangeFromSync([commit]);
            var missing = (await s.Devices.First.DataModel.GetChanges(await s.Devices.Second.DataModel.GetSyncState())).MissingFromClient;
            foreach (var commit in missing.OrderByDescending(c => c.HybridDateTime.DateTime))
                await ((ISyncable)s.Devices.Second.DataModel).AddRangeFromSync([commit]);
            var shown = await Setup.Shown(s.Devices.First);
            (await Setup.Shown(s.Devices.Second)).Should().Equal(shown);
            await s.Devices.First.DataModel.RegenerateSnapshots();
            (await Setup.Shown(s.Devices.First)).Should().Equal(shown);
            results.Add([string.Join(' ', order), .. shown.Select(l => l.Split(' ')[1])]);
        }
        return [.. results];
    }

    private static IEnumerable<int[]> Permutations(int[] items) => items.Length <= 1
        ? [items]
        : items.SelectMany(i => Permutations([.. items.Where(x => x != i)]).Select(rest => (int[])[i, .. rest]));

    /// <summary>Test 4 without FieldWorks: the sense leaves, its old entry goes, and another device adds a link without knowing either</summary>
    [Fact]
    public async Task ALinkAddedWhileTheOldEntryGoes_Survives()
    {
        await using var s = await Setup.Create();
        await s.Devices.First.Api.MoveSense(s.Mains[1].Id, s.Senses[0], new BetweenPosition(null, null), MoveKind.Reparent);
        await s.Devices.Second.Api.CreateVariant(MiniLcm.Models.Variant.FromEntries(s.Variant, s.Mains[0], s.Senses[0]));
        await s.Devices.First.Api.DeleteEntry(s.Mains[0].Id);

        await s.Devices.Sync();

        await s.Devices.ShouldBothHave(async d => (await d.Api.GetEntry(s.Variant.Id))!.VariantOf.Select(v => (v.MainEntryId, v.MainHeadword)).ToArray(),
            (s.Mains[1].Id, "main1"));
    }

    [Fact]
    public async Task ASenseMovedOnBothDevices_NeedsNothingFromTheLink()
    {
        await using var s = await Setup.Create();
        await s.Devices.First.Api.CreateVariant(MiniLcm.Models.Variant.FromEntries(s.Variant, s.Mains[0], s.Senses[0]));
        await s.Devices.Sync();
        await s.Devices.First.Api.MoveSense(s.Mains[1].Id, s.Senses[0], new BetweenPosition(null, null), MoveKind.Reparent);
        await s.Devices.Second.Api.MoveSense(s.Mains[2].Id, s.Senses[0], new BetweenPosition(null, null), MoveKind.Reparent);

        await s.Devices.Sync();

        await s.Devices.ShouldBothHave(async d => (await d.Api.GetEntry(s.Mains[2].Id))!.Variants.Select(v => v.VariantEntryId).ToArray(), s.Variant.Id);
    }

    /// <summary>Test 8: into the linking entry and out again. The link isn't shown meanwhile, and nothing of it is lost</summary>
    [Fact]
    public async Task ASenseThatMovesIntoTheVariantAndOutAgain_KeepsTheLink()
    {
        await using var s = await Setup.Create();
        var api = s.Devices.First.Api;
        await api.CreateVariant(MiniLcm.Models.Variant.FromEntries(s.Variant, s.Mains[0], s.Senses[0]) with { Types = [new() { Id = s.Types[0] }] });
        await api.MoveSense(s.Variant.Id, s.Senses[0], new BetweenPosition(null, null), MoveKind.Reparent);
        await s.Devices.Sync();
        (await Setup.Shown(s.Devices.Second)).Should().BeEmpty();

        await s.Devices.Second.Api.MoveSense(s.Mains[2].Id, s.Senses[0], new BetweenPosition(null, null), MoveKind.Reparent);
        await s.Devices.Sync(false);

        (await Setup.Shown(s.Devices.First)).Should().ContainSingle().Which.Should().Contain(s.Types[0].ToString()).And.Contain("main2");
    }

    /// <summary>Test 8: a move that closes a loop of entries through a sense, with a component on the way</summary>
    [Fact]
    public async Task ASenseMoveThatClosesALoop_KeepsTheLinks()
    {
        await using var s = await Setup.Create();
        var api = s.Devices.First.Api;
        await api.CreateVariant(MiniLcm.Models.Variant.FromEntries(s.Variant, s.Mains[0], s.Senses[0]));
        await api.CreateVariant(MiniLcm.Models.Variant.FromEntries(s.Mains[1], s.Variant));
        await api.MoveSense(s.Mains[1].Id, s.Senses[0], new BetweenPosition(null, null), MoveKind.Reparent);

        await s.Devices.Sync();

        (await Setup.Shown(s.Devices.First)).Should().HaveCount(2);
        (await Setup.Shown(s.Devices.Second)).Should().HaveCount(2);
    }

    /// <summary>Test 5: the same link on two devices with different types, in both orders</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task TheSameLinkAddedOnTwoDevices_HasTheTypesOfBoth(bool firstDeviceSyncsFirst)
    {
        await using var s = await Setup.Create();
        var link = MiniLcm.Models.Variant.FromEntries(s.Variant, s.Mains[0], s.Senses[0]);
        await s.Devices.First.Api.CreateVariant(link with { Types = [new() { Id = s.Types[0] }], HideMinorEntry = true });
        await s.Devices.Second.Api.CreateVariant(link with { Types = [new() { Id = s.Types[1] }], Comment = new() { { "en", new RichString("c", "en") } } });

        await s.Devices.Sync(firstDeviceSyncsFirst);

        await s.Devices.ShouldBothHave(async d => (await d.Api.GetEntry(s.Variant.Id))!.VariantOf
            .Select(v => (string.Join(',', v.Types.Select(t => t.Id)), v.HideMinorEntry, v.Comment.Count)).ToArray(), ($"{s.Types[0]},{s.Types[1]}", true, 1));
    }

    /// <summary>
    /// Test 5: deleted on one device, deleted and added again on the other. The last one by time decides. The price of one id for a link:
    /// a delete by a device that only knew the first link also takes the one that was added again
    /// </summary>
    [Fact]
    public async Task ADeleteAndAReAdd_InEveryOrder_TheLastOneDecides()
    {
        var results = await InEveryOrder(4, s =>
        {
            var add = new AddVariantChange(s.Variant.Id, null, s.Senses[0]);
            return [new DeleteChange<Variant>(add.EntityId), add, new AddVariantTypeChange(add.EntityId, s.Types[0]), new MoveSenseToEntryChange(s.Senses[0], s.Mains[1].Id, 1)];
        }, async s => await s.Devices.First.Api.CreateVariant(MiniLcm.Models.Variant.FromEntries(s.Variant, s.Mains[0], s.Senses[0])));

        results.Should().HaveCount(24);
        foreach (var result in results)
            (result.Length == 2).Should().Be(result[0].IndexOf('0') < result[0].IndexOf('1'), result[0]);
    }

    /// <summary>What a device that hadn't seen the second link deletes, by time after it was added</summary>
    [Fact]
    public async Task ALateDeleteOfTheFirstLink_AlsoDeletesTheOneAddedAgain()
    {
        await using var s = await Setup.Create();
        var link = MiniLcm.Models.Variant.FromEntries(s.Variant, s.Mains[0], s.Senses[0]);
        await s.Devices.First.Api.CreateVariant(link);
        await s.Devices.Sync();
        await s.Devices.First.Api.DeleteVariant(link);
        await s.Devices.First.Api.CreateVariant(link);
        await s.Devices.Second.Api.DeleteVariant(link);

        await s.Devices.Sync();

        (await Setup.Shown(s.Devices.First)).Should().BeEmpty();
    }

    /// <summary>Test 2: shuffled arrival on the second device, one commit at a time, then a full rebuild</summary>
    [Theory]
    [MemberData(nameof(Seeds))]
    public async Task RandomHistories_EndTheSame(int seed)
    {
        var random = new Random(seed);
        await using var s = await Setup.Create();
        Entry[] entries = [s.Variant, .. s.Mains];
        List<Guid> links = [];
        var time = DateTimeOffset.UtcNow;
        List<Commit> commits = [];
        T Pick<T>(IReadOnlyList<T> items) => items[random.Next(items.Count)];
        for (var i = 0; i < 60; i++)
        {
            var kind = links.Count == 0 ? 0 : random.Next(20);
            IChange change = kind switch
            {
                < 6 => new AddVariantChange(Pick(entries).Id, Pick(entries).Id, random.Next(4) > 0 ? Pick(s.Senses) : null),
                < 10 => new MoveSenseToEntryChange(Pick(s.Senses), Pick(entries).Id, random.Next(4)),
                < 13 => new AddVariantTypeChange(Pick(links), Pick(s.Types)),
                < 15 => new RemoveVariantTypeChange(Pick(links), Pick(s.Types)),
                < 18 => new DeleteChange<Variant>(Pick(links)),
                18 when random.Next(3) == 0 => new DeleteChange<Entry>(Pick(entries).Id),
                _ => new DeleteChange<VariantType>(Pick(s.Types)),
            };
            if (change is AddVariantChange) links.Add(change.EntityId);
            commits.Add(SyncedCommit.Create(time.AddMinutes(i + 1), change));
        }
        // changes to a link must come after it, but may arrive in any order as whole batches
        await ((ISyncable)s.Devices.First.DataModel).AddRangeFromSync(commits);
        var shown = await Setup.Shown(s.Devices.First);
        var copies = (await s.Devices.First.DataModel.GetChanges(await s.Devices.Second.DataModel.GetSyncState())).MissingFromClient;
        var adds = copies.Where(c => c.ChangeEntities.Single().Change is AddVariantChange).OrderBy(c => c.HybridDateTime.DateTime).DistinctBy(c => c.ChangeEntities.Single().EntityId).ToArray();
        var rest = copies.Except(adds).OrderBy(_ => random.Next());
        foreach (var chunk in adds.OrderBy(_ => random.Next()).Concat(rest).Chunk(5)) await ((ISyncable)s.Devices.Second.DataModel).AddRangeFromSync(chunk);
        (await Setup.Shown(s.Devices.Second)).Should().Equal(shown);
        await s.Devices.Second.DataModel.RegenerateSnapshots();
        (await Setup.Shown(s.Devices.Second)).Should().Equal(shown);
        shown.Select(l => l.Split(' ')[0]).Should().OnlyHaveUniqueItems();
    }

    public static TheoryData<int> Seeds() => [.. Enumerable.Range(1, 40)];
}
