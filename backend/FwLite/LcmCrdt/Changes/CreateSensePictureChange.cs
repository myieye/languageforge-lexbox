using System.Text.Json.Serialization;
using LcmCrdt.Utils;
using MiniLcm.Media;
using MiniLcm.SyncHelpers;
using SIL.Harmony.Changes;
using SIL.Harmony.Core;
using SIL.Harmony.Entities;

namespace LcmCrdt.Changes;

/// <summary>
/// Legacy: from when pictures lived inside their sense. Only replayed from history, new code authors
/// <see cref="CreatePictureChange"/>. It emits the change that does the same to the <see cref="Picture"/> entity.
/// </summary>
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
        var existing = await context.GetCurrent<Picture>(PictureId);
        // a duplicate of a change that already put the picture here
        if (existing is { DeletedAt: null } && existing.SenseId == entity.Id) return;
        var siblings = await context.GetPicturesOfSense(entity.Id);
        var order = OrderPicker.PickOrder(siblings, Between);
        // Inside a sense, a picture already in another sense would have been copied, leaving it in both.
        // As an entity it can only be in one, so the picture moves.
        if (existing is { DeletedAt: null })
        {
            context.Emit(new MovePictureToSenseChange(PictureId, entity.Id, order));
            return;
        }

        // creates the picture, or revives it after a RemoveSensePictureChange, which is how a move was written
        context.Emit(new CreatePictureChange(new Picture
        {
            Id = PictureId,
            Order = order,
            Caption = Caption ?? new(),
            MediaUri = MediaUri,
        }, entity.Id));
    }
}
