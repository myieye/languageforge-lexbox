using System.Text.RegularExpressions;
using FwDataMiniLcmBridge.Api;
using FwDataMiniLcmBridge.Tests.Fixtures;
using MiniLcm.Models;
using MiniLcm.SyncHelpers;
using SIL.LCModel;
using SIL.LCModel.Infrastructure;

namespace FwDataMiniLcmBridge.Tests.MiniLcmTests;

/// <summary>
/// MiniLcm's senses are a flat list, FieldWorks' are a tree. Trees are written like "p(a,b),x": p has the subsenses a and b.
/// </summary>
[Collection(ProjectLoaderFixture.Name)]
public class MoveSubsenseTests(ProjectLoaderFixture fixture) : MiniLcmTestBase
{
    // a sense inside itself makes LCM loop forever without ever awaiting, so xunit's own timeout wouldn't fire
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(30);

    private readonly Dictionary<string, Guid> _ids = [];

    private FwDataMiniLcmApi FwApi => (FwDataMiniLcmApi)BaseApi;

    protected override Task<IMiniLcmApi> NewApi()
    {
        return Task.FromResult<IMiniLcmApi>(fixture.NewProjectApi("MoveSubsenseTests", "en", "en"));
    }

    [Theory]
    // to between or right after its own subsenses: there is no such spot in the tree
    [InlineData("p(a,b),x", "p", "a", "b", "p(a,b),x")]
    [InlineData("p(a,b),x", "p", "b", "x", "p(a,b),x")]
    [InlineData("p(a,b)", "p", null, "b", "p(a,b)")]
    [InlineData("p(a(b),c),x", "p", "a", "b", "p(a(b),c),x")]
    [InlineData("p(a(b(d),c)),x", "p", "d", "c", "p(a(b(d),c)),x")]
    [InlineData("x(p(a,b),c)", "p", "b", "c", "x(p(a,b),c)")]
    // past other senses
    [InlineData("p(a(b),c),x", "p", "x", null, "x,p(a(b),c)")]
    [InlineData("x,p(a,b)", "p", null, "x", "p(a,b),x")]
    [InlineData("p(a),x(b,c)", "p", "b", "c", "x(b,c),p(a)")]
    [InlineData("x(p(a),y),z", "p", "y", "z", "x(y,p(a)),z")]
    // to where it already is
    [InlineData("x,p(a,b),y", "p", "x", "a", "x,p(a,b),y")]
    [InlineData("p(a,b),y", "p", null, "a", "p(a,b),y")]
    [InlineData("p(a),x(b,c)", "p", "x", "b", "x(b,c),p(a)")]
    // a subsense can't leave its parent
    [InlineData("p(a(b),c),x", "a", "x", null, "p(c,a(b)),x")]
    [InlineData("p(a,b),x", "b", null, "p", "p(b,a),x")]
    [InlineData("x,p(a,b)", "b", "x", "p", "x,p(b,a)")]
    // a subsense to the end of its parent
    [InlineData("p(a(b),c),x", "a", "c", "x", "p(c,a(b)),x")]
    [InlineData("p(a,b)", "a", "b", null, "p(b,a)")]
    [InlineData("p(a,b(c)),x", "a", "c", "x", "p(b(c),a),x")]
    [InlineData("x(p(a,b)),y", "a", "b", "y", "x(p(b,a)),y")]
    // without a position: to the end
    [InlineData("x,y", "x", null, null, "y,x")]
    [InlineData("x,y", "y", null, null, "x,y")]
    [InlineData("p(a,b),x", "p", null, null, "x,p(a,b)")]
    [InlineData("x,p(a,b)", "a", null, null, "x,p(b,a)")]
    // next to itself
    [InlineData("x,p(a),y", "p", "p", "y", "x,p(a),y")]
    public async Task MoveSense_TakesSubsensesAlong(string tree, string moved, string? previous, string? next, string expected)
    {
        var entry = await CreateEntry(tree);

        await Move(entry, moved, previous, next);

        Describe(entry.SensesOS).Should().Be(expected);
    }

    [Theory]
    // moves are written like "p>u": move p to right below u
    [InlineData("x,p(a(b),c),y", "t(u,v)", "p>u", "x,a(b),c,y", "t(u,v),p")]
    [InlineData("x(p(a(b),c),y)", "t", "p>t", "x(a(b),c,y)", "t,p")]
    [InlineData("p(a(b),c)", "t", "a>t", "p(b,c)", "t,a")]
    [InlineData("p(a)", "", "p>", "a", "p")]
    // subsenses that move after their parent stay under it
    [InlineData("p(a(b),c),y", "t", "p>t a>p b>a c>b", "y", "t,p(a(b),c)")]
    [InlineData("p(a(b),c),y", "t(u)", "p>t a>p c>a", "b,y", "t(u),p(a,c)")]
    [InlineData("p(a,b)", "t", "p>t b>p a>b", "", "t,p(b,a)")]
    [InlineData("p(a,b)", "t,u", "p>t a>u", "b", "t,p(a),u")]
    [InlineData("p(a)", "t", "a>t p>a", "", "t,a,p")]
    [InlineData("p(a)", "t", "p>t a>t a>p", "", "t,p(a)")]
    // a subsense of a subsense was never right under it
    [InlineData("p(a(b))", "t", "p>t b>p", "a", "t,p,b")]
    public async Task MoveSense_ToAnotherEntry_LeavesSubsensesBehind(string source, string target, string moves, string expectedSource, string expectedTarget)
    {
        var sourceEntry = await CreateEntry(source);
        var targetEntry = await CreateEntry(target);

        foreach (var move in moves.Split(' ').Select(m => m.Split('>')))
        {
            await Move(targetEntry, move[0], move[1] == "" ? null : move[1], null, MoveKind.Reparent);
        }

        Describe(sourceEntry.SensesOS).Should().Be(expectedSource);
        Describe(targetEntry.SensesOS).Should().Be(expectedTarget);
    }

    [Fact]
    public async Task MoveSense_RandomMoves_KeepTheTree()
    {
        for (var seed = 0; seed < 40; seed++)
        {
            var random = new Random(seed);
            var entry = await CreateEntry(RandomTree(random, seed));
            for (var i = 0; i < 8; i++)
            {
                var before = Describe(entry.SensesOS);
                var owners = entry.AllSenses.ToDictionary(Name, s => s.Owner.Guid);
                var flat = entry.AllSenses.Select(Name).ToList();
                var moved = flat[random.Next(flat.Count)];
                flat.Remove(moved);
                var index = random.Next(flat.Count + 1);
                var previous = flat.ElementAtOrDefault(index - 1);
                var next = flat.ElementAtOrDefault(index);
                flat.Insert(index, moved);

                await Move(entry, moved, previous, next);

                var because = $"seed {seed}: {moved} was moved between {previous} and {next} in {before}";
                entry.AllSenses.ToDictionary(Name, s => s.Owner.Guid).Should().BeEquivalentTo(owners, because);
                foreach (var siblings in flat.GroupBy(s => owners[s]))
                {
                    entry.AllSenses.Where(s => s.Owner.Guid == siblings.Key).Select(Name).Should().Equal(siblings, because);
                }
            }
        }
    }

    [Theory]
    [InlineData("p", "a", "p(a,b),new,x")]
    [InlineData("a", "b", "p(a,b),new,x")]
    [InlineData("b", "x", "p(a,b),new,x")]
    [InlineData(null, "p", "new,p(a,b),x")]
    [InlineData("x", null, "p(a,b),x,new")]
    public async Task CreateSense_IsAtTheTopLevel(string? previous, string? next, string expected)
    {
        var entry = await CreateEntry("p(a,b),x");

        await Api.CreateSense(entry.Guid, new Sense { Gloss = { { "en", "new" } } },
            new BetweenPosition(previous is null ? null : _ids[previous], next is null ? null : _ids[next]));

        Describe(entry.SensesOS).Should().Be(expected);
    }

    private Task Move(ILexEntry entry, string sense, string? previous, string? next, MoveKind kind = MoveKind.Reorder)
    {
        var between = new BetweenPosition(previous is null ? null : _ids[previous], next is null ? null : _ids[next]);
        return Task.Run(() => Api.MoveSense(entry.Guid, _ids[sense], between, kind)).WaitAsync(Timeout);
    }

    /// <summary>CreateEntryTests has the one where nothing moved</summary>
    [Fact]
    public async Task AddingADeletedEntryAgain_WhenAParentWasMovedAway_KeepsTheRestOfTheTree()
    {
        var entry = await CreateEntry("p(a(b),c),x");
        var target = await CreateEntry("t");
        var known = (await Api.GetEntry(entry.Guid))!;
        await Move(target, "a", "t", null, MoveKind.Reparent);
        await Api.DeleteEntry(known.Id);

        await Api.CreateEntry(known, new CreateEntryOptions(LeaveOutExistingParts: true));

        Describe(FwApi.EntriesRepository.GetObject(known.Id).SensesOS).Should().Be("p(c),b,x");
    }

    private static string RandomTree(Random random, int seed)
    {
        var subsenses = Enumerable.Range(0, random.Next(3, 9)).Select(_ => new List<int>()).ToArray();
        var topLevel = new List<int>();
        for (var i = 0; i < subsenses.Length; i++)
        {
            var parent = random.Next(-1, i);
            (parent < 0 ? topLevel : subsenses[parent]).Add(i);
        }
        return Write(topLevel);

        string Write(List<int> senses) => string.Join(",",
            senses.Select(i => $"s{seed}_{i}" + (subsenses[i].Count == 0 ? "" : $"({Write(subsenses[i])})")));
    }

    private async Task<ILexEntry> CreateEntry(string tree)
    {
        var entry = await Api.CreateEntry(new Entry { LexemeForm = { { "en", "entry" } } });
        var lexEntry = FwApi.EntriesRepository.GetObject(entry.Id);
        UndoableUnitOfWorkHelper.DoUsingNewOrCurrentUOW("Add senses",
            "Remove senses",
            FwApi.Cache.ServiceLocator.ActionHandler,
            () =>
            {
                var factory = FwApi.Cache.ServiceLocator.GetInstance<ILexSenseFactory>();
                var owners = new Stack<ILcmOwningSequence<ILexSense>>([lexEntry.SensesOS]);
                foreach (var token in Regex.Matches(tree, @"\w+|[()]").Select(m => m.Value))
                {
                    if (token == "(") owners.Push(owners.Peek().Last().SensesOS);
                    else if (token == ")") owners.Pop();
                    else
                    {
                        var sense = factory.Create(_ids[token] = Guid.NewGuid());
                        owners.Peek().Add(sense);
                        sense.Gloss.set_String(FwApi.Cache.DefaultAnalWs, token);
                    }
                }
            });
        Describe(lexEntry.SensesOS).Should().Be(tree);
        return lexEntry;
    }

    private static string Name(ILexSense sense) => sense.Gloss.AnalysisDefaultWritingSystem.Text;

    private static string Describe(IEnumerable<ILexSense> senses) => string.Join(",",
        senses.Select(s => Name(s) + (s.SensesOS.Count == 0 ? "" : $"({Describe(s.SensesOS)})")));
}
