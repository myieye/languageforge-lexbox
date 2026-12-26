using System.Linq.Expressions;
using LcmCrdt.Changes.CustomJsonPatches;
using SIL.Harmony.Changes;
using SystemTextJsonPatch;

namespace LcmCrdt.Changes;

/// <summary>
/// Undeletes an object with a patch, which older app versions understand too. Creating it again would replace its
/// content, and so drop edits that were made before the restore but arrive after it.
/// </summary>
internal static class Undelete
{
    private const string DeletedAtPath = "/" + nameof(IObjectWithId.DeletedAt);

    public static IChange Entry(Guid id, int? newHomographNumber)
    {
        var patch = Patch<Entry>(e => e.DeletedAt);
        if (newHomographNumber is { } number) patch.Replace(e => e.HomographNumber, number);
        return new JsonPatchChange<Entry>(id, patch);
    }

    /// <param name="entryId">always written: the sense may have been moved to a deleted entry, by a change that arrives later</param>
    public static IChange Sense(Guid id, Guid entryId) =>
        new JsonPatchChange<Sense>(id, Patch<Sense>(s => s.DeletedAt).Replace(s => s.EntryId, entryId));

    /// <inheritdoc cref="Sense"/>
    public static IChange Example(Guid id, Guid senseId) =>
        new JsonPatchExampleSentenceChange(id, Patch<ExampleSentence>(e => e.DeletedAt).Replace(e => e.SenseId, senseId));

    private static JsonPatchDocument<T> Patch<T>(Expression<Func<T, DateTimeOffset?>> deletedAt) where T : class =>
        new JsonPatchDocument<T>().Replace(deletedAt, null);

    /// <summary>Whether the change brings a deleted object back.</summary>
    public static bool Undeletes(this IChange change) => change.SupportsNewEntity() || change switch
    {
        JsonPatchChange<Entry> { PatchDocument: var patch } => SetsDeletedAt(patch),
        JsonPatchChange<Sense> { PatchDocument: var patch } => SetsDeletedAt(patch),
        JsonPatchChange<ExampleSentence> { PatchDocument: var patch } => SetsDeletedAt(patch),
        _ => false,
    };

    private static bool SetsDeletedAt<T>(JsonPatchDocument<T> patch) where T : class =>
        patch.Operations.Any(o => o.Path == DeletedAtPath);
}
