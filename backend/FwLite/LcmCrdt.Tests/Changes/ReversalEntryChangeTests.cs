using System.Reflection;
using LcmCrdt.Changes;
using LcmCrdt.Data;
using Microsoft.EntityFrameworkCore;
using SIL.Harmony;
using SIL.Harmony.Changes;
using SIL.Harmony.Core;
using SystemTextJsonPatch;
using Xunit.Abstractions;

namespace LcmCrdt.Tests.Changes;

/// <summary>
/// Devices write commits offline. Every order in time is combined with every order of arrival, and each arrival order
/// must give the same result, both step by step and after a full rebuild.
/// </summary>
public class ReversalEntryChangeTests(ITestOutputHelper output) : IAsyncLifetime
{
    private readonly MiniLcmApiFixture _fixture = MiniLcmApiFixture.Create();

    public Task InitializeAsync() => _fixture.InitializeAsync();
    public Task DisposeAsync() => _fixture.DisposeAsync();

    private delegate IChange[] Write(Func<string, Guid> id);
    private record Op(string Name, string Device, Write Write);

    private static DateTimeOffset _clock = DateTimeOffset.UtcNow.AddHours(1);
    private readonly Dictionary<Guid, string> _names = [];
    private readonly Dictionary<string, Guid> _clients = [];

    private Commit NewCommit(string device, IChange[] changes)
    {
        var commit = (Commit)Activator.CreateInstance(typeof(Commit), BindingFlags.Instance | BindingFlags.NonPublic, null,
            [Guid.NewGuid(), new HybridDateTime(_clock = _clock.AddSeconds(1), 0)], null)!;
        if (!_clients.TryGetValue(device, out var clientId)) clientId = _clients[device] = Guid.NewGuid();
        typeof(CommitBase).GetProperty(nameof(CommitBase.ClientId))!.SetValue(commit, clientId);
        commit.ChangeEntities.AddRange(changes.Select((c, i) => new ChangeEntity<IChange>
        {
            Change = c, CommitId = commit.Id, EntityId = c.EntityId, Index = i,
            AuthoredModelVersion = _fixture.HarmonyConfig.CurrentModelVersion
        }));
        return commit;
    }

    private Task Receive(params Commit[] commits) => ((ISyncable)_fixture.DataModel).AddRangeFromSync(commits);

    /// <summary>Nobody sends a commit before the earlier ones they made</summary>
    private static IEnumerable<T[]> Orders<T>(T[] items, Func<T, string> device)
    {
        if (items.Length == 0) return [[]];
        return items.GroupBy(device).Select(g => g.First())
            .SelectMany(next => Orders([.. items.Where(i => !ReferenceEquals(i, next))], device).Select(rest => (T[])[next, .. rest]));
    }

    /// <returns>For example "x y&lt;x[s1,s2]": what readers get, y is a subentry of x</returns>
    private async Task<string> Read(HashSet<Guid> ids)
    {
        var entries = (await _fixture.Api.GetReversalEntries().ToArrayAsync()).Where(e => ids.Contains(e.Id)).ToArray();
        // As a reader finds them from the sense, which goes through the lookup table
        foreach (var senseId in ids.Where(id => _names[id].StartsWith('s')))
        {
            var ofSense = await _fixture.Api.GetReversalEntriesForSense(senseId).ToArrayAsync();
            ofSense.Should().BeEquivalentTo(entries.Where(e => e.SenseIds.Contains(senseId)));
        }
        return string.Join(' ', entries.OrderBy(e => _names[e.Id]).Select(e =>
            _names[e.Id] + (e.ParentId is { } parent ? "<" + _names[parent] : "") + (e.SenseIds.Count == 0 ? "" : $"[{string.Join(',', e.SenseIds.Select(s => _names[s]))}]")));
    }

    private async Task AssertLookupMatchesTheEntries()
    {
        var expected = (await _fixture.DbContext.ReversalEntries.ToArrayAsync()).SelectMany(e => e.SenseIds.Select(s => (s, e.Id)));
        var actual = await _fixture.DbContext.ReversalEntrySenses.ToArrayAsync();
        actual.Select(l => (l.SenseId, l.ReversalEntryId)).Should().BeEquivalentTo(expected);
    }

    private static readonly Write Base = id =>
    [
        new CreateEntryChange(new Entry { Id = id("e1"), LexemeForm = { { "en", "one" } } }),
        new CreateEntryChange(new Entry { Id = id("e2"), LexemeForm = { { "en", "two" } } }),
        ..new[] { "s1", "s2", "s3" }.Select(s => new CreateSenseChange(new Sense { Id = id(s), EntryId = id("e1"), Gloss = { { "en", s } } }, id("e1"))),
    ];

    /// <returns>"operations in the order of their time: result", one for each order</returns>
    private async Task<string[]> Run(Write setup, params Op[] ops)
    {
        var results = new List<string>();
        var reads = new List<(HashSet<Guid> Ids, string Result, string Order)>();
        foreach (var timeOrder in Orders(ops, o => o.Device))
        {
            var order = string.Join(" < ", timeOrder.Select(o => o.Name));
            var perArrival = new HashSet<string>();
            foreach (var arrival in Orders([.. timeOrder.Select((o, i) => Tuple.Create(o.Device, i))], o => o.Item1))
            {
                foreach (var oneByOne in new[] { true, false })
                {
                    var ids = new Dictionary<string, Guid>();
                    Guid Id(string name)
                    {
                        if (ids.TryGetValue(name, out var id)) return id;
                        _names[id = Guid.NewGuid()] = name;
                        return ids[name] = id;
                    }
                    var baseCommit = NewCommit("base", [.. Base(Id), .. setup(Id)]);
                    var commits = timeOrder.Select(o => NewCommit(o.Device, o.Write(Id))).ToArray();
                    await Receive(baseCommit);
                    if (oneByOne) foreach (var a in arrival) await Receive(commits[a.Item2]);
                    else await Receive(commits);
                    var result = await Read([.. ids.Values]);
                    perArrival.Add(result);
                    reads.Add(([.. ids.Values], result, order));
                }
            }
            perArrival.Should().ContainSingle("the order of arrival must not matter ({0})", order);
            results.Add($"{order}: {perArrival.Single()}");
        }

        await AssertLookupMatchesTheEntries();
        await _fixture.DataModel.RegenerateSnapshots();
        foreach (var (ids, result, order) in reads) (await Read(ids)).Should().Be(result, "a full rebuild must give the same ({0})", order);
        await AssertLookupMatchesTheEntries();
        foreach (var result in results) output.WriteLine(result);
        return [.. results];
    }

    private static CreateReversalEntryChange Create(Func<string, Guid> id, string name, string? parent = null, params string[] senses) =>
        new(new ReversalEntry
        {
            Id = id(name), WritingSystem = "en", Form = { { "en", name } }, ParentId = parent is null ? null : id(parent), SenseIds = [.. senses.Select(id)]
        });
    private static DeleteChange<ReversalEntry> Delete(Guid id) => new(id);
    // the way an entry is restored
    private static JsonPatchChange<T> Undelete<T>(Guid id) where T : class, IObjectWithId => new(id, new JsonPatchDocument<T>().Replace(e => e.DeletedAt, null));
    private static JsonPatchChange<Sense> UndeleteSense(Guid id, Guid entryId) =>
        new(id, new JsonPatchDocument<Sense>().Replace(s => s.DeletedAt, null).Replace(s => s.EntryId, entryId));
    private static Op Link(string device, string entry, string sense, string? after = null) =>
        new($"link {sense}", device, id => [new AddReversalSenseChange(id(entry), id(sense), after is null ? null : id(after))]);
    private static Op Move(string device, string entry, string? parent) =>
        new($"{entry} under {parent}", device, id => [new SetReversalEntryParentChange(id(entry), parent is null ? null : id(parent))]);

    [Fact]
    public async Task ADeletedSenseIsHidden()
    {
        (await Run(id => [Create(id, "r", null, "s2")],
            Link("A", "r", "s1", "s2"), new("delete s1", "B", id => [new DeleteChange<Sense>(id("s1"))]), Link("C", "r", "s3", "s2")))
            .Should().BeEquivalentTo(
                "link s1 < delete s1 < link s3: r[s2,s3]", "link s1 < link s3 < delete s1: r[s2,s3]", "delete s1 < link s1 < link s3: r[s2,s3]",
                "delete s1 < link s3 < link s1: r[s2,s3]", "link s3 < link s1 < delete s1: r[s2,s3]", "link s3 < delete s1 < link s1: r[s2,s3]");

        (await Run(id => [Create(id, "r", null, "s1")], new Op("delete e1", "A", id => [new DeleteChange<Entry>(id("e1"))]), Link("B", "r", "s2")))
            .Should().AllSatisfy(r => r.Should().EndWith(": r"));
    }

    [Fact]
    public async Task ARestoredSenseHasItsLinksAgain()
    {
        Write setup = id => [Create(id, "q"), Create(id, "r", null, "s1", "s2")];
        Op delete = new("delete", "A", id => [new DeleteChange<Sense>(id("s1"))]);
        Op restore = new("restore", "A", id => [UndeleteSense(id("s1"), id("e1"))]);

        (await Run(setup, delete, restore)).Should().Equal("delete < restore: q r[s1,s2]");
        // also what another device linked or unlinked in between
        (await Run(setup, delete, restore, Link("B", "q", "s1"))).Should().HaveCount(3).And.AllSatisfy(r => r.Should().EndWith(": q[s1] r[s1,s2]"));
        (await Run(setup, delete, restore, new Op("unlink", "B", id => [new RemoveReversalSenseChange(id("r"), id("s1"))])))
            .Should().HaveCount(3).And.AllSatisfy(r => r.Should().EndWith(": q r[s2]"));
    }

    [Fact]
    public async Task LinksFromEveryDeviceAreKept_AndTheirPlacesAreTheSameEverywhere()
    {
        (await Run(id => [Create(id, "r", null, "s1")], Link("A", "r", "s2", "s1"), Link("B", "r", "s3", "s1"))).Should().BeEquivalentTo(
            "link s2 < link s3: r[s1,s3,s2]", "link s3 < link s2: r[s1,s2,s3]");
        (await Run(id => [Create(id, "r")], Link("A", "r", "s1"), Link("B", "r", "s1"))).Should().AllSatisfy(r => r.Should().EndWith(": r[s1]"));
        (await Run(id => [Create(id, "r", null, "s1", "s2")], Link("A", "r", "s3", "s1"), new Op("unlink s1", "B", id => [new RemoveReversalSenseChange(id("r"), id("s1"))])))
            .Should().BeEquivalentTo("link s3 < unlink s1: r[s3,s2]", "unlink s1 < link s3: r[s2,s3]");
    }

    [Fact]
    public async Task UnlinkAndLinkAgain_TheLaterOneWins()
    {
        Op unlink = new("unlink s1", "A", id => [new RemoveReversalSenseChange(id("r"), id("s1"))]);
        Op moveToEnd = new("move s1", "B", id => [new RemoveReversalSenseChange(id("r"), id("s1")), new AddReversalSenseChange(id("r"), id("s1"), id("s2"))]);
        (await Run(id => [Create(id, "r", null, "s1", "s2")], unlink, moveToEnd)).Should().BeEquivalentTo(
            "unlink s1 < move s1: r[s2,s1]", "move s1 < unlink s1: r[s2]");
    }

    [Fact]
    public async Task EntryDeletedWhileItIsLinked_StaysDeleted()
    {
        (await Run(id => [Create(id, "q"), Create(id, "r")], new Op("delete r", "A", id => [Delete(id("r"))]), Link("B", "r", "s1"), Link("C", "q", "s1")))
            .Should().HaveCount(6).And.AllSatisfy(r => r.Should().EndWith(": q[s1]"));
    }

    [Fact]
    public async Task ARestoredEntryHasItsSubentriesAndLinksAgain()
    {
        Write setup = id => [Create(id, "x", null, "s1"), Create(id, "y", "x", "s2")];
        Op delete = new("delete", "A", id => [Delete(id("x"))]);
        Op restore = new("restore", "A", id => [Undelete<ReversalEntry>(id("x"))]);
        Op createAgain = new("create", "A", id => [Create(id, "x", null, "s3")]);

        (await Run(setup, delete)).Should().Equal("delete: y[s2]");
        (await Run(setup, delete, restore)).Should().Equal("delete < restore: x[s1] y<x[s2]");
        (await Run(setup, delete, createAgain)).Should().Equal("delete < create: x[s3] y<x[s2]");
        (await Run(setup, delete, restore, Link("B", "x", "s3", "s1"))).Should().HaveCount(3).And.AllSatisfy(r => r.Should().EndWith(": x[s1,s3] y<x[s2]"));
    }

    [Fact]
    public async Task ParentDeletedWhileASubentryIsAdded_TheSubentryIsKeptAtTheTop()
    {
        Op deleteParent = new("delete x", "A", id => [Delete(id("x"))]);
        (await Run(id => [Create(id, "x")], deleteParent, new Op("add y", "B", id => [Create(id, "y", "x", "s1")])))
            .Should().HaveCount(2).And.AllSatisfy(r => r.Should().EndWith(": y[s1]"));
        (await Run(id => [Create(id, "x"), Create(id, "y")], deleteParent, Move("B", "y", "x")))
            .Should().HaveCount(2).And.AllSatisfy(r => r.Should().EndWith(": y"));
        Op restoreParent = new("restore x", "A", id => [Undelete<ReversalEntry>(id("x"))]);
        (await Run(id => [Create(id, "x"), Create(id, "y")], deleteParent, restoreParent, Move("B", "y", "x")))
            .Should().HaveCount(3).And.AllSatisfy(r => r.Should().EndWith(": x y<x"));
    }

    [Fact]
    public async Task AMoveThatWouldMakeALoopDoesNothing()
    {
        (await Run(id => [Create(id, "x"), Create(id, "y")], Move("A", "x", "y"), Move("B", "y", "x"))).Should().BeEquivalentTo(
            "x under y < y under x: x<y y", "y under x < x under y: x y<x");
        (await Run(id => [Create(id, "x")], Move("A", "x", "x"))).Should().Equal("x under x: x");
        (await Run(id => [Create(id, "x"), Create(id, "y"), Create(id, "z")], Move("A", "x", "y"), Move("B", "y", "z"), Move("C", "z", "x")))
            .Should().HaveCount(6).And.Contain("x under y < y under z < z under x: x<y y<z z");
    }

    [Fact]
    public async Task ALoopThroughADeletedEntryIsRefusedToo()
    {
        // y is deleted, but would be back below x otherwise
        Write setup = id => [Create(id, "x"), Create(id, "y", "x"), Create(id, "z", "y"), Delete(id("y"))];
        (await Run(setup, new Op("x under z, restore y", "A", id =>
            [new SetReversalEntryParentChange(id("x"), id("z")), Undelete<ReversalEntry>(id("y"))]))).Should().Equal("x under z, restore y: x y<x z<y");

        // An entry that is created again under what was below it
        (await Run(id => [Create(id, "x"), Create(id, "y", "x"), Delete(id("x"))], new Op("create x", "A", id => [Create(id, "x", "y", "s1")])))
            .Should().Equal("create x: x[s1] y<x");
    }

    [Fact]
    public async Task ASenseThatMovesKeepsItsLinks()
    {
        Op move = new("move", "A", id => [new MoveSenseToEntryChange(id("s1"), id("e2"), 1)]);
        Write setup = id => [Create(id, "r", null, "s2")];
        (await Run(setup, move, Link("B", "r", "s1"))).Should().AllSatisfy(r => r.Should().EndWith(": r[s1,s2]"));
        (await Run(setup, move, Link("B", "r", "s1"), new Op("delete e1", "C", id => [new DeleteChange<Entry>(id("e1"))])))
            .Should().HaveCount(6).And.AllSatisfy(r => r.Should().EndWith(r.IndexOf("move") < r.IndexOf("delete") ? ": r[s1]" : ": r"));
    }

    [Fact]
    public async Task EditsOfDifferentFieldsAreBothKept()
    {
        var pos = Guid.NewGuid();
        Guid entryId = default;
        await Run(id => { entryId = id("r"); return [Create(id, "r")]; },
            new Op("form", "A", id => [new JsonPatchChange<ReversalEntry>(id("r"), new JsonPatchDocument<ReversalEntry>().Replace(e => e.Form["en"], "A").Add(e => e.Form["es"], "es"))]),
            new Op("rest", "B", id =>
            [
                new JsonPatchChange<ReversalEntry>(id("r"), new JsonPatchDocument<ReversalEntry>().Replace(e => e.PartOfSpeechId, pos).Replace(e => e.WritingSystem, new WritingSystemId("en-GB"))),
                new LcmCrdt.Changes.SetOrderChange<ReversalEntry>(id("r"), 3)
            ]));

        (await _fixture.Api.GetReversalEntry(entryId)).Should().BeEquivalentTo(new ReversalEntry
        {
            Id = entryId, WritingSystem = "en-GB", Order = 3, Form = { { "en", "A" }, { "es", "es" } }, PartOfSpeechId = pos
        });
    }

    [Fact]
    public async Task ParentAndSensesCannotBePatched()
    {
        var entry = new ReversalEntry { Id = Guid.NewGuid(), WritingSystem = "en", ParentId = Guid.NewGuid(), SenseIds = [Guid.NewGuid()] };
        var before = entry.Copy();
        await new JsonPatchChange<ReversalEntry>(entry.Id, new JsonPatchDocument<ReversalEntry>().Replace(e => e.ParentId, Guid.NewGuid())).ApplyChange(entry, null!);
        await new JsonPatchChange<ReversalEntry>(entry.Id, new JsonPatchDocument<ReversalEntry>().Replace(e => e.SenseIds, [])).ApplyChange(entry, null!);
        entry.Should().BeEquivalentTo(before);
    }

    [Fact]
    public async Task RandomOfflineEdits_EndTheSameEverywhere()
    {
        var reads = new List<(HashSet<Guid> Ids, string Result)>();
        string[] senses = ["s1", "s2", "s3"], entries = ["r1", "r2", "r3", "r4"];
        for (var seed = 0; seed < 40; seed++)
        {
            var results = new HashSet<string>();
            for (var arrival = 0; arrival < 4; arrival++)
            {
                var random = new Random(seed);
                string Pick(string[] from) => from[random.Next(from.Length)];
                var ids = new Dictionary<string, Guid>();
                Guid Id(string n)
                {
                    if (ids.TryGetValue(n, out var id)) return id;
                    _names[id = Guid.NewGuid()] = n;
                    return ids[n] = id;
                }
                var baseCommit = NewCommit("base", [.. Base(Id), .. entries.Select(e => Create(Id, e))]);
                var commits = Enumerable.Range(0, 16).Select(i =>
                {
                    var (r, s) = (Pick(entries), Pick(senses));
                    IChange[] changes = random.Next(13) switch
                    {
                        0 or 1 => [new AddReversalSenseChange(Id(r), Id(s), random.Next(2) == 0 ? null : Id(Pick(senses)))],
                        2 => [new RemoveReversalSenseChange(Id(r), Id(s))],
                        3 or 4 => [new SetReversalEntryParentChange(Id(r), Id(Pick(entries))), new LcmCrdt.Changes.SetOrderChange<ReversalEntry>(Id(r), i)],
                        5 => [new DeleteChange<Sense>(Id(s))],
                        6 => [UndeleteSense(Id(s), Id("e1"))],
                        7 => [Delete(Id(r))],
                        8 => [Undelete<ReversalEntry>(Id(r))],
                        9 => [new MoveSenseToEntryChange(Id(s), Id(Pick(["e1", "e2"])), i)],
                        10 => [i % 2 == 0 ? new DeleteChange<Entry>(Id("e2")) : Undelete<Entry>(Id("e2"))],
                        11 => [new JsonPatchChange<ReversalEntry>(Id(r), new JsonPatchDocument<ReversalEntry>().Replace(e => e.WritingSystem, (WritingSystemId)Pick(["en", "fr"])))],
                        _ => [Create(Id, r, Pick(entries), s)]
                    };
                    return (Device: "ABC"[i % 3].ToString(), Commit: NewCommit("ABC"[i % 3].ToString(), changes));
                }).ToArray();
                await Receive(baseCommit);
                var left = commits.ToList();
                var arrivalRandom = new Random(seed * 100 + arrival);
                while (left.Count > 0)
                {
                    var device = left[arrivalRandom.Next(left.Count)].Device;
                    var batch = left.Where(c => c.Device == device).Take(arrivalRandom.Next(1, 4)).ToArray();
                    await Receive([.. batch.Select(b => b.Commit)]);
                    left.RemoveAll(batch.Contains);
                }
                var result = await Read([.. ids.Values]);
                results.Add(result);
                reads.Add(([.. ids.Values], result));
            }
            results.Should().ContainSingle("seed {0}", seed);
        }
        reads.Select(r => r.Result).Distinct().Should().HaveCountGreaterThan(30, "the random edits must do something");
        reads.Should().Contain(r => r.Result.Contains('<'));

        await AssertLookupMatchesTheEntries();
        await _fixture.DataModel.RegenerateSnapshots();
        foreach (var (ids, result) in reads) (await Read(ids)).Should().Be(result);
        await AssertLookupMatchesTheEntries();
    }

    [Fact]
    public async Task TwoProjectsSync()
    {
        await using var devices = await TwoDevices.Create();
        var ids = Enumerable.Range(0, 5).Select(_ => Guid.NewGuid()).ToArray();
        var (e, s1, s2, s3, r) = (ids[0], ids[1], ids[2], ids[3], ids[4]);
        Task Do(MiniLcmApiFixture device, params IChange[] changes) => device.DataModel.AddChanges(Guid.NewGuid(), changes);
        await Do(devices.First, new CreateEntryChange(new Entry { Id = e, LexemeForm = { { "en", "one" } } }),
            new CreateSenseChange(new Sense { Id = s1 }, e), new CreateSenseChange(new Sense { Id = s2 }, e), new CreateSenseChange(new Sense { Id = s3 }, e),
            new CreateReversalEntryChange(new ReversalEntry { Id = r, WritingSystem = "en", SenseIds = [s3] }));
        await devices.Sync();

        await Do(devices.First, new AddReversalSenseChange(r, s1, s3));
        await Do(devices.Second, new AddReversalSenseChange(r, s2, s1), new DeleteChange<Sense>(s3));
        await devices.Sync(firstDeviceSyncsFirst: false);

        await devices.ShouldBothHave(async d => (await d.Api.GetReversalEntry(r))!.SenseIds.ToArray(), s1, s2);
    }
}
