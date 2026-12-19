using LcmCrdt.Utils;
using SIL.Harmony.Changes;
using SIL.Harmony.Core;

namespace LcmCrdt.Changes.Dynamic;

/// <summary>
/// Replaces an entry's copies of its publications and complex form types with their current state.
/// A dynamic change: <see cref="CopiedDataReactions"/> emits it, it is never authored or stored.
/// </summary>
public class RefreshEntryCopiesChange(Guid entityId) : EditChange<Entry>(entityId)
{
    public override async ValueTask ApplyChange(Entry entity, IChangeContext context)
    {
        entity.PublishIn = await context.GetLiveCopies(entity.PublishIn);
        entity.ComplexFormTypes = await context.GetLiveCopies(entity.ComplexFormTypes);
    }
}
