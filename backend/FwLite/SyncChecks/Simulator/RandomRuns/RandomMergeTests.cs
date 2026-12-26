using SyncChecks.Checks;
using Xunit.Abstractions;

namespace SyncChecks.Simulator.RandomRuns;

/// <summary>
/// Two people edit at random in FwLite and two in FLEx, and the server merges a few times. It takes about a minute for each seed,
/// so there is only one in a normal run.
/// </summary>
public class RandomMergeTests(ITestOutputHelper output)
{
    /// <summary>More seeds, such as 1-20</summary>
    public const string SeedsVariable = "SYNC_CHECKS_MERGE_SEEDS";

    private const int Rounds = 3;
    private const int EditsPerRound = 6;
    private const int Entries = 3;
    private static readonly string[] FwLiteUsers = ["a", "b"];
    private static readonly string[] FlexUsers = ["x", "y"];

    public static TheoryData<int> Seeds
    {
        get
        {
            if (Environment.GetEnvironmentVariable(SeedsVariable) is not { Length: > 0 } range) return [1];
            var ends = range.Split('-').Select(int.Parse).ToArray();
            return [.. Enumerable.Range(ends[0], ends[^1] - ends[0] + 1)];
        }
    }

    [Theory]
    [MemberData(nameof(Seeds))]
    public async Task RandomEditsAndMerges_LoseNothing(int seed)
    {
        var random = new Random(seed);
        await using var world = await World.Start();
        foreach (var user in FwLiteUsers) await world.AddFwLiteUser(user);
        foreach (var user in FlexUsers) await world.AddFlexUser(user);
        string[] everybody = [.. FwLiteUsers, .. FlexUsers];

        for (var round = 0; round < Rounds; round++)
        {
            for (var i = 0; i < EditsPerRound; i++) await Edit(Pick(everybody));
            // Whoever doesn't sync is offline, and their edits get older
            foreach (var user in random.GetItems(everybody, 3).Distinct()) await Sync(user);
            output.WriteLine("the server merges, and meanwhile:");
            await world.Merge(meanwhile: async () =>
            {
                await Edit(Pick(everybody));
                foreach (var user in random.GetItems(everybody, 2).Distinct()) await Sync(user);
            });
            output.WriteLine("the merge is done");
        }

        var findings = await world.FindEverythingWrong();
        // Two people who add something to the end of one list always get this, see SimulatorKnownFailures
        Verdict.AssertOnlyKnownFailures($"{nameof(RandomEditsAndMerges_LoseNothing)} {seed}", [.. findings.Where(finding => finding.Kind != FindingKind.EqualOrder)], SimulatorKnownFailures.All);

        async Task Sync(string user)
        {
            output.WriteLine($"{user} syncs");
            await world.Sync(user);
        }

        async Task Edit(string user)
        {
            var state = await world.Read(user);
            var domains = world.SemanticDomains;
            while (true)
            {
                var entry = random.Next(Entries);
                var sense = random.Next(3);
                var (list, name) = (state.Lists[World.EntryName(entry)], World.SenseName(entry, sense));
                // It may have moved or been deleted
                if (!list.Contains(name)) continue;
                var action = random.Next(100);
                var domain = domains[random.Next(3)];
                if (action is >= 60 and < 70 && state.Values.ContainsKey(new(name, FinalState.SemanticDomains, domain.ToString()))) continue;
                if (action is >= 80 and < 88 && list[0] == name) continue;
                // FLEx users can move senses too, but the server can't merge that yet: see HeadlessServerTests.BothMoveTheSameSense_AndTheServerMerges
                if (action is >= 88 and < 94 && !FwLiteUsers.Contains(user)) continue;
                var (what, edit) = action switch
                {
                    < 20 => ("edits the gloss", world.EditGloss(user, entry, sense)),
                    < 30 => ("edits the Portuguese gloss", world.EditGloss(user, entry, sense, "pt")),
                    < 40 => ("edits the definition", world.EditDefinition(user, entry, sense)),
                    < 50 => ("edits the citation form", world.EditCitationForm(user, entry)),
                    < 60 => ("adds a sense", world.AddSense(user, entry)),
                    < 70 => ("adds a semantic domain", world.AddSemanticDomain(user, entry, sense, domain)),
                    < 80 => ("adds an example", world.AddExample(user, entry, sense)),
                    < 88 => ("moves the sense to the top", world.MoveSenseToTop(user, entry, sense)),
                    < 94 => ("moves the sense to the next entry", world.MoveSense(user, entry, sense, (entry + 1) % Entries)),
                    _ => ("deletes the sense", world.DeleteSense(user, entry, sense)),
                };
                output.WriteLine($"{user} {what}, {entry}.{sense}");
                await edit;
                return;
            }
        }

        T Pick<T>(IReadOnlyList<T> choices) => choices[random.Next(choices.Count)];
    }
}
