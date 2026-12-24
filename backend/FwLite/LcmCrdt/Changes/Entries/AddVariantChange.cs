using System.Security.Cryptography;
using System.Text.Json.Serialization;
using MiniLcm.SyncHelpers;
using SIL.Harmony;
using SIL.Harmony.Changes;
using SIL.Harmony.Core;
using SIL.Harmony.Entities;

namespace LcmCrdt.Changes.Entries;

/// <summary>
/// Its entity id comes from the ends, so the same link added twice is one link: adding it again does nothing, and brings it back
/// when it was deleted. What else the link has is sent in changes of its own, see <see cref="CreateChanges"/>.
/// </summary>
public class AddVariantChange : CreateChange<Variant>, ISelfNamedType<AddVariantChange>
{
    public Guid VariantEntryId { get; }
    /// <summary>Null when the link is to a sense, which can move to another entry</summary>
    public Guid? MainEntryId { get; }
    public Guid? MainSenseId { get; }

    [JsonConstructor]
    public AddVariantChange(Guid entityId, Guid variantEntryId, Guid? mainEntryId, Guid? mainSenseId) : base(entityId)
    {
        VariantEntryId = variantEntryId;
        MainEntryId = mainSenseId is null ? mainEntryId : null;
        MainSenseId = mainSenseId;
    }

    public AddVariantChange(Guid variantEntryId, Guid? mainEntryId, Guid? mainSenseId = null)
        : this(LinkId(variantEntryId, mainSenseId ?? mainEntryId ?? default), variantEntryId, mainEntryId, mainSenseId)
    {
    }

    public static IEnumerable<IChange> CreateChanges(Variant variant)
    {
        var add = new AddVariantChange(variant.VariantEntryId, variant.LinkedEntryId, variant.MainSenseId);
        yield return add;
        foreach (var type in variant.Types.DistinctBy(t => t.Id)) yield return new AddVariantTypeChange(add.EntityId, type.Id);
        if (VariantSync.VariantDiffToUpdate(variant with { HideMinorEntry = false, Comment = new() }, variant) is { } update)
            yield return new JsonPatchChange<Variant>(add.EntityId, update.Patch);
    }

    /// <summary>Permanent: every app must get the same id</summary>
    public static Guid LinkId(Guid variantEntryId, Guid targetId)
    {
        Span<byte> hash = stackalloc byte[SHA256.HashSizeInBytes];
        SHA256.HashData([.. "Variant"u8, .. variantEntryId.ToByteArray(bigEndian: true), .. targetId.ToByteArray(bigEndian: true)], hash);
        // version 8 (custom), so it is a valid uuid
        hash[6] = (byte)((hash[6] & 0x0F) | 0x80);
        hash[8] = (byte)((hash[8] & 0x3F) | 0x80);
        return new Guid(hash[..16], bigEndian: true);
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
        };
        var isMissingAnEnd = variantEntry is null or { DeletedAt: not null }
                             || mainEntry is null or { DeletedAt: not null }
                             || (MainSenseId is not null && mainSense is null or { DeletedAt: not null });
        // With another id it would be a second link with the same ends
        var hasOtherId = EntityId != LinkId(VariantEntryId, MainSenseId ?? MainEntryId ?? default);
        if (isMissingAnEnd || hasOtherId || await context.WouldCreateLoop(variant.ToLink())) variant.DeletedAt = commit.DateTime;
        return variant;
    }
}
