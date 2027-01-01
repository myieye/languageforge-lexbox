using LcmCrdt.Data;
using LcmCrdt.Merging;
using Microsoft.EntityFrameworkCore;
using SIL.Harmony.Core;
using Xunit.Abstractions;

namespace LcmCrdt.Tests.Merging;

/// <summary>
/// A team that syncs nearby and with Lexbox, in any order. Ann merges words, and chooses the text for the result.
/// What she saw in them and left out must not come back, and what she didn't know about must get there.
/// </summary>
public class LeftOutOfAMergeTests(ITestOutputHelper output)
{
    /// <summary>LEFT_OUT_ORDERS=1000 for more</summary>
    private static readonly int Orders = int.TryParse(Environment.GetEnvironmentVariable("LEFT_OUT_ORDERS"), out var count) ? count : 3;
    private const int Lexbox = 3;
    private static readonly string[] Names = ["Ann", "Ben", "Cid", "Lexbox"];
    private static readonly (int From, int To)[] Syncs = [(0, Lexbox), (1, Lexbox), (2, Lexbox), (0, 1), (1, 0), (0, 2), (2, 0), (1, 2), (2, 1)];

    private enum Typed { BeforeTheSyncs, BeforeTheMerge, AfterTheMerge }

    private record Case(Guid Merged, Guid Into, int Author, Typed When, bool IsInMerged)
    {
        public bool WasSeen { get; set; }
        public override string ToString() => $"{Names[Author]} typed {When} in {(IsInMerged ? "the merged word" : "the other word")}, seen: {WasSeen}";
    }

    public static IEnumerable<object[]> Seeds() => Enumerable.Range(0, Orders).SelectMany(i => new object[][] { [i, false], [i, true] });

    /// <param name="interrupted">the app is closed after half of the syncs, before it could write</param>
    [Theory]
    [MemberData(nameof(Seeds))]
    public async Task OnlyWhatSheDidNotKnowIsTakenAlong(int seed, bool interrupted)
    {
        var random = new Random(seed);
        var (before, after) = (Pick(random.Next(1, 4)), Pick(random.Next(0, 5)));
        var order = $"{string.Join(", ", before.Select(Name))} | merge | {string.Join(", ", after.Select(Name))}";
        List<MiniLcmApiFixture> devices = [];
        try
        {
            for (var i = 0; i < 4; i++)
            {
                devices.Add(MiniLcmApiFixture.Create(seedWs: i == 0));
                await devices[i].InitializeAsync();
            }
            var ann = devices[0].Api;
            List<Case> cases = [];
            foreach (var author in new[] { 0, 1, 2 })
            foreach (var when in Enum.GetValues<Typed>())
            foreach (var isInMerged in new[] { true, false })
            {
                if (author == 0 && when == Typed.AfterTheMerge) continue;
                var (merged, into) = (await ann.CreateEntry(new() { LexemeForm = { ["en"] = "merged" } }), await ann.CreateEntry(new() { LexemeForm = { ["en"] = "into" } }));
                cases.Add(new(merged.Id, into.Id, author, when, isInMerged));
            }
            foreach (var i in new[] { 0, 1, 2 }) await Sync((i, Lexbox));

            await Type(Typed.BeforeTheSyncs);
            foreach (var sync in before) await Sync(sync, interrupted && random.Next(2) == 0);
            await Type(Typed.BeforeTheMerge);
            foreach (var c in cases)
            {
                var (merged, into) = ((await ann.GetEntry(c.Merged))!, (await ann.GetEntry(c.Into))!);
                c.WasSeen = (c.IsInMerged ? merged : into).Note.Count > 0;
                var result = into.Copy();
                result.Note = new() { ["en"] = new("chosen", "en") };
                await ann.MergeEntries(merged, into, result, new Dictionary<Guid, Guid>());
            }
            await Type(Typed.AfterTheMerge);
            foreach (var sync in after) await Sync(sync, interrupted && random.Next(2) == 0);
            for (var round = 0; round < 2; round++) foreach (var i in new[] { 0, 1, 2 }) await Sync((i, Lexbox));

            List<string> wrong = [];
            foreach (var i in new[] { 0, 1, 2 })
            {
                var written = await Sync((i, Lexbox));
                if (written > 0) wrong.Add($"{Names[i]} writes again");
                foreach (var c in cases)
                {
                    var note = (await devices[i].Api.GetEntry(c.Into))!.Note["en"].GetPlainText();
                    if (c.WasSeen && note != "chosen") wrong.Add($"{Names[i]} has '{note}': {c}");
                    if (!c.WasSeen && c.IsInMerged && !MergedTexts.HasPart(note, "typed")) wrong.Add($"{Names[i]} has '{note}': {c}");
                }
            }
            foreach (var w in wrong) output.WriteLine($"{seed} [{order}] {w}");
            wrong.Should().BeEmpty(order);

            async Task Type(Typed when)
            {
                foreach (var c in cases.Where(c => c.When == when))
                {
                    var api = devices[c.Author].Api;
                    var entry = (await api.GetEntry(c.IsInMerged ? c.Merged : c.Into))!;
                    await api.UpdateEntry(entry, entry with { Note = new() { ["en"] = new("typed", "en") } });
                }
            }
        }
        finally
        {
            foreach (var device in devices) await device.DisposeAsync();
        }

        (int From, int To)[] Pick(int count) => [.. Enumerable.Range(0, count).Select(_ => Syncs[random.Next(Syncs.Length)])];
        static string Name((int From, int To) sync) => $"{Names[sync.From]} -> {Names[sync.To]}";

        async Task<int> Sync((int From, int To) sync, bool isCut = false)
        {
            var (device, other) = (devices[sync.From], devices[sync.To]);
            var results = await device.DataModel.SyncWith(other.DataModel);
            if (isCut) return 0;
            var late = await device.GetService<LateEditsOfMerged>().TakeAlong(results.MissingFromLocal, results.MissingFromRemote, withUndated: sync.To == Lexbox);
            if (late.ChangedEntryIds.Length > 0) await device.DataModel.SyncWith(other.DataModel);
            if (sync.To == Lexbox)
            {
                await using var db = await device.GetService<IDbContextFactory<LcmCrdtDbContext>>().CreateDbContextAsync();
                await device.GetService<SyncRepository>().UpdateSyncDate(DateTimeOffset.UtcNow, await db.Set<Commit>().Select(c => c.Id).ToArrayAsync());
            }
            return late.ChangedEntryIds.Length;
        }
    }
}
