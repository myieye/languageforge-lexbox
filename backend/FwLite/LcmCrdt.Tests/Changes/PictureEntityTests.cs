using LcmCrdt.Changes;
using MiniLcm.Media;
using MiniLcm.SyncHelpers;
using SIL.Harmony.Changes;
using SystemTextJsonPatch;

namespace LcmCrdt.Tests.Changes;

/// <summary>
/// Pictures are their own entity. History still holds the legacy changes from when they lived inside their sense,
/// and those replay into picture entities by emitting the matching picture change.
/// </summary>
public class PictureEntityTests(MiniLcmApiFixture fixture) : IClassFixture<MiniLcmApiFixture>
{
    private async Task<(Entry entry, Sense first, Sense second)> CreateEntryWithTwoSenses()
    {
        var entry = await fixture.Api.CreateEntry(new()
        {
            LexemeForm = { { "en", "entry" } },
            Senses = [new() { Gloss = { { "en", "first" } } }, new() { Gloss = { { "en", "second" } } }],
        });
        return (entry, entry.Senses[0], entry.Senses[1]);
    }

    private static Picture NewPicture(string caption) => new()
    {
        Id = Guid.NewGuid(),
        Caption = { { "en", new RichString(caption) } },
        MediaUri = new MediaUri(Guid.NewGuid(), "localhost"),
    };

    [Fact]
    public async Task ALegacyCreateSensePictureChangeCreatesAPicture()
    {
        var (entry, sense, _) = await CreateEntryWithTwoSenses();
        var picture = NewPicture("legacy");

        await fixture.DataModel.AddChange(Guid.NewGuid(), new CreateSensePictureChange(picture, sense.Id));

        var actual = await fixture.Api.GetSense(entry.Id, sense.Id);
        actual!.Pictures.Should().ContainSingle().Which.Id.Should().Be(picture.Id);
        (await fixture.DataModel.GetLatest<Picture>(picture.Id))!.SenseId.Should().Be(sense.Id);
    }

    [Fact]
    public async Task ALegacyCreateSenseChangeWithPicturesCreatesThem()
    {
        var entry = await fixture.Api.CreateEntry(new() { LexemeForm = { { "en", "entry" } } });
        var sense = new Sense { Id = Guid.NewGuid() };
        var picture = NewPicture("in the sense");
        var legacy = new CreateSenseChange(sense, entry.Id) { Pictures = [picture] };

        await fixture.DataModel.AddChange(Guid.NewGuid(), legacy);

        var actual = await fixture.Api.GetSense(entry.Id, sense.Id);
        actual!.Pictures.Should().ContainSingle().Which.Caption["en"].GetPlainText().Should().Be("in the sense");
    }

    [Fact]
    public async Task LegacyChangesToAPictureWithoutAnIdStillApply()
    {
        var entry = await fixture.Api.CreateEntry(new() { LexemeForm = { { "en", "entry" } } });
        var sense = new Sense { Id = Guid.NewGuid() };
        var idless = NewPicture("no id");
        idless.Id = Guid.Empty;
        var other = NewPicture("has an id");
        // a picture stored without an id was named by the empty id
        await fixture.DataModel.AddChange(Guid.NewGuid(), new CreateSenseChange(sense, entry.Id) { Pictures = [idless, other] });
        await fixture.DataModel.AddChange(Guid.NewGuid(), new UpdateSensePictureChange(Guid.Empty, sense.Id,
            new JsonPatchDocument<Picture>().Replace(p => p.Caption, new() { { "en", new RichString("edited") } })));
        var legacyId = Picture.LegacyId(sense.Id, 0);
        (await fixture.DataModel.GetLatest<Picture>(legacyId))!.Caption["en"].GetPlainText().Should().Be("edited");

        await fixture.DataModel.AddChange(Guid.NewGuid(), new RemoveSensePictureChange(Guid.Empty, sense.Id));

        (await fixture.DataModel.GetLatest<Picture>(legacyId))!.DeletedAt.Should().NotBeNull();
        (await fixture.Api.GetSense(entry.Id, sense.Id))!.Pictures.Should().ContainSingle().Which.Id.Should().Be(other.Id);
        await AssertSameAfterRegeneration(legacyId);
    }

    [Fact]
    public async Task ALegacyMoveKeepsThePictureAndAnEditUnderTheOldSenseFollowsIt()
    {
        var (entry, first, second) = await CreateEntryWithTwoSenses();
        var picture = NewPicture("moving");
        await fixture.DataModel.AddChange(Guid.NewGuid(), new CreateSensePictureChange(picture, first.Id));

        // how a move was written while pictures lived inside their sense
        await fixture.DataModel.AddChanges(Guid.NewGuid(),
            [new RemoveSensePictureChange(picture.Id, first.Id), new CreateSensePictureChange(picture, second.Id)]);
        // another client, not having seen the move, edits the picture under the sense it left
        await fixture.DataModel.AddChange(Guid.NewGuid(), new UpdateSensePictureChange(picture.Id, first.Id,
            new JsonPatchDocument<Picture>().Replace(p => p.Caption, new() { { "en", new RichString("edited") } })));

        (await fixture.Api.GetSense(entry.Id, first.Id))!.Pictures.Should().BeEmpty();
        var moved = (await fixture.Api.GetSense(entry.Id, second.Id))!.Pictures.Should().ContainSingle().Subject;
        moved.Id.Should().Be(picture.Id);
        moved.Caption["en"].GetPlainText().Should().Be("edited");
        await AssertSameAfterRegeneration(picture.Id);
    }

    [Fact]
    public async Task MovingAPictureKeepsItsId()
    {
        var (entry, first, second) = await CreateEntryWithTwoSenses();
        var picture = await fixture.Api.CreatePicture(entry.Id, first.Id, NewPicture("moving"));

        await fixture.Api.MovePicture(entry.Id, second.Id, picture.Id, new(null, null), MoveKind.Reparent);

        (await fixture.Api.GetSense(entry.Id, first.Id))!.Pictures.Should().BeEmpty();
        (await fixture.Api.GetSense(entry.Id, second.Id))!.Pictures.Should().ContainSingle().Which.Id.Should().Be(picture.Id);
    }

    [Fact]
    public async Task DeletingASenseDeletesItsPictures()
    {
        var (entry, sense, _) = await CreateEntryWithTwoSenses();
        var picture = await fixture.Api.CreatePicture(entry.Id, sense.Id, NewPicture("doomed"));

        await fixture.Api.DeleteSense(entry.Id, sense.Id);

        (await fixture.DataModel.GetLatest<Picture>(picture.Id))!.DeletedAt.Should().NotBeNull();
    }

    private async Task AssertSameAfterRegeneration(Guid entityId)
    {
        var before = await fixture.DataModel.GetLatestSnapshotByObjectId(entityId);
        await fixture.DataModel.RegenerateSnapshots();
        var after = await fixture.DataModel.GetLatestSnapshotByObjectId(entityId);
        after.Entity.DbObject.Should().BeEquivalentTo(before.Entity.DbObject);
    }
}
