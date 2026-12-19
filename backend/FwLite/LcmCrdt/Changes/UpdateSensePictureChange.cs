using LcmCrdt.Utils;
using System.Text.Json.Serialization;
using SIL.Harmony.Changes;
using SIL.Harmony.Core;
using SIL.Harmony.Entities;
using SystemTextJsonPatch;

namespace LcmCrdt.Changes;

/// <summary>
/// Legacy: from when pictures lived inside their sense. Only replayed from history, new code authors
/// <see cref="JsonPatchChange{T}"/> of <see cref="Picture"/>, which this emits. The edit follows the picture wherever
/// it is now: inside a sense, an edit made under the sense a picture had just left was lost.
/// </summary>
public class UpdateSensePictureChange : EditChange<Sense>, ISelfNamedType<UpdateSensePictureChange>
{
    public UpdateSensePictureChange(Guid pictureId, Guid entityId, JsonPatchDocument<Picture> patch) : base(entityId)
    {
        PictureId = pictureId;
        Patch = patch;
        JsonPatchValidator.ValidatePatchDocument(patch);
    }

    [JsonConstructor]
    private UpdateSensePictureChange(Guid entityId) : base(entityId)
    {
    }

    public Guid PictureId { get; init; }
    public JsonPatchDocument<Picture> Patch { get; init; } = new();

    public override async ValueTask ApplyChange(Sense entity, IChangeContext context)
    {
        var pictureId = (await context.ResolveLegacyPictureIds(entity.Id, PictureId)).FirstOrDefault();
        if (pictureId == Guid.Empty || await context.IsObjectDeleted(pictureId)) return;
        JsonPatchChange<Picture> edit;
        try
        {
            edit = new JsonPatchChange<Picture>(pictureId, Patch);
        }
        catch (NotSupportedException)
        {
            // the same validation ran when this change was authored, so this shouldn't happen;
            // a throw here would stop the whole history from replaying, so drop the edit instead
            return;
        }
        context.Emit(edit);
    }
}
