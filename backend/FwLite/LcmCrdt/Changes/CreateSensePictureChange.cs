using System.Text.Json.Serialization;
using MiniLcm.Media;
using MiniLcm.SyncHelpers;
using SIL.Harmony.Changes;
using SIL.Harmony.Core;
using SIL.Harmony.Entities;

namespace LcmCrdt.Changes;

public class CreateSensePictureChange: EditChange<Sense>, ISelfNamedType<CreateSensePictureChange>
{
    public CreateSensePictureChange(Picture picture, Guid entityId, BetweenPosition? between = null)
        : base(entityId)
    {
        PictureId = picture.Id == Guid.Empty ? Guid.NewGuid() : picture.Id;
        Order = picture.Order;
        Caption = picture.Caption;
        MediaUri = picture.MediaUri;
        Between = between;
    }

    [JsonConstructor]
    private CreateSensePictureChange(Guid entityId) : base(entityId)
    {
    }

    public Guid PictureId { get; set; }
    public double Order { get; set; }
    public RichMultiString? Caption { get; set; }
    public MediaUri MediaUri { get; set; }
    public BetweenPosition? Between { get; set; }

    public override async ValueTask ApplyChange(Sense entity, IChangeContext context)
    {
        if (entity is { DeletedAt: not null, MergedIntoId: not null } && !await BringBack(entity, context)) return;
        // Skip creating if this is a duplicate change
        if (entity.Pictures.Any(pic => pic.Id == PictureId)) return;
        Order = OrderPicker.PickOrder(entity.Pictures, Between);
        var pic = new Picture
        {
            Id = PictureId,
            Order = Order,
            Caption = Caption ?? new(),
            MediaUri = MediaUri,
        };
        entity.Pictures.Add(pic);
        entity.Pictures.Sort(Picture.ComparePictures);
    }

    /// <summary>
    /// A picture is part of its sense, and a change can't edit the sense this one was merged into. So that the picture isn't lost,
    /// the merged sense comes back with it, next to the other one. Not for a picture the other one has: that is the copy
    /// somebody made who merged the two the other way round.
    /// </summary>
    private async ValueTask<bool> BringBack(Sense sense, IChangeContext context)
    {
        var mergedInto = await context.GetCurrent<Sense>(await context.FollowMerges(sense.Id));
        if (mergedInto is not { DeletedAt: null } || mergedInto.HasPicture(new Picture { Id = PictureId, MediaUri = MediaUri })) return false;
        if (await context.IsObjectDeleted(mergedInto.EntryId)) return false;
        // It keeps its own pictures, though the other one has copies: an undo by someone who doesn't know of this removes those
        sense.EntryId = mergedInto.EntryId;
        sense.DeletedAt = null;
        return true;
    }
}
