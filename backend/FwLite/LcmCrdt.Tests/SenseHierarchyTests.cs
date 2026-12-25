using Microsoft.EntityFrameworkCore;
using MiniLcm.SyncHelpers;
using SIL.Harmony.Changes;
using Xunit.Abstractions;

namespace LcmCrdt.Tests;

/// <summary>
/// Experiment: senses that store their parent. Several devices with their own database, synced through Harmony.
/// "Old" edits are what an app without parents writes: the flat list only.
/// </summary>
public class SenseHierarchyTests(ITestOutputHelper output) : IAsyncLifetime
{
    private readonly MiniLcmApiFixture[] _devices =
        [MiniLcmApiFixture.Create(), MiniLcmApiFixture.Create(seedWs: false), MiniLcmApiFixture.Create(seedWs: false)];
    private readonly Dictionary<Guid, string> _names = [];

    public async Task InitializeAsync()
    {
        foreach (var device in _devices) await device.InitializeAsync();
        await SyncAll();
    }

    public async Task DisposeAsync()
    {
        SenseTreeRules.RefuseLoops = true;
        SenseTreeRules.ClearHiddenParents = true;
        foreach (var device in _devices) await device.DisposeAsync();
    }

    private async Task SyncAll()
    {
        for (var i = 0; i < 2; i++)
            foreach (var device in _devices.Skip(1)) await _devices[0].DataModel.SyncWith(device.DataModel);
    }

    #region the study's table of conflicts
    private readonly Guid _a = Guid.NewGuid();
    private readonly Guid _b = Guid.NewGuid();
    private readonly Guid[] _s = [.. Enumerable.Range(0, 6).Select(_ => Guid.NewGuid())];

    private static readonly BetweenPosition Last = new(null, null);

    private Task Do(CrdtMiniLcmApi api, string edit) => edit switch
    {
        "nest 1 under 4" => api.SubmitMoveSenseInTree(_a, _s[1], _s[4], Last),
        "nest 4 under 1" => api.SubmitMoveSenseInTree(_a, _s[4], _s[1], Last),
        "nest 4 under 2" => api.SubmitMoveSenseInTree(_a, _s[4], _s[2], Last),
        "unnest 3" => api.SubmitMoveSenseInTree(_a, _s[3], null, new BetweenPosition(_s[1], _s[4])),
        "delete 2" => api.DeleteSense(_a, _s[2]),
        "old: delete 2" => OldDelete(api, _s[2]),
        "add 5 under 2" => api.SubmitCreateSenseInTree(_a, NewSense(5, _s[2])),
        "add 5 under 1" => api.SubmitCreateSenseInTree(_a, NewSense(5, _s[1])),
        "edit 3" => api.UpdateSense(_a, _s[3], new UpdateObjectInput<Sense>().Set(s => s.Gloss["en"], "edited")),
        "move 1 to B" => api.SubmitMoveSenseInTree(_b, _s[1], null, Last),
        "move 2 to B" => api.SubmitMoveSenseInTree(_b, _s[2], null, Last),
        "move 4 to B" => api.SubmitMoveSenseInTree(_b, _s[4], null, Last),
        "old: move 1 to B" => api.MoveSense(_b, _s[1], Last, MoveKind.Reparent),
        _ => throw new ArgumentOutOfRangeException(nameof(edit), edit, null)
    };

    private Sense NewSense(int name, Guid? parentId = null)
    {
        _names[_s[name]] = name.ToString();
        return new Sense { Id = _s[name], ParentSenseId = parentId, Gloss = { { "en", name.ToString() } } };
    }

    private async Task OldDelete(CrdtMiniLcmApi api, Guid id)
    {
        var device = _devices.Single(d => d.Api == api);
        await device.DataModel.AddChange(api.ProjectData.ClientId, new DeleteChange<Sense>(id));
    }

    [Theory]
    [InlineData("nest 1 under 4", "nest 4 under 1", "4(1(2(3)))", "")]
    [InlineData("nest 4 under 1", "nest 1 under 4", "1(4 2(3))", "")]
    [InlineData("delete 2", "add 5 under 2", "1(3) 5 4", "")]
    [InlineData("add 5 under 2", "delete 2", "1(3) 5 4", "")]
    [InlineData("delete 2", "nest 4 under 2", "1(3) 4", "")]
    [InlineData("nest 4 under 2", "delete 2", "1(3) 4", "")]
    [InlineData("old: delete 2", "edit 3", "1 3 4", "")]
    [InlineData("edit 3", "old: delete 2", "1 3 4", "")]
    [InlineData("move 1 to B", "add 5 under 2", "5 4", "1(2(3))")]
    [InlineData("add 5 under 2", "move 1 to B", "5 4", "1(2(3))")]
    [InlineData("move 2 to B", "unnest 3", "1 4", "2 3")]
    [InlineData("unnest 3", "move 2 to B", "1 4", "2 3")]
    [InlineData("old: move 1 to B", "add 5 under 1", "2(3) 5 4", "1")]
    [InlineData("add 5 under 1", "old: move 1 to B", "2(3) 5 4", "1")]
    [InlineData("move 4 to B", "nest 4 under 2", "1(2(3))", "4")]
    [InlineData("nest 4 under 2", "move 4 to B", "1(2(3))", "4")]
    public async Task OfflineConflict(string first, string second, string expectedA, string expectedB)
    {
        await _devices[0].Api.CreateEntry(new Entry
        {
            Id = _a,
            LexemeForm = { { "en", "A" } },
            Senses = [NewSense(1), NewSense(2, _s[1]), NewSense(3, _s[2]), NewSense(4)]
        });
        await _devices[0].Api.CreateEntry(new Entry { Id = _b, LexemeForm = { { "en", "B" } } });
        await SyncAll();
        (await Show(_devices[1], _a)).Should().Be("1(2(3)) 4");

        await Do(_devices[1].Api, first);
        await Do(_devices[2].Api, second);
        await SyncAll();

        foreach (var device in _devices)
        {
            (await Show(device, _a)).Should().Be(expectedA);
            (await Show(device, _b)).Should().Be(expectedB);
        }
        await _devices[0].DataModel.RegenerateSnapshots();
        (await Show(_devices[0], _a)).Should().Be(expectedA);
        (await Show(_devices[0], _b)).Should().Be(expectedB);
    }

    /// <summary>The loop goes through a sense that was deleted: a check that skips deleted senses would miss it.</summary>
    [Fact]
    public async Task LoopThroughADeletedSense_IsRefused()
    {
        var device = _devices[0];
        await device.Api.CreateEntry(new Entry { Id = _a, LexemeForm = { { "en", "A" } }, Senses = [NewSense(1), NewSense(2, _s[1]), NewSense(3, _s[2])] });
        await OldDelete(device.Api, _s[2]);

        await device.DataModel.AddChange(device.Api.ProjectData.ClientId, new LcmCrdt.Changes.SetParentChange<Sense>(_s[1], _s[3]));

        (await StoredParent(device, _s[1])).Should().BeNull();
        (await StoredParent(device, _s[3])).Should().Be(_s[2]);
    }

    /// <summary>
    /// Not covered by the study, and still open: a json patch can write every property of a sense, this one too, and it skips the loop check.
    /// A real version has to refuse such a patch, both when it is written and when it is applied.
    /// </summary>
    [Fact]
    public async Task PatchOfTheParent_StillMakesALoop()
    {
        var api = _devices[0].Api;
        await api.CreateEntry(new Entry { Id = _a, LexemeForm = { { "en", "A" } }, Senses = [NewSense(1), NewSense(2, _s[1])] });
        await api.UpdateSense(_a, _s[1], new UpdateObjectInput<Sense>().Set(s => s.ParentSenseId, _s[2]));
        (await Show(_devices[0], _a)).Should().BeEmpty();
    }

    /// <summary>What a skipped parent does without rule 5: a move that looks fine on the screen is refused.</summary>
    [Theory]
    [InlineData(true, "3(1)")]
    [InlineData(false, "3 1")] // only its order changed
    public async Task HiddenParent_DoesNotBlockAMove(bool clearHiddenParents, string expected)
    {
        SenseTreeRules.ClearHiddenParents = clearHiddenParents;
        var api = _devices[0].Api;
        await api.CreateEntry(new Entry { Id = _a, LexemeForm = { { "en", "A" } }, Senses = [NewSense(1), NewSense(2, _s[1]), NewSense(3, _s[2])] });
        await OldDelete(api, _s[2]);
        (await Show(_devices[0], _a)).Should().Be("1 3");

        await api.SubmitMoveSenseInTree(_a, _s[1], _s[3], Last);

        (await Show(_devices[0], _a)).Should().Be(expected);
    }
    #endregion

    #region random histories
    private record Problem(int History, string Kind, string Detail);

    [Theory]
    [InlineData(1, 60)]
    [InlineData(2, 60)]
    public async Task RandomHistories_KeepEverySenseAndTheSameTreeEverywhere(int seed, int count)
    {
        // e.g. HIERARCHY_HISTORIES=1000 HIERARCHY_SEED=10 for a longer run
        if (int.TryParse(Environment.GetEnvironmentVariable("HIERARCHY_HISTORIES"), out var more)) count = more;
        if (int.TryParse(Environment.GetEnvironmentVariable("HIERARCHY_SEED"), out var offset)) seed += offset;
        var problems = await RunHistories(seed, count);
        problems.Should().BeEmpty();
    }

    [Fact]
    public async Task WithoutTheLoopCheck_BothSensesDisappearFromTheTree()
    {
        SenseTreeRules.RefuseLoops = false;
        await _devices[0].Api.CreateEntry(new Entry { Id = _a, LexemeForm = { { "en", "A" } }, Senses = [NewSense(1), NewSense(4)] });
        await SyncAll();
        await Do(_devices[1].Api, "nest 1 under 4");
        await Do(_devices[2].Api, "nest 4 under 1");
        await SyncAll();
        (await Show(_devices[0], _a)).Should().BeEmpty();
    }

    [Fact]
    public async Task WithoutTheLoopCheck_RandomHistoriesFail()
    {
        SenseTreeRules.RefuseLoops = false;
        var problems = await RunHistories(1, 200);
        problems.Should().Contain(p => p.Kind == "loop");
    }

    [Fact]
    public async Task WithoutClearingHiddenParents_RandomHistoriesFail()
    {
        SenseTreeRules.ClearHiddenParents = false;
        var problems = await RunHistories(1, 60);
        problems.Should().Contain(p => p.Kind == "not what the user did");
    }

    private async Task<List<Problem>> RunHistories(int seed, int count)
    {
        const int rounds = 4;
        var problems = new List<Problem>();
        var histories = Enumerable.Range(0, count).Select(i => new History(i, new Random(seed * 1_000_003 + i))).ToArray();
        foreach (var history in histories)
        {
            foreach (var entry in history.Entries)
                await _devices[0].Api.CreateEntry(new Entry { Id = entry, LexemeForm = { { "en", "word" } } });
            for (var i = 0; i < 5; i++) await RandomEdit(history, 0, problems, create: true);
        }
        await SyncAll();

        var syncRandom = new Random(seed);
        var edits = 0;
        for (var round = 0; round < rounds; round++)
        {
            foreach (var history in histories)
            {
                for (var i = history.Random.Next(1, 6); i > 0; i--, edits++)
                    await RandomEdit(history, history.Random.Next(_devices.Length), problems);
            }
            // only two of the devices meet, the third one stays offline
            var offline = syncRandom.Next(_devices.Length);
            var online = _devices.Where((_, i) => i != offline).ToArray();
            await online[0].DataModel.SyncWith(online[1].DataModel);
        }
        await SyncAll();

        var states = new Dictionary<int, string>[_devices.Length];
        for (var i = 0; i < _devices.Length; i++) states[i] = await FinalStates(_devices[i], histories);
        await _devices[1].DataModel.RegenerateSnapshots();
        var regenerated = await FinalStates(_devices[1], histories);
        foreach (var history in histories)
        {
            var state = states[0][history.Index];
            if (states.Any(s => s[history.Index] != state)) problems.Add(new(history.Index, "devices differ", string.Join(" / ", states.Select(s => s[history.Index]))));
            if (regenerated[history.Index] != states[1][history.Index]) problems.Add(new(history.Index, "rebuild differs", $"{states[1][history.Index]} / {regenerated[history.Index]}"));

            var alive = new HashSet<Guid>();
            foreach (var entry in history.Entries)
            {
                if (await _devices[0].Api.GetEntry(entry) is not { } e) continue;
                foreach (var sense in e.Senses)
                {
                    if (!alive.Add(sense.Id)) problems.Add(new(history.Index, "twice", sense.Id.ToString()));
                }
                // the reader puts what it can't reach from the top at the end; a user wouldn't see it in the tree
                var shown = new Tree(e.Senses).ReadingOrder().ToHashSet();
                foreach (var sense in e.Senses.Where(s => !shown.Contains(s.Id))) problems.Add(new(history.Index, "lost", sense.Id.ToString()));
            }
            if (!history.DeletesEntries && !alive.SetEquals(history.Created.Except(history.Deleted)))
                problems.Add(new(history.Index, "lost", $"{alive.Count} alive, {history.Created.Count} created, {history.Deleted.Count} deleted"));

            foreach (var sense in history.Created)
            {
                var steps = 0;
                for (Guid? id = sense; id is not null; id = await StoredParent(_devices[0], id.Value))
                {
                    if (++steps <= history.Created.Count) continue;
                    problems.Add(new(history.Index, "loop", sense.ToString()));
                    break;
                }
            }
        }
        output.WriteLine($"{count} histories, {edits} edits after the first sync, {histories.Count(h => h.HasOldApp)} with an old app. Problems: " +
            string.Join(", ", problems.GroupBy(p => p.Kind).Select(g => $"{g.Key} in {g.Select(p => p.History).Distinct().Count()} histories")));
        return problems;
    }

    private class History(int index, Random random)
    {
        public int Index => index;
        public Random Random => random;
        public bool HasOldApp => index % 2 == 1;
        public bool DeletesEntries => index % 10 == 9;
        public Guid[] Entries { get; } = [NewId(random), NewId(random)];
        public HashSet<Guid> Created { get; } = [];
        public HashSet<Guid> Deleted { get; } = [];

        public Guid NewId()
        {
            var id = NewId(random);
            Created.Add(id);
            return id;
        }

        private static Guid NewId(Random random)
        {
            var bytes = new byte[16];
            random.NextBytes(bytes);
            return new Guid(bytes);
        }
    }

    /// <summary>What the user sees and does, kept apart from the code under test.</summary>
    private class Tree
    {
        private readonly Dictionary<Guid, List<Guid>> _children = [];
        private readonly List<Guid> _top = [];
        public Tree(List<Sense> senses)
        {
            foreach (var sense in senses) ChildrenOf(sense.ParentSenseId).Add(sense.Id);
        }
        public List<Guid> ChildrenOf(Guid? id) => id is null ? _top : _children.TryGetValue(id.Value, out var c) ? c : _children[id.Value] = [];
        public List<Guid> ListWith(Guid id) => _top.Contains(id) ? _top : _children.Values.Single(c => c.Contains(id));
        public IEnumerable<Guid> Below(Guid id) => ChildrenOf(id).ToArray().SelectMany(c => Below(c).Prepend(c));
        public IEnumerable<Guid> ReadingOrder() => _top.ToArray().SelectMany(c => Below(c).Prepend(c));
        public string Show(Func<Guid, string>? name = null, Guid? id = null) => string.Join(" ", ChildrenOf(id).ToArray().Select(c =>
            (name?.Invoke(c) ?? c.ToString()[..4]) + (ChildrenOf(c).Count == 0 ? "" : $"({Show(name, c)})")));
    }

    private async Task RandomEdit(History history, int deviceIndex, List<Problem> problems, bool create = false)
    {
        var random = history.Random;
        var device = _devices[deviceIndex];
        var api = device.Api;
        var target = history.Entries[create ? random.Next(3) == 0 ? 1 : 0 : random.Next(2)];
        var trees = new Dictionary<Guid, Tree>();
        foreach (var id in history.Entries)
            if (await api.GetEntry(id) is { } e) trees[id] = new Tree(e.Senses);
        if (!trees.TryGetValue(target, out var targetTree)) return;
        if (history.DeletesEntries && !create && random.Next(12) == 0)
        {
            await api.DeleteEntry(target);
            return;
        }
        var all = trees.SelectMany(t => t.Value.ReadingOrder().Select(id => (Entry: t.Key, Id: id))).ToArray();
        var edit = create || all.Length == 0 ? 0 : random.Next(10);
        var (entry, sense) = all.Length == 0 ? default : all[random.Next(all.Length)];

        if (history.HasOldApp && deviceIndex == 2)
        {
            var flat = targetTree.ReadingOrder().Where(id => id != sense || edit < 3).ToList();
            var place = random.Next(flat.Count + 1);
            var between = new BetweenPosition(place == 0 ? null : flat[place - 1], place == flat.Count ? null : flat[place]);
            if (edit < 3) await api.CreateSense(target, new Sense { Id = history.NewId() }, between);
            else if (edit < 8) await api.MoveSense(target, sense, between, entry == target ? MoveKind.Reorder : MoveKind.Reparent);
            else
            {
                await OldDelete(api, sense);
                history.Deleted.Add(sense);
            }
            return;
        }

        if (edit < 8)
        {
            var isNew = edit < 3;
            var moved = isNew ? history.NewId() : sense;
            Guid[] notBelow = isNew ? [] : [moved, .. trees[entry].Below(moved)];
            Guid[] parents = [.. targetTree.ReadingOrder().Except(notBelow)];
            Guid? parent = random.Next(5) < 2 || parents.Length == 0 ? null : parents[random.Next(parents.Length)];
            if (!isNew) trees[entry].ListWith(moved).Remove(moved);
            var siblings = targetTree.ChildrenOf(parent);
            var place = random.Next(siblings.Count + 1);
            var between = new BetweenPosition(place == 0 ? null : siblings[place - 1], place == siblings.Count ? null : siblings[place]);
            siblings.Insert(place, moved);
            if (!isNew && entry != target) foreach (var id in notBelow) targetTree.ChildrenOf(id).AddRange(trees[entry].ChildrenOf(id));
            if (isNew) await api.SubmitCreateSenseInTree(target, new Sense { Id = moved, ParentSenseId = parent }, between);
            else await api.SubmitMoveSenseInTree(target, moved, parent, between);
        }
        else
        {
            var list = trees[entry].ListWith(sense);
            var place = list.IndexOf(sense);
            list.RemoveAt(place);
            list.InsertRange(place, trees[entry].ChildrenOf(sense));
            await api.DeleteSense(entry, sense);
            history.Deleted.Add(sense);
        }

        foreach (var (id, tree) in trees)
        {
            var expected = tree.Show();
            var actual = await Show(device, id);
            if (actual != expected) problems.Add(new(history.Index, "not what the user did", $"expected {expected} but got {actual}"));
        }
    }

    private static async Task<Dictionary<int, string>> FinalStates(MiniLcmApiFixture device, History[] histories)
    {
        // what is stored, parents that don't count included
        var senses = (await device.GetService<IDbContextFactory<LcmCrdtDbContext>>().CreateDbContext().Senses.ToListAsync()).ToLookup(s => s.EntryId);
        return histories.ToDictionary(h => h.Index, h => string.Join(" | ", h.Entries.Select(e =>
            string.Join(" ", senses[e].OrderBy(s => s.Order).ThenBy(s => s.Id).Select(s => $"{s.Id.ToString()[..4]}:{s.ParentSenseId?.ToString()[..4]}:{s.Order}")))));
    }
    #endregion

    private static async Task<Guid?> StoredParent(MiniLcmApiFixture device, Guid sense) =>
        (await device.DataModel.GetLatestSnapshotByObjectId(sense)).Entity.DbObject is Sense s ? s.ParentSenseId : null;

    private async Task<string> Show(MiniLcmApiFixture device, Guid entry)
    {
        var senses = (await device.Api.GetEntry(entry))?.Senses ?? [];
        var tree = new Tree(senses);
        // FW Lite shows the flat list, so that has to be in reading order too
        senses.Select(s => s.Id).Take(tree.ReadingOrder().Count()).Should().Equal(tree.ReadingOrder());
        return tree.Show(_names.Count == 0 ? null : id => _names[id]);
    }
}
