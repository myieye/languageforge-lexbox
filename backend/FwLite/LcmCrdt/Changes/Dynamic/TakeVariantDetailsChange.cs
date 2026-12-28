using LcmCrdt.Merging;
using SIL.Harmony.Changes;
using SIL.Harmony.Core;
using SIL.Harmony.Entities;

namespace LcmCrdt.Changes.Dynamic;

/// <summary>
/// Gives a variant link the types and comment of one that a merge dropped, because it would have repeated this one.
/// A dynamic change, never authored or stored.
/// </summary>
public class TakeVariantDetailsChange(Guid entityId, Variant dropped) : EditChange<Variant>(entityId)
{
    public override ValueTask ApplyChange(Variant entity, IChangeContext context)
    {
        entity.Types = [.. entity.Types, .. dropped.Types.ExceptBy(entity.Types.Select(t => t.Id), t => t.Id).Select(t => t.Copy())];
        entity.Comment = JoinedTexts.Join(entity.Comment, dropped.Comment);
        return ValueTask.CompletedTask;
    }
}
