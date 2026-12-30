using SIL.Harmony.Changes;
using SIL.Harmony.Core;
using SIL.Harmony.Entities;

namespace LcmCrdt.Changes;

/// <summary>
/// Copies a sense's parent from FieldWorks, or null for a top level sense. Only the sync with FieldWorks writes it: it doesn't move the sense.
/// It takes any parent, also one that is deleted or below the sense, because the readers ignore such a parent.
/// </summary>
public class SetSenseParentChange(Guid entityId, Guid? parentId) : EditChange<Sense>(entityId), IPolyType
{
    public static string TypeName => "SetParentChange:" + nameof(Sense);

    public Guid? ParentId { get; } = parentId;

    public override ValueTask ApplyChange(Sense sense, IChangeContext context)
    {
        sense.ParentSenseId = ParentId;
        return ValueTask.CompletedTask;
    }
}
