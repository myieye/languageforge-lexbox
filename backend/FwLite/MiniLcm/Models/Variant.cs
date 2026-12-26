using System.Diagnostics;
using MiniLcm.Attributes;

namespace MiniLcm.Models;

/// <summary>
/// One link from a variant entry to its main entry, or to a sense of it.
/// It is identified by <see cref="Ends"/>: links from FwData have no id. A sense keeps its id when it moves, so the link stays the same.
/// </summary>
public record Variant : IObjectWithId<Variant>, IRepointable
{
    public static Variant FromEntries(Entry variantEntry, Entry mainEntry, Guid? mainSenseId = null)
    {
        if (variantEntry.Id == default) throw new ArgumentException("variantEntry.Id is empty");
        if (mainEntry.Id == default) throw new ArgumentException("mainEntry.Id is empty");
        return new Variant
        {
            Id = Guid.NewGuid(),
            VariantEntryId = variantEntry.Id,
            VariantHeadword = variantEntry.Headword(),
            MainEntryId = mainEntry.Id,
            MainHeadword = mainEntry.Headword(),
            MainSenseId = mainSenseId,
        };
    }

    private Guid _id;
    [MiniLcmInternal]
    public Guid Id
    {
        get
        {
            Debug.Assert(_id != Guid.Empty, "Id is not set and should not be used");
            return _id;
        }
        set
        {
            _id = value;
        }
    }

    [MiniLcmInternal]
    public Guid? MaybeId => _id == Guid.Empty ? null : _id;

    public DateTimeOffset? DeletedAt { get; set; }
    public virtual required Guid VariantEntryId { get; set; }
    public string? VariantHeadword { get; set; }
    /// <summary>For a link to a sense, the CRDT doesn't store this: it is read from the sense, and empty on a stored object</summary>
    public virtual required Guid MainEntryId { get; set; }
    public virtual Guid? MainSenseId { get; set; }
    /// <summary>What the CRDT stores of <see cref="MainEntryId"/>: nothing beside a sense</summary>
    [MiniLcmInternal]
    public Guid? LinkedEntryId
    {
        get => MainSenseId is null ? MainEntryId : null;
        set
        {
            if (value is { } entryId) MainEntryId = entryId;
        }
    }
    public string? MainHeadword { get; set; }
    /// <summary>A set: the order means nothing here. FieldWorks has an order, which the sync neither reads nor changes</summary>
    public virtual List<VariantTypeRef> Types { get; set; } = [];
    /// <summary>Same name and meaning as in FieldWorks: true leaves the variant's own entry out of the dictionary</summary>
    public virtual bool HideMinorEntry { get; set; }
    public virtual RichMultiString Comment { get; set; } = new();

    public (Guid VariantEntryId, Guid TargetId) Ends() => (VariantEntryId, MainSenseId ?? MainEntryId);

    public (Guid VariantEntryId, Guid MainEntryId, Guid? MainSenseId) Key() => (VariantEntryId, MainEntryId, MainSenseId);

    public Guid[] GetReferences()
    {
        return
        [
            VariantEntryId,
            MainSenseId ?? MainEntryId,
            ..Types.Select(t => t.Id)
        ];
    }

    public void RemoveReference(Guid id, DateTimeOffset time)
    {
        if (VariantEntryId == id || (MainSenseId ?? MainEntryId) == id)
            DeletedAt = time;
        else
            Types = [..Types.Where(t => t.Id != id)];
    }

    public bool Repoint(Guid fromId, Guid intoId)
    {
        if (VariantEntryId != fromId && MainEntryId != fromId && MainSenseId != fromId) return false;
        if (VariantEntryId == fromId) VariantEntryId = intoId;
        if (MainEntryId == fromId) MainEntryId = intoId;
        if (MainSenseId == fromId) MainSenseId = intoId;
        return true;
    }

    public Variant Copy()
    {
        return new Variant
        {
            Id = _id,
            DeletedAt = DeletedAt,
            VariantEntryId = VariantEntryId,
            VariantHeadword = VariantHeadword,
            MainEntryId = MainEntryId,
            MainSenseId = MainSenseId,
            MainHeadword = MainHeadword,
            Types = [..Types.Select(t => t.Copy())],
            HideMinorEntry = HideMinorEntry,
            Comment = Comment.Copy(),
        };
    }

    // FieldWorks gives these lists no order, so both APIs sort them by key.
    public static readonly Comparer<Variant> VariantOfOrder = Comparer<Variant>.Create((a, b) =>
        (a.MainEntryId, a.MainSenseId ?? Guid.Empty).CompareTo((b.MainEntryId, b.MainSenseId ?? Guid.Empty)));

    public static readonly Comparer<Variant> VariantsOrder = Comparer<Variant>.Create((a, b) =>
        (a.VariantEntryId, a.MainSenseId ?? Guid.Empty).CompareTo((b.VariantEntryId, b.MainSenseId ?? Guid.Empty)));

    public override string ToString()
    {
        return
            $"{nameof(DeletedAt)}: {DeletedAt}, {nameof(VariantEntryId)}: {VariantEntryId}, {nameof(VariantHeadword)}: {VariantHeadword}, {nameof(MainEntryId)}: {MainEntryId}, {nameof(MainSenseId)}: {MainSenseId}, {nameof(MainHeadword)}: {MainHeadword}, {nameof(Types)}: [{string.Join(", ", Types.Select(t => t.Id))}]";
    }
}
