using LcmCrdt.Changes;
using LcmCrdt.Changes.Entries;
using LcmCrdt.Changes.Merging;
using LcmCrdt.Tests.Utils;
using Microsoft.EntityFrameworkCore;
using SIL.Harmony;
using SIL.Harmony.Changes;
using SIL.Harmony.Core;
using SystemTextJsonPatch;

namespace LcmCrdt.Tests;

/// <summary>
/// <see cref="HistoryService.LoadChangeContext"/> gives the activity preview the entity before and after a change.
/// </summary>
public class HistoryServiceChangeContextTests : HistoryServiceActivityTestsBase
{
    [Fact]
    public async Task LoadChangeContext_Edit_HasBeforeAndAfter()
    {
        var entryId = await CreateEntry("run");
        var rename = await Rename(entryId, "jog");

        var context = await Service.LoadChangeContext(rename.Id, 0);

        context.EntityType.Should().Be(nameof(Entry));
        ((Entry)context.PreviousSnapshot!).LexemeForm["en"].Should().Be("run");
        ((Entry)context.Snapshot!).LexemeForm["en"].Should().Be("jog");
    }

    /// <summary>It arrives later with a later time when the clock of the device that created it was ahead</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task LoadChangeContext_ToleratesAnEditOfAnObjectThatWasntThere(bool arrivesLater)
    {
        var id = Guid.NewGuid();
        var edit = SyncedCommit.Create(DateTimeOffset.UtcNow, new JsonPatchChange<Entry>(id, new JsonPatchDocument<Entry>().Replace(e => e.LexemeForm["en"], "edited")));
        await ((ISyncable)DataModel).AddRangeFromSync([edit]);
        if (arrivesLater) await ((ISyncable)DataModel).AddRangeFromSync([SyncedCommit.Create(DateTimeOffset.UtcNow.AddMinutes(1), new CreateEntryChange(new Entry { Id = id, LexemeForm = { ["en"] = "created" } }))]);

        var context = await Service.LoadChangeContext(edit.Id, 0);

        context.PreviousSnapshot.Should().BeNull();
        context.Snapshot.Should().BeNull();
        context.AffectedEntries.Select(e => e.LexemeForm["en"]).Should().Equal(arrivesLater ? ["created"] : []);
        (await Service.ProjectActivity(0, 10)).Should().Contain(a => a.CommitId == edit.Id);
        (await Fixture.GetService<VersionRestoreService>().GetVersionRestores(edit.Id, id)).Should().Be(new VersionRestores(null, null));
    }

    [Fact]
    public async Task TheActivity_ToleratesAnUndoneMergeOfAnEntryThatWasntThere()
    {
        var id = Guid.NewGuid();
        var undo = SyncedCommit.Create(DateTimeOffset.UtcNow, new UndoMergeChange<Entry>(id));
        await ((ISyncable)DataModel).AddRangeFromSync([undo, SyncedCommit.Create(DateTimeOffset.UtcNow.AddMinutes(1), new CreateEntryChange(new Entry { Id = id, LexemeForm = { ["en"] = "created" } }))]);

        (await Service.ProjectActivity(0, 10)).Should().Contain(a => a.CommitId == undo.Id);
    }

    [Fact]
    public async Task LoadChangeContext_Create_HasNoBefore()
    {
        var entryId = await CreateEntry("run");
        var create = await CommitsOf(entryId).FirstAsync();

        var context = await Service.LoadChangeContext(create.Id, 0);

        context.EntityType.Should().Be(nameof(Entry));
        context.PreviousSnapshot.Should().BeNull();
        ((Entry)context.Snapshot!).LexemeForm["en"].Should().Be("run");
    }

    [Fact]
    public async Task LoadChangeContext_Delete_HasNoAfter()
    {
        var entryId = await CreateEntry("run");
        var delete = await DataModel.AddChange(ClientId, new DeleteChange<Entry>(entryId), Meta());

        var context = await Service.LoadChangeContext(delete.Id, 0);

        context.EntityType.Should().Be(nameof(Entry));
        var before = (Entry)context.PreviousSnapshot!;
        before.DeletedAt.Should().BeNull();
        before.LexemeForm["en"].Should().Be("run");
        // the snapshot at a delete is the deleted entity, which the preview shows as having no after
        ((Entry)context.Snapshot!).DeletedAt.Should().NotBeNull();
    }

    [Fact]
    public async Task LoadChangeContext_SenseEdit_HasBeforeAndAfter()
    {
        var entryId = await CreateEntry("run");
        var senseId = await CreateSense(entryId, "move fast", 1);
        var patch = new JsonPatchDocument<Sense>();
        patch.Replace(s => s.Gloss["en"], "go quickly");
        var edit = await DataModel.AddChange(ClientId, new JsonPatchChange<Sense>(senseId, patch), Meta());

        var context = await Service.LoadChangeContext(edit.Id, 0);

        context.EntityType.Should().Be(nameof(Sense));
        ((Sense)context.PreviousSnapshot!).Gloss["en"].Should().Be("move fast");
        ((Sense)context.Snapshot!).Gloss["en"].Should().Be("go quickly");
    }

    [Fact]
    public async Task LoadChangeContext_VariantOfASense_HasTheEntryOfTheSense()
    {
        var variantId = await CreateEntry("colour");
        var mainId = await CreateEntry("color");
        var senseId = await CreateSense(mainId, "hue", 1);
        var add = await DataModel.AddChange(ClientId, new AddVariantChange(Guid.NewGuid(), variantId, mainId, senseId), Meta());

        var context = await Service.LoadChangeContext(add.Id, 0);

        ((Variant)context.Snapshot!).MainEntryId.Should().Be(mainId);
        context.AffectedEntries.Select(e => e.Id).Should().BeEquivalentTo([variantId, mainId]);
    }

    [Fact]
    public async Task HistoryOfAVariantOfASense_HasTheEntryTheSenseWasInThen()
    {
        var variantId = await CreateEntry("colour");
        var mainId = await CreateEntry("color");
        var laterId = await CreateEntry("hue");
        var senseId = await CreateSense(mainId, "hue", 1);
        var linkId = Guid.NewGuid();
        var add = await DataModel.AddChange(ClientId, new AddVariantChange(linkId, variantId, mainId, senseId), Meta());
        await DataModel.AddChange(ClientId, new MoveSenseToEntryChange(senseId, laterId, 1), Meta());
        var edit = await DataModel.AddChange(ClientId, new JsonPatchChange<Variant>(linkId, new JsonPatchDocument<Variant>().Replace(v => v.HideMinorEntry, true)), Meta());

        var added = await Service.LoadChangeContext(add.Id, 0);
        ((Variant)added.Snapshot!).MainEntryId.Should().Be(mainId);
        ((Variant)added.CurrentSnapshot!).MainEntryId.Should().Be(laterId);
        ((Variant)(await Service.LoadChangeContext(edit.Id, 0)).PreviousSnapshot!).MainEntryId.Should().Be(laterId);
        ((Variant)await Service.GetObject(add.Id, linkId)).MainEntryId.Should().Be(mainId);
        ((Variant)await Service.GetObject(edit.Id, linkId)).MainEntryId.Should().Be(laterId);
        var history = await Service.GetHistory(linkId);
        history.Select(h => ((Variant?)h.Entity)?.MainEntryId).OfType<Guid>().Should().Equal(mainId, laterId);
        foreach (var item in history.Where(h => h.SnapshotId is not null))
            ((Variant)(await Service.GetSnapshot(item.SnapshotId!.Value))!.Entity.DbObject).MainEntryId.Should().Be(((Variant)item.Entity!).MainEntryId);
    }

    [Fact]
    public async Task HistoryOfALinkWhoseSenseMoved_HasOnlyItsOwnChanges()
    {
        var complexFormId = await CreateEntry("blackbird");
        var mainId = await CreateEntry("bird");
        var laterId = await CreateEntry("animal");
        var senseId = await CreateSense(mainId, "wings", 1);
        var linkId = Guid.NewGuid();
        var add = await DataModel.AddChange(ClientId, new AddEntryComponentChange(linkId, 1, complexFormId, mainId, senseId), Meta());
        await DataModel.AddChange(ClientId, new MoveSenseToEntryChange(senseId, laterId, 1), Meta());
        var delete = await DataModel.AddChange(ClientId, new DeleteChange<ComplexFormComponent>(linkId), Meta());

        var history = await Service.GetHistory(linkId);

        history.Select(h => h.CommitId).Should().Equal(add.Id, delete.Id);
        ((ComplexFormComponent)(await Service.LoadChangeContext(delete.Id, 0)).PreviousSnapshot!).ComponentEntryId.Should().Be(laterId);
    }

    /// <summary>A merge touches much that its commit doesn't name, and links that it drops have the same entry at both ends</summary>
    [Fact]
    public async Task AMergeAndItsUndo_CanBeOpened_AndSoCanWhatTheyMoved()
    {
        var (sourceId, targetId, otherId) = (await CreateEntry("source"), await CreateEntry("target"), await CreateEntry("other"));
        var (senseId, intoId) = (await CreateSense(sourceId, "a", 1), await CreateSense(targetId, "b", 1));
        var links = new[] { Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid() };
        await DataModel.AddChanges(ClientId, [new AddEntryComponentChange(links[0], 1, sourceId, targetId), new AddEntryComponentChange(links[1], 1, otherId, sourceId),
            new AddVariantChange(links[2], targetId, sourceId, senseId)], Meta());
        var merge = await DataModel.AddChanges(ClientId, [new MergeChange<Entry>(sourceId, targetId, [new(senseId, intoId)]), new MergeChange<Sense>(senseId, intoId)], Meta());
        var undo = await DataModel.AddChanges(ClientId, [new UndoMergeChange<Entry>(sourceId), new UndoMergeChange<Sense>(senseId)], Meta());

        ((Entry)(await Service.LoadChangeContext(merge.Id, 0)).Snapshot!).DeletedAt.Should().NotBeNull();
        ((Sense)(await Service.LoadChangeContext(merge.Id, 1)).PreviousSnapshot!).EntryId.Should().Be(sourceId);
        ((Entry)(await Service.LoadChangeContext(undo.Id, 0)).Snapshot!).DeletedAt.Should().BeNull();
        ((Sense)(await Service.LoadChangeContext(undo.Id, 1)).Snapshot!).EntryId.Should().Be(sourceId);
        foreach (var id in links.Concat([sourceId, targetId, senseId, intoId])) (await Service.GetHistory(id)).Should().NotBeEmpty();
    }

    /// <summary>Somebody moved the meaning into the word that links to it</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task LoadChangeContext_ALinkInsideOneWord_NamesThatWordOnce(bool isVariant)
    {
        var entryId = await CreateEntry("blackbird");
        var otherId = await CreateEntry("bird");
        var senseId = await CreateSense(otherId, "wings", 1);
        IChange link = isVariant ? new AddVariantChange(Guid.NewGuid(), entryId, otherId, senseId) : new AddEntryComponentChange(Guid.NewGuid(), 1, entryId, otherId, senseId);
        var add = await DataModel.AddChange(ClientId, link, Meta());
        await DataModel.AddChange(ClientId, new MoveSenseToEntryChange(senseId, entryId, 1), Meta());

        var context = await Service.LoadChangeContext(add.Id, 0);

        context.CurrentSnapshot!.DeletedAt.Should().BeNull();
        context.AffectedEntries.Select(e => e.Id).Should().Equal(entryId);
    }

    [Fact]
    public async Task LoadChangeContext_EditedSince_CurrentSnapshotHasTheLaterValue()
    {
        var entryId = await CreateEntry("run");
        var rename = await Rename(entryId, "jog");
        await Rename(entryId, "sprint");

        var context = await Service.LoadChangeContext(rename.Id, 0);

        ((Entry)context.Snapshot!).LexemeForm["en"].Should().Be("jog");
        ((Entry)context.CurrentSnapshot!).LexemeForm["en"].Should().Be("sprint");
    }

    [Fact]
    public async Task LoadChangeContext_DeletedSince_CurrentSnapshotIsDeleted()
    {
        var entryId = await CreateEntry("run");
        var rename = await Rename(entryId, "jog");
        await DataModel.AddChange(ClientId, new DeleteChange<Entry>(entryId), Meta());

        var context = await Service.LoadChangeContext(rename.Id, 0);

        ((Entry)context.Snapshot!).DeletedAt.Should().BeNull();
        context.CurrentSnapshot.Should().NotBeNull();
        context.CurrentSnapshot!.DeletedAt.Should().NotBeNull();
    }

    [Fact]
    public async Task LoadChangeContext_Unchanged_CurrentSnapshotEqualsTheSnapshot()
    {
        var entryId = await CreateEntry("run");
        var rename = await Rename(entryId, "jog");

        var context = await Service.LoadChangeContext(rename.Id, 0);

        context.CurrentSnapshot!.DeletedAt.Should().BeNull();
        ((Entry)context.CurrentSnapshot!).LexemeForm["en"].Should().Be("jog");
    }

    private async Task<Commit> Rename(Guid entryId, string headword)
    {
        return await DataModel.AddChange(ClientId, RenameChange(entryId, headword), Meta());
    }
}
