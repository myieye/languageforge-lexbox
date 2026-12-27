using System.Text.Json.Serialization;
using MiniLcm.Models;

namespace MiniLcm;

/// <param name="CustomFieldDefinitions">Null in a snapshot from before custom fields were synced</param>
/// <param name="ReversalEntries">
/// Null means not known: the snapshot is from before reversal entries were synced. Nothing reads it from a stored snapshot yet,
/// because the sync goes one way. It is there so that a sync in both directions can tell on which side an entry changed.
/// </param>
public record ProjectSnapshot(
    Entry[] Entries,
    PartOfSpeech[] PartsOfSpeech,
    Publication[] Publications,
    SemanticDomain[] SemanticDomains,
    ComplexFormType[] ComplexFormTypes,
    MorphType[] MorphTypes,
    WritingSystems WritingSystems,
    VariantType[] VariantTypes,
    CustomFieldDefinition[]? CustomFieldDefinitions = null,
    ReversalEntry[]? ReversalEntries = null)
{
    /// <summary>
    /// Null if the snapshot was written by a version without it or by an admin. The next sync then takes FieldWorks' lexeme forms as they are.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public LexemeFormRecord? LexemeForms { get; init; }

    // Snapshots from before variants have none
    public VariantType[] VariantTypes { get; init; } = VariantTypes ?? [];

    public static ProjectSnapshot Empty { get; } = new([], [], [], [], [], [], new WritingSystems(), []);
}

/// <summary>
/// Which object in FieldWorks was the lexeme form of each entry at the last sync. FieldWorks can swap it with an allomorph,
/// and entries in FW Lite don't have the id of their form.
/// </summary>
/// <param name="Current">The id of the lexeme form by entry id</param>
/// <param name="Allomorphs">The ids of all other forms. One of them that is the lexeme form later was swapped in, and isn't the old one with a new id.</param>
/// <param name="Swapped">Only entries whose lexeme form became another form since this is recorded</param>
public record LexemeFormRecord(Dictionary<Guid, Guid> Current, Guid[] Allomorphs, Dictionary<Guid, SwappedLexemeForm> Swapped);

/// <param name="Periods">In order. The last one has the current lexeme form.</param>
/// <param name="Texts">What FW Lite last wanted each form to be that isn't the lexeme form now, by form id</param>
/// <param name="Restored">
/// Commits that only gave FW Lite the text again that the lexeme form had. They aren't changes in FieldWorks,
/// so a change from before them that arrives later still counts.
/// </param>
public record SwappedLexemeForm(LexemeFormPeriod[] Periods, Dictionary<Guid, MultiString> Texts, Guid[] Restored);

/// <param name="FirstCommit">The one that gave this form to FW Lite as the lexeme form. Null for the first period.</param>
public record LexemeFormPeriod(Guid FormId, Guid? FirstCommit);
