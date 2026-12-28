using System.Text.Json.Serialization;
using SIL.Harmony;
using SIL.Harmony.Changes;
using SIL.Harmony.Core;
using SIL.Harmony.Entities;

namespace LcmCrdt.Changes.Entries;

public class AddVariantChange : CreateChange<Variant>, ISelfNamedType<AddVariantChange>
{
    public Guid VariantEntryId { get; }
    /// <summary>Null when the link is to a sense, which can move to another entry</summary>
    public Guid? MainEntryId { get; }
    public Guid? MainSenseId { get; }
    public VariantTypeRef[] Types { get; }
    public bool HideMinorEntry { get; }
    public RichMultiString Comment { get; }

    [JsonConstructor]
    public AddVariantChange(Guid entityId,
        Guid variantEntryId,
        Guid? mainEntryId,
        Guid? mainSenseId = null,
        VariantTypeRef[]? types = null,
        bool hideMinorEntry = false,
        RichMultiString? comment = null) : base(entityId)
    {
        VariantEntryId = variantEntryId;
        MainEntryId = mainSenseId is null ? mainEntryId : null;
        MainSenseId = mainSenseId;
        Types = types ?? [];
        HideMinorEntry = hideMinorEntry;
        Comment = comment ?? new();
    }

    public AddVariantChange(Variant variant) : this(variant.MaybeId ?? Guid.NewGuid(),
        variant.VariantEntryId,
        variant.LinkedEntryId,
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
        var mainEntry = (mainSense?.EntryId ?? MainEntryId) is { } mainEntryId ? await context.GetCurrent<Entry>(mainEntryId) : null;
        var variant = new Variant
        {
            Id = EntityId,
            VariantEntryId = VariantEntryId,
            VariantHeadword = variantEntry?.Headword(),
            MainEntryId = mainEntry?.Id ?? default,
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
        return types;
    }

    private static async ValueTask<bool> IsDuplicate(Variant variant, IChangeContext context)
    {
        return await context.GetObjectsReferencing(variant.VariantEntryId)
            .OfType<Variant>()
            .AnyAsync(v => v.DeletedAt is null && v.Id != variant.Id && v.Ends() == variant.Ends());
    }
}
