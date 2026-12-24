using System.Diagnostics;
using System.Text.Json.Nodes;
using MiniLcm;
using MiniLcm.Models;
using SyncChecks.Checks;
using SyncChecks.Footprint;
using SyncChecks.Projects;
using SyncChecks.RawFwData;

namespace SyncChecks.Upgrade;

/// <summary>Opens what an older release left behind with today's code, and records everything that goes wrong from there.</summary>
public sealed class UpgradeRunner(OldProject old, Action<string> log) : IAsyncDisposable
{
    private static readonly bool ShowText = Environment.GetEnvironmentVariable(ScenarioRunner.ShowTextVariable) == "1";

    private readonly Workspace _workspace = new();
    private readonly List<Finding> _findings = [];
    private readonly Stopwatch _elapsed = Stopwatch.StartNew();
    private readonly JsonObject _oldState = old.ReadSyncedState();
    private string _step = "Setup";

    public FwLiteProject FwLite { get; private set; } = null!;
    public FlexProject Flex { get; private set; } = null!;

    public async Task<IReadOnlyList<Finding>> Run(Func<UpgradeRunner, Task> scenario)
    {
        try
        {
            await scenario(this);
        }
        catch (Exception e)
        {
            log($"{_step}: {(ShowText ? e : e.GetType().Name)}");
            _findings.Add(CrashFinding.From(_step, e));
        }
        log($"Took {_elapsed.Elapsed.TotalSeconds:F0} s");
        return Finding.Sum(_findings);
    }

    /// <summary>Opens both projects, which updates the database. That alone may not change anything the old release knew.</summary>
    /// <param name="addEditsTo">Makes the edits that FwLite has and its last synced state doesn't</param>
    public async Task Open(Action<JsonObject>? addEditsTo = null)
    {
        Start("Open");
        (FwLite, Flex) = await old.CopyTo(_workspace);
        _findings.AddRange(FwLite.TakeLoggedErrors());

        addEditsTo?.Invoke(_oldState);
        var opened = await FwLite.Read();
        _findings.AddRange(SnapshotComparison.CompareWithEarlier(FindingKind.ChangedByOpening, _oldState, opened));
        var (oldDatabase, database) = (old.Database, FwLite.Api.Project.DbPath);
        _findings.AddRange(StoredHistory.Compare(await StoredHistory.Read(oldDatabase), await StoredHistory.Read(database)));
        _findings.AddRange(StoredHistory.ChangedColumns(await StoredHistory.ReadProjectData(oldDatabase), await StoredHistory.ReadProjectData(database))
            .Where(column => !(old.IsAnotherClient && column == "ClientId"))
            .Select(column => new Finding(FindingKind.ChangedByOpening, $"ProjectData.{column}")));
        const string LocalFiles = "SELECT * FROM LocalResource ORDER BY Id";
        var localFiles = (await StoredHistory.ReadRows(oldDatabase, LocalFiles)).Select(row => row.ToJsonString());
        if (!localFiles.SequenceEqual((await StoredHistory.ReadRows(database, LocalFiles)).Select(row => row.ToJsonString())))
            _findings.Add(new(FindingKind.ChangedByOpening, "LocalResource"));
        var flexChanges = RawChanges.Between(RawProject.Load(old.Flex), Flex.ReadFiles(), PendingEdits.ChosenIds);
        Log("Opening changed FLEx", flexChanges);
        _findings.AddRange(flexChanges.Select(c => new Finding(FindingKind.ChangedByOpening, $"FLEx {c.SubjectWithoutWritingSystem}")));
        await CheckStored(opened);
    }

    /// <summary>
    /// The first sync with today's code. FwLite gets what the old release didn't know yet, so what changes there isn't listed,
    /// but what the old release did know has to stay.
    /// </summary>
    /// <param name="toFlex">All that may change in FLEx</param>
    public async Task FirstSync(IReadOnlyList<ObjectChange> toFlex)
    {
        Start("First sync");
        var (_, flexChanges) = await Sync();
        _findings.AddRange(Compare(toFlex, flexChanges, "FLEx"));
        OldProject.CorrectFromFlex(_oldState);
        _findings.AddRange(SnapshotComparison.CompareWithEarlier(FindingKind.Damaged, _oldState, await FwLite.Read())
            .Select(f => f with { Subject = $"FwLite {f.Subject}" }));
    }

    /// <summary>
    /// Goes back to the synced state of the last commit that the old release made. Until June 2026 there were no morph types in FwLite,
    /// so its list of them is empty, although FwLite has them by now.
    /// </summary>
    public async Task RestoreOldSyncedState()
    {
        Start("Restore the synced state");
        var lastOldCommit = (await StoredHistory.Read(old.Database))[^1];
        await FwLite.RestoreSyncedState(Flex, Guid.Parse(lastOldCommit.Id));
        log($"It has {(await FwLite.ReadSyncedState(Flex)).MorphTypes.Length} morph types");
    }

    /// <param name="inFwLite">All that <paramref name="edit"/> may change in FwLite</param>
    public async Task Edit(string step, Func<Task> edit, IReadOnlyList<ObjectChange> inFwLite)
    {
        Start(step);
        var before = await FwLite.Read();
        await edit();
        var changes = FwLiteChanges.Between(before, await FwLite.Read(), PendingEdits.ChosenIds);
        Log($"{step} changed FwLite", changes);
        _findings.AddRange(Compare(inFwLite, changes, "FwLite"));
    }

    /// <summary>A sync that may change only what is listed.</summary>
    public async Task SyncEdits(IReadOnlyList<ObjectChange> toFwLite, IReadOnlyList<ObjectChange> toFlex)
    {
        Start("Sync of the edits");
        var (fwLiteChanges, flexChanges) = await Sync();
        _findings.AddRange(Compare(toFwLite, fwLiteChanges, "FwLite"));
        _findings.AddRange(Compare(toFlex, flexChanges, "FLEx"));
    }

    /// <summary>Syncs once more, which may do nothing.</summary>
    public async Task SyncAgain()
    {
        Start("Sync again");
        var again = await SyncStep.Run(FwLite, Flex);
        _findings.AddRange(again.Findings);
        _findings.AddRange(again.StoredChanges.Select(c => new Finding(FindingKind.SecondSyncNotEmpty, c.Key, c.Value)));
        _findings.AddRange(RawChanges.Between(again.FlexBefore, again.FlexAfter, PendingEdits.ChosenIds).Select(c => new Finding(FindingKind.SecondSyncNotEmpty, c.SubjectWithoutWritingSystem)));
    }

    /// <summary>Both sides have to be equal, now and after closing them.</summary>
    public async Task CompareSides()
    {
        Start("Compare the sides");
        var fwLite = await FwLite.Read();
        using (var flex = Flex.Open())
            _findings.AddRange(SnapshotComparison.Compare(FindingKind.SidesDiffer, await flex.TakeProjectSnapshot(), fwLite));
        await Flex.CloseAndWaitUntilWritten();
        await CheckStored(fwLite);
    }

    /// <summary>Another device has to show the same as the server.</summary>
    public async Task CompareWith(FwLiteProject device)
    {
        Start("Compare with the device");
        _findings.AddRange(SnapshotComparison.CompareWithEarlier(FindingKind.DevicesDiffer, SnapshotComparison.ToFullJson(await FwLite.Read()), await device.Read()));
        _findings.AddRange(device.TakeLoggedErrors());
    }

    private async Task<(IReadOnlyList<ObjectChange> FwLite, IReadOnlyList<ObjectChange> Flex)> Sync()
    {
        var before = await FwLite.Read();
        var sync = await SyncStep.Run(FwLite, Flex);
        _findings.AddRange(sync.Findings);
        _findings.AddRange(Ownership.FindNewBreaks(sync.FlexBefore, sync.FlexAfter)
            .Select(id => new Finding(FindingKind.BrokenOwnership, sync.FlexAfter.Objects.GetValueOrDefault(id)?.Class ?? "(missing object)")));
        var fwLiteChanges = FwLiteChanges.Between(before, await FwLite.Read(), PendingEdits.ChosenIds);
        var flexChanges = RawChanges.Between(sync.FlexBefore, sync.FlexAfter, PendingEdits.ChosenIds);
        Log($"{_step} changed FwLite", fwLiteChanges);
        Log($"{_step} changed FLEx", flexChanges);
        log($"{_step} stored: {string.Join(", ", sync.StoredChanges)}");
        return (fwLiteChanges, flexChanges);
    }

    /// <summary>Opens a copy of the database, as after a restart. It has to hold what the open one showed, and so does its history.</summary>
    private async Task CheckStored(ProjectSnapshot shown)
    {
        var expected = SnapshotComparison.ToFullJson(shown);
        await using var workspace = new Workspace();
        var copy = await workspace.AddCopy(FwLite);
        _findings.AddRange(SnapshotComparison.CompareWithEarlier(FindingKind.LostOnSave, expected, await copy.Read()));
        await CheckSearchIndex(copy, shown);
        await copy.ReplayHistory();
        _findings.AddRange(SnapshotComparison.CompareWithEarlier(FindingKind.ReplayDiffers, expected, await copy.Read()));
        _findings.AddRange(copy.TakeLoggedErrors());
    }

    private async Task CheckSearchIndex(FwLiteProject fwLite, ProjectSnapshot shown)
    {
        var indexed = (await StoredHistory.ReadRows(fwLite.Api.Project.DbPath, "SELECT * FROM EntrySearchRecord")).ToLookup(row => Guid.Parse(row["Id"]!.ToString()));
        var audio = shown.WritingSystems.Vernacular.Where(ws => ws.IsAudio).Select(ws => ws.WsId).ToHashSet();
        foreach (var entry in shown.Entries)
        {
            if (indexed[entry.Id].ToArray() is not [var row])
            {
                _findings.Add(new(FindingKind.SearchIndexDiffers, "Entry (not once)"));
                continue;
            }
            Check(nameof(Entry.LexemeForm), entry.LexemeForm.Values.Where(v => !audio.Contains(v.Key)).Select(v => v.Value));
            Check(nameof(Entry.CitationForm), entry.CitationForm.Values.Where(v => !audio.Contains(v.Key)).Select(v => v.Value));
            Check(nameof(Sense.Gloss), entry.Senses.SelectMany(s => s.Gloss.Values.Values));
            Check(nameof(Sense.Definition), entry.Senses.SelectMany(s => s.Definition.Values).Select(text => text.GetPlainText()));

            void Check(string column, IEnumerable<string> texts)
            {
                var stored = row[column]!.ToString().Normalize();
                if (!texts.All(text => stored.Contains(text.Normalize()))) _findings.Add(new(FindingKind.SearchIndexDiffers, $"Entry.{column}"));
            }
        }
        var extra = indexed.Count - shown.Entries.Length;
        if (extra > 0) _findings.Add(new(FindingKind.SearchIndexDiffers, "Entry (extra)", extra));
    }

    private static IEnumerable<Finding> Compare(IReadOnlyList<ObjectChange> expected, IReadOnlyList<ObjectChange> changes, string side)
    {
        var missing = expected.ToList();
        var unexpected = changes.Where(change => !missing.Remove(change)).ToList();
        return
        [
            .. unexpected.Select(c => new Finding(FindingKind.Damaged, $"{side} {c.SubjectWithoutWritingSystem}")),
            .. missing.Select(c => new Finding(FindingKind.NotApplied, $"{side} {c.SubjectWithoutWritingSystem}")),
        ];
    }

    private void Start(string step)
    {
        log($"{_elapsed.Elapsed.TotalSeconds:F1} s: {step}");
        _step = step;
    }

    private void Log(string title, IReadOnlyList<ObjectChange> changes)
    {
        log($"{title}: {(changes.Count == 0 ? "nothing" : string.Join(", ", changes.CountBy(c => c.SubjectWithoutWritingSystem)))}");
        if (!ShowText) return;
        foreach (var change in changes.Take(40)) log($"  {change}");
    }

    public ValueTask DisposeAsync() => _workspace.DisposeAsync();
}
