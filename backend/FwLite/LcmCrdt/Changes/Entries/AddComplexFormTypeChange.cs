using LcmCrdt.Utils;
using SIL.Harmony.Changes;
using SIL.Harmony.Core;
using SIL.Harmony.Entities;

namespace LcmCrdt.Changes.Entries;

public class AddComplexFormTypeChange(Guid entityId, ComplexFormType complexFormType)
    : EditChange<Entry>(entityId), ISelfNamedType<AddComplexFormTypeChange>
{
    public ComplexFormType ComplexFormType { get; } = complexFormType;

    public override async ValueTask ApplyChange(Entry entity, IChangeContext context)
    {
        entity.FromMerged?.Remove(ComplexFormType.Id);
        if (entity.ComplexFormTypes.Any(t => t.Id == ComplexFormType.Id)) return;
        // the type as it is now, not the author's copy, which a rename may have made stale
        if (await context.GetLiveCopy<ComplexFormType>(ComplexFormType.Id) is not { } complexFormType) return;
        entity.ComplexFormTypes.Add(complexFormType);
    }
}
