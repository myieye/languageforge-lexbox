using LcmCrdt.Changes;
using LcmCrdt.Changes.Merging;
using LcmCrdt.Merging;
using LcmCrdt.Tests.Merging;
using LcmCrdt.Tests.Utils;
using SIL.Harmony;
using SIL.Harmony.Changes;
using SIL.Harmony.Core;
using SystemTextJsonPatch;

namespace LcmCrdt.Tests.Homographs;

/// <summary>
/// Random edits on three devices that sync now and then. Every device has the same numbers, also after replaying everything, and they are
/// 1, 2, 3 and so on in every group, or 0. HOMOGRAPH_SEEDS (a number) runs more histories.
/// </summary>
public class RandomHomographTests(MergeDevices devices) : IClassFixture<MergeDevices>
{
    private static readonly int Seeds = int.Parse(Environment.GetEnvironmentVariable("HOMOGRAPH_SEEDS") ?? "3");
    private const int Steps = 40;
    private static readonly MorphTypeKind[] MorphTypes = [MorphTypeKind.Stem, MorphTypeKind.Root, MorphTypeKind.Suffix, MorphTypeKind.Unknown];

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task EveryGroupIsNumberedTheSameWayEverywhere(bool withOldApp)
    {
        for (var seed = 1; seed <= Seeds; seed++) await Run(new Random(seed), $"seed {seed}", withOldApp);
    }

    private async Task Run(Random random, string because, bool withOldApp)
    {
        var prefix = Guid.NewGuid().ToString("N");
        Guid[] ids = [.. Enumerable.Range(0, 7).Select(_ => Guid.NewGuid())];
        await devices.SyncAll();
        await devices.Server.Commit(devices.Now(), [.. ids.Select(Create)]);
        await devices.Server.Commit(devices.Now(), [.. ids.Skip(4).Select(id => new DeleteChange<Entry>(id))]);
        for (var i = 0; i < 6; i++) devices.Now(); // clocks are wrong by up to 6 seconds, but no edit comes before its word
        await devices.SyncAll();
        for (var step = 0; step < Steps; step++)
        {
            var device = Pick(devices.All);
            if (random.Next(4) == 0) await device.SyncWith(devices.Server == device ? Pick([devices.Ann, devices.Ben]) : devices.Server);
            var words = await device.Words();
            var live = words.Entries.Select(e => e.Id).ToHashSet();
            // As many as an app writes in one commit, and never for a word the device doesn't know
            IChange[] changes = [.. Enumerable.Range(0, random.Next(1, 4)).SelectMany(_ => Edit(words, live))];
            if (changes.Length == 0) continue;
            var merged = random.Next(8) == 0 ? await FindMerged(device) : null;
            if (merged is not null) changes = await MergeWriter.Undo(device, merged.Value);
            var isOld = withOldApp && random.Next(3) == 0 && !changes.Any(c => c is MergeChange<Entry> or UndoMergeChange<Entry> or UndoMergeChange<Sense>);
            var commit = SyncedCommit.Create(new HybridDateTime(devices.Now().AddSeconds(random.Next(-6, 1)), 0), changes);
            foreach (var change in commit.ChangeEntities) change.AuthoredModelVersion = LcmCrdtKernel.HomographsModelVersion - (isOld ? 1 : 0);
            await ((ISyncable)device.Fixture.DataModel).AddRangeFromSync([commit]);
        }
        await devices.SyncAll();

        await devices.ShouldAgree(async device =>
        {
            var entries = (await device.Words()).Entries.Where(e => ids.Contains(e.Id)).ToArray();
            if (!withOldApp)
            {
                foreach (var group in entries.GroupBy(e => (Headword(e), e.MorphType == MorphTypeKind.Suffix)))
                {
                    var expected = group.Key.Item1.Length == 0 || group.Count() == 1 ? Enumerable.Repeat(0, group.Count()) : Enumerable.Range(1, group.Count());
                    group.Select(e => e.HomographNumber).Order().Should().Equal(expected, "{0}", because);
                }
            }
            var stored = await ids.ToAsyncEnumerable().Select(async (Guid id, CancellationToken _) => await device.Stored(id)).ToArrayAsync();
            return string.Join('\n', [because, .. entries.OrderBy(e => e.Id).Select(e => $"{e.Id} {e.HomographNumber}"), .. stored]);
        });

        async Task<Guid?> FindMerged(MergeDevices.Device device)
        {
            foreach (var id in ids)
            {
                if (await device.Latest(id) is Entry { Merged: not null }) return id;
            }
            return null;
        }

        T Pick<T>(IReadOnlyList<T> items) => items[random.Next(items.Count)];
        string Form() => random.Next(6) == 0 ? "" : prefix + random.Next(3);
        string Headword(Entry e) => !string.IsNullOrEmpty(e.CitationForm["en"]) ? e.CitationForm["en"] : e.LexemeForm["en"] ?? "";
        IChange Create(Guid id) => new CreateEntryChange(new Entry { Id = id, LexemeForm = { ["en"] = Form() }, MorphType = Pick(MorphTypes) });
        IChange Patch(Guid id, Action<JsonPatchDocument<Entry>> edit)
        {
            var patch = new JsonPatchDocument<Entry>();
            edit(patch);
            return new JsonPatchChange<Entry>(id, patch);
        }

        IEnumerable<IChange> Edit(Words words, HashSet<Guid> live)
        {
            if (ids.Except(live).ToArray() is { Length: > 0 } missing && random.Next(4) == 0)
            {
                var id = Pick(missing);
                live.Add(id);
                return [Create(id)];
            }
            if (ids.Where(i => words.Entries.Any(e => e.Id == i)).ToArray() is not { Length: > 1 } known) return [];
            var word = Pick(known);
            var other = Pick(known);
            return random.Next(8) switch
            {
                0 or 1 => [Patch(word, p => p.Replace(e => e.LexemeForm["en"], Form()))],
                2 => [Patch(word, p => p.Replace(e => e.CitationForm["en"], Form()))],
                3 => [Patch(word, p => p.Replace(e => e.MorphType, Pick(MorphTypes)))],
                4 or 5 => [new DeleteChange<Entry>(word)],
                6 when word != other => [EntryMerge.MergeEntries(word, other)],
                _ => []
            };
        }
    }
}
