using SIL.Harmony;

namespace LcmCrdt;

/// <summary>
/// The one place that knows which entries an object belongs to. Screens, history and sync notifications all ask here.
/// </summary>
public static class EntryOwnership
{
    /// <summary>
    /// The objects directly above this one on the way to its entries, the entry that names it first.
    /// A link belongs to the entries at both ends. Empty for objects that aren't part of an entry.
    /// Only knows the parent the object has now: for a moved object, also ask with its state from before the move.
    /// </summary>
    public static (Type Type, Guid Id)[] GetOwners(IObjectWithId obj) => obj switch
    {
        Entry entry => [(typeof(Entry), entry.Id)],
        Sense sense => [(typeof(Entry), sense.EntryId)],
        ExampleSentence example => [(typeof(Sense), example.SenseId)],
        ComplexFormComponent link => [(typeof(Entry), link.ComplexFormEntryId), (typeof(Entry), link.ComponentEntryId)],
        Variant variant => [(typeof(Entry), variant.VariantEntryId), (typeof(Entry), variant.MainEntryId)],
        ReviewMark mark => [(typeof(Entry), mark.EntryId)],
        UserComment comment => [(typeof(CommentThread), comment.CommentThreadId)],
        CommentThread thread => thread.SubjectType switch
        {
            SubjectType.Entry => [(typeof(Entry), thread.SubjectId)],
            SubjectType.Sense => [(typeof(Sense), thread.SubjectId)],
            SubjectType.ExampleSentence => [(typeof(ExampleSentence), thread.SubjectId)],
            _ => [],
        },
        WritingSystem or PartOfSpeech or Publication or SemanticDomain or ComplexFormType or VariantType or CustomFieldDefinition or ReversalEntry or MorphType or CustomView or ViewAssignment or Plugin or MiniLcm.Models.Lcm.ILcmEntity => [],
        _ => throw new ArgumentException($"{obj.GetType().Name} has no answer to which entries it belongs to", nameof(obj)),
    };

    /// <summary>
    /// The entries the object belongs to, also when it, or something above it, is deleted.
    /// Leaves out what this client can't find because something above the object never got here.
    /// </summary>
    public static async IAsyncEnumerable<Guid> GetEntryIds(this DataModel dataModel, IObjectWithId obj)
    {
        foreach (var (type, id) in GetOwners(obj))
        {
            if (type == typeof(Entry)) yield return id;
            else if (await dataModel.GetLatest<IObjectWithId>(id) is { } owner)
            {
                await foreach (var entryId in dataModel.GetEntryIds(owner)) yield return entryId;
            }
        }
    }
}
