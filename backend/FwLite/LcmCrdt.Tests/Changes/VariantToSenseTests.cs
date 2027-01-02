using LcmCrdt.Changes;
using LcmCrdt.Changes.Entries;
using LcmCrdt.Tests.Utils;
using MiniLcm.SyncHelpers;
using SIL.Harmony;
using SIL.Harmony.Changes;

namespace LcmCrdt.Tests.Changes;

/// <summary>A variant link to a sense also stores the entry of the sense, which a reaction keeps right when the sense moves</summary>
public class VariantToSenseTests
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

    /// <summary>Every order of the clocks. The second device receives the commits one by one, the last one first</summary>
    [Fact]
    public async Task ALinkIsKept_AsLongAsItsSenseIs()
    {
        foreach (var order in Permutations([.. Enumerable.Range(0, 4)]))
        {
            await using var s = await Setup.Create();
            IChange[] all =
            [
                new DeleteChange<Entry>(s.Mains[0].Id),
                new MoveSenseToEntryChange(s.Senses[0], s.Mains[1].Id, 2),
                new MoveSenseToEntryChange(s.Senses[0], s.Mains[2].Id, 2),
                new AddVariantChange(Guid.NewGuid(), s.Variant.Id, s.Mains[0].Id, s.Senses[0]),
            ];
            var time = DateTimeOffset.UtcNow;
            foreach (var (i, minute) in order.Select((i, minute) => (i, minute)))
                await ((ISyncable)s.Devices.First.DataModel).AddRangeFromSync([SyncedCommit.Create(time.AddMinutes(minute + 1), all[i])]);
            var missing = (await s.Devices.First.DataModel.GetChanges(await s.Devices.Second.DataModel.GetSyncState())).MissingFromClient;
            foreach (var commit in missing.OrderByDescending(c => c.HybridDateTime.DateTime))
                await ((ISyncable)s.Devices.Second.DataModel).AddRangeFromSync([commit]);

            var shown = await Setup.Shown(s.Devices.First);
            var senseIsDeleted = order.First(i => i != 3) == 0;
            shown.Should().HaveCount(senseIsDeleted ? 0 : 1, string.Join(' ', order));
            (await Setup.Shown(s.Devices.Second)).Should().Equal(shown);
            await s.Devices.First.DataModel.RegenerateSnapshots();
            (await Setup.Shown(s.Devices.First)).Should().Equal(shown);
        }
    }

    private static IEnumerable<int[]> Permutations(int[] items) => items.Length <= 1
        ? [items]
        : items.SelectMany(i => Permutations([.. items.Where(x => x != i)]).Select(rest => (int[])[i, .. rest]));

    /// <summary>Also with the query methods of EF Core, which would leave the main entry empty</summary>
    [Fact]
    public async Task TheDbContext_ReadsTheMainEntryOfALinkToASense()
    {
        await using var s = await Setup.Create();
        await s.Devices.First.Api.CreateVariant(MiniLcm.Models.Variant.FromEntries(s.Variant, s.Mains[0], s.Senses[0]));

        var link = await Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.SingleAsync(s.Devices.First.DbContext.Variants);

        link.MainEntryId.Should().Be(s.Mains[0].Id);
    }

    /// <summary>The sense leaves, its old entry goes, and another device adds a link without knowing either</summary>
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

    /// <summary>Each add makes a link with an id of its own, so the late delete is only for the first one</summary>
    [Fact]
    public async Task ALinkAddedAgain_SurvivesALateDeleteOfTheFirst()
    {
        await using var s = await Setup.Create();
        var link = MiniLcm.Models.Variant.FromEntries(s.Variant, s.Mains[0], s.Senses[0]);
        await s.Devices.First.Api.CreateVariant(link);
        await s.Devices.Sync();
        await s.Devices.First.Api.DeleteVariant(link);
        await s.Devices.First.Api.CreateVariant(link);
        await s.Devices.Second.Api.DeleteVariant(link);

        await s.Devices.Sync();

        await s.Devices.ShouldBothHave(async d => (await d.Api.GetEntry(s.Variant.Id))!.VariantOf.Select(v => v.MainSenseId).ToArray(), s.Senses[0]);
    }

    /// <summary>Into the linking entry and out again. The link isn't shown meanwhile, and nothing of it is lost</summary>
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

    /// <summary>When a merge in FieldWorks moves the senses to another entry and deletes the old one, only a link made offline to something that is gone is lost</summary>
    [Theory]
    [InlineData("link, move, delete", true)]
    [InlineData("move, link, delete", true)]
    [InlineData("move, delete, link", true)]
    [InlineData("move, delete, link to the entry", false)]
    [InlineData("link to the entry, move, delete", false)]
    [InlineData("move, delete, delete sense, link", false)]
    [InlineData("link, move, delete, delete sense", false)]
    public async Task ALinkMadeOfflineDuringAMerge_IsLostOnlyWithWhatItLinks(string history, bool kept)
    {
        await using var s = await Setup.Create();
        var time = DateTimeOffset.UtcNow;
        var commits = history.Split(", ").Select((step, i) => SyncedCommit.Create(time.AddMinutes(i + 1), step switch
        {
            "link" => new IChange[] { new AddVariantChange(Guid.NewGuid(), s.Variant.Id, s.Mains[0].Id, s.Senses[0]),
                new AddEntryComponentChange(Guid.NewGuid(), 1, s.Variant.Id, s.Mains[0].Id, s.Senses[0]) },
            "link to the entry" => [new AddVariantChange(Guid.NewGuid(), s.Variant.Id, s.Mains[0].Id),
                new AddEntryComponentChange(Guid.NewGuid(), 1, s.Variant.Id, s.Mains[0].Id)],
            "move" => [new MoveSenseToEntryChange(s.Senses[0], s.Mains[1].Id, 2)],
            "delete" => [new DeleteChange<Entry>(s.Mains[0].Id)],
            _ => [new DeleteChange<Sense>(s.Senses[0])],
        })).ToArray();
        foreach (var commit in commits)
            foreach (var change in commit.ChangeEntities) change.AuthoredModelVersion = LcmCrdtKernel.LinksModelVersion;
        // the offline link arrives last
        foreach (var commit in commits.OrderBy(c => c.ChangeEntities[0].Change is AddVariantChange))
            await ((ISyncable)s.Devices.First.DataModel).AddRangeFromSync([commit]);
        await s.Devices.Sync();

        await s.Devices.ShouldBothHave(async d =>
        {
            var entry = (await d.Api.GetEntry(s.Variant.Id))!;
            return entry.VariantOf.Select(v => v.MainEntryId).Concat(entry.Components.Select(c => c.ComponentEntryId)).ToArray();
        }, kept ? [s.Mains[1].Id, s.Mains[1].Id] : []);
    }

    /// <summary>FieldWorks can hold a loop through a sense</summary>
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

    /// <summary>Shuffled arrival on the second device, then a full rebuild</summary>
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
                < 6 => new AddVariantChange(new Variant
                {
                    Id = Guid.NewGuid(), VariantEntryId = Pick(entries).Id, MainEntryId = Pick(entries).Id,
                    MainSenseId = random.Next(4) > 0 ? Pick(s.Senses) : null, Types = [new() { Id = Pick(s.Types) }]
                }),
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
        var adds = copies.Where(c => c.ChangeEntities.Single().Change is AddVariantChange).OrderBy(_ => random.Next());
        var rest = copies.Where(c => c.ChangeEntities.Single().Change is not AddVariantChange).OrderBy(_ => random.Next());
        foreach (var chunk in adds.Concat(rest).Chunk(5)) await ((ISyncable)s.Devices.Second.DataModel).AddRangeFromSync(chunk);
        (await Setup.Shown(s.Devices.Second)).Should().Equal(shown);
        await s.Devices.Second.DataModel.RegenerateSnapshots();
        (await Setup.Shown(s.Devices.Second)).Should().Equal(shown);
        shown.Select(l => l.Split(' ')[0]).Should().OnlyHaveUniqueItems();
    }

    public static TheoryData<int> Seeds() => [.. Enumerable.Range(1, 10)];
}
