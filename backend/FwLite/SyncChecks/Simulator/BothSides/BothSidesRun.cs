using System.Diagnostics;
using MiniLcm;
using MiniLcm.Models;
using SIL.LCModel;
using SyncChecks.Checks;
using SyncChecks.RawFwData;

namespace SyncChecks.Simulator.BothSides;

/// <summary>When the FieldWorks user's edits reach the server that also has those of FwLite</summary>
public enum Timing
{
    /// <summary>Both are there when the sync starts.</summary>
    BeforeTheSync,
    /// <summary>FieldWorks sends when the server has put the FwLite edits in its own project and not sent them, so Chorus merges on the server.</summary>
    DuringTheSync,
    /// <summary>As before, but the server can't send its merge until the next sync.</summary>
    WhileAMergeWaits,
    /// <summary>The FwLite edits were already sent when the FieldWorks user, who hasn't seen them, sends. Chorus merges on their computer.</summary>
    AfterTheSync,
    /// <summary>A second FieldWorks user edits the same word and sends first, so Chorus merges those two before the sync.</summary>
    AfterAnotherFlexUser,
    /// <summary>For comparison: two FieldWorks users, one of whom does what the FwLite user does, and is the second to send like the server in <see cref="DuringTheSync"/>.</summary>
    OnlyFlexXFirst,
    /// <summary>The same for <see cref="AfterTheSync"/></summary>
    OnlyFlexXSecond,
}

/// <param name="ByAnother">What a second FieldWorks user does, in <see cref="Timing.AfterAnotherFlexUser"/> only</param>
public record WordCase(SharedWord Word, WordEdit? InFlex, WordEdit? InFwLite, WordEdit? ByAnother = null)
{
    public override string ToString() => $"{InFlex?.Name ?? "nothing"} x {InFwLite?.Name ?? "nothing"}{(ByAnother is null ? "" : $" x {ByAnother.Name}")}";
}

/// <summary>Does all cases in one go, with one word for each, and judges what became of every word.</summary>
public sealed class BothSidesRun(Timing timing, WordCase[] cases, Action<string> log)
{
    private const int MaxRounds = 5;
    private readonly Stopwatch _time = Stopwatch.StartNew();
    private readonly Dictionary<Guid, string> _reversalNames = [];

    private bool OnlyFlex => timing is Timing.OnlyFlexXFirst or Timing.OnlyFlexXSecond;

    private Rules Rules => timing switch
    {
        // Whoever comes to Chorus second has the last word, and an edit brings back what was deleted
        Timing.DuringTheSync or Timing.WhileAMergeWaits or Timing.OnlyFlexXFirst => new(FlexWinsTexts: false, DeleteWins: false),
        Timing.AfterTheSync or Timing.OnlyFlexXSecond => new(FlexWinsTexts: true, DeleteWins: false),
        _ => new(FlexWinsTexts: true, DeleteWins: true),
    };

    /// <returns>What is wrong, by case. What concerns no single word is under null.</returns>
    public async Task<List<(WordCase? Case, string Finding)>> Run()
    {
        var findings = new List<(WordCase?, string)>();
        await using var simulation = await Simulation.StartUnsynced();
        var x = await simulation.AddFlexUser("x");
        await AddWords(x);
        await x.SendReceive();
        Log("words are sent");
        await Merge();
        Log("first sync");
        var y = timing == Timing.AfterAnotherFlexUser || OnlyFlex ? await simulation.AddFlexUser("y") : null;
        var l = await simulation.AddFwLiteUser("l");

        var context = await Context(l.Api);
        var before = await ReadFlex(x);
        var beforeInFwLite = Read(await l.ReadAll());
        foreach (var word in cases)
            foreach (var difference in Differences(before[word.Word.Case], beforeInFwLite[word.Word.Case])) findings.Add((word, $"BEFORE {difference}"));

        EditInFlex(x, "x", word => word.InFlex);
        if (y is not null) EditInFlex(y, OnlyFlex ? "l" : "y", word => OnlyFlex ? word.InFwLite : word.ByAnother);
        foreach (var word in cases)
        {
            if (OnlyFlex || word.InFwLite is not { } edit) continue;
            try { await edit.InFwLite!(l.Api, word.Word, context); }
            catch (Exception e) { throw new InvalidOperationException($"{word}: {edit.Name} in FwLite", e); }
        }
        var afterX = await ReadFlex(x);
        var afterL = OnlyFlex ? await ReadFlex(y!) : Read(await l.ReadAll());
        Log("edited");

        switch (timing)
        {
            case Timing.BeforeTheSync:
                await x.SendReceive();
                await l.Sync();
                await Merge();
                break;
            case Timing.DuringTheSync:
                await l.Sync();
                simulation.Server.Steps.At(MergeStep.Synced, x.SendReceive);
                await Merge();
                break;
            case Timing.WhileAMergeWaits:
                await l.Sync();
                IDisposable? broken = null;
                simulation.Server.Steps.At(MergeStep.Synced, async () =>
                {
                    await x.SendReceive();
                    broken = simulation.Server.SendReceives.DisconnectHub();
                });
                (await simulation.Server.Merge()).Error.Should().NotBeNull("the server can't send");
                broken!.Dispose();
                simulation.Server.TakeLoggedErrors().Should().NotBeEmpty();
                break;
            case Timing.AfterTheSync:
                await l.Sync();
                await Merge();
                await x.CommitBeforePulling();
                await x.SendReceive();
                break;
            case Timing.AfterAnotherFlexUser:
                await x.CommitBeforePulling();
                await y!.SendReceive();
                await x.SendReceive();
                // How Chorus merges two FieldWorks users isn't up to us, so for the sync they are one
                afterX = await ReadFlex(x);
                await l.Sync();
                await Merge();
                break;
            case Timing.OnlyFlexXFirst:
                await y!.CommitBeforePulling();
                await x.SendReceive();
                await y.SendReceive();
                break;
            case Timing.OnlyFlexXSecond:
                await x.CommitBeforePulling();
                await y!.SendReceive();
                await x.SendReceive();
                break;
        }
        Log("met");
        if (timing is Timing.BeforeTheSync or Timing.AfterAnotherFlexUser)
        {
            var commits = CountCommits();
            await Merge();
            if (CountCommits() != commits) findings.Add((null, $"SECOND SYNC wrote something: {commits} became {CountCommits()}"));
        }

        var settled = false;
        for (var round = 0; round < MaxRounds && !settled; round++)
        {
            var commits = CountCommits();
            await l.Sync();
            await x.SendReceive();
            if (y is not null) await y.SendReceive();
            await Merge();
            settled = CountCommits() == commits;
            Log($"round {round}, {commits} became {CountCommits()}");
        }
        if (!settled) findings.Add((null, "NEVER SETTLES"));

        foreach (var damage in RawComparison.FindDamage(simulation.ReadHub().Files, x.ReadFiles())) findings.Add((null, $"FLEX USER DIFFERS {damage}"));
        findings.AddRange(simulation.Server.TakeLoggedErrors().Select(error => ((WordCase?)null, $"LOGGED {error}")));
        var flex = await ReadFlex(x);
        var fwLite = Read(await l.ReadAll());
        var onNewDevice = await simulation.AddFwLiteUser("new device");
        var newDevice = Read(await onNewDevice.ReadAll());
        await onNewDevice.ReplayHistory();
        var replayed = Read(await onNewDevice.ReadAll());
        foreach (var word in cases)
        {
            var id = word.Word.Case;
            var old = before[id];
            List<Author> authors = [];
            AddAuthor("x", true, word.InFlex is not null || word.ByAnother is not null, afterX);
            AddAuthor("l", false, word.InFwLite is not null, afterL);
            findings.AddRange(new WordJudge(old, [.. authors], State(flex, id), Rules).Judge().Select(finding => ((WordCase?)word, finding)));
            findings.AddRange(Differences(State(flex, id), State(fwLite, id)).Select(difference => ((WordCase?)word, $"SIDES DIFFER {difference}")));
            findings.AddRange(Differences(State(fwLite, id), State(newDevice, id)).Select(difference => ((WordCase?)word, $"NEW DEVICE DIFFERS {difference}")));
            findings.AddRange(Differences(State(newDevice, id), State(replayed, id)).Select(difference => ((WordCase?)word, $"REPLAY DIFFERS {difference}")));

            void AddAuthor(string name, bool inFlex, bool edited, Dictionary<int, WordState> after)
            {
                if (!edited) return;
                if (!Differences(old, State(after, id)).Any()) findings.Add((word, $"NOTHING CHANGED by {name}"));
                authors.Add(new Author(name, inFlex, State(after, id)));
            }
        }
        Log("judged");
        return findings;

        async Task Merge()
        {
            var result = await simulation.Server.Merge();
            if (result.Error is not null) findings.Add((null, $"SYNC FAILED {result.Status}: {result.Error}"));
            foreach (var step in simulation.Server.Steps.NotReached) findings.Add((null, $"NEVER CAME TO {step}"));
        }

        void EditInFlex(FlexUser user, string by, Func<WordCase, WordEdit?> choose)
        {
            // One undo step for all takes a fraction of the time
            user.Edit(cache => EditAll(cache, ownTask: false));
            if (cases.Any(word => choose(word)?.HasOwnTask == true)) user.EditWithoutTask(cache => EditAll(cache, ownTask: true));

            void EditAll(LcmCache cache, bool ownTask)
            {
                foreach (var word in cases)
                {
                    if (choose(word) is not { } edit || edit.HasOwnTask != ownTask) continue;
                    try { edit.InFlex!(cache, word.Word, context, by); }
                    catch (Exception e)
                    {
                        Log($"{word}: {edit.Name} by {by} in FieldWorks: {e}");
                        throw;
                    }
                }
            }
        }

        (int, int) CountCommits() => (simulation.Lexbox.Commits.Count, simulation.HgHub.CountCommits(SimulatedProject.Code));
    }

    private void Log(string what) => log($"{timing} {_time.Elapsed.TotalSeconds:0} s: {what}");

    private static WordState State(Dictionary<int, WordState> states, int word) => states.GetValueOrDefault(word) ?? new WordState([], []);

    private Dictionary<int, WordState> Read(ProjectSnapshot project) => WordState.ReadAll(project, _reversalNames);

    private async Task<Dictionary<int, WordState>> ReadFlex(FlexUser user) => Read(await user.ReadAll());

    private static IEnumerable<string> Differences(WordState expected, WordState found)
    {
        foreach (var key in expected.Values.Keys.Union(found.Values.Keys))
            if (expected[key] != found[key]) yield return $"{key}: '{expected[key]}' and '{found[key]}'";
        foreach (var (list, items) in expected.Lists)
            if (found.Lists.TryGetValue(list, out var others) && !items.SequenceEqual(others)) yield return $"{list}: [{string.Join(" ", items)}] and [{string.Join(" ", others)}]";
    }

    private async Task AddWords(FlexUser user)
    {
        await user.EditWithApi(async api =>
        {
            var context = await Context(api);
            var publications = await api.GetPublications().ToListAsync();
            var type = await api.GetComplexFormType(context.ComplexFormTypes[0]);
            foreach (var word in cases)
                foreach (var entry in word.Word.Entries(context.PartsOfSpeech[0], context.Domains[0]))
                {
                    entry.PublishIn = [.. publications];
                    entry.ComplexFormTypes = entry.Components.Count == 0 ? [] : [type!];
                    await api.CreateEntry(entry);
                }
        });
        user.Edit(cache =>
        {
            foreach (var word in cases)
            {
                word.Word.AddWhatOnlyFlexHas(cache);
                _reversalNames[word.Word.ReversalEntry] = "0";
            }
        });
    }

    private static async Task<EditContext> Context(IMiniLcmApi api) => new(
        [.. (await api.GetPartsOfSpeech().ToArrayAsync()).Select(p => p.Id).Order().Take(4)],
        [.. (await api.GetSemanticDomains().ToArrayAsync()).OrderBy(d => d.Id).Take(3)],
        [.. (await api.GetVariantTypes().ToArrayAsync()).Select(t => t.Id).Order().Take(3)],
        [.. (await api.GetComplexFormTypes().ToArrayAsync()).Select(t => t.Id).Order().Take(4)],
        [.. (await api.GetPublications().ToArrayAsync()).Select(p => p.Id).Order()]);
}
