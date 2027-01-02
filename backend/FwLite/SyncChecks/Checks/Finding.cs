namespace SyncChecks.Checks;

public enum FindingKind
{
    /// <summary>The scenario changed nothing that sync should act on, so it proves nothing. Can't be a known failure.</summary>
    NothingToActOn,
    /// <summary>FwLite saved an edit differently from what the user entered.</summary>
    EditNotSaved,
    /// <summary>The sync threw. The rest of the scenario wasn't checked.</summary>
    Crash,
    /// <summary>Something logged an error, but the sync went on.</summary>
    ErrorLogged,
    /// <summary>The number of changes sync reports is zero although it made some, or the other way round. FwHeadless acts on that number.</summary>
    CountMismatch,
    /// <summary>FwLite differs from what a fresh import of the same FLEx project gives.</summary>
    DiffersFromImport,
    /// <summary>Sync brought changes in from one side, and then wrote changes back to that side.</summary>
    Echo,
    /// <summary>A change to a supported property didn't reach FLEx.</summary>
    NotApplied,
    /// <summary>The value in FLEx is neither the one before the change nor the one after it.</summary>
    WrongValue,
    /// <summary>Something in FLEx changed that the edit didn't touch.</summary>
    Damaged,
    /// <summary>An object and its owner no longer agree: the owner doesn't list it exactly once, or lists one that isn't its own.
    /// Or a sense uses the grammatical info of another entry.</summary>
    BrokenOwnership,
    /// <summary>Sync created several objects in FLEx, and it isn't clear which of the expected ones they are.</summary>
    AmbiguousMatch,
    /// <summary>A property changed that <see cref="RawFwData.FwLiteSupport"/> doesn't list.</summary>
    UnlistedProperty,
    /// <summary>Syncing again without edits wrote changes.</summary>
    SecondSyncNotEmpty,
    /// <summary>Sync stored another number of changes of a type in FwLite's history than the edit needs. The count is what it stored.</summary>
    StoredChangesDiffer,
    /// <summary>In FwLite, two items of a list have the same position in it.</summary>
    EqualOrder,
    /// <summary>After the sync, the MiniLcm API reads something else from FwLite than from FLEx.</summary>
    SidesDiffer,
    /// <summary>Syncing again from the synced state of before the sync, as after a failed Send/Receive, changed something.</summary>
    ChangedByRetry,
    /// <summary>FLEx data that was there after the sync is gone after closing and opening the project.</summary>
    LostOnSave,
    /// <summary>Opening a project of an older release, without a sync, changed what was in it.</summary>
    ChangedByOpening,
    /// <summary>Making the FwLite project's data again from its history gives something else, so another device could see something else.</summary>
    ReplayDiffers,
    /// <summary>The FwData bridge shows something else than the objects of liblcm have.</summary>
    BridgeDiffers,
    /// <summary>Undoing an edit didn't bring back what was there before it.</summary>
    NotUndone,
    /// <summary>The FwLite project's search index doesn't have an entry, or has another form of it.</summary>
    SearchIndexDiffers,
    /// <summary>Two devices that have the same history show something else.</summary>
    DevicesDiffer,
    /// <summary>The state saved for the next sync isn't read back the way it was written.</summary>
    SyncedStateNotRestored,
    /// <summary>An edit that nobody replaced isn't there, although everybody has synced.</summary>
    LostEdit,
    /// <summary>A value that somebody had already replaced is back.</summary>
    Reverted,
    /// <summary>A value that nobody entered.</summary>
    UnexplainedValue,
    /// <summary>Something is still there although somebody deleted it who knew of every edit.</summary>
    CameBack,
    /// <summary>One of two edits made at the same time won, but not the one that should have.</summary>
    WrongWinner,
    /// <summary>An edit counts as older than one that its author had already seen, so it can lose to the value that it replaced.</summary>
    SortedTooEarly,
    /// <summary>Items of a list that nobody moved have changed places, or the only item that was moved isn't where it was put.</summary>
    WrongOrder,
    /// <summary>One of two edits made at the same time had to lose. It isn't a bug by itself, but each scenario says how often it happens.</summary>
    OverwrittenByConflict,
    /// <summary>An edit is gone because somebody else deleted the object at the same time.</summary>
    OverwrittenByDelete,
    /// <summary>Two places hold different values, although everybody has synced.</summary>
    Diverged,
    /// <summary>Every round of syncing changes something again, although nobody edits.</summary>
    NeverSettles,
    /// <summary>FwHeadless can't sync the project any more, whatever the users do.</summary>
    Stuck,
    /// <summary>The history names somebody else as the author of an edit, or nobody.</summary>
    WrongAuthor,
    /// <summary>What FwHeadless reports about a sync isn't what happened.</summary>
    WrongReport,
    /// <summary>FieldWorks' own code found something wrong with the project that wasn't wrong before the sync.</summary>
    RejectedByFlex,
    /// <summary>An edit from FwLite left something else in FLEx than the same edit made with FLEx's own code.</summary>
    DiffersFromFlex,
    /// <summary>The same edit, made in a FieldWorks project and in an FwLite project, left something else.</summary>
    TwinsDiffer,
    /// <summary>A FieldWorks project and an FwLite project don't agree on whether an edit can be made, or why not.</summary>
    RefusedByOne,
    /// <summary>An edit that changes nothing was stored anyway.</summary>
    WroteNothingNew,
}

/// <param name="Subject">What is affected, usually <c>Class.Property</c>. Never project content, because it ends up in public CI logs.</param>
public record Finding(FindingKind Kind, string Subject, int Count = 1)
{
    /// <summary>Adds up the same finding from several steps, because a known failure lists it once.</summary>
    public static IReadOnlyList<Finding> Sum(IEnumerable<Finding> findings) =>
        [.. findings.GroupBy(f => (f.Kind, f.Subject)).Select(g => new Finding(g.Key.Kind, g.Key.Subject, g.Sum(f => f.Count)))];

    public override string ToString() => $"{Kind}: {Subject} x{Count}";
}
