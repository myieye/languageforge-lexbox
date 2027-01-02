using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using SyncChecks.Projects;
using SyncChecks.Replay;
using SyncChecks.Upgrade;

namespace SyncChecks.Simulator.ManyDevices;

/// <param name="Counter">Orders commits of the same time</param>
/// <param name="Changes">The rows of its changes, as stored</param>
public sealed record ChainCommit(string Id, int Number, DateTimeOffset Time, long Counter, JsonObject Row, IReadOnlyList<ChainChange> Changes, bool FromImport)
{
    /// <summary>As Lexbox sends it</summary>
    public DeviceCommit ToSend() => new(Id, Time, Counter, StoredHistory.ToJson([new(Id, Row, [.. Changes.Select(c => c.Row)])])[1..^1]);
}

/// <param name="Object">What it creates, changes or deletes</param>
/// <param name="Mentions">All other objects of the project that it names</param>
/// <param name="FillsList">Creates a writing system, a part of speech or anything else that every project has</param>
public sealed record ChainChange(JsonObject Row, Guid Object, IReadOnlySet<Guid> Mentions, bool FillsList);

/// <summary>The FwLite commits that <see cref="ChainRun"/> made from a FLEx project's real history. They stay in the cache, because they hold the project's text.</summary>
public sealed class ChainCommits
{
    private static readonly string[] ListTypes = ["CreateWritingSystemChange", "CreateMorphTypeChange", "CreatePublicationChange", "CreatePartOfSpeechChange", "CreateVariantTypeChange", "CreateComplexFormType", "CreateCustomFieldDefinitionChange"];

    private readonly ILookup<Guid, ChainCommit> _byObject;
    private readonly ILookup<Guid, Guid> _mentionedBy;

    /// <summary>The state of the chain that the commits are from</summary>
    public static string Source { get; private set; } = "";

    public IReadOnlyList<ChainCommit> All { get; }
    public IReadOnlyList<ChainCommit> FromSyncs { get; }

    private ChainCommits(IReadOnlyList<ChainCommit> commits)
    {
        All = commits;
        FromSyncs = [.. commits.Where(c => !c.FromImport)];
        _byObject = commits.SelectMany(c => c.Changes.Select(change => change.Object).Distinct().Select(o => (o, c))).ToLookup(x => x.o, x => x.c);
        _mentionedBy = commits.SelectMany(c => c.Changes).SelectMany(c => c.Mentions.Select(m => (m, c.Object))).Distinct().ToLookup(x => x.m, x => x.Object);
    }

    /// <summary>Set it to a step, such as 511, to use the whole chain as it was after that. Otherwise it's a short chain. A seed gives the same plan only with the same step.</summary>
    public const string StepVariable = "SYNC_CHECKS_DEVICE_CHAIN_STEP";

    private static Task<ChainCommits>? _loaded;

    public static Task<ChainCommits> Get() => _loaded ??= Load();

    private static async Task<ChainCommits> Load()
    {
        // A normal run does the same on each machine, whether the whole chain is in the cache or not. Its chain is made in a minute
        var saved = Environment.GetEnvironmentVariable(StepVariable) is { Length: > 0 } step ? await ChainRun.LastSaved(ChainTests.WholeChainFolder, int.Parse(step)) : await MakeShortOne();
        var (folder, steps) = saved!.Value;
        Source = Path.GetFileName(folder);
        var fromSyncs = steps.SelectMany(s => s.NewCommits).ToHashSet();
        var stored = await StoredHistory.Read(Path.Combine(folder, ChainRun.DatabaseFile));
        var known = stored.SelectMany(c => c.Changes).Select(change => Guid.Parse(change["EntityId"]!.ToString())).ToHashSet();
        return new([.. stored.Select((commit, i) => new ChainCommit(commit.Id, i, DateTimeOffset.Parse(commit.Row["DateTime"]!.ToString(), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal),
            long.Parse(commit.Row["Counter"]!.ToString()), commit.Row, [.. commit.Changes.Select(row =>
            {
                var id = Guid.Parse(row["EntityId"]!.ToString());
                var change = row["Change"]!.ToString();
                return new ChainChange(row, id, GuidsIn(JsonNode.Parse(change)).Where(other => other != id && known.Contains(other)).ToHashSet(), ListTypes.Any(change.Contains));
            })], !fromSyncs.Contains(Guid.Parse(commit.Id))))]);
    }

    private static async Task<(string, IReadOnlyList<ChainStep>)> MakeShortOne()
    {
        var folder = Path.Combine(TestData.CacheFolder, "chain-short-for-devices");
        if (await ChainRun.LastSaved(folder) is { Steps.Count: > 0 } saved) return saved;
        var history = new ProjectHistory(await SeedProject.Elawa.GetRepository());
        var line = history.LongestLine();
        await new ChainRun(history, new([line[0], line[60], line[120]], CheckEvery: 100, folder), _ => { }).Run();
        return (await ChainRun.LastSaved(folder))!.Value;
    }

    private static IEnumerable<Guid> GuidsIn(JsonNode? node) => node switch
    {
        JsonObject obj => obj.SelectMany(p => GuidsIn(p.Value)),
        JsonArray array => array.SelectMany(GuidsIn),
        JsonValue value when value.GetValueKind() == JsonValueKind.String && Guid.TryParse(value.GetValue<string>(), out var id) => [id],
        _ => [],
    };

    /// <summary>
    /// A small project cut out of the chain: a few objects that have to do with each other, and what they refer to. Few objects also mean that more edits meet.
    /// </summary>
    /// <param name="count">About how many commits to choose</param>
    /// <returns>
    /// Chosen: what the syncs did to these objects. Before: the lists of the project, and what created the objects if none of the chosen commits did.
    /// Commits have only their changes of these objects left. So no edit is about something that nobody has created.
    /// </returns>
    public (IReadOnlyList<ChainCommit> Before, IReadOnlyList<ChainCommit> Chosen) Choose(Random random, int count)
    {
        var chosen = new SortedSet<ChainCommit>(Comparer<ChainCommit>.Create((x, y) => x.Number.CompareTo(y.Number)));
        var objects = new HashSet<Guid>();
        for (var attempts = 0; chosen.Count < count && attempts < 20; attempts++)
        {
            var commit = FromSyncs[random.Next(FromSyncs.Count)];
            var open = new Queue<Guid>([commit.Changes[random.Next(commit.Changes.Count)].Object]);
            while (chosen.Count < count && open.TryDequeue(out var id))
            {
                // Something like a part of speech has to do with everything
                if (!objects.Add(id) || _mentionedBy[id].Take(50).Count() == 50) continue;
                var history = _byObject[id].Where(c => !c.FromImport).ToArray();
                var start = random.Next(Math.Max(1, history.Length - 9));
                chosen.UnionWith(history.Skip(start).Take(10));
                Guid[] related = [.. _mentionedBy[id].Concat(_byObject[id].SelectMany(c => c.Changes).Where(c => c.Object == id).SelectMany(c => c.Mentions)).Distinct()];
                random.Shuffle(related);
                foreach (var other in related.Take(3)) open.Enqueue(other);
            }
        }
        var ofChosen = chosen.SelectMany(c => c.Changes.Where(change => objects.Contains(change.Object)).Select(change => (Commit: c, Change: change))).ToHashSet();
        var before = All.Where(c => c.FromImport).SelectMany(c => c.Changes.Where(change => change.FillsList).Select(change => (Commit: c, Change: change))).ToHashSet();
        var created = before.Concat(ofChosen).Select(x => x.Change).Where(IsCreation).Select(c => c.Object).ToHashSet();
        var needed = new Queue<Guid>(objects.Concat(ofChosen.SelectMany(x => x.Change.Mentions)));
        while (needed.TryDequeue(out var id))
        {
            if (!created.Add(id)) continue;
            var first = _byObject[id].First();
            foreach (var change in first.Changes.Where(change => change.Object == id))
            {
                (chosen.Contains(first) ? ofChosen : before).Add((first, change));
                foreach (var other in change.Mentions) needed.Enqueue(other);
            }
        }
        return (Cut(before), Cut(ofChosen));

        static IReadOnlyList<ChainCommit> Cut(IEnumerable<(ChainCommit Commit, ChainChange Change)> changes) => [.. changes.GroupBy(x => x.Commit, x => x.Change).OrderBy(g => g.Key.Number)
            .Select(g => g.Key with { Changes = [.. g.OrderBy(c => int.Parse(c.Row["Index"]!.ToString()))] })];

        bool IsCreation(ChainChange change) => ReferenceEquals(_byObject[change.Object].First().Changes.First(c => c.Object == change.Object), change);
    }

    /// <summary>
    /// The same commits from clocks that often show the same time, as if it stood still for some commits. The counter keeps them in their order.
    /// </summary>
    public static IReadOnlyList<ChainCommit> WithStandingClocks(IReadOnlyList<ChainCommit> commits, Random random)
    {
        var result = new List<ChainCommit>();
        for (var at = 0; at < commits.Count;)
        {
            foreach (var (i, commit) in commits.Skip(at).Take(random.Next(1, 8)).ToArray().Index())
            {
                var row = commit.Row.DeepClone().AsObject();
                row["DateTime"] = commits[at - i].Row["DateTime"]!.ToString();
                row["Counter"] = (commits[at - i].Counter + i).ToString();
                result.Add(commit with { Time = commits[at - i].Time, Counter = commits[at - i].Counter + i, Row = row });
                at++;
            }
        }
        return result;
    }
}
