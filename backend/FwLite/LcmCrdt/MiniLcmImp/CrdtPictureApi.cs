using LcmCrdt.Changes;
using LcmCrdt.Data;
using LcmCrdt.Harmony;
using LinqToDB.EntityFrameworkCore;
using MiniLcm.Exceptions;
using MiniLcm.SyncHelpers;
using SIL.Harmony.Changes;

namespace LcmCrdt.MiniLcmImp;

public class CrdtPictureApi(MiniLcmRepositoryFactory repoFactory, HarmonyChangeWriter harmonyChangeWriter)
{
    public async Task<Picture> CreatePicture(Guid entryId,
        Guid senseId,
        Picture picture,
        BetweenPosition? between = null)
    {
        await VerifySenseBelongsToEntry(entryId, senseId);
        await SubmitCreatePicture(entryId, senseId, picture, between);
        return await GetPicture(entryId, senseId, picture.Id) ?? throw NotFoundException.ForType<Picture>(picture.Id);
    }

    public async Task SubmitCreatePicture(Guid entryId, Guid senseId, Picture picture, BetweenPosition? between = null)
    {
        await using var repo = await repoFactory.CreateRepoAsync();
        picture.Order = await PickPictureOrder(repo, senseId, between);
        // a deleted or missing sense still gets the picture, created deleted, so history keeps it
        await harmonyChangeWriter.AddChange(new CreatePictureChange(picture, senseId));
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
        return await GetPicture(repo, entryId, senseId, id);
    }

    // sense first: loading it brings its pictures along, so the second query only runs when the picture isn't there
    private static async Task<Picture?> GetPicture(MiniLcmRepository repo, Guid entryId, Guid senseId, Guid id)
    {
        var sense = await repo.GetSense(senseId);
        if (sense is not null)
        {
            CrdtSenseApi.VerifySenseBelongsToEntry(entryId, sense);
            var owned = sense.Pictures.FirstOrDefault(pic => pic.Id == id);
            if (owned is not null) return owned;
        }
        var picture = await repo.GetPicture(id);
        if (picture is null) return null;
        if (picture.SenseId != senseId) throw ParentMismatchException.ForType<Picture>(id, senseId, picture.SenseId);
        return picture;
    }

    public async Task SubmitUpdatePicture(Guid entryId,
        Guid senseId,
        Guid pictureId,
        UpdateObjectInput<Picture> update)
    {
        await using var repo = await repoFactory.CreateRepoAsync();
        // Harmony throws for an edit of an entity that never existed; a deleted picture takes the edit, history keeps it
        if (!await repo.EverExisted(pictureId)) return;
        await harmonyChangeWriter.AddChange(new JsonPatchChange<Picture>(pictureId, update.Patch));
    }

    public async Task<Picture> UpdatePicture(Guid entryId,
        Guid senseId,
        Guid pictureId,
        UpdateObjectInput<Picture> update)
    {
        // throws for a wrong entry or a picture under another sense, before anything is written
        _ = await GetPicture(entryId, senseId, pictureId);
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
        if (kind == MoveKind.Reorder)
        {
            // throws when the picture is under another sense, see MoveSense
            _ = await GetPicture(repo, entryId, senseId, pictureId) ?? throw NotFoundException.ForType<Picture>(pictureId);
            await harmonyChangeWriter.AddChange(new Changes.SetOrderChange<Picture>(pictureId, await PickPictureOrder(repo, senseId, between)));
            return;
        }
        if (!await repo.Pictures.AnyAsyncEF(p => p.Id == pictureId)) throw NotFoundException.ForType<Picture>(pictureId);
        var targetSense = await repo.GetSense(senseId) ?? throw NotFoundException.ForType<Sense>(senseId);
        CrdtSenseApi.VerifySenseBelongsToEntry(entryId, targetSense);
        await harmonyChangeWriter.AddChange(new MovePictureToSenseChange(pictureId, senseId, await PickPictureOrder(repo, senseId, between)));
    }

    public async Task SubmitMovePicture(Guid entryId, Guid senseId, Guid pictureId, BetweenPosition position, MoveKind kind = MoveKind.Reorder)
    {
        await using var repo = await repoFactory.CreateRepoAsync();
        if (kind == MoveKind.Reorder)
        {
            // the picture is gone or was reparented on this side: the reorder is moot, skip it
            var picture = await repo.GetPicture(pictureId);
            if (picture is null || picture.SenseId != senseId) return;
            await harmonyChangeWriter.AddChange(new Changes.SetOrderChange<Picture>(pictureId, await PickPictureOrder(repo, senseId, position)));
            return;
        }
        // see SubmitUpdatePicture
        if (!await repo.EverExisted(pictureId)) return;
        // no target checks: a deleted target sense makes the move change delete the picture (delete wins)
        await harmonyChangeWriter.AddChange(new MovePictureToSenseChange(pictureId, senseId, await PickPictureOrder(repo, senseId, position)));
    }

    private static async Task<double> PickPictureOrder(MiniLcmRepository repo, Guid senseId, BetweenPosition? between)
    {
        return await OrderPicker.PickOrder(repo.Pictures.Where(p => p.SenseId == senseId), between);
    }

    public async Task DeletePicture(Guid entryId, Guid senseId, Guid pictureId)
    {
        await using var repo = await repoFactory.CreateRepoAsync();
        // see SubmitUpdatePicture: deleting a picture that was never there does nothing
        if (!await repo.EverExisted(pictureId)) return;
        await harmonyChangeWriter.AddChange(new DeleteChange<Picture>(pictureId));
    }
}
