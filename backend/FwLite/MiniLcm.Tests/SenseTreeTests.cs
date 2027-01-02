using MiniLcm.SyncHelpers;

namespace MiniLcm.Tests;

public class SenseTreeTests
{
    private readonly Guid _entryId = Guid.NewGuid();
    private readonly Dictionary<char, Guid> _ids = "abcdex".ToDictionary(c => c, _ => Guid.NewGuid());

    /// <param name="fieldWorks">each sense with the one above it, "-" for none</param>
    /// <param name="lite">the order of the list, without what was deleted there</param>
    [Theory]
    [InlineData("a- ba cb da x-", "acdx", "acdx", "cd")] // b is deleted
    [InlineData("a- ba cb dc ea x-", "adex", "adex", "de")] // b and c are deleted
    [InlineData("a- ba cb da x-", "bcdx", "bcdx", "c")] // a is deleted
    [InlineData("a- ba cb da x-", "axbcd", "abcdx", "bcd")] // x was moved
    public void ASubsenseGoesToTheNearestSenseAboveItThatIsLeft(string fieldWorks, string lite, string arranged, string subsenses)
    {
        var tree = new SenseTree([Entry(fieldWorks.Split(' ').Select(s => (s[0], s[1])))]);
        var entry = Entry(lite.Select(c => (c, '-')));

        Letters(tree.Arrange(entry).Select(s => s.Id)).Should().Be(arranged);
        Letters(tree.Subsenses(entry)).Order().Should().Equal(subsenses);
    }

    /// <summary>
    /// Every change of every tree of 4 senses. What the sync writes is enough for FieldWorks' tree,
    /// and it writes nothing about senses that have the same parent and the same order as before.
    /// </summary>
    [Theory]
    [InlineData(true, true)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    public async Task WhatIsMovedInTheTree_IsPlacedBesideItsSiblings(bool knowsParentsBefore, bool isStillThere)
    {
        List<string> faults = [];
        foreach (var before in Trees("abcd").Where(t => string.Concat(t.Select(s => s.Sense)) == "abcd"))
        foreach (var after in Trees("abcd"))
        {
            var beforeSenses = Entry(knowsParentsBefore ? before : before.Select(s => (s.Sense, '-'))).Senses;
            var afterEntry = Entry(after);
            var api = new Moves(beforeSenses.Select(s => s.Id));

            await DiffCollection.DiffOrderable(beforeSenses, afterEntry.Senses, api, await SenseTree.FindPlaces(beforeSenses, afterEntry.Senses, knowsParentsBefore, _ => Task.FromResult(isStillThere)));

            var description = $"{string.Join(' ', before)} -> {string.Join(' ', after)}: moved {Letters(api.Moved)}";
            var arranged = new SenseTree([afterEntry]).Arrange(new Entry { Id = _entryId, Senses = [.. api.Order.Select(id => new Sense { Id = id })] });
            if (!arranged.Select(s => s.Id).SequenceEqual(afterEntry.Senses.Select(s => s.Id))) faults.Add($"{description}, which gives {Letters(arranged.Select(s => s.Id))}");
            if (!knowsParentsBefore || !isStillThere) continue;
            foreach (var siblings in after.GroupBy(s => s.Parent))
            {
                var same = siblings.Where(before.Contains).Select(s => s.Sense).ToArray();
                if (same.Order().SequenceEqual(same) && same.Any(c => api.Moved.Contains(_ids[c]))) faults.Add(description);
            }
        }
        faults.Should().BeEmpty();
    }

    /// <summary>Its subsenses would have to follow, and an order of those that arrives from FW Lite later would be ignored</summary>
    [Theory]
    [InlineData("a- ba ca d-", "d- a- ba ca", 'd')]
    [InlineData("a- b- cb db", "b- cb db a-", 'a')]
    public async Task OfTwoThatChangedPlaces_TheOneWithoutSubsensesIsMoved(string before, string after, char moved)
    {
        var (beforeSenses, afterSenses) = (Entry(before.Split(' ').Select(s => (s[0], s[1]))).Senses, Entry(after.Split(' ').Select(s => (s[0], s[1]))).Senses);

        var places = await SenseTree.FindPlaces(beforeSenses, afterSenses, knowsParentsBefore: true, _ => Task.FromResult(true));

        afterSenses.Where(s => !places!.Stays(s)).Select(s => s.Id).Should().Equal(_ids[moved]);
    }

    [Fact]
    public async Task WithoutSubsenses_TheListsAreComparedAsAnyOther()
    {
        (await SenseTree.FindPlaces(Entry([('a', '-'), ('b', '-')]).Senses, Entry([('b', '-'), ('a', '-')]).Senses, knowsParentsBefore: true, _ => Task.FromResult(true))).Should().BeNull();
    }

    /// <summary>Every order and nesting, as the flat list of senses with their parents</summary>
    private static IEnumerable<List<(char Sense, char Parent)>> Trees(string senses)
    {
        return Add([], senses);

        static IEnumerable<List<(char Sense, char Parent)>> Add(List<(char Sense, char Parent)> tree, string left)
        {
            if (left == "") return [tree];
            // the next sense can only be under the one above it or one of that one's parents, or at the top
            List<char> parents = ['-'];
            for (var parent = tree.LastOrDefault((Sense: '-', Parent: '-')).Sense; parent != '-'; parent = tree.Find(s => s.Sense == parent).Parent) parents.Add(parent);
            return from sense in left from parent in parents from result in Add([.. tree, (sense, parent)], left.Replace($"{sense}", "")) select result;
        }
    }

    /// <summary>Puts senses in a list as the CRDT does</summary>
    private class Moves(IEnumerable<Guid> senses) : IOrderableCollectionDiffApi<Sense, Guid>
    {
        public List<Guid> Order { get; } = [.. senses];
        public List<Guid> Moved { get; } = [];
        public Guid GetId(Sense value) => value.Id;
        public Task<int> Replace(Sense before, Sense after) => Task.FromResult(0);
        public Task<int> Add(Sense value, BetweenPosition<Sense> between) => throw new NotSupportedException();
        public Task<int> Remove(Sense value) => throw new NotSupportedException();

        public Task<int> Move(Sense value, BetweenPosition<Sense> between)
        {
            Moved.Add(value.Id);
            Order.Remove(value.Id);
            Order.Insert(between.Previous is { } previous ? Order.IndexOf(previous.Id) + 1 : Order.IndexOf(between.Next!.Id), value.Id);
            return Task.FromResult(1);
        }
    }

    private Entry Entry(IEnumerable<(char Sense, char Parent)> senses) => new()
    {
        Id = _entryId,
        Senses = [.. senses.Select(s => new Sense { Id = _ids[s.Sense], ParentSenseId = s.Parent == '-' ? null : _ids[s.Parent] })],
    };

    private string Letters(IEnumerable<Guid> ids) => string.Concat(ids.Select(id => _ids.Single(l => l.Value == id).Key));
}
