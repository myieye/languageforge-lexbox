using SIL.LCModel;
using SIL.LCModel.Infrastructure;
using Xunit.Abstractions;

namespace SyncChecks.Simulator;

/// <summary>
/// Why the sync can't take away the reversal links that a meaning only got through a merge, when the merge is undone (ReversalLinksOfUndoneMergeTests).
/// In the index en somebody linked the remaining meaning too, offline, and in pt nobody did. After Send/Receive both look the same, also the date of the index:
/// when both sides changed it, FLEx Bridge takes the one from before.
/// </summary>
public class OfflineReversalLinkTests(ITestOutputHelper output)
{
    [Fact]
    public async Task ALinkThatSomebodyMadeOfflineLooksLikeOneFromTheMerge()
    {
        await using var simulation = await Simulation.StartUnsynced();
        var server = await simulation.AddFlexUser("server");
        var person = await simulation.AddFlexUser("person");
        var other = await simulation.AddFlexUser("other");
        var (a, b) = (SimulatedProject.SenseId(1, 0), SimulatedProject.SenseId(2, 0));
        server.Edit(cache =>
        {
            foreach (var ws in new[] { "en", "pt" })
            {
                var index = cache.ServiceLocator.GetInstance<IReversalIndexRepository>().FindOrCreateIndexForWs(cache.ServiceLocator.WritingSystemManager.GetWsFromStr(ws));
                for (var i = 0; i < 2; i++)
                {
                    var entry = cache.ServiceLocator.GetInstance<IReversalIndexEntryFactory>().Create();
                    index.EntriesOC.Add(entry);
                    entry.ReversalForm.set_String(cache.DefaultAnalWs, $"fruit {ws} {i}");
                    entry.SensesRS.Add(Sense(cache, a));
                    if (i == 1) entry.SensesRS.Add(Sense(cache, SimulatedProject.SenseId(3, 0)));
                }
            }
        });
        await server.SendReceive();
        await person.SendReceive();
        await other.SendReceive();
        Show("start", person);

        person.Edit(cache =>
        {
            foreach (var entry in Entries(cache, "en")) entry.SensesRS.Insert(1, Sense(cache, b));
        });
        await person.CommitBeforePulling();
        Show("the person linked the other meaning too, only in en", person);
        await Task.Delay(1500);
        server.EditWithoutTask(cache =>
        {
            Do(cache, () => Sense(cache, b).Entry.MergeObject(Sense(cache, a).Entry, true));
            Do(cache, () => Sense(cache, b).MergeObject(Sense(cache, a), true));
        });
        var merged = Show("server after the merge", server);
        await server.SendReceive();
        await other.SendReceive();
        Show("other FLEx user has the merge", other);
        await Task.Delay(1500);
        other.Edit(cache =>
        {
            foreach (var index in cache.LangProject.LexDbOA.ReversalIndexesOC.Where(i => i.WritingSystem is "en"))
            {
                var entry = cache.ServiceLocator.GetInstance<IReversalIndexEntryFactory>().Create();
                index.EntriesOC.Add(entry);
                entry.ReversalForm.set_String(cache.DefaultAnalWs, "vegetable");
            }
        });
        await other.CommitBeforePulling();
        await person.SendReceive();
        Show("person after Send/Receive", person);
        await other.SendReceive();
        await server.SendReceive();
        var seen = Show("server, before the undo", server);
        seen["en"].Should().Be(merged["en"], "this hides the person's link");
        seen["pt"].Should().Be(merged["pt"]);

        static void Do(LcmCache cache, Action action) => UndoableUnitOfWorkHelper.Do("u", "r", cache.ActionHandlerAccessor, action);
        static ILexSense Sense(LcmCache cache, Guid id) => cache.ServiceLocator.GetInstance<ILexSenseRepository>().GetObject(id);
        static string? Form(LcmCache cache, IReversalIndexEntry entry) => entry.ReversalForm.get_String(cache.DefaultAnalWs).Text;
        static IEnumerable<IReversalIndexEntry> Entries(LcmCache cache, string ws) => cache.LangProject.LexDbOA.ReversalIndexesOC.Single(i => i.WritingSystem == ws).EntriesOC.Where(e => Form(cache, e)?.StartsWith("fruit") is true).OrderBy(e => Form(cache, e));
        Dictionary<string, string> Show(string step, FlexUser user)
        {
            Dictionary<string, string> shown = [];
            user.EditWithoutTask(cache =>
            {
                foreach (var ws in new[] { "en", "pt" })
                {
                    var links = Entries(cache, ws).Select(e => $"[{string.Join(' ', e.SensesRS.Select(s => s.Guid == a ? "A" : s.Guid == b ? "B" : "X"))}]");
                    shown[ws] = $"{string.Join(", ", links)}, index changed {cache.LangProject.LexDbOA.ReversalIndexesOC.Single(i => i.WritingSystem == ws).DateModified:HH:mm:ss.fff}";
                    output.WriteLine($"{step}, {ws}: {shown[ws]}");
                }
            });
            return shown;
        }
    }
}
