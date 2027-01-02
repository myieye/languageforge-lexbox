using System.Text.Json.Serialization;

namespace MiniLcm;

public record CreateEntryOptions(
    /// <summary>
    /// Can be excluded for the purpose of deferring referencing entities that might not exist yet.
    /// Also covers variants.
    /// </summary>
    bool IncludeComplexFormsAndComponents = true,
    bool AutoAddMainPublication = false,
    /// <summary>
    /// For adding a deleted entry again from an old copy: does nothing if the entry is back already, and leaves out the parts that belong to another entry by now.
    /// Only for FieldWorks projects. CRDT projects undelete an entry instead.
    /// </summary>
    bool LeaveOutExistingParts = false,
    /// <summary>
    /// Accept entry, sense and example sentence ids already in use (on CRDT that includes deleted objects).
    /// Only for recreating objects with their old ids (Restore, sync).
    /// </summary>
    bool AllowExistingIds = false
)
{
    /// <summary>
    /// Called with the id of an existing entry that gets a homograph number because the new entry has the same headword.
    /// </summary>
    [JsonIgnore]
    public Action<Guid>? OnHomographRenumbered { get; init; }

    /// <summary>Create the entry exactly as given — no main publication injected.</summary>
    public static readonly CreateEntryOptions AsIs = new();

    /// <summary>For interactive entry creation: auto-add the project's main publication.</summary>
    public static readonly CreateEntryOptions WithMainPublication = new(AutoAddMainPublication: true);

    /// <summary>
    /// Defers complex forms, components and variants to a later sync pass (they may reference entries that don't exist yet).
    /// Allows existing ids: after a stale snapshot or a Chorus merge, sync can add an entry the target already has or has deleted.
    /// </summary>
    public static readonly CreateEntryOptions ForSync = new(IncludeComplexFormsAndComponents: false, AllowExistingIds: true);
}
