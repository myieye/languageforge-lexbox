using LcmCrdt.Utils;
using SIL.Harmony.Changes;
using SIL.Harmony.Core;
using SIL.Harmony.Entities;

namespace LcmCrdt.Changes;

/// <summary>
/// Follows a <see cref="MergeChange{T}"/> in the same commit, and gives the remaining object what is stored inside the merged one,
/// also what the author of the merge didn't know: the pictures and semantic domains of a sense, the publications and complex form types of an entry.
/// Does nothing when that merge did nothing. So a picture is never in two senses (FieldWorks refuses a second object with the same id),
/// and what was removed since doesn't come back when somebody else merges the same two.
/// </summary>
public class TakeMergedChange<T>(Guid entityId, Guid fromId) : EditChange<T>(entityId), IPolyType
    where T : class, IMergeable
{
    public static string TypeName => "TakeMerged:" + typeof(T).Name;

    public Guid FromId { get; } = fromId;

    public override async ValueTask ApplyChange(T entity, IChangeContext context)
    {
        if (entity.DeletedAt is not null) return;
        if (await context.GetSnapshot(FromId) is not { Entity.DbObject: T merged }) return;
        if (merged.MergedIntoId != entity.Id || merged.MergedInCommitId != context.Commit.Id) return;
        switch (entity, merged)
        {
            case (Sense sense, Sense from):
                sense.TakePictures(from.Pictures);
                sense.SemanticDomains = await Union(sense.SemanticDomains, from.SemanticDomains, sense, context);
                break;
            case (Entry entry, Entry from):
                entry.PublishIn = await Union(entry.PublishIn, from.PublishIn, entry, context);
                entry.ComplexFormTypes = await Union(entry.ComplexFormTypes, from.ComplexFormTypes, entry, context);
                break;
        }
    }

    private static async ValueTask<List<TItem>> Union<TItem>(ICollection<TItem> items, IEnumerable<TItem> others, IMergeable entity, IChangeContext context) where TItem : IObjectWithId
    {
        // An entry also lists publications and types that were deleted
        var added = await context.FilterDeleted(others.ExceptBy(items.Select(i => i.Id), other => other.Id)).ToArrayAsync();
        if (added.Length > 0) (entity.IdsFromMerges ??= []).UnionWith(added.Select(item => item.Id));
        return [.. items, .. added];
    }
}
