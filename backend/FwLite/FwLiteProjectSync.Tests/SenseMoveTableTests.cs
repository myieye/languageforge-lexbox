using FwDataMiniLcmBridge.Api;
using FwLiteProjectSync.Tests.Fixtures;
using LcmCrdt;
using LexCore.Sync;
using MiniLcm;
using MiniLcm.Models;
using MiniLcm.SyncHelpers;
using SIL.LCModel;
using SIL.LCModel.Infrastructure;
using Xunit.Abstractions;

namespace FwLiteProjectSync.Tests;

/// <summary>
/// Every move of a sense in every small tree. FieldWorks owns the tree, so a move in FW Lite only changes the order of senses with the same parent.
/// Senses are named a, b, c... in the order of the original list. Each case is an entry of its own, and all are synced at once.
/// </summary>
[Trait("Category", "Integration")]
public class SenseMoveTableTests(ITestOutputHelper output) : IAsyncLifetime
{
    private readonly SyncFixture _fixture = new();
    private FwDataMiniLcmApi FwDataApi => _fixture.FwDataApi;
    private CrdtMiniLcmApi CrdtApi => _fixture.CrdtApi;

    public Task InitializeAsync() => _fixture.InitializeAsync();
    public Task DisposeAsync() => _fixture.DisposeAsync();

    /// <summary>A sense's parent for each sense, -1 for none. A parent is always before its subsenses.</summary>
    private sealed record Tree(int[] Parents)
    {
        public int Count => Parents.Length;
        public IEnumerable<int> Group(int sense) => Enumerable.Range(sense, Count - sense).Where(s => IsWithin(s, sense));
        public bool IsWithin(int sense, int ancestor) => sense == ancestor || (sense >= 0 && IsWithin(Parents[sense], ancestor));
        public override string ToString() => Write(Enumerable.Range(0, Count), s => Parents[s]);
    }

    private sealed class Case(Tree tree, string description, int[] screen)
    {
        public Tree Tree { get; } = tree;
        public string Description { get; } = description;
        /// <summary>The order that FW Lite shows before the sync. A number after the tree's last sense is a new one.</summary>
        public int[] Screen { get; } = screen;
        public (int Sense, int Parent, int Index)? FieldWorksEdit { get; init; }
        public Guid EntryId { get; set; }
        public List<Guid> Ids { get; } = [];
    }

    [Fact]
    public async Task MovesThatTheScreenOffers()
    {
        // a sense with all its subsenses, to the place of another one with the same parent
        var cases = Trees(5).SelectMany(tree => Enumerable.Range(0, tree.Count).SelectMany(moved =>
        {
            var siblings = Enumerable.Range(0, tree.Count).Where(s => tree.Parents[s] == tree.Parents[moved]).ToList();
            return Enumerable.Range(0, siblings.Count).Where(i => siblings[i] != moved).Select(i =>
            {
                var order = siblings.Where(s => s != moved).ToList();
                order.Insert(i, moved);
                return new Case(tree, $"{Name(moved)} to place {i + 1}", Flatten(tree, (parent, children) => parent == tree.Parents[moved] ? order : children));
            });
        })).ToList();

        var result = await Run(cases);

        foreach (var c in cases) result.Lite[c].Should().Equal(c.Screen, "{0}, {1}: the order was valid", c.Tree, c.Description);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task MovesToAnyPlaceInTheList(bool parentsAreStored)
    {
        // an older app, a plugin or the API can put a single sense anywhere
        await Run(FlatMoves(parentsAreStored ? 5 : 4).ToList(), parentsAreStored);
    }

    [Fact]
    public async Task MovesWhileFieldWorksChangesTheTree()
    {
        await Run(FlatMoves(4).Where(c => c.Tree.Count < 4).SelectMany(WithFieldWorksEdits).ToList());
    }

    [Fact]
    public async Task MovesWhileFieldWorksChangesABiggerTree()
    {
        // a fixed fifth of them, all take minutes
        await Run(FlatMoves(4).Where(c => c.Tree.Count == 4).SelectMany(WithFieldWorksEdits).Where((_, i) => i % 5 == 0).ToList());
    }

    [Fact]
    public async Task NewSensesAtAnyPlaceInTheList()
    {
        var cases = Trees(4).SelectMany(tree => Enumerable.Range(0, tree.Count + 1).Select(i =>
        {
            var screen = Enumerable.Range(0, tree.Count).ToList();
            screen.Insert(i, tree.Count);
            return new Case(tree, $"new at {i + 1}", [.. screen]);
        })).ToList();

        await Run(cases);
    }

    [Fact]
    public async Task MovesInAProjectOpenedFromFieldWorks()
    {
        var problems = new List<string>();
        var cases = FlatMoves(4).ToList();
        foreach (var c in cases)
        {
            await Create(c);
            var before = (await FwDataApi.GetEntry(c.EntryId))!;
            var after = before with { Senses = [.. c.Screen.Select(s => before.Senses.Single(x => x.Id == c.Ids[s]))] };
            await Task.Run(() => FwDataApi.UpdateEntry(before, after)).WaitAsync(TimeSpan.FromMinutes(1));
            if (FwTree(c) != Expected(c)) problems.Add($"{c.Tree}, {c.Description}: {FwTree(c)} instead of {Expected(c)}");
        }

        output.WriteLine($"{cases.Count} cases, {problems.Count} wrong");
        problems.Should().BeEmpty();
    }

    private sealed record Result(Dictionary<Case, int[]> Lite);

    private async Task<Result> Run(List<Case> cases, bool parentsAreStored = true)
    {
        foreach (var c in cases) await Create(c);
        await _fixture.SyncService.Import(CrdtApi, FwDataApi);
        if (!parentsAreStored) await CrdtApi.CopySenseParents(new Dictionary<Guid, Guid>());
        var snapshot = await _fixture.RegenerateAndGetSnapshot();

        foreach (var c in cases)
        {
            await EditInFwLite(c);
            if (c.FieldWorksEdit is { } edit) EditInFieldWorks(() => MoveInFieldWorks(c, edit));
        }
        var parents = cases.ToDictionary(c => c, FwParents);

        await Sync(snapshot);

        var lite = new Dictionary<Case, int[]>();
        var firstTrees = new Dictionary<Case, string>();
        List<string> treeChanged = [], order = [], differs = [], changedLater = [], lost = [];
        foreach (var c in cases)
        {
            var because = $"{c.Tree}, {c.Description}: {FwTree(c)}";
            var liteOrder = lite[c] = await LiteOrder(c);
            firstTrees[c] = FwTree(c) + string.Concat(liteOrder.Select(Name));
            var fwOrder = FwOrder(c);
            if (!fwOrder.Order().SequenceEqual(Enumerable.Range(0, c.Ids.Count)) || !liteOrder.Order().SequenceEqual(fwOrder.Order())) lost.Add(because);
            if (!FwParents(c).SequenceEqual(parents[c])) treeChanged.Add(because);
            if (!fwOrder.SequenceEqual(liteOrder)) differs.Add($"{because}, Lite has {string.Concat(liteOrder.Select(Name))}");
            if (c.FieldWorksEdit is null && FwTree(c) != Expected(c)) order.Add($"{because} instead of {Expected(c)}");
        }
        var second = await Sync(await _fixture.RegenerateAndGetSnapshot());
        foreach (var c in cases)
        {
            if (firstTrees[c] != FwTree(c) + string.Concat((await LiteOrder(c)).Select(Name))) changedLater.Add($"{c.Tree}, {c.Description}: {firstTrees[c]}, then {FwTree(c)}");
        }

        output.WriteLine($"{cases.Count} cases: tree changed {treeChanged.Count}, not the nearest order {order.Count}, Lite differs from FieldWorks {differs.Count}, " +
            $"changed by the second sync {changedLater.Count} {second}, lost {lost.Count}");
        lost.Should().BeEmpty();
        treeChanged.Should().BeEmpty();
        order.Should().BeEmpty();
        differs.Should().BeEmpty();
        second.Should().Be(new SyncResult(0, 0));
        changedLater.Should().BeEmpty();
        return new Result(lite);
    }

    /// <summary>FieldWorks' tree, with the senses of each parent in the order of the screen. A new sense is at the top level.</summary>
    private static string Expected(Case c) => Write(c.Screen, s => s < c.Tree.Count ? c.Tree.Parents[s] : -1);

    private static IEnumerable<Tree> Trees(int maxCount)
    {
        return Enumerable.Range(2, maxCount - 1).SelectMany(count => Add([], count));

        // the next sense can only be under the previous one or one of its parents, or at the top
        static IEnumerable<Tree> Add(int[] parents, int count)
        {
            if (parents.Length == count) return [new Tree(parents)];
            List<int> possible = [-1];
            for (var s = parents.Length - 1; s >= 0; s = parents[s]) possible.Add(s);
            return possible.SelectMany(parent => Add([.. parents, parent], count));
        }
    }

    private static IEnumerable<Case> FlatMoves(int maxCount) => Trees(maxCount).SelectMany(tree =>
        Enumerable.Range(0, tree.Count).SelectMany(moved => Enumerable.Range(0, tree.Count).Where(i => i != moved).Select(i =>
        {
            var screen = Enumerable.Range(0, tree.Count).Where(s => s != moved).ToList();
            screen.Insert(i, moved);
            return new Case(tree, $"{Name(moved)} to line {i + 1}", [.. screen]);
        })));

    private static IEnumerable<Case> WithFieldWorksEdits(Case c)
    {
        var tree = c.Tree;
        foreach (var sense in Enumerable.Range(0, tree.Count))
        {
            foreach (var parent in Enumerable.Range(-1, tree.Count + 1).Where(p => !tree.IsWithin(p, sense)))
            {
                var siblings = Enumerable.Range(0, tree.Count).Where(s => tree.Parents[s] == parent).ToList();
                var count = siblings.Count(s => s != sense);
                foreach (var index in Enumerable.Range(0, count + 1).Where(i => parent != tree.Parents[sense] || i != siblings.IndexOf(sense)))
                {
                    yield return new Case(tree, $"{c.Description}, in FieldWorks {Name(sense)} to {(parent < 0 ? "top" : Name(parent))} {index + 1}", c.Screen)
                    {
                        FieldWorksEdit = (sense, parent, index),
                    };
                }
            }
        }
    }

    private static int[] Flatten(Tree tree, Func<int, List<int>, List<int>> order)
    {
        return [.. Children(-1)];

        IEnumerable<int> Children(int parent) =>
            order(parent, [.. Enumerable.Range(0, tree.Count).Where(s => tree.Parents[s] == parent)]).SelectMany(s => Children(s).Prepend(s));
    }

    private static string Write(IEnumerable<int> order, Func<int, int> parentOf)
    {
        var children = order.ToLookup(parentOf);
        return Children(-1);

        string Children(int parent) => string.Join(",", children[parent].Select(s => Name(s) + (children.Contains(s) ? $"({Children(s)})" : "")));
    }

    private static string Name(int sense) => $"{(char)('a' + sense)}";

    private async Task Create(Case c)
    {
        c.EntryId = (await FwDataApi.CreateEntry(new Entry { LexemeForm = { { "en", $"entry {Guid.NewGuid()}" } } })).Id;
        EditInFieldWorks(() =>
        {
            foreach (var parent in c.Tree.Parents)
            {
                var sense = FwDataApi.Cache.ServiceLocator.GetInstance<ILexSenseFactory>().Create(Guid.NewGuid());
                Siblings(c, parent).Add(sense);
                sense.Gloss.set_String(FwDataApi.Cache.DefaultAnalWs, Name(c.Ids.Count));
                c.Ids.Add(sense.Guid);
            }
        });
    }

    private async Task EditInFwLite(Case c)
    {
        var before = (await CrdtApi.GetEntry(c.EntryId))!;
        if (c.Screen.Length > c.Tree.Count)
        {
            var i = c.Screen.IndexOf(c.Tree.Count);
            c.Ids.Add(Guid.NewGuid());
            await CrdtApi.CreateSense(c.EntryId, new Sense { Id = c.Ids[^1], Gloss = { { "en", "new" } } },
                new BetweenPosition(i == 0 ? null : c.Ids[c.Screen[i - 1]], i == c.Tree.Count ? null : c.Ids[c.Screen[i + 1]]));
            return;
        }
        // as the editor does it
        await CrdtApi.UpdateEntry(before, before with { Senses = [.. c.Screen.Select(s => before.Senses.Single(x => x.Id == c.Ids[s]))] });
    }

    private void MoveInFieldWorks(Case c, (int Sense, int Parent, int Index) edit)
    {
        var siblings = Siblings(c, edit.Parent);
        var sense = FwSense(c, edit.Sense);
        var others = siblings.Where(s => s != sense).ToList();
        if (edit.Index < others.Count) siblings.Insert(siblings.IndexOf(others[edit.Index]), sense);
        else siblings.Insert(siblings.Count, sense);
    }

    private ILcmOwningSequence<ILexSense> Siblings(Case c, int parent) => parent < 0 ? FwEntry(c).SensesOS : FwSense(c, parent).SensesOS;
    private ILexEntry FwEntry(Case c) => FwDataApi.EntriesRepository.GetObject(c.EntryId);
    private ILexSense FwSense(Case c, int sense) => FwDataApi.Cache.ServiceLocator.GetInstance<ILexSenseRepository>().GetObject(c.Ids[sense]);

    private int[] FwOrder(Case c) => [.. FwEntry(c).AllSenses.Select(s => c.Ids.IndexOf(s.Guid))];
    private int FwParent(Case c, int sense) => FwSense(c, sense).Owner is ILexSense parent ? c.Ids.IndexOf(parent.Guid) : -1;
    private int[] FwParents(Case c) => [.. Enumerable.Range(0, c.Tree.Count).Select(s => FwParent(c, s))];
    private string FwTree(Case c) => Write(FwOrder(c), s => FwParent(c, s));
    private async Task<int[]> LiteOrder(Case c) => [.. (await CrdtApi.GetEntry(c.EntryId))!.Senses.Select(s => c.Ids.IndexOf(s.Id))];

    private void EditInFieldWorks(Action edit)
    {
        UndoableUnitOfWorkHelper.DoUsingNewOrCurrentUOW("Edit", "Undo edit", FwDataApi.Cache.ServiceLocator.ActionHandler, edit);
    }

    // a sense inside itself makes LCM loop forever without ever awaiting, so xunit's own timeout wouldn't fire
    private Task<SyncResult> Sync(ProjectSnapshot snapshot)
    {
        return Task.Run(() => _fixture.SyncService.Sync(CrdtApi, FwDataApi, snapshot)).WaitAsync(TimeSpan.FromMinutes(8));
    }
}
