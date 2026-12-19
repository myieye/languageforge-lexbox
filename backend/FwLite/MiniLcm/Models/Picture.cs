using MiniLcm.Attributes;
using MiniLcm.Media;
using UUIDNext;

namespace MiniLcm.Models;

public class Picture : IObjectWithId<Picture>, IOrderable
{
    public virtual Guid Id { get; set; } // Will correspond to the CmPicture.Guid property in liblcm
    [MiniLcmInternal]
    public double Order { get; set; }
    public virtual MediaUri MediaUri { get; set; }
    public virtual RichMultiString Caption { get; set; } = [];
    /// <summary>
    /// The sense that owns the picture. The CRDT keeps pictures in their own table, so it needs this; in FieldWorks the
    /// sense owns the picture, and callers pass the sense id alongside the picture instead.
    /// </summary>
    [MiniLcmInternal]
    public Guid SenseId { get; set; }
    public DateTimeOffset? DeletedAt { get; set; }

    public Guid[] GetReferences()
    {
        return [SenseId];
    }

    public void RemoveReference(Guid id, DateTimeOffset time)
    {
        if (id == SenseId)
            DeletedAt = time;
    }

    public Picture Copy()
    {
        return new Picture
        {
            Id = Id,
            Order = Order,
            MediaUri = MediaUri,
            Caption = Caption.Copy(),
            SenseId = SenseId,
            DeletedAt = DeletedAt,
        };
    }

    private static Guid LegacyIdNamespace { get; } = new("f07da7dc-0184-46e5-8be4-a70484996bf9");

    /// <summary>
    /// The id for a picture that a legacy change created without one. Derived rather than random, so every client
    /// that replays the change gives the picture the same id.
    /// </summary>
    public static Guid LegacyId(Guid senseId, int index) => Uuid.NewNameBased(LegacyIdNamespace, $"{senseId}:{index}");

    public static int ComparePictures(Picture a, Picture b)
    {
        return a.Order == b.Order ?
            a.Id.CompareTo(b.Id) :
            a.Order.CompareTo(b.Order);
    }
}
