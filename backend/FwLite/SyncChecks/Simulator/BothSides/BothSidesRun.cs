using System.Diagnostics;
using LexCore.Utils;
using MiniLcm;
using MiniLcm.Media;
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
    /// <summary>FieldWorks sent before the sync, but the FwLite edits, made before it too, reach Lexbox when the server has already read FwLite's state.</summary>
    FwLiteDuringTheSync,
    /// <summary>The server has merged the FieldWorks edits and can't send that. Then come the FwLite edits, and it restarts before it tries again.</summary>
    FwLiteWhileAMergeWaits,
    /// <summary>The server can't send a merge, and restarts. Only then do both edit, and both edits are there when it tries again.</summary>
    AfterARestart,
    /// <summary>As <see cref="BeforeTheSync"/>, but Chorus finds a broken file when the server sends, undoes its commit and puts its FieldWorks project back.</summary>
    AfterARolledBackCommit,
    /// <summary>As <see cref="WhileAMergeWaits"/>, but it is the merge with the FieldWorks edits that fails, so Chorus rolls it back.</summary>
    AfterARolledBackMerge,
    /// <summary>For comparison: two FieldWorks users, one of whom does what the FwLite user does, and is the second to send like the server in <see cref="DuringTheSync"/>.</summary>
    OnlyFlexXFirst,
    /// <summary>The same for <see cref="AfterTheSync"/></summary>
    OnlyFlexXSecond,
}

/// <param name="ByAnother">What a second FieldWorks user does, in <see cref="Timing.AfterAnotherFlexUser"/> only</param>
public record WordCase(SharedWord Word, WordEdit? InFlex, WordEdit? InFwLite, WordEdit? ByAnother = null)
{
    public bool CorrectsAnEarlierForm => InFlex?.Name == "lexeme-form-swapped" && InFwLite?.Name is ("lexeme-form" or "recording-replaced");

    public override string ToString() => $"{InFlex?.Name ?? "nothing"} x {InFwLite?.Name ?? "nothing"}{(ByAnother is null ? "" : $" x {ByAnother.Name}")}";
}

/// <summary>Does all cases in one go, with one word for each, and judges what became of every word.</summary>
public sealed class BothSidesRun(Timing timing, WordCase[] cases, Action<string> log, bool? repeatsMerges = null)
{
    private const int MaxRounds = 5;
    private readonly Stopwatch _time = Stopwatch.StartNew();
    private readonly Dictionary<Guid, string> _reversalNames = [];
    private Dictionary<string, string> _filesInFwLite = [];

    private bool OnlyFlex => timing is Timing.OnlyFlexXFirst or Timing.OnlyFlexXSecond;

    private Rules Rules => timing switch
    {
        // Whoever comes to Chorus second has the last word, and an edit brings back what was deleted
        Timing.DuringTheSync or Timing.WhileAMergeWaits or Timing.AfterARolledBackMerge or Timing.OnlyFlexXFirst => new(FlexWinsTexts: false, DeleteWins: false),
        Timing.AfterTheSync or Timing.OnlyFlexXSecond => new(FlexWinsTexts: true, DeleteWins: false),
        // The clocks decide, and what the server has merged is older. Neither side saw the other's moves, and each move only names the item that it moves.
        Timing.FwLiteWhileAMergeWaits => new(FlexWinsTexts: false, DeleteWins: true, BothMove: true),
        Timing.FwLiteDuringTheSync => new(FlexWinsTexts: true, DeleteWins: true, BothMove: true),
        _ => new(FlexWinsTexts: true, DeleteWins: true),
    };

    /// <returns>What is wrong, by case. What concerns no single word is under null.</returns>
    public async Task<List<(WordCase? Case, string Finding)>> Run()
    {
        var findings = new List<(WordCase?, string)>();
        await using var simulation = await Simulation.StartUnsynced(repeatsMerges: repeatsMerges);
        var x = await simulation.AddFlexUser("x");
        await AddWords(x);
        await x.SendReceive();
        Log("words are sent");
        await Merge();
        findings.Should().BeEmpty("without the first sync there is nothing to edit in FwLite");
        Log("first sync");
        var y = timing == Timing.AfterAnotherFlexUser || OnlyFlex ? await simulation.AddFlexUser("y") : null;
        var l = await simulation.AddFwLiteUser("l");

        var context = await Context(l.Api);
        var before = await ReadFlex(x);
        var beforeInFwLite = await ReadFwLite(l);
        foreach (var word in cases)
            foreach (var difference in Differences(before[word.Word.Case], beforeInFwLite[word.Word.Case])) findings.Add((word, $"BEFORE {difference}"));

        if (timing == Timing.AfterARestart)
        {
            await l.SetGloss(0, 0, "something to send");
            await l.Sync();
            await FailToSend(simulation.Server.SendReceives.DisconnectHub);
            await simulation.RestartServer();
        }

        EditInFlex(x, "x", word => word.InFlex);
        if (y is not null) EditInFlex(y, OnlyFlex ? "l" : "y", word => OnlyFlex ? word.InFwLite : word.ByAnother);
        var afterX = await ReadFlex(x);
        var afterL = OnlyFlex ? await ReadFlex(y!) : beforeInFwLite;
        if (!OnlyFlex && timing != Timing.FwLiteWhileAMergeWaits) await EditInFwLite();
        Log("edited");

        switch (timing)
        {
            case Timing.BeforeTheSync or Timing.AfterARestart:
                await x.SendReceive();
                await l.Sync();
                await l.UploadFiles();
                await Merge();
                break;
            case Timing.DuringTheSync:
                await l.Sync();
                simulation.Server.Steps.At(MergeStep.Synced, async () =>
                {
                    await x.SendReceive();
                    await l.UploadFiles();
                });
                await Merge();
                break;
            case Timing.WhileAMergeWaits:
                await l.Sync();
                await FailToSend(simulation.Server.SendReceives.DisconnectHub, x.SendReceive);
                await l.UploadFiles();
                break;
            case Timing.AfterARolledBackCommit:
                await x.SendReceive();
                await l.Sync();
                await l.UploadFiles();
                await FailToSend(() =>
                {
                    simulation.Server.CutSettingsShort();
                    // Chorus puts the settings back too
                    return Defer.Action(() => { });
                });
                await Merge();
                break;
            case Timing.AfterARolledBackMerge:
                await l.Sync();
                await l.UploadFiles();
                await FailToSend(() => new BrokenTool(BrokenTool.MergeTool), x.SendReceive);
                simulation.Server.SendReceives.Reports[^1].ChorusRolledBack.Should().BeTrue("this needs a real rollback");
                await Merge();
                break;
            case Timing.FwLiteDuringTheSync:
                await x.SendReceive();
                simulation.Server.Steps.At(MergeStep.Synced, async () =>
                {
                    await l.Sync();
                    await l.UploadFiles();
                });
                await Merge();
                break;
            case Timing.FwLiteWhileAMergeWaits:
                await x.SendReceive();
                // So that the server has something to send
                await l.SetGloss(0, 0, "something to send");
                await l.Sync();
                await FailToSend(simulation.Server.SendReceives.DisconnectHub);
                await EditInFwLite();
                await l.Sync();
                // Its scheduler does this without waiting for the merge
                await simulation.Server.SyncWithLexboxOnly();
                await l.UploadFiles();
                await simulation.RestartServer();
                await Merge();
                break;
            case Timing.AfterTheSync:
                await l.Sync();
                await Merge();
                await l.UploadFiles();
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
                await l.UploadFiles();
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
        if (timing is Timing.BeforeTheSync or Timing.AfterAnotherFlexUser or Timing.AfterARestart or Timing.AfterARolledBackCommit)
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
        await x.Read(api =>
        {
            // WordState doesn't know the allomorphs
            findings.AddRange(cases.Where(word => word.CorrectsAnEarlierForm && !SharedWordEdits.IsInAForm(api.Cache, word.Word, "l"))
                .Select(word => ((WordCase?)word, $"NO FORM HAS what l did in {word.InFwLite!.Name}")));
            return Task.FromResult(true);
        });
        var fwLite = await ReadFwLite(l);
        var onNewDevice = await simulation.AddFwLiteUser("new device");
        var newDevice = await ReadFwLite(onNewDevice);
        await onNewDevice.ReplayHistory();
        var replayed = await ReadFwLite(onNewDevice);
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

        async Task EditInFwLite()
        {
            foreach (var word in cases)
            {
                if (word.InFwLite is not { } edit) continue;
                try { await edit.InFwLite!(l.Api, word.Word, context); }
                catch (Exception e) { throw new InvalidOperationException($"{word}: {edit.Name} in FwLite", e); }
            }
            afterL = (await ReadFwLiteOffline(l)).ToDictionary(word => word.Key, word => word.Value.WithoutAbsentParents());
        }

        async Task FailToSend(Func<IDisposable> cause, Func<Task>? meanwhile = null)
        {
            IDisposable? broken = null;
            simulation.Server.Steps.At(MergeStep.Synced, async () =>
            {
                if (meanwhile is not null) await meanwhile();
                broken = cause();
            });
            (await simulation.Server.Merge()).Error.Should().NotBeNull("the server can't send");
            broken!.Dispose();
            simulation.Server.TakeLoggedErrors().Should().NotBeEmpty();
            if (await simulation.Server.IsBlocked()) await simulation.Server.Unblock();
        }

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
                    try { ((OnlyFlex && by == "l" ? edit.InFlexForComparison : null) ?? edit.InFlex)!(cache, word.Word, context, by); }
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

    private Task<Dictionary<int, WordState>> ReadFlex(FlexUser user) => user.Read(async api =>
    {
        var project = await api.TakeProjectSnapshot();
        return WordState.ReadAll(project, await ReadFiles(project, uri => api.GetFileStream(uri)), _reversalNames);
    });

    private async Task<Dictionary<int, WordState>> ReadFwLite(FwLiteUser user)
    {
        var project = await user.ReadAll();
        return WordState.ReadAll(project, _filesInFwLite = await ReadFiles(project, user.OpenFile), _reversalNames);
    }

    // The server can already lack what a FieldWorks user deleted, but this device still has what it showed before
    private async Task<Dictionary<int, WordState>> ReadFwLiteOffline(FwLiteUser user)
    {
        var project = await user.ReadAll();
        var files = await ReadFiles(project, user.OpenFile);
        foreach (var (uri, content) in _filesInFwLite) files[uri] = content;
        return WordState.ReadAll(project, files, _reversalNames);
    }

    /// <returns>What is in the pictures and recordings of the words, by their uri</returns>
    private static async Task<Dictionary<string, string>> ReadFiles(ProjectSnapshot project, Func<MediaUri, Task<ReadFileResponse>> open)
    {
        var words = project.Entries.Where(entry => entry.LexemeForm["seh"] is [>= '0' and <= '9', ..]).ToArray();
        var senses = words.SelectMany(word => word.Senses).ToArray();
        var recordings = words.SelectMany(word => new[] { word.LexemeForm, word.CitationForm }).Select(texts => texts[SharedWord.Audio])
            .Concat(senses.SelectMany(sense => sense.ExampleSentences).Select(example => example.Sentence[SharedWord.Audio].GetPlainText()));
        var files = new Dictionary<string, string>();
        foreach (var uri in recordings.Where(text => !string.IsNullOrEmpty(text)).Concat(senses.SelectMany(sense => sense.Pictures).Select(picture => picture.MediaUri.ToString())).Distinct())
        {
            var file = await open(new MediaUri(uri));
            if (file.Stream is null) continue;
            using var reader = new StreamReader(file.Stream);
            files[uri] = await reader.ReadToEndAsync();
        }
        return files;
    }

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
