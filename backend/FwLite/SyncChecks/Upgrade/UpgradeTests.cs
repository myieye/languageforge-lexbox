using System.Runtime.CompilerServices;
using System.Text.Json;
using MiniLcm;
using MiniLcm.Models;
using SIL.Harmony.Core;
using SIL.LCModel;
using SyncChecks.Checks;
using SyncChecks.Projects;
using Xunit.Abstractions;

namespace SyncChecks.Upgrade;

/// <summary>Continues with today's code where an older release stopped, see <see cref="UpgradeRunner"/>.</summary>
public abstract class UpgradeTests(ITestOutputHelper output)
{
    /// <summary>The folders in fixtures.tar.xz. Its README says which release made each one.</summary>
    public static TheoryData<string> Releases => ["old-1", "old-2", "old-3", "old-4", "old-5", "old-6"];

    protected async Task Check(string release, OldProject old, Func<UpgradeRunner, Task> scenario, [CallerMemberName] string name = "")
    {
        await using var runner = new UpgradeRunner(old, output.WriteLine);
        var findings = await runner.Run(scenario);
        output.WriteLine($"Findings: {string.Join("; ", findings)}");
        Verdict.AssertOnlyKnownFailures($"{GetType().Name}.{name}({release})", findings, UpgradeKnownFailures.All);
    }
}

public class EditsAfterTheUpdateTests(ITestOutputHelper output) : UpgradeTests(output)
{
    private const string Entry = "03830f0e-f6ea-4022-9293-9b1700f8b954";
    private const string Sense = "aa2f490f-656d-4fac-85ba-f27ffd198fc7";
    private const string Translation = "bcb28fdf-eeda-4fbf-a068-2378b022b86d";
    private const string MainPublication = "70c0a758-5901-4884-b992-94ca31087607";
    private const string OtherPublication = "50637405-33f3-4cda-a53e-2a79470bebc9";
    private const string EntryWithDomain = "701bbea4-6b2f-45c9-8a01-86d512091405";
    private const string SenseWithDomain = "7b0399ba-f65d-4a8d-a58c-123281cd7c74";
    private const string Domain = "36e8f1df-1798-4ae6-904d-600ca6eb4145";

    /// <summary>
    /// Nothing may reach FLEx until someone edits, and then only the edit. The edits are to things
    /// that old releases stored in another way, and both sides edit the same sense.
    /// </summary>
    [Theory, MemberData(nameof(Releases))]
    public Task EditsOnBothSides(string release) => Check(release, new OldProject(release, withPendingEdits: false), async upgrade =>
    {
        await upgrade.Open();
        await upgrade.FirstSync(toFlex: []);
        await upgrade.SyncAgain();
        await upgrade.Edit("Edit in FwLite", async () =>
        {
            await EditEntry(upgrade.FwLite.UserApi, Entry, entry =>
            {
                entry.PublishIn = [];
                entry.Senses[0].Gloss["en"] = "edited";
                entry.Senses[0].ExampleSentences[0].Translations[0].Text["pt"] = new RichString("edited", "pt");
            });
            await EditEntry(upgrade.FwLite.UserApi, EntryWithDomain, entry => entry.Senses.Single(s => s.Id == Guid.Parse(SenseWithDomain)).SemanticDomains = []);
        },
        [
            new(Entry, "Entry.PublishIn", ""),
            new(Sense, "Sense.Gloss[en]", "edited"),
            new(Translation, "Translation.Text[pt]", "edited"),
            new(SenseWithDomain, "Sense.SemanticDomains", ""),
        ]);
        await upgrade.Flex.Edit(flex =>
        {
            var sense = flex.Get<ILexSense>(Sense);
            flex.Set(sense, "Definition", ("en", "edited in FLEx"));
            sense.SemanticDomainsRC.Add(flex.Get<ICmSemanticDomain>(Domain));
        });
        await upgrade.SyncEdits(toFwLite:
        [
            new(Sense, "Sense.Definition[en]", "edited in FLEx"),
            new(Sense, "Sense.SemanticDomains", Domain),
        ], toFlex:
        [
            new(Entry, "LexEntry.DoNotPublishIn", $"{OtherPublication} {MainPublication}"),
            new(Sense, "LexSense.Gloss[en]", "edited"),
            new(Translation, "CmTranslation.Translation[pt]", "edited"),
            new(SenseWithDomain, "LexSense.SemanticDomains", ""),
        ]);
        await upgrade.SyncAgain();
        await upgrade.CompareSides();
    });

    private static async Task EditEntry(IMiniLcmApi api, string id, Action<Entry> edit)
    {
        var before = await api.GetEntry(Guid.Parse(id)) ?? throw new InvalidOperationException("FwLite doesn't have the entry");
        var after = before.Copy();
        edit(after);
        await api.UpdateEntry(before, after);
    }
}

public class EditsBeforeTheUpdateTests(ITestOutputHelper output) : UpgradeTests(output)
{
    /// <summary>The server is updated after it got the edits and before it synced them.</summary>
    [Theory, MemberData(nameof(Releases))]
    public Task EditsWaitOnTheServer(string release) => Check(release, new OldProject(release, withPendingEdits: true), async upgrade =>
    {
        await upgrade.Open(PendingEdits.AddTo);
        await upgrade.FirstSync(PendingEdits.InFlex(release));
        await upgrade.SyncAgain();
        await upgrade.CompareSides();
    });
}

/// <summary>The server is updated and syncs. Only then a device sends what it edited before that.</summary>
public class LateEditsTests(ITestOutputHelper output) : UpgradeTests(output)
{
    [Theory, MemberData(nameof(Releases))]
    public Task SentByTheOldApp(string release) => Check(release, Server(release), async upgrade =>
    {
        await upgrade.Open();
        await upgrade.FirstSync(toFlex: []);
        await ReceiveAndSync(upgrade, release, await ReadPendingCommits(release));
    });

    /// <summary>The app is updated before it sends the edits. Then it gets what the server has added.</summary>
    [Theory, MemberData(nameof(Releases))]
    public Task SentByTheUpdatedApp(string release) => Check(release, Server(release), async upgrade =>
    {
        await using var workspace = new Workspace();
        var device = await new OldProject(release, withPendingEdits: true).OpenFwLite(workspace);
        await upgrade.Open();
        await upgrade.FirstSync(toFlex: []);
        await ReceiveAndSync(upgrade, release, await device.CommitsMissingFrom(await upgrade.FwLite.ReadSyncState()));
        await device.ReceiveCommits(ThroughLexbox(await upgrade.FwLite.CommitsMissingFrom(await device.ReadSyncState())));
        await upgrade.CompareWith(device);
    });

    private static OldProject Server(string release) => new(release, withPendingEdits: false, asAnotherClient: true);

    private static async Task ReceiveAndSync(UpgradeRunner upgrade, string release, string commits)
    {
        await upgrade.Edit("Receive the edits", () => upgrade.FwLite.ReceiveCommits(ThroughLexbox(commits)), PendingEdits.InFwLite(release));
        await upgrade.SyncEdits(toFwLite: [], PendingEdits.InFlex(release));
        await upgrade.SyncAgain();
        await upgrade.CompareSides();
    }

    private static async Task<string> ReadPendingCommits(string release)
    {
        var synced = await StoredHistory.Read(new OldProject(release, withPendingEdits: false).Database);
        var all = await StoredHistory.Read(new OldProject(release, withPendingEdits: true).Database, withBookkeeping: true);
        return StoredHistory.ToJson(all.ExceptBy(synced.Select(c => c.Id), c => c.Id));
    }

    /// <summary>Lexbox reads and writes commits without knowing the types of change.</summary>
    private static string ThroughLexbox(string commits) =>
        JsonSerializer.Serialize(JsonSerializer.Deserialize<ServerCommit[]>(commits, JsonSerializerOptions.Web), JsonSerializerOptions.Web);
}
