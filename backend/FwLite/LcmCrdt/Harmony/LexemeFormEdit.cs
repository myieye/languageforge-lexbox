using System.Text.Json;
using SIL.Harmony.Core;
using SystemTextJsonPatch;

namespace LcmCrdt.Harmony;

/// <summary>
/// What someone saw when they changed a lexeme form or morph type. FieldWorks can put another form in the lexeme form's place,
/// and the change doesn't say which of them was meant. Kept forever as a JSON string in the commit's metadata,
/// so a different format needs a different key.
/// </summary>
/// <param name="Seen">The newest commit by <see cref="CommitHelpers.FieldWorksClientId"/> that this device had, null if it had none</param>
/// <param name="Shown">The forms before the change, by entry id. Whole, because the text that was changed can be the same in both forms</param>
public record LexemeFormEdit(Guid? Seen, Dictionary<Guid, LexemeFormEdit.Form> Shown)
{
    public const string MetadataKey = "LexemeFormEdit";

    public record Form(MultiString LexemeForm, MorphTypeKind MorphType);

    public static bool IsIn(JsonPatchDocument<Entry> patch) => patch.Operations.Any(o =>
        o.Path?.Split('/') is ["", nameof(Entry.LexemeForm) or nameof(Entry.MorphType), ..]);

    /// <summary>What the note of a commit says about an entry, or null. Leaves out the morph type, which can be one that this version doesn't know.</summary>
    public static (Guid? Seen, MultiString LexemeForm)? ReadFrom(CommitMetadata metadata, Guid entryId)
    {
        if (metadata[MetadataKey] is not { } json) return null;
        try
        {
            var note = JsonSerializer.Deserialize<Note>(json);
            return note?.Shown?.GetValueOrDefault(entryId)?.LexemeForm is { } shown ? (note.Seen, shown) : null;
        }
        // An invalid writing system is an ArgumentException. A note that can't be read must not stop the sync.
        catch (Exception e) when (e is JsonException or ArgumentException)
        {
            return null;
        }
    }

    private record Note(Guid? Seen, Dictionary<Guid, NotedForm>? Shown);
    private record NotedForm(MultiString? LexemeForm);

    public void AddTo(CommitMetadata metadata) => metadata[MetadataKey] = JsonSerializer.Serialize(this);
}
