using System.Reflection;
using LcmCrdt.Changes;
using LcmCrdt.Changes.Reversals;
using Microsoft.EntityFrameworkCore;
using SIL.Harmony;
using SIL.Harmony.Changes;
using SIL.Harmony.Core;
using SystemTextJsonPatch;
using Xunit.Abstractions;

namespace LcmCrdt.Tests.Changes;

/// <summary>One way to store the links between a reversal entry and its senses.</summary>
public abstract class ReversalModel
{
    public virtual IChange Create(Guid entry, string form, Guid? parent = null) =>
        new CreateReversalEntryChange(entry, "en", new() { { "en", form } }, parent);
    public abstract IChange Link(Guid link, Guid entry, Guid sense);
    public abstract IChange Unlink(Guid link, Guid entry, Guid sense);
    /// <summary>What a restore of the sense adds for a link it lost, if anything.</summary>
    public virtual IChange[] Relink(Guid link, Guid entry, Guid sense) => [Link(link, entry, sense)];
    public abstract Task<ILookup<Guid, Guid>> SensesByEntry(LcmCrdtDbContext db);
    /// <summary>As an import would write it.</summary>
    public abstract IChange[] CreateWithLinks(Guid entry, string form, (Guid Link, Guid Sense)[] links);
    public abstract string FormsSql(string senseIds);

    public static ReversalModel Get(string name) => name switch
    {
        "A" => new IdListModel(false),
        "A keeps ids" => new IdListModel(true),
        "C" => new LinkObjectModel(),
        _ => throw new ArgumentOutOfRangeException(nameof(name))
    };
}

public class IdListModel(bool keepsDeletedSenses) : ReversalModel
{
    public override IChange Create(Guid entry, string form, Guid? parent = null) =>
        new CreateReversalEntryChange(entry, "en", new() { { "en", form } }, parent, keepsDeletedSenses: keepsDeletedSenses);
    public override IChange Link(Guid link, Guid entry, Guid sense) => new AddReversalSenseChange(entry, sense);
    public override IChange Unlink(Guid link, Guid entry, Guid sense) => new RemoveReversalSenseChange(entry, sense);
    public override IChange[] Relink(Guid link, Guid entry, Guid sense) => keepsDeletedSenses ? [] : base.Relink(link, entry, sense);

    public override IChange[] CreateWithLinks(Guid entry, string form, (Guid Link, Guid Sense)[] links) =>
        [new CreateReversalEntryChange(entry, "en", new() { { "en", form } }, senseIds: [.. links.Select(l => l.Sense)], keepsDeletedSenses: keepsDeletedSenses)];

    // the list is JSON, so every reversal entry of the project is looked at
    public override string FormsSql(string senseIds) =>
        $"SELECT r.Form, s.value FROM ReversalEntries r, json_each(r.SenseIds) s WHERE upper(s.value) IN ({senseIds})";

    public override async Task<ILookup<Guid, Guid>> SensesByEntry(LcmCrdtDbContext db)
    {
        var live = (await db.Senses.Select(s => s.Id).ToArrayAsync()).ToHashSet();
        var entries = await db.ReversalEntries.Where(e => e.KeepsDeletedSenses == keepsDeletedSenses).ToArrayAsync();
        var links = entries.SelectMany(e => e.SenseIds.Select(s => (Entry: e.Id, Sense: s))).ToArray();
        // only the variant that keeps the ids of deleted senses may need this filter
        if (!keepsDeletedSenses) links.Should().OnlyContain(l => live.Contains(l.Sense));
        return links.Where(l => live.Contains(l.Sense)).ToLookup(l => l.Entry, l => l.Sense);
    }
}

public class LinkObjectModel : ReversalModel
{
    public override IChange Link(Guid link, Guid entry, Guid sense) => new CreateReversalLinkChange(link, entry, sense);
    public override IChange Unlink(Guid link, Guid entry, Guid sense) => new DeleteChange<ReversalLink>(link);
    public override IChange[] CreateWithLinks(Guid entry, string form, (Guid Link, Guid Sense)[] links) =>
        [Create(entry, form), .. links.Select((l, i) => new CreateReversalLinkChange(l.Link, entry, l.Sense, i))];
    public override string FormsSql(string senseIds) =>
        $"SELECT r.Form, l.SenseId FROM ReversalLinks l JOIN ReversalEntries r ON r.Id = l.ReversalEntryId WHERE l.SenseId IN ({senseIds})";

    public override async Task<ILookup<Guid, Guid>> SensesByEntry(LcmCrdtDbContext db) =>
        (await db.ReversalLinks.ToArrayAsync()).ToLookup(l => l.ReversalEntryId, l => l.SenseId);
}

/// <summary>
/// Lab prototype. Devices write commits offline; every order in time is combined with every order of arrival, and each
/// arrival order must give the same result, step by step and after a full rebuild.
/// </summary>
public class ReversalLabTests(MiniLcmApiFixture fixture, ITestOutputHelper output) : IClassFixture<MiniLcmApiFixture>
{
    public static TheoryData<string> Models => ["A", "A keeps ids", "C"];

    private delegate IChange[] Write(Func<string, Guid> id);
    private record Op(string Name, string Device, Write Write);

    private static DateTimeOffset _clock = DateTimeOffset.UtcNow.AddHours(1);
    private readonly Dictionary<Guid, string> _names = [];
    private readonly Dictionary<string, Guid> _clients = [];

    private Guid ClientId(string device) => _clients.TryGetValue(device, out var id) ? id : _clients[device] = Guid.NewGuid();

    private Commit NewCommit(string device, IChange[] changes)
    {
        var commit = (Commit)Activator.CreateInstance(typeof(Commit), BindingFlags.Instance | BindingFlags.NonPublic, null,
            [Guid.NewGuid(), new HybridDateTime(_clock = _clock.AddSeconds(1), 0)], null)!;
        typeof(CommitBase).GetProperty(nameof(CommitBase.ClientId))!.SetValue(commit, ClientId(device));
        commit.ChangeEntities.AddRange(changes.Select((c, i) => new ChangeEntity<IChange>
        {
            Change = c, CommitId = commit.Id, EntityId = c.EntityId, Index = i,
            AuthoredModelVersion = fixture.HarmonyConfig.CurrentModelVersion
        }));
        return commit;
    }

    private Task Receive(params Commit[] commits) => ((ISyncable)fixture.DataModel).AddRangeFromSync(commits);

    private static IEnumerable<T[]> Orders<T>(T[] items, Func<T, string> device)
    {
        if (items.Length == 0) return [[]];
        // the next one is the first remaining one of some device: nobody sends a commit before the earlier ones they made
        return items.GroupBy(device).Select(g => g.First())
            .SelectMany(next => Orders([.. items.Where(i => !ReferenceEquals(i, next))], device).Select(rest => (T[])[next, .. rest]));
    }

    private async Task<string> Read(ReversalModel model, HashSet<Guid> ids)
    {
        var entries = await fixture.DbContext.ReversalEntries.Where(e => ids.Contains(e.Id)).ToArrayAsync();
        var senses = await model.SensesByEntry(fixture.DbContext);
        return string.Join(' ', entries.OrderBy(e => _names[e.Id]).Select(e =>
            $"{(e.ParentId is { } p ? _names[p] + ">" : "")}{_names[e.Id]}[{string.Join(',', senses[e.Id].Select(s => _names[s]).Order())}]"));
    }

    private static readonly Write Base = id =>
    [
        new CreateEntryChange(new Entry { Id = id("e1"), LexemeForm = { { "en", "one" } } }),
        new CreateEntryChange(new Entry { Id = id("e2"), LexemeForm = { { "en", "two" } } }),
        ..new[] { "s1", "s2", "s3" }.Select(s => new CreateSenseChange(new Sense { Id = id(s), EntryId = id("e1"), Gloss = { { "en", s } } }, id("e1"))),
    ];

    /// <returns>"operations in the order of their time: result", one line per order</returns>
    private async Task<string[]> Run(ReversalModel model, Write setup, params Op[] ops)
    {
        var results = new List<string>();
        var reads = new List<(HashSet<Guid> Ids, string Result, string Order)>();
        foreach (var timeOrder in Orders(ops, o => o.Device))
        {
            var order = string.Join(" < ", timeOrder.Select(o => o.Name));
            var perArrival = new HashSet<string>();
            foreach (var arrival in Orders([.. timeOrder.Select((o, i) => (o.Device, Index: i).ToTuple())], o => o.Item1))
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
                    var result = await Read(model, [.. ids.Values]);
                    perArrival.Add(result);
                    reads.Add(([.. ids.Values], result, order));
                }
            }
            perArrival.Should().ContainSingle("arrival order must not matter ({0})", order);
            results.Add($"{order}: {perArrival.Single()}");
        }

        await fixture.DataModel.RegenerateSnapshots();
        foreach (var (ids, result, order) in reads)
            (await Read(model, ids)).Should().Be(result, "a full rebuild must give the same ({0})", order);
        foreach (var result in results) output.WriteLine(result);
        return [.. results];
    }

    private static IChange DeleteSense(Guid id) => new DeleteChange<Sense>(id);
    // as claude/restore-entry does it
    private static IChange UndeleteSense(Guid id, Guid entryId) =>
        new JsonPatchChange<Sense>(id, new JsonPatchDocument<Sense>().Replace(s => s.DeletedAt, null).Replace(s => s.EntryId, entryId));

    private static Write Entries(ReversalModel m, params string[] names) => id => [.. names.Select(n => m.Create(id(n), n))];
    private static Op Link(ReversalModel m, string device, string entry, string sense, string? link = null) =>
        new($"link {sense}", device, id => [m.Link(id(link ?? entry + sense), id(entry), id(sense))]);

    [Theory, MemberData(nameof(Models))]
    public async Task Case1_LinkedSenseDeleted(string name)
    {
        var m = ReversalModel.Get(name);
        var results = await Run(m, id => [m.Create(id("r"), "r"), m.Link(id("L2"), id("r"), id("s2"))],
            Link(m, "A", "r", "s1"),
            new("delete s1", "B", id => [DeleteSense(id("s1"))]),
            Link(m, "C", "r", "s3"));
        results.Should().HaveCount(6).And.AllSatisfy(r => r.Should().EndWith(": r[s2,s3]"));

        results = await Run(m, id => [m.Create(id("r"), "r"), m.Link(id("L1"), id("r"), id("s1"))],
            new Op("delete e1", "A", id => [new DeleteChange<Entry>(id("e1"))]), Link(m, "B", "r", "s2"));
        results.Should().AllSatisfy(r => r.Should().EndWith(": r[]"));
    }

    [Theory, MemberData(nameof(Models))]
    public async Task Case2_SenseRestored(string name)
    {
        var m = ReversalModel.Get(name);
        var keeps = name == "A keeps ids";
        Write setup = id => [m.Create(id("r"), "r"), m.Create(id("q"), "q"), m.Link(id("L1"), id("r"), id("s1"))];
        Op delete = new("delete", "A", id => [DeleteSense(id("s1"))]);
        Op restoreOnly = new("restore", "A", id => [UndeleteSense(id("s1"), id("e1"))]);
        Op restoreWithLinks = new("restore", "A", id => [UndeleteSense(id("s1"), id("e1")), .. m.Relink(id("L1"), id("r"), id("s1"))]);

        (await Run(m, setup, delete, restoreOnly)).Should().Equal($"delete < restore: q[] r[{(keeps ? "s1" : "")}]");
        (await Run(m, setup, delete, restoreWithLinks)).Should().Equal("delete < restore: q[] r[s1]");
        // another device links the sense to q, and the restore doesn't know about that
        (await Run(m, setup, delete, restoreWithLinks, Link(m, "B", "q", "s1"))).Should().BeEquivalentTo(
            "link s1 < delete < restore: q[" + (keeps ? "s1" : "") + "] r[s1]",
            "delete < link s1 < restore: q[" + (keeps ? "s1" : "") + "] r[s1]",
            "delete < restore < link s1: q[s1] r[s1]");
        // another device unlinks, and the restore doesn't know about that
        (await Run(m, setup, delete, restoreWithLinks, new Op("unlink", "B", id => [m.Unlink(id("L1"), id("r"), id("s1"))]))).Should().BeEquivalentTo(
            "unlink < delete < restore: q[] r[" + (keeps ? "" : "s1") + "]",
            "delete < unlink < restore: q[] r[" + (keeps ? "" : "s1") + "]",
            "delete < restore < unlink: q[] r[]");
    }

    [Theory, MemberData(nameof(Models))]
    public async Task Case3_TwoSensesLinkedAtOnce(string name)
    {
        var m = ReversalModel.Get(name);
        (await Run(m, Entries(m, "r"), Link(m, "A", "r", "s1"), Link(m, "B", "r", "s2"), Link(m, "C", "r", "s3")))
            .Should().HaveCount(6).And.AllSatisfy(r => r.Should().EndWith(": r[s1,s2,s3]"));
        // the same link from two devices is there once
        (await Run(m, Entries(m, "r"), Link(m, "A", "r", "s1", "La"), Link(m, "B", "r", "s1", "Lb")))
            .Should().AllSatisfy(r => r.Should().EndWith(": r[s1]"));
    }

    [Theory, MemberData(nameof(Models))]
    public async Task Case4_UnlinkAndLinkAgain(string name)
    {
        var m = ReversalModel.Get(name);
        Write setup = id => [m.Create(id("r"), "r"), m.Link(id("L1"), id("r"), id("s1"))];
        Op unlink = new("unlink", "A", id => [m.Unlink(id("L1"), id("r"), id("s1"))]);
        // links what is still there on that device
        (await Run(m, setup, unlink, Link(m, "B", "r", "s1", "L2"))).Should().BeEquivalentTo(
            "unlink < link s1: r[s1]", "link s1 < unlink: r[]");
        // unlinks by mistake and links again
        (await Run(m, setup, unlink, new Op("unlink+link", "B", id =>
                [m.Unlink(id("L1"), id("r"), id("s1")), m.Link(id("L2"), id("r"), id("s1"))]))).Should().BeEquivalentTo(
            "unlink < unlink+link: r[s1]", $"unlink+link < unlink: r[{(name == "C" ? "s1" : "")}]");
    }

    [Theory, MemberData(nameof(Models))]
    public async Task Case5_ReversalEntryDeletedWhileLinked(string name)
    {
        var m = ReversalModel.Get(name);
        (await Run(m, Entries(m, "r", "q"),
                new Op("delete r", "A", id => [new DeleteChange<ReversalEntry>(id("r"))]), Link(m, "B", "r", "s1"), Link(m, "C", "q", "s1")))
            .Should().HaveCount(6).And.AllSatisfy(r => r.Should().EndWith(": q[s1]"));
    }

    [Theory, MemberData(nameof(Models))]
    public async Task Case6_Nesting(string name)
    {
        var m = ReversalModel.Get(name);
        static Op Move(string device, string entry, string parent) =>
            new($"{entry} under {parent}", device, id => [new MoveReversalEntryChange(id(entry), id(parent), 1)]);

        (await Run(m, Entries(m, "x", "y"), Move("A", "x", "y"), Move("B", "y", "x"))).Should().BeEquivalentTo(
            "x under y < y under x: y>x[] y[]", "y under x < x under y: x[] x>y[]");
        (await Run(m, Entries(m, "x", "y", "z"), Move("A", "x", "y"), Move("B", "y", "z"), Move("C", "z", "x"))).Should().HaveCount(6);

        Op deleteParent = new("delete x", "A", id => [new DeleteChange<ReversalEntry>(id("x"))]);
        // the new subentry goes with its parent, as in FieldWorks
        (await Run(m, Entries(m, "x"), deleteParent, new Op("add y", "B", id => [m.Create(id("y"), "y", id("x")), m.Link(id("L"), id("y"), id("s1"))])))
            .Should().BeEquivalentTo("delete x < add y: ", "add y < delete x: ");
        (await Run(m, Entries(m, "x", "y"), deleteParent, Move("B", "y", "x"))).Should().BeEquivalentTo(
            "delete x < y under x: y[]", "y under x < delete x: ");
    }

    [Theory, MemberData(nameof(Models))]
    public async Task Case7_SenseMovesToAnotherEntry(string name)
    {
        var m = ReversalModel.Get(name);
        Op move = new("move", "A", id => [new MoveSenseToEntryChange(id("s1"), id("e2"), 1)]);
        Write setup = id => [m.Create(id("r"), "r"), m.Link(id("L2"), id("r"), id("s2"))];
        (await Run(m, setup, move, Link(m, "B", "r", "s1"))).Should().AllSatisfy(r => r.Should().EndWith(": r[s1,s2]"));
        // and the entry it came from, or goes to, is deleted
        (await Run(m, setup, move, Link(m, "B", "r", "s1"), new Op("delete e1", "C", id => [new DeleteChange<Entry>(id("e1"))])))
            .Should().HaveCount(6).And.AllSatisfy(r => r.Should().EndWith(r.IndexOf("move") < r.IndexOf("delete") ? ": r[s1]" : ": r[]"));
        (await Run(m, setup, move, Link(m, "B", "r", "s1"), new Op("delete e2", "C", id => [new DeleteChange<Entry>(id("e2"))])))
            .Should().HaveCount(6).And.AllSatisfy(r => r.Should().EndWith(": r[s2]"));
    }

    /// <summary>
    /// The entry's delete arrives before the move that saves the sense from it. The replay doesn't touch the link then,
    /// so Harmony has to put its table row back from the snapshot that is current again.
    /// </summary>
    [Theory, MemberData(nameof(Models))]
    public async Task Case7_NothingElseIsLinked(string name)
    {
        var m = ReversalModel.Get(name);
        (await Run(m, id => [m.Create(id("r"), "r"), m.Link(id("L1"), id("r"), id("s1"))],
                new Op("move", "A", id => [new MoveSenseToEntryChange(id("s1"), id("e2"), 1)]),
                new Op("delete e1", "B", id => [new DeleteChange<Entry>(id("e1"))])))
            .Should().BeEquivalentTo("move < delete e1: r[s1]", "delete e1 < move: r[]");
    }

    /// <summary>The same without reversals: an example sentence that exists today.</summary>
    [Fact]
    public async Task ExampleOfAMovedSense_DeleteOfTheOldEntryArrivesFirst()
    {
        var (e1, e2, s, x) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        await Receive(NewCommit("base", [
            new CreateEntryChange(new Entry { Id = e1, LexemeForm = { { "en", "one" } } }),
            new CreateEntryChange(new Entry { Id = e2, LexemeForm = { { "en", "two" } } }),
            new CreateSenseChange(new Sense { Id = s, EntryId = e1 }, e1),
            new CreateExampleSentenceChange(new ExampleSentence { Id = x, SenseId = s }, s)]));
        var move = NewCommit("A", [new MoveSenseToEntryChange(s, e2, 1)]);
        var delete = NewCommit("B", [new DeleteChange<Entry>(e1)]);

        await Receive(delete);
        await Receive(move);

        (await fixture.DataModel.GetLatest<ExampleSentence>(x))!.DeletedAt.Should().BeNull("the snapshot is right");
        (await fixture.DbContext.Senses.AnyAsync(o => o.Id == s)).Should().BeTrue();
        (await fixture.DbContext.Set<ExampleSentence>().AnyAsync(o => o.Id == x)).Should().BeTrue("the table must match the snapshot");
    }

    /// <summary>Three devices do random things offline; five random arrival orders and a rebuild must agree.</summary>
    [Theory, MemberData(nameof(Models))]
    public async Task RandomOfflineEdits_EndTheSameEverywhere(string name)
    {
        var m = ReversalModel.Get(name);
        var reads = new List<(HashSet<Guid> Ids, string Result)>();
        string[] senses = ["s1", "s2", "s3"], entries = ["r1", "r2", "r3", "r4"];
        for (var seed = 0; seed < 40; seed++)
        {
            var results = new HashSet<string>();
            for (var arrival = 0; arrival < 5; arrival++)
            {
                var random = new Random(seed);
                string Pick(string[] from) => from[random.Next(from.Length)];
                var ids = new Dictionary<string, Guid>();
                Guid Id(string n)
                {
                    if (ids.TryGetValue(n, out var id)) return id;
                    // the same ids sort alike in every arrival order
                    _names[id = new Guid(seed + 1, (short)(arrival + 1), (short)(name[0] * 100 + name.Length), 0, 0, 0, 0, 0, 0, 0, (byte)ids.Count)] = n;
                    return ids[n] = id;
                }
                var baseCommit = NewCommit("base", [.. Base(Id), .. entries.Select(e => m.Create(Id(e), e))]);
                var commits = Enumerable.Range(0, 14).Select(i =>
                {
                    var (r, s) = (Pick(entries), Pick(senses));
                    IChange[] changes = random.Next(8) switch
                    {
                        0 or 1 => [m.Link(Id($"L{i}"), Id(r), Id(s))],
                        // all devices know a link by the first id it got, which model A ignores
                        2 => [m.Link(Id(r + s), Id(r), Id(s)), m.Unlink(Id(r + s), Id(r), Id(s))],
                        3 => [new MoveReversalEntryChange(Id(r), Id(Pick(entries)), i)],
                        4 => [DeleteSense(Id(s))],
                        5 => [UndeleteSense(Id(s), Id("e1")), .. m.Relink(Id($"L{i}"), Id(r), Id(s))],
                        6 => [new MoveSenseToEntryChange(Id(s), Id(Pick(["e1", "e2"])), i)],
                        _ => i % 3 == 0 ? [new DeleteChange<ReversalEntry>(Id(r))] : [m.Create(Id(r), r, Id(Pick(entries)))]
                    };
                    return (Device: "ABC"[random.Next(3)], Commit: NewCommit("ABC"[i % 3].ToString(), changes));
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
                var result = await Read(m, [.. ids.Values]);
                results.Add(result);
                reads.Add(([.. ids.Values], result));
            }
            results.Should().ContainSingle("seed {0}", seed);
        }
        reads.Select(r => r.Result).Distinct().Should().HaveCountGreaterThan(20, "the random edits must do something");
        await fixture.DataModel.RegenerateSnapshots();
        foreach (var (ids, result) in reads) (await Read(m, ids)).Should().Be(result);
    }

    /// <summary>The same through two real projects and the real sync.</summary>
    [Theory, MemberData(nameof(Models))]
    public async Task TwoProjects_LinkAndDelete(string name)
    {
        var m = ReversalModel.Get(name);
        await using var devices = await TwoDevices.Create();
        var (e, s1, s2, s3, r) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        Task Do(MiniLcmApiFixture device, params IChange[] changes) => device.DataModel.AddChanges(Guid.NewGuid(), changes);
        await Do(devices.First, new CreateEntryChange(new Entry { Id = e, LexemeForm = { { "en", "one" } } }),
            new CreateSenseChange(new Sense { Id = s1 }, e), new CreateSenseChange(new Sense { Id = s2 }, e), new CreateSenseChange(new Sense { Id = s3 }, e),
            m.Create(r, "r"), m.Link(Guid.NewGuid(), r, s3));
        await devices.Sync();

        await Do(devices.First, m.Link(Guid.NewGuid(), r, s1));
        await Do(devices.Second, m.Link(Guid.NewGuid(), r, s2), DeleteSense(s3));
        await devices.Sync(firstDeviceSyncsFirst: false);

        await devices.ShouldBothHave(async d => (await m.SensesByEntry(d.DbContext))[r].ToArray(), s1, s2);
    }
}
