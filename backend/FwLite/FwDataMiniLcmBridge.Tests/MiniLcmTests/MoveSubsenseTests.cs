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
    // below its own subsenses: the ones now above it move out, the ones still below it stay
    [InlineData("p(a,b),x", "p", "a", "b", "a,p(b),x")]
    [InlineData("p(a,b),x", "p", "b", "x", "a,b,p,x")]
    [InlineData("p(a(b),c),x", "p", "b", "c", "a(b),p(c),x")]
    [InlineData("x(p(a,b),c)", "p", "a", "b", "x(a,p(b),c)")]
    [InlineData("p(a,b)", "p", null, "b", "a,p(b)")]
    [InlineData("p(a,b)", "p", "b", null, "a,b,p")]
    // between a subsense and that one's own subsenses
    [InlineData("p(a(b),c),x", "p", "a", "b", "a(p,b),c,x")]
    [InlineData("p(a(b(d),c)),x", "p", "d", "c", "a(b(d),p,c),x")]
    // past other senses: its subsenses stay where they are
    [InlineData("p(a(b)),x", "p", "x", null, "a(b),x,p")]
    [InlineData("x,p(a,b)", "p", null, "x", "p,x,a,b")]
    [InlineData("p(a),x(b,c)", "p", "b", "c", "a,x(b,p,c)")]
    // to where it already is
    [InlineData("x,p(a,b),y", "p", "x", "a", "x,p(a,b),y")]
    [InlineData("x,p(a,b),y", "p", "x", null, "x,p(a,b),y")]
    [InlineData("p(a,b),y", "p", null, "a", "p(a,b),y")]
    // a subsense out of its parent, taking nothing along
    [InlineData("p(a(b),c),x", "a", "x", null, "p(b,c),x,a")]
    [InlineData("p(a,b),x", "b", null, "p", "b,p(a),x")]
    // without a position: to the end
    [InlineData("x,y", "x", null, null, "y,x")]
    [InlineData("x,y", "y", null, null, "x,y")]
    [InlineData("p(a,b)", "p", null, null, "a,b,p")]
    [InlineData("x,p(a,b)", "a", null, null, "x,p(b),a")]
    // next to itself
    [InlineData("x,p(a),y", "p", "p", "y", "x,a,p,y")]
    public async Task MoveSense_FollowsTheFlatOrder(string tree, string moved, string? previous, string? next, string expected)
    {
        var entry = await CreateEntry(tree);

        await Move(entry, moved, previous, next);

        Describe(entry.SensesOS).Should().Be(expected);
    }

    [Fact]
    public async Task MoveSense_ToAnotherEntry_LeavesSubsensesBehind()
    {
        var source = await CreateEntry("x,p(a(b),c),y");
        var target = await CreateEntry("t(u,v)");

        await Move(target, "p", "u", "v", MoveKind.Reparent);

        Describe(source.SensesOS).Should().Be("x,a(b),c,y");
        Describe(target.SensesOS).Should().Be("t(u,p,v)");
    }

    [Fact]
    public async Task MoveSense_RandomMoves_FollowTheFlatOrder()
    {
        for (var seed = 0; seed < 40; seed++)
        {
            var random = new Random(seed);
            var entry = await CreateEntry(RandomTree(random, seed));
            var flat = entry.AllSenses.Select(Name).ToList();
            for (var i = 0; i < 8; i++)
            {
                var before = Describe(entry.SensesOS);
                var owners = entry.AllSenses.ToDictionary(Name, s => s.Owner.Guid);
                var moved = flat[random.Next(flat.Count)];
                var subsenses = entry.AllSenses.Single(s => Name(s) == moved).SensesOS.Select(Name).ToArray();
                flat.Remove(moved);
                var index = random.Next(flat.Count + 1);
                var previous = flat.ElementAtOrDefault(index - 1);
                var next = flat.ElementAtOrDefault(index);
                flat.Insert(index, moved);

                await Move(entry, moved, previous, next);

                var because = $"seed {seed}: {moved} was moved between {previous} and {next} in {before}";
                entry.AllSenses.Select(Name).Should().Equal(flat, because);
                entry.AllSenses.Where(s => s.Owner.Guid != owners[Name(s)]).Select(Name)
                    .Should().BeSubsetOf([moved, .. subsenses], because);
            }
        }
    }

    private Task Move(ILexEntry entry, string sense, string? previous, string? next, MoveKind kind = MoveKind.Reorder)
    {
        var between = new BetweenPosition(previous is null ? null : _ids[previous], next is null ? null : _ids[next]);
        return Task.Run(() => Api.MoveSense(entry.Guid, _ids[sense], between, kind)).WaitAsync(Timeout);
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
