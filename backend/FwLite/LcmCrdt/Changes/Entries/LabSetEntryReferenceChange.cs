using SIL.Harmony.Changes;
using SIL.Harmony.Core;
using SIL.Harmony.Entities;

namespace LcmCrdt.Changes.Entries;

/// <summary>
/// LAB PROTOTYPE (lab-notes/stored-formats/03-attack.md), not for release: says later, on a link that is already stored,
/// which FieldWorks entry reference it is in and whether the complex form is shown under it.
/// </summary>
public class LabSetEntryReferenceChange(Guid entityId, Guid? refId, bool? showUnder)
    : EditChange<ComplexFormComponent>(entityId), ISelfNamedType<LabSetEntryReferenceChange>
{
    public Guid? RefId { get; } = refId;
    public bool? ShowUnder { get; } = showUnder;

    public override ValueTask ApplyChange(ComplexFormComponent entity, IChangeContext context)
    {
        entity.RefId = RefId;
        entity.ShowUnder = ShowUnder;
        return ValueTask.CompletedTask;
    }
}
