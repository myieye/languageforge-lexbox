using System.Text.Json;
using System.Text.Json.Nodes;
using SyncChecks.Projects;
using SyncChecks.Replay;
using SyncChecks.Upgrade;

namespace SyncChecks.Simulator.ManyDevices;

/// <param name="Json">As Lexbox sends it</param>
/// <param name="Objects">The objects it creates, changes or deletes</param>
/// <param name="FillsList">Creates writing systems, parts of speech or anything else that every project has</param>
/// <param name="Mentions">All other objects of the project that its changes name</param>
public sealed record ChainCommit(string Id, int Number, string Json, IReadOnlySet<Guid> Objects, IReadOnlySet<Guid> Mentions, bool FromImport, bool FillsList);

/// <summary>The FwLite commits that <see cref="ChainRun"/> made from a FLEx project's real history. They stay in the cache, because they hold the project's text.</summary>
public sealed class ChainCommits
{
    private static readonly string[] ListTypes = ["CreateWritingSystemChange", "CreateMorphTypeChange", "CreatePublicationChange", "CreatePartOfSpeechChange", "CreateVariantTypeChange", "CreateComplexFormType", "CreateCustomFieldDefinitionChange"];

    private readonly ILookup<Guid, ChainCommit> _byObject;

    /// <summary>The state of the chain that the commits are from</summary>
    public static string Source { get; private set; } = "";

    public IReadOnlyList<ChainCommit> All { get; }
    public IReadOnlyList<ChainCommit> FromSyncs { get; }

    private ChainCommits(IReadOnlyList<ChainCommit> commits)
    {
        All = commits;
        FromSyncs = [.. commits.Where(c => !c.FromImport)];
        _byObject = commits.SelectMany(c => c.Objects.Select(o => (o, c))).ToLookup(x => x.o, x => x.c);
    }

    /// <summary>Uses the whole chain as it was after this step. A seed gives the same plan only with the same step.</summary>
    public const string StepVariable = "SYNC_CHECKS_DEVICE_CHAIN_STEP";

    private static Task<ChainCommits>? _loaded;

    public static Task<ChainCommits> Get() => _loaded ??= Load();

    private static async Task<ChainCommits> Load()
    {
        var saved = await ChainRun.LastSaved(ChainTests.WholeChainFolder, Environment.GetEnvironmentVariable(StepVariable) is { Length: > 0 } step ? int.Parse(step) : int.MaxValue);
        // Enough for a normal run, and made in a minute
        if (saved is null || saved.Value.Steps.Count == 0) saved = await MakeShortOne();
        var (folder, steps) = saved.Value;
        Source = Path.GetFileName(folder);
        var fromSyncs = steps.SelectMany(s => s.NewCommits).ToHashSet();
        var stored = await StoredHistory.Read(Path.Combine(folder, ChainRun.DatabaseFile));
        var known = stored.SelectMany(c => c.Changes).Select(change => Guid.Parse(change["EntityId"]!.ToString())).ToHashSet();
        return new([.. stored.Select((commit, i) =>
        {
            var objects = commit.Changes.Select(change => Guid.Parse(change["EntityId"]!.ToString())).ToHashSet();
            var mentions = commit.Changes.SelectMany(change => GuidsIn(JsonNode.Parse(change["Change"]!.ToString()))).Where(known.Contains).ToHashSet();
            mentions.ExceptWith(objects);
            return new ChainCommit(commit.Id, i, StoredHistory.ToJson([commit])[1..^1], objects, mentions, !fromSyncs.Contains(Guid.Parse(commit.Id)),
                commit.Changes.Any(change => ListTypes.Any(change["Change"]!.ToString().Contains)));
        })]);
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
    /// Some commits that have to do with each other, and what they build on.
    /// Everything about the objects in them belongs to it, so that no edit is about something that nobody has created.
    /// </summary>
    public (IReadOnlyList<ChainCommit> Before, IReadOnlyList<ChainCommit> Chosen) Choose(Random random, int count)
    {
        var chosen = new HashSet<ChainCommit>();
        var before = All.Where(c => c is { FromImport: true, FillsList: true }).ToHashSet();
        var objects = new HashSet<Guid>();
        for (var attempts = 0; chosen.Count < count && attempts < 20; attempts++)
            Add(FromSyncs[random.Next(FromSyncs.Count)]);
        return ([.. before.OrderBy(c => c.Number)], [.. chosen.OrderBy(c => c.Number)]);

        void Add(ChainCommit first)
        {
            var open = new Queue<ChainCommit>([first]);
            while (open.TryDequeue(out var commit))
            {
                if (!(commit.FromImport ? before : chosen).Add(commit)) continue;
                foreach (var id in commit.Objects.Concat(commit.Mentions))
                {
                    if (!objects.Add(id)) continue;
                    // All of its history while there is room, and at least what created it
                    var all = _byObject[id].ToArray();
                    foreach (var next in chosen.Count + open.Count < count ? all : all[..1]) open.Enqueue(next);
                }
            }
        }
    }
}
