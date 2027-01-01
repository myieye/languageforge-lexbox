using System.Text.Json.Serialization;
using LcmCrdt.Changes.Merging;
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
        var variantEntryId = await context.FollowMerges(VariantEntryId, new MovedByMerge(EntityId));
        var variantEntry = await context.GetCurrent<Entry>(variantEntryId);
        var targetId = await context.FollowMerges(MainSenseId ?? MainEntryId, new MovedByMerge(EntityId, IsTarget: true));
        var mainSense = MainSenseId is null ? null : await context.GetCurrent<Sense>(targetId);
        // The author may not have known that the sense moved, or that the entry it was in is gone since. A reaction moves the link later on
        var mainEntryId = mainSense?.EntryId ?? (MainSenseId is null ? targetId : MainEntryId);
        var mainEntry = await context.GetCurrent<Entry>(mainEntryId);
        var variant = new Variant
        {
            Id = EntityId,
            VariantEntryId = variantEntryId,
            VariantHeadword = variantEntry?.Headword(),
            MainEntryId = mainEntryId,
            MainSenseId = MainSenseId is null ? null : targetId,
            MainHeadword = mainEntry?.Headword(),
            Types = await TypesToKeep(context),
            HideMinorEntry = HideMinorEntry,
            Comment = Comment.Copy(),
        };
        var isMissingAnEnd = variantEntry is null or { DeletedAt: not null }
                             || mainEntry is null or { DeletedAt: not null }
                             || (MainSenseId is not null && mainSense is null or { DeletedAt: not null });
        var isRepeated = !isMissingAnEnd && await IsDuplicate(variant, context);
        if (isMissingAnEnd || isRepeated || await context.WouldCreateLoop(variant.ToLink()))
        {
            variant.DeletedAt = commit.DateTime;
            // One of the two can be here because of a merge, or this one links other words because of it. When that is undone, this one is needed
            variant.DroppedByMerge = isRepeated || variantEntryId != VariantEntryId || targetId != (MainSenseId ?? MainEntryId);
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
        return types;
    }

    private static async ValueTask<bool> IsDuplicate(Variant variant, IChangeContext context)
    {
        return await context.GetObjectsReferencing(variant.VariantEntryId)
            .OfType<Variant>()
            .AnyAsync(v => v.DeletedAt is null && v.Id != variant.Id && v.Ends() == variant.Ends());
    }
}
