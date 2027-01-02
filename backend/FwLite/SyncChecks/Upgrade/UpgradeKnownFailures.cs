using SyncChecks.Checks;
using static SyncChecks.Checks.FindingKind;

namespace SyncChecks.Upgrade;

public static class UpgradeKnownFailures
{
    private const string Exemplars =
        "Releases of 2025 collected the first letters of the entries. Today's reads only an index that FLEx users can define, and this project has none. Sync doesn't compare them.";

    private const string CollationBeforeMigration =
        "SetupCollationInterceptor reads the writing systems when the database is opened, before the migration that adds their collation. It logs that and goes on without them.";

    private static readonly string[] BeforeCollation = ["old-1", "old-2", "old-3", "old-4", "old-5"];
    private static readonly string[] WithExemplars = ["old-1", "old-2"];

    private const string EditsAfter = $"{nameof(EditsAfterTheUpdateTests)}.{nameof(EditsAfterTheUpdateTests.EditsOnBothSides)}";
    private const string Waiting = $"{nameof(EditsBeforeTheUpdateTests)}.{nameof(EditsBeforeTheUpdateTests.EditsWaitOnTheServer)}";
    private const string SentByOldApp = $"{nameof(LateEditsTests)}.{nameof(LateEditsTests.SentByTheOldApp)}";
    private const string SentByUpdatedApp = $"{nameof(LateEditsTests)}.{nameof(LateEditsTests.SentByTheUpdatedApp)}";

    private const string StateRestored = $"{nameof(EditsAfterTheUpdateTests)}.{nameof(EditsAfterTheUpdateTests.OldSyncedStateRestored)}";
    private const string SentWithNewer = $"{nameof(LateEditsTests)}.{nameof(LateEditsTests.SentWithNewerEdits)}";
    private const string OtherSentByOldApp = $"{nameof(LateEditsTests)}.{nameof(LateEditsTests.OtherEditsSentByTheOldApp)}";

    public static IReadOnlyList<KnownFailure> All { get; } =
    [
        Known(SidesDiffer, "WritingSystems.Vernacular.Exemplars (count)", Exemplars, WithExemplars, 2),
        // Once for each time the database is opened until it is migrated, also to look for a lock of a killed migration. A device that is updated too counts as well.
        Known(ErrorLogged, "Microsoft.EntityFrameworkCore.Database.Command", CollationBeforeMigration, BeforeCollation, 9, onDeviceToo: 18),
        Known(ErrorLogged, "Microsoft.EntityFrameworkCore.Query: SqliteException", CollationBeforeMigration, BeforeCollation, 9, onDeviceToo: 18),
    ];

    private static KnownFailure Known(FindingKind kind, string subject, string situation, string[] releases, int count, int? onDeviceToo = null) =>
        new(kind, subject, KnownFailure.NoIssueFound, situation)
        {
            Scenarios = releases.SelectMany(release => new[]
            {
                KeyValuePair.Create($"{EditsAfter}({release})", count),
                KeyValuePair.Create($"{Waiting}({release})", count),
                KeyValuePair.Create($"{SentByOldApp}({release})", count),
                KeyValuePair.Create($"{SentByUpdatedApp}({release})", onDeviceToo ?? count),
                KeyValuePair.Create($"{SentWithNewer}({release})", onDeviceToo ?? count),
                KeyValuePair.Create($"{OtherSentByOldApp}({release})", count),
                KeyValuePair.Create($"{StateRestored}({release})", count),
            }).ToDictionary(),
        };
}
