using SIL.Harmony.Changes;
using SIL.Harmony.Core;
using SIL.Harmony.Entities;

namespace LcmCrdt.Changes;

/// <summary>
/// Puts an item below another one of the same type, or at the top level. Does nothing if that would make a loop:
/// every client replays in the same order, so they all refuse the same change and stored parents never form one.
/// </summary>
public class SetParentChange<T>(Guid entityId, Guid? parentId) : EditChange<T>(entityId), IPolyType
    where T : class, IHasParent
{
    public static string TypeName => $"{nameof(SetParentChange<T>)}:" + typeof(T).Name;

    public Guid? ParentId { get; } = parentId;

    public override async ValueTask ApplyChange(T entity, IChangeContext context)
    {
        if (SenseTreeRules.RefuseLoops && await IsBelow(ParentId, EntityId, context)) return;
        entity.ParentId = ParentId;
    }

    // walks through deleted items too: one can come back, and it keeps its parent
    private static async ValueTask<bool> IsBelow(Guid? id, Guid ancestorId, IChangeContext context)
    {
        while (id is not null)
        {
            if (id == ancestorId) return true;
            id = ((await context.GetSnapshot(id.Value))?.Entity.DbObject as T)?.ParentId;
        }
        return false;
    }
}
