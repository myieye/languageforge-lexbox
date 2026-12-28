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
    bool LeaveOutExistingParts = false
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

    /// <summary>Defer complex forms, components and variants to a later sync pass (they may reference entries that don't exist yet).</summary>
    public static readonly CreateEntryOptions WithoutComplexFormsAndComponents = new(IncludeComplexFormsAndComponents: false);
}
