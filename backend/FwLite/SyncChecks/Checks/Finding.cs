namespace SyncChecks.Checks;

public enum FindingKind
{
    /// <summary>The scenario changed nothing that sync should act on, so it proves nothing. Can't be a known failure.</summary>
    NothingToActOn,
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
    /// <summary>FLEx data that was there after the sync is gone after closing and opening the project.</summary>
    LostOnSave,
    /// <summary>The state saved for the next sync isn't read back the way it was written.</summary>
    SyncedStateNotRestored,
}

/// <param name="Subject">What is affected, usually <c>Class.Property</c>. Never project content, because it ends up in public CI logs.</param>
public record Finding(FindingKind Kind, string Subject, int Count = 1)
{
    public override string ToString() => $"{Kind}: {Subject} x{Count}";
}
