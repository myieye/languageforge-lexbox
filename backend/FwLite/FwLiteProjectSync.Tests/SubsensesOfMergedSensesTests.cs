using FwDataMiniLcmBridge.Tests.MiniLcmTests;
using FwLiteProjectSync.Tests.Fixtures;
using LcmCrdt.Tests.Utils;
using LexCore.Sync;
using Microsoft.Extensions.DependencyInjection;
using MiniLcm.Models;
using MiniLcm.SyncHelpers;
using SIL.Harmony;
using SIL.Harmony.Core;
using SIL.LCModel;

namespace FwLiteProjectSync.Tests;

/// <summary>
/// When a meaning becomes part of another one, FieldWorks puts its subsenses below that one. Lite's list is flat and has them behind all other meanings of the word,
/// so the sync took them out to the top level, or put another meaning that stood in between below the merged one.
/// The words are A(a(b(c) d) e) and B(p(q) r), with brackets for subsenses.
/// #288 alone places them with MergeSync.PlaceSubsensesOfMerged. Together with #308 its sense tree does that, and a move in Lite never changes the tree.
/// Only that newer rule makes twelve expectations differ from #288, each with a comment.
/// </summary>
[Trait("Category", "Integration")]
public class SubsensesOfMergedSensesTests(SyncFixture fixture) : MergeSyncTestsBase(fixture)
{
    public override async Task InitializeAsync()
    {
        await base.InitializeAsync();
        await CreateEntry(FwData, "A", [.. "abcde".Select(s => Sense($"{s}"))]);
        await CreateEntry(FwData, "B", [.. "pqr".Select(s => Sense($"{s}"))]);
        FwData.Do(() =>
        {
            Nest("b", "a");
            Nest("c", "b");
            Nest("d", "a");
            Nest("q", "p");
        });
        await Import();
    }

    [Theory]
    [InlineData("a>p", "p(q b(c) d) r e")]
    [InlineData("a>r", "p(q) r(b(c) d) e")]
    [InlineData("a>q", "p(q(b(c) d)) r e")]
    [InlineData("b>p", "p(q c) r a(d) e")]
    [InlineData("p>r", "r(q) a(b(c) d) e")]
    [InlineData("a>e", "p(q) r e(b(c) d)")]
    // #288: p(q d c). FieldWorks puts c last when it merges b into p, but #308 keeps the order of Lite's list for siblings
    [InlineData("a>p b>p", "p(q c d) r e")]
    [InlineData("a>p e>r", "p(q b(c) d) r")]
    [InlineData("e>p", "p(q) r a(b(c) d)")]
    [InlineData("a>b", "p(q) r b(c d) e")]
    public async Task MergedInLite_StayBelowWhatTheirParentBecamePartOf(string combined, string expected)
    {
        await MergeInLite("A", "B", Combined(combined));

        await SyncTwice();

        Tree("B").Should().Be(expected);
    }

    /// <summary>What the test above expects is what FieldWorks makes</summary>
    [Theory]
    [InlineData("a>p", "p(q b(c) d) r e")]
    [InlineData("a>r", "p(q) r(b(c) d) e")]
    [InlineData("a>q", "p(q(b(c) d)) r e")]
    [InlineData("b>p", "p(q c) r a(d) e")]
    [InlineData("p>r", "r(q) a(b(c) d) e")]
    [InlineData("a>e", "p(q) r e(b(c) d)")]
    [InlineData("e>p", "p(q) r a(b(c) d)")]
    public async Task MergedInFieldWorks_StayBelowWhatTheirParentBecamePartOf(string combined, string expected)
    {
        MergeInFieldWorks("A", "B", Combined(combined));

        Tree("B").Should().Be(expected);
        await SyncTwice();
        Tree("B").Should().Be(expected);
    }

    [Fact]
    public async Task MergedOnBothSides()
    {
        MergeInFieldWorks("A", "B", ("a", "p"));
        await MergeInLite("A", "B", ("a", "p"));

        await SyncTwice();

        Tree("B").Should().Be("p(q b(c) d) r e");
    }

    [Theory]
    [InlineData("a>p", "a>r", "p(q) r(b(c) d) e")]
    [InlineData("a>r", "a>p", "p(q b(c) d) r e")]
    [InlineData("a>p", "", "p(q b(c) d) r e")]
    [InlineData("", "a>p", "p(q b(c) d) r e")]
    public async Task CombinedDifferentlyOnBothSides(string inLite, string inFieldWorks, string expected)
    {
        MergeInFieldWorks("A", "B", Combined(inFieldWorks));
        await MergeInLite("A", "B", Combined(inLite));

        await SyncTwice();

        Tree("B").Should().Be(expected);
    }

    [Fact]
    public async Task ManyWordsMergedIntoOne()
    {
        await CreateEntry(FwData, "C", Sense("x"), Sense("y"), Sense("z"));
        FwData.Do(() => Nest("y", "x"));
        await Sync();
        // the other way round than they are in the project
        await MergeInLite("C", "B", ("x", "p"));
        await MergeInLite("A", "B", ("a", "p"));

        await SyncTwice();

        Senses("B").Should().BeEquivalentTo("p", "q", "y", "b", "c", "d", "r", "z", "e");
        Tree("B").Should().MatchRegex(@"^p\(q (y b\(c\) d|b\(c\) d y)\) r ");
    }

    [Fact]
    public async Task MergedInAChain()
    {
        await CreateEntry(FwData, "C", Sense("x"), Sense("y"), Sense("z"));
        FwData.Do(() => Nest("y", "x"));
        await Sync();
        await MergeInLite("A", "B", ("a", "p"));
        await MergeInLite("B", "C", ("p", "x"));

        await SyncTwice();

        Tree("C").Should().MatchRegex(@"^x\(y (q b\(c\) d|b\(c\) d q)\) z ");
        Senses("C").Should().BeEquivalentTo("x", "y", "z", "q", "b", "c", "d", "r", "e");
    }

    [Theory]
    [InlineData("d", "z")]
    [InlineData("d", "q")]
    [InlineData("y", "e")]
    [InlineData("z", "p")]
    [InlineData("r", "z")]
    public async Task ThreeWordsInAChain_AMoveMovesNothingElse(string moved, string behind)
    {
        await CreateEntry(FwData, "C", Sense("x"), Sense("y"), Sense("z"));
        FwData.Do(() => Nest("y", "x"));
        await Sync();
        await MergeInLite("C", "A", ("x", "a"));
        await MergeInLite("A", "B", ("a", "p"));
        await MoveInLite("B", moved, behind);

        await SyncTwice();

        Senses("B").Should().BeEquivalentTo("p", "q", "y", "b", "c", "d", "r", "z", "e");
        LexSense("c").Owner.Should().Be(LexSense("b"));
        foreach (var sense in new[] { "q", "b", "d", "y" }.Where(s => s != moved)) LexSense(sense).Owner.Should().Be(LexSense("p"), sense);
        foreach (var sense in new[] { "p", "r", "e", "z" }.Where(s => s != moved)) LexSense(sense).Owner.Should().Be(LexEntry("B"), sense);
    }

    /// <summary>What somebody moved after the merge, or meanwhile on another device, goes where they put it</summary>
    [Theory]
    // #288: p(q b(c)) r e d and p(q d) r e b(c). With #308 a move only orders siblings, so a subsense stays below its parent
    [InlineData("d", "e", "p(q b(c) d) r e")]
    [InlineData("b", "e", "p(q d b(c)) r e")]
    [InlineData("e", null, "e p(q b(c) d) r")]
    [InlineData("r", "e", "p(q b(c) d) e r")]
    public async Task MovedInLiteToo(string moved, string? behind, string expected)
    {
        await MergeInLite("A", "B", ("a", "p"));
        await MoveInLite("B", moved, behind);

        await Sync();
        // A meaning takes its subsenses along, which the next sync copies
        await SyncTwice();

        Tree("B").Should().Be(expected);
    }

    /// <summary>The second diff only sees two lists: it took the smaller part of them for what was moved, and so put what nobody had touched below another meaning</summary>
    [Theory]
    // In #288 the moved one left its parent, or went below another: p(q) r(d) e b(c), p r q(b(c) d) e, p(b(c) q) r(d) e, b(c) p(q d) r e
    // and p(e(b(c) d) q) r. With #308 it only gets another place beside its siblings
    [InlineData("a>r", "b", "e", "p(q) r(d b(c)) e")]
    [InlineData("a>q", "q", "d", "p(q(b(c) d)) r e")]
    [InlineData("a>r", "b", "p", "p(q) r(b(c) d) e")]
    [InlineData("a>p", "b", null, "p(b(c) q d) r e")]
    [InlineData("a>e", "e", "p", "p(q) e(b(c) d) r")]
    public async Task MovedInLiteToo_MovesNothingElse(string combined, string moved, string? behind, string expected)
    {
        await MergeInLite("A", "B", Combined(combined));
        await MoveInLite("B", moved, behind);

        await SyncTwice();

        Tree("B").Should().Be(expected);
    }

    /// <summary>In another order they still belong to the same meaning</summary>
    [Theory]
    [InlineData("d", "a", "p(q d b(c)) r e")]
    [InlineData("c", "a", "p(q b(c) d) r e")]
    public async Task ReorderedInLiteBeforeTheMerge_StayTogether(string moved, string? behind, string expected)
    {
        await MoveInLite("A", moved, behind);
        await MergeInLite("A", "B", ("a", "p"));

        await SyncTwice();

        Tree("B").Should().Be(expected);
    }

    /// <summary>
    /// A move on another device that only knows the old word. One from before the merge comes too late for the subsenses, which the sync has placed since then.
    /// Either way nothing else moves
    /// </summary>
    [Theory]
    [InlineData("d", "e", true, "p(q b(c) d) r e")]
    // The two after the merge, in #288: p(q b(c)) r d e and p(q d) r b(c) e. With #308 a subsense that is behind all its siblings already stays
    [InlineData("d", "e", false, "p(q b(c) d) r e")]
    [InlineData("b", "e", true, "p(q b(c) d) r e")]
    [InlineData("b", "e", false, "p(q d b(c)) r e")]
    [InlineData("e", null, true, "p(q b(c) d) r e")]
    [InlineData("e", null, false, "e p(q b(c) d) r")]
    public async Task MovedOffline_ArrivesAfterTheMergeWasSynced(string moved, string? behind, bool beforeTheMerge, string expected)
    {
        var senses = (await Entry(Crdt, "A")).Senses;
        var order = behind is null ? senses[0].Order - 1 : senses.Single(s => s.Id == Id(behind)).Order + 1;
        var time = DateTimeOffset.UtcNow;
        await Task.Delay(20);
        await MergeInLite("A", "B", ("a", "p"));
        await SyncTwice();
        if (!beforeTheMerge) time = DateTimeOffset.UtcNow;

        var dataModel = Fixture.Services.GetRequiredService<DataModel>();
        await ((ISyncable)dataModel).AddRangeFromSync([SyncedCommit.Create(time, new LcmCrdt.Changes.SetOrderChange<Sense>(Id(moved), order))]);
        await Sync();
        await SyncTwice();

        Tree("B").Should().Be(expected);
    }

    /// <summary>The first diff puts what is new in FieldWorks into the CRDT's list. That is no move</summary>
    [Fact]
    public async Task AddedInFieldWorksAndMovedInLite()
    {
        await MergeInLite("A", "B", ("a", "p"));
        await MoveInLite("B", "q", "d");
        await CreateSenseInFieldWorks("B", "n", below: "p");
        FwData.Do(() => LexSense("p").SensesOS.Insert(0, LexSense("n")));

        await SyncTwice();

        // #288: p(n b(c) d) r q e. With #308 the moved q goes behind its siblings
        Tree("B").Should().Be("p(n b(c) d q) r e");
    }

    [Fact]
    public async Task ChangedInFieldWorksMeanwhile()
    {
        await MergeInLite("A", "B", ("a", "p"));
        await CreateSenseInFieldWorks("A", "n", below: "a");
        FwData.Do(() => LexSense("a").SensesOS.Insert(0, LexSense("d")));

        await SyncTwice();

        Tree("B").Should().Be("p(q d b(c) n) r e");
    }

    [Fact]
    public async Task DeletedAndAddedInLiteMeanwhile()
    {
        await MergeInLite("A", "B", ("a", "p"));
        await Crdt.DeleteSense(Id("B"), Id("d"));
        await AddSense(Crdt, "B", Sense("n"));

        await SyncTwice();

        Tree("B").Should().Be("p(q b(c)) r e n");
    }

    /// <summary>
    /// What Lite puts between a meaning and its subsense goes behind that meaning.
    /// #288 made it a subsense, p(n q b(c) d) r e. With #308 a new meaning is only a subsense if it says so
    /// </summary>
    [Fact]
    public async Task AddedInLiteBelowTheOneThatStays()
    {
        await MergeInLite("A", "B", ("a", "p"));
        await Crdt.CreateSense(Id("B"), Sense("n"), new BetweenPosition(Id("p"), Id("q")));

        await SyncTwice();

        Tree("B").Should().Be("p(q b(c) d) n r e");
    }

    [Fact]
    public async Task UndoneBeforeTheSync_ChangesNothing()
    {
        await MergeInLite("A", "B", ("a", "p"));
        await Crdt.UndoMergeEntries(Id("A"));

        (await SyncTwice()).Should().Be("A(a b c d e) B(p q r)");

        Tree("A").Should().Be("a(b(c) d) e");
        Tree("B").Should().Be("p(q) r");
    }

    [Fact]
    public async Task UndoneAfterTheSync_GoBackToTheirWord()
    {
        await MergeInLite("A", "B", ("a", "p"));
        await SyncTwice();
        await Crdt.UndoMergeEntries(Id("A"));

        await Sync();
        await SyncTwice();

        // FW Lite doesn't know the tree of before, so what was below the merged one comes back beside it
        Tree("A").Should().Be("a b(c) d e");
        Tree("B").Should().Be("p(q) r");
    }

    [Fact]
    public async Task ASyncThatStoppedBeforeFieldWorksWasSaved_IsRepeated()
    {
        await MergeInLite("A", "B", ("a", "p"));
        var snapshot = await SavedSnapshot();
        await Fixture.SyncService.Sync(Crdt, FwData, snapshot);
        // FieldWorks has it now, the snapshot is the old one
        await Fixture.SyncService.Sync(Crdt, FwData, snapshot);
        await Fixture.RegenerateAndGetSnapshot();

        await ShouldBeInSync();

        Tree("B").Should().Be("p(q b(c) d) r e");
    }

    /// <summary>Each merge is made in Lite with one pair of words, and in FieldWorks with an equal pair</summary>
    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public async Task RandomMergesInLite_GiveTheSameTreeAsInFieldWorks(int seed)
    {
        const int count = 30;
        var random = new Random(seed);
        var shapes = Enumerable.Range(0, count).Select(_ => (Source: RandomParents(), Target: RandomParents())).ToArray();
        for (var i = 0; i < count; i++)
        {
            foreach (var pair in new[] { $"L{i}", $"F{i}" })
            {
                await CreateNested(pair, "s", shapes[i].Source);
                await CreateNested(pair, "t", shapes[i].Target);
            }
        }
        await Sync();

        for (var i = 0; i < count; i++)
        {
            var (source, target) = shapes[i];
            var combined = Enumerable.Range(0, source.Length).Where(_ => random.Next(2) == 0)
                .Select(sense => ($"s{sense}", $"t{random.Next(target.Length)}")).ToArray();
            await MergeInLite($"L{i}s", $"L{i}t", [.. combined.Select(c => ($"L{i}" + c.Item1, $"L{i}" + c.Item2))]);
            MergeInFieldWorks($"F{i}s", $"F{i}t", [.. combined.Select(c => ($"F{i}" + c.Item1, $"F{i}" + c.Item2))]);
        }
        await SyncTwice();

        for (var i = 0; i < count; i++) Tree($"L{i}t").Replace($"L{i}", "").Should().Be(Tree($"F{i}t").Replace($"F{i}", ""), "that is what FieldWorks makes of merge {0}", i);

        // of each sense, or -1 for the top level
        int[] RandomParents() => [.. Enumerable.Range(0, random.Next(1, 6)).Select(i => random.Next(-1, i))];
    }

    private async Task CreateNested(string pair, string word, int[] parents)
    {
        await CreateEntry(FwData, pair + word, [.. parents.Select((_, i) => Sense($"{pair}{word}{i}"))]);
        FwData.Do(() =>
        {
            for (var i = 0; i < parents.Length; i++)
            {
                if (parents[i] >= 0) Nest($"{pair}{word}{i}", $"{pair}{word}{parents[i]}");
            }
        });
    }

    private static (string, string)[] Combined(string combined) =>
        [.. combined.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(c => (c[..1], c[2..]))];

    private void Nest(string sense, string parent) => LexSense(parent).SensesOS.Add(LexSense(sense));

    private async Task CreateSenseInFieldWorks(string entry, string name, string below)
    {
        await AddSense(FwData, entry, Sense(name));
        FwData.Do(() => Nest(name, below));
    }

    private async Task MoveInLite(string entry, string moved, string? behind)
    {
        var senses = (await Entry(Crdt, entry)).Senses.Select(s => s.Id).Where(id => id != Id(moved)).ToList();
        var index = behind is null ? 0 : senses.IndexOf(Id(behind)) + 1;
        await Crdt.MoveSense(Id(entry), Id(moved), new BetweenPosition(index == 0 ? null : senses[index - 1], index == senses.Count ? null : senses[index]));
    }

    private string[] Senses(string entry) => [.. LexEntry(entry).AllSenses.Select(s => Names[s.Guid])];

    private string Tree(string entry)
    {
        return Describe(LexEntry(entry).SensesOS);

        string Describe(IEnumerable<ILexSense> senses) => string.Join(' ', senses.Select(s =>
            Names[s.Guid] + (s.SensesOS.Count > 0 ? $"({Describe(s.SensesOS)})" : "")));
    }
}
