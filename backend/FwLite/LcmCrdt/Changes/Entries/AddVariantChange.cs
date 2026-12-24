using System.Text.Json.Serialization;
using SIL.Harmony;
using SIL.Harmony.Changes;
using SIL.Harmony.Core;
using SIL.Harmony.Entities;

namespace LcmCrdt.Changes.Entries;

public class AddVariantChange : CreateChange<Variant>, ISelfNamedType<AddVariantChange>
{
    public Guid VariantEntryId { get; }
    public Guid MainEntryId { get; }
    public Guid? MainSenseId { get; }
    public VariantTypeRef[] Types { get; }
    public bool HideMinorEntry { get; }
    public RichMultiString Comment { get; }

    [JsonConstructor]
    public AddVariantChange(Guid entityId,
        Guid variantEntryId,
        Guid mainEntryId,
        Guid? mainSenseId = null,
        VariantTypeRef[]? types = null,
        bool hideMinorEntry = false,
        RichMultiString? comment = null) : base(entityId)
    {
        VariantEntryId = variantEntryId;
        MainEntryId = mainEntryId;
        MainSenseId = mainSenseId;
        Types = types ?? [];
        HideMinorEntry = hideMinorEntry;
        Comment = comment ?? new();
    }

    public AddVariantChange(Variant variant) : this(variant.MaybeId ?? Guid.NewGuid(),
        variant.VariantEntryId,
        variant.MainEntryId,
        variant.MainSenseId,
        [..variant.Types.Select(t => t.Copy())],
        variant.HideMinorEntry,
        variant.Comment.Copy())
    {
    }

    public override async ValueTask<Variant> NewEntity(Commit commit, IChangeContext context)
    {
        var variantEntry = await context.GetCurrent<Entry>(VariantEntryId);
        var mainSense = MainSenseId is null ? null : await context.GetCurrent<Sense>(MainSenseId.Value);
        // Same as for a component: in FieldWorks the entry is always the sense's owner
        var mainEntryId = mainSense?.EntryId ?? MainEntryId;
        var mainEntry = await context.GetCurrent<Entry>(mainEntryId);
        var variant = new Variant
        {
            Id = EntityId,
            VariantEntryId = VariantEntryId,
            VariantHeadword = variantEntry?.Headword(),
            MainEntryId = mainEntryId,
            MainSenseId = MainSenseId,
            MainHeadword = mainEntry?.Headword(),
            Types = await TypesToKeep(context),
            HideMinorEntry = HideMinorEntry,
            Comment = Comment.Copy(),
        };
        var isMissingAnEnd = variantEntry is null or { DeletedAt: not null }
                             || mainEntry is null or { DeletedAt: not null }
                             || (MainSenseId is not null && mainSense is null or { DeletedAt: not null });
        if (isMissingAnEnd || await IsDuplicate(variant, context) || await context.WouldCreateLoop(variant.ToLink()))
        {
            variant.DeletedAt = commit.DateTime;
        }

        return variant;
    }

    private async ValueTask<List<VariantTypeRef>> TypesToKeep(IChangeContext context)
    {
        List<VariantTypeRef> types = [];
        // A type this project doesn't know is kept, only deleted ones are dropped
        foreach (var type in Types.DistinctBy(t => t.Id))
        {
            if (await context.GetSnapshot(type.Id) is not { EntityIsDeleted: true }) types.Add(type.Copy());
        }

        if (types.All(t => t.Order == 0))
        {
            for (var i = 0; i < types.Count; i++) types[i].Order = i + 1;
        }

        types.Sort(VariantTypeRef.ByOrder);
        return types;
    }

    private static async ValueTask<bool> IsDuplicate(Variant variant, IChangeContext context)
    {
        return await context.GetObjectsReferencing(variant.VariantEntryId)
            .OfType<Variant>()
            .AnyAsync(v => v.DeletedAt is null && v.Id != variant.Id && v.Key() == variant.Key());
    }
}
