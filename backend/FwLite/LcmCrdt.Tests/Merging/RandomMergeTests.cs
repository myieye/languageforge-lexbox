using LcmCrdt.Changes;
using LcmCrdt.Changes.Comments;
using LcmCrdt.Changes.Entries;
using LcmCrdt.Changes.Merging;
using LcmCrdt.Tests.Changes;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using MiniLcm.Media;
using MiniLcm.Validators;
using SIL.Harmony;
using SIL.Harmony.Changes;
using SIL.Harmony.Core;
using SystemTextJsonPatch;
using Xunit.Abstractions;

namespace LcmCrdt.Tests.Merging;

/// <summary>
/// Random merges and edits on three devices that sync now and then, also in one direction only, with clocks that are ahead or behind.
/// Nothing may be gone that nobody deleted, neither itself nor what it was in. And what is merged into something must be in the text of that.
/// </summary>
public class RandomMergeTests(MergeDevices devices, ITestOutputHelper output) : IClassFixture<MergeDevices>
{
    private const int Histories = 12;
    private const int Steps = 14;

    [Theory]
    [InlineData(7)]
    [InlineData(11)]
    [InlineData(13)]
    public async Task NothingIsLost(int seed) => (await Run(seed, Histories, MergeWriter.Merge)).Should().BeEmpty();

    /// <summary>So the check can see a loss</summary>
    [Fact]
    public async Task WithTheOldChangeTypes_ThingsAreLost() => (await Run(7, Histories, MergeWriter.MergeWithOldTypes)).Should().NotBeEmpty();

    [Theory]
    [InlineData(17)]
    [InlineData(19)]
    public async Task WithUndo_NothingIsLost(int seed) => (await Run(seed, Histories, MergeWriter.Merge, withUndo: true)).Should().BeEmpty();

    /// <summary>
    /// People also give meanings semantic domains and take them away. An undo made before somebody's domain arrives can take it away, a known limit
    /// that new seeds can meet.
    /// </summary>
    [Theory]
    [InlineData(23)]
    [InlineData(29)]
    public async Task WithUndoAndDeletes_NothingElseIsLost(int seed) =>
        (await Run(seed, Histories, MergeWriter.Merge, withUndo: true, withDeletes: true)).Should().BeEmpty();

    /// <summary>The lookups that name the types find what going through everything does, also of what a merge moved, dropped or brought back</summary>
    [Fact]
    public async Task LookingAmongAFewTypesFindsWhatLookingAmongAllDoes()
    {
        await using var controlled = new ControlledDevices();
        await controlled.InitializeAsync();
        (await new RandomMergeTests(controlled, output).Run(31, histories: 4, MergeWriter.Merge, withUndo: true, withDeletes: true)).Should().BeEmpty();
        controlled.Control.ShouldHaveComparedLinks();
        controlled.Control.Homographs.Should().BePositive();
    }

    private sealed class ControlledDevices : MergeDevices, IAsyncDisposable
    {
        public LookupControl Control { get; } = new();
        protected override void ConfigureServices(IServiceCollection services) => Control.Register(services);
        async ValueTask IAsyncDisposable.DisposeAsync() => await DisposeAsync();
    }

    private delegate IChange[] MergeChanges(Words words, Guid source, Guid target, IReadOnlyDictionary<Guid, Guid>? combine, params IChange[] chosen);

    /// <returns>a line for each history that lost something</returns>
    private async Task<string[]> Run(int seed, int histories, MergeChanges merge, bool withUndo = false, bool withDeletes = false)
    {
        List<History> all = [];
        for (var i = 0; i < histories; i++)
        {
            var history = new History(devices, new Random(seed * 100_000 + i), merge, withUndo, withDeletes);
            await history.Run();
            all.Add(history);
        }

        await devices.ShouldAgree(async device =>
        {
            var words = await device.Words();
            // Also what isn't shown, and what the deleted ones remember
            var stored = await all.SelectMany(h => h.Names.Keys).ToAsyncEnumerable().Select(async (Guid id, CancellationToken _) => await device.Stored(id)).ToArrayAsync();
            return string.Join('\n', [.. all.Select(h => words.Show(h.Names)), .. stored]);
        });
        List<string> problems = [];
        foreach (var history in all)
        {
            if (!withUndo && await history.FindMissingTexts() is { Length: > 0 } missing) problems.Add($"{string.Join(", ", missing)} after {string.Join("; ", history.Log)}");
            if (await history.FindLost() is { Length: > 0 } lost) problems.Add(string.Join(", ", lost) + " after " + string.Join("; ", history.Log));
        }
        output.WriteLine($"{problems.Count} of {histories} histories lost something");
        problems.ForEach(output.WriteLine);
        return [.. problems];
    }

    private class History(MergeDevices devices, Random random, MergeChanges merge, bool withUndo, bool withDeletes)
    {
        public Dictionary<Guid, string> Names { get; } = [];
        public List<string> Log { get; } = [];
        private readonly Guid[] _entries = [Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid()];
        private readonly HashSet<Guid> _merged = [];
        private readonly HashSet<Guid> _removedPictures = [];
        private readonly HashSet<Guid> _deleted = [];
        private readonly HashSet<Guid> _deletedEntries = [];
        /// <summary>What was ever in, or linked to, or merged into something, on any device: it can go when that is deleted</summary>
        private readonly HashSet<(Guid Owner, Guid Id)> _owned = [];
        private readonly SemanticDomain[] _domains = [.. Enumerable.Range(1, 3).Select(i => new SemanticDomain { Id = Guid.NewGuid(), Code = $"{i}", Name = { { "en", $"{i}" } } })];
        private readonly HashSet<(Guid SenseId, Guid DomainId)> _givenDomains = [];
        private readonly HashSet<Guid> _removedDomains = [];
        /// <summary>Links that never were there: they closed a loop or repeated another one when somebody tried to add them</summary>
        private readonly Dictionary<Guid, DateTimeOffset> _refusedLinks = [];
        // Never the same time on two devices: then the random ids of the commits would decide, and a seed wouldn't always give the same history
        private readonly Dictionary<MergeDevices.Device, TimeSpan> _clocks = devices.All.Index()
            .ToDictionary(d => d.Item, d => TimeSpan.FromSeconds(random.Next(-8, 9) + d.Index / 10d));

        private T Pick<T>(IReadOnlyList<T> items) => items[random.Next(items.Count)];

        private Guid New(string name)
        {
            var id = Guid.NewGuid();
            Names[id] = name + Names.Count;
            return id;
        }

        private CreateSenseChange CreateSense(double order, Guid entryId)
        {
            var id = New("s");
            return new(new Sense { Id = id, Order = order, Gloss = { { "en", Names[id] } } }, entryId);
        }

        /// <summary>The headwords and glosses of all that becomes one, one after the other</summary>
        private static IChange[] JoinTexts(Words words, Guid source, Guid target, Dictionary<Guid, Guid> combine)
        {
            var headwords = words.Entries.ToDictionary(e => e.Id, e => e.LexemeForm["en"]);
            var glosses = words.Senses.ToDictionary(s => s.Id, s => s.Gloss["en"]);
            return
            [
                new JsonPatchChange<Entry>(target, new JsonPatchDocument<Entry>().Replace(e => e.LexemeForm["en"], $"{headwords[target]}; {headwords[source]}")),
                .. combine.GroupBy(c => c.Value, c => glosses[c.Key]).Select(sources => new JsonPatchChange<Sense>(sources.Key,
                    new JsonPatchDocument<Sense>().Replace(s => s.Gloss["en"], string.Join("; ", [glosses[sources.Key], .. sources]))))
            ];
        }

        /// <summary>
        /// Something that was merged, but isn't in the text of what it is in now. That can have a text too many: when its author knew a merge that
        /// another one, which arrives later, turned into none. And after an undo, because later edits stay
        /// </summary>
        public async Task<string[]> FindMissingTexts()
        {
            var words = Mine(await devices.Ann.Words());
            var texts = words.Entries.Select(e => (e.Id, e.LexemeForm["en"])).Concat(words.Senses.Select(s => (s.Id, s.Gloss["en"])))
                .ToDictionary(t => t.Id, t => t.Item2.Split("; ").ToHashSet());
            List<string> missing = [];
            foreach (var (id, name) in Names.Where(n => n.Value[0] is >= 'A' and <= 'D' or 's'))
            {
                var isIn = id;
                while (await devices.Ann.Latest(isIn) is IMergeable { DeletedAt: not null, Merged.IntoId: var into }) isIn = into;
                if (texts.TryGetValue(isIn, out var parts) && !parts.Contains(name)) missing.Add($"{Names[isIn]} lacks {name}");
            }
            return [.. missing];
        }

        /// <summary>Like a hybrid clock: what the device's own clock says, but after everything it has seen</summary>
        private async Task Commit(MergeDevices.Device device, params IChange[] changes)
        {
            var clock = devices.Now() + _clocks[device];
            device.LastSeen = clock > device.LastSeen ? clock : device.LastSeen.AddMilliseconds(1 + random.NextDouble());
            await device.Commit(device.LastSeen, changes);
        }

        private async Task Sync(params MergeDevices.Device[] others)
        {
            foreach (var device in others)
            {
                await device.SyncWith(devices.Server);
                device.LastSeen = devices.Server.LastSeen = new[] { device.LastSeen, devices.Server.LastSeen }.Max();
            }
        }

        /// <summary>The connection breaks after the first half</summary>
        private async Task SyncOneWay(MergeDevices.Device from, MergeDevices.Device to)
        {
            ISyncable source = from.Fixture.DataModel, target = to.Fixture.DataModel;
            await target.AddRangeFromSync((await source.GetChanges(await target.GetSyncState())).MissingFromClient);
            to.LastSeen = new[] { from.LastSeen, to.LastSeen }.Max();
        }

        public async Task Run()
        {
            for (var i = 0; i < _entries.Length; i++) Names[_entries[i]] = "ABCD"[i].ToString();
            if (withDeletes)
            {
                foreach (var domain in _domains) Names[domain.Id] = "d" + domain.Code;
                await Commit(devices.Server, [.. _domains.Select(d => new CreateSemanticDomainChange(d))]);
            }
            await Commit(devices.Server,
            [
                .. _entries.Select(id => new CreateEntryChange(new Entry { Id = id, LexemeForm = { { "en", Names[id] } } })),
                .. _entries.Select(id => CreateSense(1, id))
            ]);
            await Sync(devices.Ann, devices.Ben);
            foreach (var _ in Enumerable.Range(0, Steps))
            {
                var device = Pick(devices.All);
                Remember(Mine(await device.Words()));
                await Step(device);
                Remember(Mine(await device.Words()));
            }
            await Sync(devices.Ann, devices.Ben, devices.Ann);
        }

        private async Task Step(MergeDevices.Device device)
        {
            var words = Mine(await device.Words());
            var entries = words.Entries.OrderBy(e => Names[e.Id]).Select(e => e.Id).ToArray();
            var senses = words.Senses.OrderBy(s => Names[s.Id], StringComparer.Ordinal).ToArray();
            if (entries.Length == 0) return;
            var (a, b) = (Pick(entries), Pick(entries));
            var action = random.Next(withDeletes ? 20 : withUndo ? 15 : 13);
            switch (action)
            {
                case 0 or 1 or 2 when a != b:
                    var targets = senses.Where(s => s.EntryId == b).Select(s => s.Id).ToArray();
                    var combine = senses.Where(s => s.EntryId == a && targets.Length > 0 && random.Next(2) == 0).ToDictionary(s => s.Id, _ => Pick(targets));
                    var changes = merge(words, a, b, combine, JoinTexts(words, a, b, combine));
                    await Commit(device, changes);
                    _merged.Add(a);
                    _owned.UnionWith([(b, a), .. combine.Select(c => (c.Value, c.Key))]);
                    Did($"merges {Names[a]} into {Names[b]} [{string.Join(", ", combine.Select(c => $"{Names[c.Key]} into {Names[c.Value]}"))}]");
                    break;
                case 3:
                    await Commit(device, CreateSense(2, a));
                    Did($"adds {Names.Last().Value} to {Names[a]}");
                    break;
                case 4 when senses.Length > 0:
                    var sense = Pick(senses).Id;
                    await Commit(device, random.Next(2) == 0
                        ? new CreateExampleSentenceChange(new ExampleSentence { Id = New("e"), Order = 2 }, sense)
                        : new CreateSensePictureChange(new Picture { Id = New("p"), MediaUri = new MediaUri(Guid.NewGuid(), "test") }, sense));
                    Did($"adds {Names.Last().Value} to {Names[sense]}");
                    break;
                case 5 when a != b:
                    Guid? toSense = random.Next(2) == 0 ? senses.FirstOrDefault(s => s.EntryId == b)?.Id : null;
                    await Commit(device, random.Next(2) == 0
                        ? new AddEntryComponentChange(New("c"), 1, a, b, toSense)
                        : new AddVariantChange(New("v"), a, b, toSense));
                    Did($"links {Names[a]} to {Names[b]} {(toSense is null ? "" : Names[toSense.Value])}");
                    var link = Names.Last().Key;
                    if ((await device.Latest(link))?.DeletedAt is { } refusedAt) _refusedLinks.Add(link, refusedAt);
                    break;
                case 6:
                    var (subject, type) = random.Next(2) == 0 || senses.Length == 0 ? (a, SubjectType.Entry) : (Pick(senses).Id, SubjectType.Sense);
                    await Commit(device, new CreateCommentThreadChange(new CommentThread { Id = New("t"), SubjectId = subject, SubjectType = type }));
                    Did($"comments on {Names[subject]}");
                    break;
                case 7 when senses.Length > 0 && random.Next(3) == 0:
                    var moved = Pick(senses).Id;
                    await Commit(device, new MoveSenseToEntryChange(moved, a, 3));
                    Did($"moves {Names[moved]} to {Names[a]}");
                    break;
                case 8 or 9:
                    var client = device == devices.Server ? devices.Ann : device;
                    var direction = random.Next(4);
                    if (direction == 0) await SyncOneWay(client, devices.Server);
                    else if (direction == 1) await SyncOneWay(devices.Server, client);
                    else await Sync(client);
                    Did(direction switch { 0 => "only sends", 1 => "only receives", _ => "syncs" });
                    break;
                case 10 or 11 when senses.Length > 0 && merge != MergeWriter.MergeWithOldTypes:
                    var (combined, into) = (Pick(senses).Id, Pick(senses).Id);
                    if (combined == into) break;
                    var (text, ownText) = (senses.Single(s => s.Id == combined).Gloss["en"], senses.Single(s => s.Id == into).Gloss["en"]);
                    await Commit(device, new MergeChange<Sense>(combined, into, included: [.. new[] { combined, into }.SelectMany(words.MergedHere)],
                        edits: [new JsonPatchChange<Sense>(into, new JsonPatchDocument<Sense>().Replace(s => s.Gloss["en"], $"{ownText}; {text}"))]));
                    _owned.Add((into, combined));
                    Did($"combines {Names[combined]} into {Names[into]}");
                    break;
                case 12 when senses.FirstOrDefault(s => s.Pictures.Count > 0) is { } withPicture:
                    var removed = Pick(withPicture.Pictures).Id;
                    _removedPictures.Add(removed);
                    await Commit(device, new RemoveSensePictureChange(removed, withPicture.Id));
                    Did($"removes {Names[removed]} from {Names[withPicture.Id]}");
                    break;
                case 13 or 14 when _merged.Count > 0:
                    var source = Pick([.. _merged]);
                    if (await device.Latest(source) is not Entry { Merged: not null }) break;
                    await Commit(device, await MergeWriter.Undo(device, source));
                    Did($"undoes the merge of {Names[source]}");
                    break;
                case 15:
                    var delete = random.Next(2) == 0 || senses.Length == 0 ? await MergeWriter.Delete<Entry>(device, a) : await MergeWriter.Delete<Sense>(device, Pick(senses).Id);
                    await Commit(device, delete);
                    _deleted.Add(delete.EntityId);
                    await RememberDeletedEntry(device, delete.EntityId);
                    Did($"deletes {Names[delete.EntityId]}");
                    break;
                case 16 or 17 or 18 when senses.Length > 0:
                    var (given, receiver) = (Pick(_domains), Pick(senses));
                    if (receiver.SemanticDomains.Any(d => d.Id == given.Id)) break;
                    await Commit(device, new AddSemanticDomainChange(given, receiver.Id));
                    _givenDomains.Add((receiver.Id, given.Id));
                    Did($"gives {Names[given.Id]} to {Names[receiver.Id]}");
                    break;
                case 19 when senses.FirstOrDefault(s => s.SemanticDomains.Count > 0) is { } withDomain:
                    var removedDomain = withDomain.SemanticDomains[0].Id;
                    _removedDomains.Add(removedDomain);
                    await Commit(device, new RemoveSemanticDomainChange(removedDomain, withDomain.Id));
                    Did($"removes {Names[removedDomain]} from {Names[withDomain.Id]}");
                    break;
            }

            void Did(string what) => Log.Add($"{(device == devices.Ann ? "Ann" : device == devices.Ben ? "Ben" : "Server")} {what}");
        }

        private void Remember(Words words) => _owned.UnionWith([
            .. words.Senses.Select(s => (s.EntryId, s.Id)),
            .. words.Senses.SelectMany(s => s.Pictures.Select(p => (s.Id, p.Id))),
            .. words.Examples.Select(e => (e.SenseId, e.Id)),
            .. words.Threads.Select(t => (t.SubjectId, t.Id)),
            .. words.Components.SelectMany(c => new[] { c.ComplexFormEntryId, c.ComponentEntryId, c.ComponentSenseId ?? c.ComponentEntryId }.Select(id => (id, c.Id))),
            .. words.Variants.SelectMany(v => new[] { v.VariantEntryId, v.MainEntryId, v.MainSenseId ?? v.MainEntryId }.Select(id => (id, v.Id)))
        ]);

        /// <summary>With what is merged into it, as far as the device knows</summary>
        private async Task RememberDeletedEntry(MergeDevices.Device device, Guid id)
        {
            if (await device.Latest(id) is not Entry entry) return;
            _deletedEntries.Add(id);
            foreach (var mergedId in entry.MergedHere ?? []) await RememberDeletedEntry(device, mergedId);
        }

        private HashSet<Guid> FindDeleted()
        {
            HashSet<Guid> deleted = [.. _deleted];
            while (true)
            {
                var count = deleted.Count;
                deleted.UnionWith(_owned.Where(o => deleted.Contains(o.Owner)).Select(o => o.Id));
                if (deleted.Count == count) return deleted;
            }
        }

        private Words Mine(Words words) => new(
            [.. words.Entries.Where(e => Names.ContainsKey(e.Id))],
            [.. words.Senses.Where(s => Names.ContainsKey(s.Id))],
            [.. words.Examples.Where(e => Names.ContainsKey(e.Id))],
            [.. words.Components.Where(c => Names.ContainsKey(c.ComplexFormEntryId))],
            [.. words.Variants.Where(v => Names.ContainsKey(v.VariantEntryId))],
            [.. words.Threads.Where(t => Names.ContainsKey(t.Id))]);

        public async Task<string[]> FindLost()
        {
            var device = devices.Ann;
            var words = Mine(await device.Words());
            List<string> lost = [];
            var deleted = FindDeleted();
            foreach (var (senseId, domainId) in _givenDomains.Where(g => !deleted.Contains(g.SenseId) && !_removedDomains.Contains(g.DomainId)))
            {
                var now = await Follow(senseId);
                if (words.Senses.Any(s => s.Id == now && s.SemanticDomains.Any(d => d.Id == domainId))) continue;
                lost.Add($"{Names[domainId]} of {Names[senseId]}");
            }
            foreach (var (id, name) in Names.Where(n => !deleted.Contains(n.Key)))
            {
                if (_domains.Any(d => d.Id == id)) continue;
                if (_removedPictures.Contains(id) || words.Senses.Any(s => s.Pictures.Any(p => p.Id == id))) continue;
                if (!await IsThere(id)) lost.Add(name);
            }
            foreach (var id in _entries.Where(id => !_deletedEntries.Contains(id)))
            {
                if (!IsLive(await Follow(id))) lost.Add($"{Names[id]}, which nobody deleted");
            }
            return [.. lost];

            async Task<bool> IsThere(Guid id) => await device.Latest(id) switch
            {
                Entry entry => words.Entries.Any(e => e.Id == entry.Id) || entry.Merged is not null,
                Sense sense => IsLive(await Follow(sense.Id)),
                ExampleSentence example => words.Examples.Any(e => e.Id == example.Id),
                CommentThread thread => IsLive(thread.SubjectId),
                ComplexFormComponent c => words.Components.Any(o => o.Id == c.Id)
                    || await HadToGo(c, o => (o.ComplexFormEntryId, o.ComponentEntryId, o.ComponentSenseId))
                    || await IsSaidByAnother(c.ToLink(), c.ComplexFormEntryId, c.ComponentEntryId, c.ComponentSenseId,
                        words.Components.Select(o => (o.ComplexFormEntryId, o.ComponentEntryId, o.ComponentSenseId))),
                Variant v => words.Variants.Any(o => o.Id == v.Id)
                    || await HadToGo(v, o => o.Key())
                    || await IsSaidByAnother(v.ToLink(), v.VariantEntryId, v.MainEntryId, v.MainSenseId, words.Variants.Select(o => o.Key())),
                _ => false
            };

            bool IsLive(Guid id) => words.Entries.Any(e => e.Id == id) || words.Senses.Any(s => s.Id == id);

            async Task<Guid> Follow(Guid id)
            {
                while (await device.Latest(id) is IMergeable { DeletedAt: not null, Merged.IntoId: var into }) id = into;
                return id;
            }

            // When it went, it linked a word to itself or repeated another link, whatever happened to the words later
            async Task<bool> HadToGo<T>(T link, Func<T, (Guid From, Guid To, Guid? ToSense)> ends) where T : class, IObjectWithId
            {
                if (await WhenItWent(link) is not { } commit) return false;
                // The loop may be gone by now, but that doesn't add the link. A link that was there at first in the final order still counts.
                if (_refusedLinks.TryGetValue(link.Id, out var refusedAt) && commit.DateTime == refusedAt) return true;
                await using var then = await device.Fixture.DataModel.OpenAtCommit(commit);
                var (from, to, toSense) = ends(link);
                if (from == (toSense is null ? to : (await then.Get<Sense>(toSense.Value))?.EntryId)) return true;
                foreach (var id in Names.Keys.Where(id => id != link.Id))
                {
                    if ((await then.GetSnapshot(id))?.Entity.DbObject is T { DeletedAt: null } other && ends(other) is var otherEnds
                        && (otherEnds.From, otherEnds.ToSense ?? otherEnds.To) == (from, toSense ?? to) && await IsThere(id)) return true;
                }
                return false;
            }

            // Its DeletedAt can be later: Harmony sets it again when a word that it links is deleted
            async Task<Commit?> WhenItWent(IObjectWithId link)
            {
                if (link.DeletedAt is not { } deletedAt) return null;
                Commit? went = null;
                var commits = await device.Fixture.DbContext.Set<Commit>().AsNoTracking().Where(c => c.HybridDateTime.DateTime <= deletedAt).ToArrayAsync();
                foreach (var commit in commits.OrderByDescending(c => c.CompareKey))
                {
                    await using var then = await device.Fixture.DataModel.OpenAtCommit(commit);
                    if (await then.GetSnapshot(link.Id) is not { EntityIsDeleted: true }) break;
                    went = commit;
                }
                return went;
            }

            // A link may only go when it linked a word to itself, repeats another link, or closes a loop
            async Task<bool> IsSaidByAnother(LinkGraph.Link link, Guid from, Guid to, Guid? toSense, IEnumerable<(Guid From, Guid To, Guid? ToSense)> others)
            {
                if (from == to) return true;
                from = await Follow(from);
                if (toSense is not null) toSense = await Follow(toSense.Value);
                if (toSense is not null && words.Senses.All(s => s.Id != toSense)) return false;
                to = toSense is null ? await Follow(to) : words.Senses.Single(s => s.Id == toSense).EntryId;
                if (from == to || others.Contains((from, to, toSense))) return true;
                var links = words.Components.Select(c => c.ToLink()).Concat(words.Variants.Select(v => v.ToLink())).ToLookup(l => l.FromEntryId);
                return await LinkGraph.WouldCreateLoop(new(from, to, link.ToSense), id => links[id].ToAsyncEnumerable(), throughSenses: false);
            }
        }
    }
}
