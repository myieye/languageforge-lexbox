using SIL.Harmony.Changes;
using SIL.Harmony.Core;
using SIL.Harmony.Entities;

namespace LcmCrdt.Changes;

/// <summary>
/// Copies a sense's parent from FieldWorks, or null for a top level sense. Only the sync with FieldWorks writes it: it doesn't move the sense.
/// </summary>
public class SetSenseParentChange(Guid entityId, Guid? parentSenseId) : EditChange<Sense>(entityId), ISelfNamedType<SetSenseParentChange>
{
    public Guid? ParentSenseId { get; } = parentSenseId;

    public override ValueTask ApplyChange(Sense sense, IChangeContext context)
    {
        sense.ParentSenseId = ParentSenseId;
        return ValueTask.CompletedTask;
    }
}
