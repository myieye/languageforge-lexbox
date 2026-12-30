using LcmCrdt.Changes;
using LcmCrdt.Data;
using LcmCrdt.Harmony;
using MiniLcm.Exceptions;
using MiniLcm.SyncHelpers;
using SIL.Harmony;
using SIL.Harmony.Changes;

namespace LcmCrdt.MiniLcmImp;

public class CrdtPictureApi(MiniLcmRepositoryFactory repoFactory, HarmonyChangeWriter harmonyChangeWriter, DataModel dataModel)
{
    public async Task<Picture> CreatePicture(Guid entryId,
        Guid senseId,
        Picture picture,
        BetweenPosition? between = null)
    {
        await VerifySenseBelongsToEntry(entryId, senseId);
        await using var repo = await repoFactory.CreateRepoAsync();
        IChange[] changes = [.. CreateChanges(picture, await repo.GetSense(senseId), senseId, between)];
        await harmonyChangeWriter.AddChanges(changes);
        var id = ((CreateSensePictureChange)changes[0]).PictureId;
        return await GetPicture(entryId, senseId, id) ?? throw NotFoundException.ForType<Picture>(id);
    }

    public async Task SubmitCreatePicture(Guid entryId, Guid senseId, Picture picture, BetweenPosition? between = null)
    {
        await using var repo = await repoFactory.CreateRepoAsync();
        // Harmony throws for an edit to a sense that never existed here; a deleted sense still gets the picture, so history keeps it
        if (!await repo.EverExisted(senseId)) return;
        await harmonyChangeWriter.AddChanges(CreateChanges(picture, await repo.GetSense(senseId), senseId, between));
    }

    /// <summary>
    /// Every app works out the position of a new picture again when it replays the change: always halfway between the neighbours,
    /// and at the end when they are gone. So a position that leaves room for more pictures, that isn't taken already,
    /// or that fits without the neighbours, is written after it, which older apps understand too.
    /// </summary>
    private static IEnumerable<IChange> CreateChanges(Picture picture, Sense? sense, Guid senseId, BetweenPosition? between)
    {
        var create = new CreateSensePictureChange(picture, senseId, between);
        yield return create;
        // One that is there already isn't created again, so it stays where it is
        if (sense is null || sense.Pictures.Exists(p => p.Id == create.PictureId)) yield break;
        var (room, order) = PickPlace(sense, between);
        foreach (var change in room) yield return change;
        if (order != OrderPicker.PickOrder(sense.Pictures, create.Between)) yield return new ReorderSensePictureChange(create.PictureId, senseId, order);
    }

    /// <returns>the changes that make room for it, and its order after those</returns>
    private static (IChange[] Room, double Order) PickPlace(Sense sense, BetweenPosition? between, Guid? movedId = null)
    {
        var moved = OrderPicker.MakeRoom(sense.Pictures, between, movedId);
        List<Picture> pictures = [.. sense.Pictures.Select(p => moved.Find(m => m.Id == p.Id) ?? p)];
        return ([.. moved.Select(p => new ReorderSensePictureChange(p.Id, sense.Id, p.Order))], OrderPicker.PickFreeOrder(pictures, between, movedId));
    }

    private async Task VerifySenseBelongsToEntry(Guid entryId, Guid senseId)
    {
        await using var repo = await repoFactory.CreateRepoAsync();
        var sense = await repo.GetSense(senseId);
        if (sense is not null) CrdtSenseApi.VerifySenseBelongsToEntry(entryId, sense);
    }

    public async Task<Picture?> GetPicture(Guid entryId, Guid senseId, Guid id)
    {
        await using var repo = await repoFactory.CreateRepoAsync();
        // sense first: loading it brings its pictures along, so the owner search only runs when the picture isn't there
        var sense = await repo.GetSense(senseId);
        if (sense is not null)
        {
            CrdtSenseApi.VerifySenseBelongsToEntry(entryId, sense);
            var owned = sense.Pictures.FirstOrDefault(pic => pic.Id == id);
            if (owned is not null) return owned;
        }
        var owner = await repo.GetPictureOwner(id);
        if (owner is null) return null;
        throw ParentMismatchException.ForType<Picture>(id, senseId, owner.Id);
    }

    public async Task SubmitUpdatePicture(Guid entryId,
        Guid senseId,
        Guid pictureId,
        UpdateObjectInput<Picture> update)
    {
        var jsonPatch = update.Patch;
        var patchChange = new UpdateSensePictureChange(pictureId, senseId, jsonPatch);
        await harmonyChangeWriter.AddChange(patchChange);
    }

    public async Task<Picture> UpdatePicture(Guid entryId,
        Guid senseId,
        Guid pictureId,
        UpdateObjectInput<Picture> update)
    {
        await VerifySenseBelongsToEntry(entryId, senseId);
        await SubmitUpdatePicture(entryId, senseId, pictureId, update);
        return await GetPicture(entryId, senseId, pictureId) ?? throw NotFoundException.ForType<Picture>(pictureId);
    }

    public async Task<Picture> UpdatePicture(Guid entryId,
        Guid senseId,
        Picture before,
        Picture after,
        IMiniLcmApi api)
    {
        await VerifySenseBelongsToEntry(entryId, senseId);
        await PictureSync.Sync(entryId, senseId, before, after, api);
        return await GetPicture(entryId, senseId, after.Id) ?? throw NotFoundException.ForType<Picture>(after.Id);
    }

    public async Task MovePicture(Guid entryId, Guid senseId, Guid pictureId, BetweenPosition between, MoveKind kind = MoveKind.Reorder)
    {
        await using var repo = await repoFactory.CreateRepoAsync();
        var sense = await repo.GetSense(senseId) ?? throw NotFoundException.ForType<Sense>(senseId);
        CrdtSenseApi.VerifySenseBelongsToEntry(entryId, sense);
        if (sense.Pictures.Any(p => p.Id == pictureId))
        {
            await Reorder(sense, pictureId, between);
            return;
        }
        var owner = await repo.GetPictureOwner(pictureId) ?? throw NotFoundException.ForType<Picture>(pictureId);
        if (kind == MoveKind.Reorder) throw ParentMismatchException.ForType<Picture>(pictureId, senseId, owner.Id);
        await Reparent(repo, pictureId, owner, senseId, between);
    }

    public async Task SubmitMovePicture(Guid entryId, Guid senseId, Guid pictureId, BetweenPosition between, MoveKind kind = MoveKind.Reorder)
    {
        await using var repo = await repoFactory.CreateRepoAsync();
        // also when the sense is deleted here, for when it is restored
        var sense = await dataModel.GetLatest<Sense>(senseId);
        if (sense is not null && sense.Pictures.Any(p => p.Id == pictureId))
        {
            await Reorder(sense, pictureId, between);
            return;
        }
        // the picture was deleted or moved on this side, so a reorder is moot
        if (kind == MoveKind.Reorder) return;
        var owner = await repo.GetPictureOwner(pictureId);
        // deleted on this side: delete wins
        if (owner is null) return;
        await Reparent(repo, pictureId, owner, senseId, between);
    }

    private async Task Reorder(Sense sense, Guid pictureId, BetweenPosition between)
    {
        var (room, order) = PickPlace(sense, between, pictureId);
        await harmonyChangeWriter.AddChanges([.. room, new ReorderSensePictureChange(pictureId, sense.Id, order)]);
    }

    /// <summary>
    /// Pictures live inside their sense's row, so a move is a remove from one sense and a create (same id, data copied now)
    /// on the other. Unlike an example move, an edit or delete another client made under the old sense doesn't follow the picture,
    /// and two concurrent moves leave it in both senses. A single change that edits both senses needs harmony#48.
    /// </summary>
    private async Task Reparent(MiniLcmRepository repo, Guid pictureId, Sense owner, Guid targetSenseId, BetweenPosition between)
    {
        var picture = owner.Pictures.First(p => p.Id == pictureId);
        var remove = new RemoveSensePictureChange(pictureId, owner.Id);
        // see SubmitCreatePicture
        if (!await repo.EverExisted(targetSenseId))
        {
            await harmonyChangeWriter.AddChange(remove);
            return;
        }
        await harmonyChangeWriter.AddChanges([remove, .. CreateChanges(picture, await repo.GetSense(targetSenseId), targetSenseId, between)]);
    }

    public async Task DeletePicture(Guid entryId, Guid senseId, Guid pictureId)
    {
        await harmonyChangeWriter.AddChange(new RemoveSensePictureChange(pictureId, senseId));
    }
}
