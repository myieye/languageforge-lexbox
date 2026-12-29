using MiniLcm;
using SyncChecks.GeneratedProjects;
using SyncChecks.Projects;
using SyncChecks.RawFwData;

namespace SyncChecks.Footprint;

public enum Side
{
    /// <summary>The sync changes this in FLEx. The edit isn't about it, FwLite doesn't show it, or the same edit in FLEx doesn't change it.</summary>
    Sync,
    /// <summary>The same edit in FLEx changes this, and the sync doesn't.</summary>
    OnlyFlex,
    /// <summary>The sync changes this in FwLite, although the edit was made there.</summary>
    FwLite,
}

/// <summary>A difference that is right, with its exact value, and why it is right.</summary>
public record RightDifference(Side Side, ObjectChange Change, string Why);

/// <summary>One edit, and everything that syncing it may change.</summary>
public record Scenario
{
    /// <summary>The edit, made in FwLite the way the app does.</summary>
    public Func<IMiniLcmApi, Task>? InFwLite { get; init; }

    /// <summary>The edit, made in FLEx with liblcm alone. With <see cref="InFwLite"/> too, both sides change before the same sync.</summary>
    public Action<ProjectEditor>? InFlex { get; init; }

    /// <summary>
    /// What the edit has to change on the side where it is made, FwLite if it is made on both. If it doesn't, the scenario proves nothing.
    /// Null if any change will do, or if there is no edit.
    /// </summary>
    public required ObjectChange? Edited { get; init; }

    /// <summary>
    /// All that sync may change on the other side, FLEx if the edit is made on both.
    /// Null if that is too much to list. The two sides have to be equal in any case, and for an edit in FwLite,
    /// nothing it can't see may change in FLEx either.
    /// </summary>
    public IReadOnlyList<ObjectChange>? Expected { get; init; } = [];

    /// <summary>
    /// The words and list items that the edits are about, by id. If it is set, sync may change nothing anywhere else in FLEx, not even what FwLite supports.
    /// For edits on both sides, it may change nothing else in FwLite either.
    /// </summary>
    public IReadOnlyList<string>? About { get; init; }

    /// <summary>The edit in FwLite, if it needs more than the API that all projects share.</summary>
    public Func<FwLiteProject, Task>? InFwLiteProject { get; init; }

    /// <summary>What may change in the objects of <see cref="About"/> although FwLite can't see it, as <c>Class.Property</c>.</summary>
    public IReadOnlyList<string> UnseenIn { get; init; } = [];

    /// <summary>
    /// With <see cref="About"/>: the differences that are right. Each of them has to be there, and there may be no others.
    /// Gets the files from before the sync, which have what was made first and what was edited in FLEx.
    /// </summary>
    public Func<RawProject, IEnumerable<RightDifference>> Differences { get; init; } = _ => [];

    /// <summary>
    /// If <see cref="Expected"/> is null for an edit in FwLite: what may change in FLEx although FwLite can't see it.
    /// Gets the files from before the edit, which have what was made first.
    /// </summary>
    public Func<RawProject, IReadOnlyList<ObjectChange>> ExpectedUnseen { get; init; } = _ => [];

    /// <summary>If the edit is made on both sides: all that sync may change in FwLite.</summary>
    public IReadOnlyList<ObjectChange> ExpectedInFwLite { get; init; } = [];

    /// <summary>If there is an edit in FLEx: how many changes of each type sync adds to FwLite's history.</summary>
    public IReadOnlyDictionary<string, int> StoredChanges { get; init; } = new Dictionary<string, int>();

    /// <summary>
    /// For an edit in FwLite that makes liblcm rewrite other things too: the same edit with liblcm alone.
    /// What that changes in a copy of the project, sync may change as well, to the same value. It is made after <see cref="FirstInFlex"/> and <see cref="InFlex"/>.
    /// </summary>
    public Action<ProjectEditor>? ControlInFlex { get; init; }

    /// <summary>Is made and synced before the edit.</summary>
    public Func<IMiniLcmApi, Task>? FirstInFwLite { get; init; }

    /// <summary>Is made and synced before the edit.</summary>
    public Action<ProjectEditor>? FirstInFlex { get; init; }

    /// <summary>Ids that the edit gives to new objects.</summary>
    public IReadOnlyList<Guid> ChosenIds { get; init; } = [];
}
