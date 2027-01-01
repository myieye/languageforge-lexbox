using MiniLcm.Validators;
using Link = MiniLcm.Validators.LinkGraph.Link;

namespace MiniLcm.Tests.Validators;

public class LinkGraphTests
{
    private const int GraphCount = 300;
    private const int EntryCount = 6;

    private static ValueTask<bool> WouldCreateLoop(Link candidate, IEnumerable<Link> links, bool throughSenses) =>
        LinkGraph.WouldCreateLoop(candidate,
            entryId => links.Where(l => l.FromEntryId == entryId).ToAsyncEnumerable(),
            throughSenses);

    private static async Task<List<Link>> AddInOrder(IEnumerable<Link> links, bool throughSenses)
    {
        List<Link> accepted = [];
        foreach (var link in links)
        {
            if (!await WouldCreateLoop(link, accepted, throughSenses)) accepted.Add(link);
        }
        return accepted;
    }

    private static IEnumerable<(Link[] Links, Random Random)> RandomGraphs()
    {
        for (var seed = 0; seed < GraphCount; seed++)
        {
            var random = new Random(seed);
            var entries = Enumerable.Range(0, EntryCount).Select(_ => Guid.NewGuid()).ToArray();
            yield return (Enumerable.Range(0, random.Next(1, 12))
                .Select(_ => new Link(random.GetItems(entries, 1)[0], random.GetItems(entries, 1)[0], random.Next(2) == 0))
                .Distinct().ToArray(), random);
        }
    }

    // A deliberately different algorithm: drop links to entries nothing leads out of, until only loops are left
    private static bool HasLoop(IEnumerable<Link> links)
    {
        var remaining = links.ToList();
        while (remaining.RemoveAll(l => remaining.All(next => next.FromEntryId != l.ToEntryId)) > 0) { }
        return remaining.Count > 0;
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ALinkToTheEntryItselfOrItsSenseIsALoop(bool throughSenses)
    {
        var entry = Guid.NewGuid();
        (await WouldCreateLoop(new(entry, entry, ToSense: false), [], throughSenses)).Should().BeTrue();
        (await WouldCreateLoop(new(entry, entry, ToSense: true), [], throughSenses)).Should().BeTrue();
    }

    [Fact]
    public async Task ALoopThroughASenseIsOnlyALoopForUsers()
    {
        Guid a = Guid.NewGuid(), b = Guid.NewGuid(), c = Guid.NewGuid();
        Link[] links = [new(a, b, ToSense: true), new(b, c, ToSense: false), new(c, a, ToSense: false)];
        foreach (var candidate in links)
        {
            var others = links.Where(l => l != candidate);
            (await WouldCreateLoop(candidate, others, throughSenses: true)).Should().BeTrue();
            (await WouldCreateLoop(candidate, others, throughSenses: false)).Should().BeFalse();
        }
    }

    [Fact]
    public async Task ReplayRule_NeverKeepsALoopOfEntryLinks_AndDropsNothingElse()
    {
        var graphsWithLoops = 0;
        foreach (var (links, random) in RandomGraphs())
        {
            var hasLoop = HasLoop(links.Where(l => !l.ToSense)) || links.Any(l => l.FromEntryId == l.ToEntryId);
            if (hasLoop) graphsWithLoops++;
            for (var order = 0; order < 5; order++)
            {
                random.Shuffle(links);
                var kept = await AddInOrder(links, throughSenses: false);

                HasLoop(kept.Where(l => !l.ToSense)).Should().BeFalse();
                if (!hasLoop) kept.Should().Equal(links);
            }
        }
        graphsWithLoops.Should().BeInRange(GraphCount / 10, GraphCount * 9 / 10, "both kinds need to be covered");
    }

    [Fact]
    public async Task UserRule_NeverKeepsAnyLoop_AndDropsNothingElse()
    {
        foreach (var (links, _) in RandomGraphs())
        {
            List<Link> kept = [];
            foreach (var link in links)
            {
                var isLoop = await WouldCreateLoop(link, kept, throughSenses: true);
                isLoop.Should().Be(HasLoop([.. kept, link]));
                if (!isLoop) kept.Add(link);
            }
        }
    }
}
