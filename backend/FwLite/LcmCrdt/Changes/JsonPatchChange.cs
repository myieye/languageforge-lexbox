using System.Text.Json;
using System.Text.Json.Serialization;
using SIL.Harmony.Changes;
using SIL.Harmony.Core;
using SIL.Harmony.Entities;
using SystemTextJsonPatch;
using SystemTextJsonPatch.Internal;
using SystemTextJsonPatch.Operations;

namespace LcmCrdt.Changes;

public class JsonPatchChange<T> : EditChange<T>, IPolyType where T : class
{
    public static string TypeName => "jsonPatch:" + typeof(T).Name;

    [JsonConstructor]
    public JsonPatchChange(Guid entityId, JsonPatchDocument<T> patchDocument) : base(entityId)
    {
        PatchDocument = patchDocument;
        JsonPatchValidator.ValidatePatchDocument(PatchDocument);
    }

    public JsonPatchDocument<T> PatchDocument { get; }

    public override ValueTask ApplyChange(T entity, IChangeContext context)
    {
        ApplyTo(entity);
        return ValueTask.CompletedTask;
    }

    /// <summary>Leaves out what has changes of its own</summary>
    public void ApplyTo(T entity)
    {
        var operations = PatchDocument.Operations.Where(o => !IsForAnotherChange(o.Path) && !IsForAnotherChange(o.From)).ToList();
        (operations.Count == PatchDocument.Operations.Count ? PatchDocument : new JsonPatchDocument<T>(operations, PatchDocument.Options)).ApplyTo(entity);
    }

    private static readonly string[] FieldsOfOtherChanges =
        typeof(IMergeable).IsAssignableFrom(typeof(T)) ? [nameof(IMergeable.Merged), nameof(IMergeable.FromMerged), nameof(IMergeable.MergedHere)] : [];

    // The patch library ignores the case of a name too
    private static bool IsForAnotherChange(string? path) =>
        FieldsOfOtherChanges.Length > 0 && path is not null && new ParsedPath(path).Segments.Any(s => FieldsOfOtherChanges.Contains(s, StringComparer.OrdinalIgnoreCase));
}

internal static class JsonPatchValidator
{

    /// <summary>
    /// prevents the use of indexes in the path, as this will cause major problems with CRDTs.
    /// </summary>
    public static void ValidatePatchDocument(IJsonPatchDocument patchDocument)
    {
        // An older app skips a whole patch with a path it doesn't know. SetCustomFieldTextChange exists for this
        if (patchDocument.ChangesCustomFields())
            throw new NotSupportedException("custom fields can't be changed with a JSON patch");
        foreach (var operation in patchDocument.GetOperations())
        {
            var path = new ParsedPath(operation.Path);
            // These have changes of their own, which check for loops and keep what another device linked
            if (patchDocument is JsonPatchDocument<ReversalEntry> && path.Segments is [nameof(ReversalEntry.ParentId) or nameof(ReversalEntry.SenseIds), ..])
                throw new NotSupportedException($"{operation.Path} of a reversal entry can't be changed with a JSON patch");
            // int.TryParse is how the patch library recognizes an index, so this also catches signed ones like "-0".
            // A key that only ends in a digit is fine, e.g. the writing system in /LexemeForm/es-419.
            if (operation.OperationType == OperationType.Remove && path.Segments.Any(s => int.TryParse(s, out _)))
            {
                throw new NotSupportedException("remove at index not supported, op " + JsonSerializer.Serialize(operation));
            }

            // we want to make sure that the path is not an index, as a shortcut we just check the first character is not a digit, because it's invalid for fields to start with a digit.
            //however this could be overriden with a json path name
            if (path.Segments.Any(s => char.IsDigit(s[0])))
            {
                throw new NotSupportedException($"no path operation can be made with an index, path: {operation.Path}");
            }
        }
    }
}
