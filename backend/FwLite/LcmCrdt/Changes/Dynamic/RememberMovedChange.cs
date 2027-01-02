using SIL.Harmony.Changes;
using SIL.Harmony.Core;
using SIL.Harmony.Entities;

namespace LcmCrdt.Changes.Dynamic;

/// <summary>A dynamic change: emitted when something came later than the merge that it follows, never authored or stored.</summary>
public class RememberMovedChange<T>(Guid entityId, MovedByMerge moved) : EditChange<T>(entityId)
    where T : class, IMergeable
{
    public override ValueTask ApplyChange(T entity, IChangeContext context)
    {
        if (entity.Merged is { } merged && !merged.Moved.Any(m => m.IsSameAs(moved))) entity.Merged = merged with { Moved = [.. merged.Moved, moved] };
        return ValueTask.CompletedTask;
    }
}
