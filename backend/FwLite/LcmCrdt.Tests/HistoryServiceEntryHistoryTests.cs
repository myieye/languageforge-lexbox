using LcmCrdt.Changes;
using LcmCrdt.Changes.Entries;
using SIL.Harmony.Changes;
using SIL.Harmony.Core;

namespace LcmCrdt.Tests;

public class HistoryServiceEntryHistoryTests : HistoryServiceActivityTestsBase
{
    private async Task<IChange[]> Changes(Guid id) => [.. (await Service.GetHistory(id)).Select(h => h.change.Change)];

    [Fact]
    public async Task GetHistory_IncludesTheLinksAtEitherEnd()
    {
        var complexForm = await CreateEntry("blackbird");
        var component = await CreateEntry("bird");
        await AddComponent(complexForm, component);

        foreach (var entryId in new[] { complexForm, component })
        {
            var history = await Service.GetHistory(entryId);
            history.Select(h => h.change.Change.GetType()).Should().Equal(typeof(CreateEntryChange), typeof(AddEntryComponentChange));
            // Both ends read the same sentence: "blackbird Added component bird"
            history[1].Info.Entry!.Headword.Should().Be("blackbird");
            history[1].Info.Target!.Text.Should().Be("bird");
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task GetHistory_IncludesVariantLinksAtEitherEnd(bool ofASense)
    {
        var variant = await CreateEntry("colour");
        var main = await CreateEntry("color");
        var link = Guid.NewGuid();
        Guid? sense = ofASense ? await CreateSense(main, "hue", 1) : null;
        await DataModel.AddChange(ClientId, new AddVariantChange(link, variant, main, sense), Meta());
        await DataModel.AddChange(ClientId, new DeleteChange<Variant>(link), Meta());

        foreach (var entryId in new[] { variant, main })
        {
            var history = await Service.GetHistory(entryId);
            history.Select(h => h.change.Change.GetType())
                .Should().Equal(typeof(CreateEntryChange), typeof(AddVariantChange), typeof(DeleteChange<Variant>));
            history.Skip(1).Select(h => ((Variant)h.Entity!).MainEntryId).Should().Equal(main, main);
            history[1].Info.Entry!.Headword.Should().Be("colour");
            history[1].Info.Target!.Text.Should().Be("color");
        }
    }

    [Fact]
    public async Task GetHistory_KeepsRemovedLinks()
    {
        var complexForm = await CreateEntry("blackbird");
        var component = await CreateEntry("bird");
        var link = await AddComponent(complexForm, component);
        await DataModel.AddChange(ClientId, new DeleteChange<ComplexFormComponent>(link.Id), Meta());
        // Rebuilding keeps fewer snapshots
        await DataModel.RegenerateSnapshots();

        (await Changes(component)).Select(c => c.GetType())
            .Should().Equal(typeof(CreateEntryChange), typeof(AddEntryComponentChange), typeof(DeleteChange<ComplexFormComponent>));
    }

    [Fact]
    public async Task GetHistory_NamesALinkWhoseOtherEndIsGone()
    {
        var complexForm = await CreateEntry("blackbird");
        var component = await CreateEntry("bird");
        await AddComponent(complexForm, component);
        await DataModel.AddChange(ClientId, new DeleteChange<Entry>(component), Meta());

        // Deleting the entry deleted the link too, but nobody changed the link, so it has no row of its own
        var history = await Service.GetHistory(complexForm);
        history.Select(h => h.change.Change.GetType()).Should().Equal(typeof(CreateEntryChange), typeof(AddEntryComponentChange));
        history[1].Info.Target!.Text.Should().Be("bird");

        (await Changes(component)).Select(c => c.GetType())
            .Should().Equal(typeof(CreateEntryChange), typeof(AddEntryComponentChange), typeof(DeleteChange<Entry>));
    }

    [Fact]
    public async Task GetHistory_LeavesOutLinksBetweenOtherEntries()
    {
        var phrase = await CreateEntry("blackbird pie");
        var complexForm = await CreateEntry("blackbird");
        var component = await CreateEntry("bird");
        await AddComponent(complexForm, component);
        var other = await AddComponent(phrase, complexForm);

        (await Service.GetHistory(component)).Should().NotContain(h => h.EntityId == other.Id);
        (await Service.GetHistory(complexForm)).Should().Contain(h => h.EntityId == other.Id);
    }

    [Fact]
    public async Task GetHistory_OfASenseOrALink_HasOnlyItsOwnChanges()
    {
        var complexForm = await CreateEntry("blackbird");
        var component = await CreateEntry("bird");
        var sense = await CreateSense(component, "animal", 1);
        var link = ComplexFormComponent.FromEntries(new Entry { Id = complexForm }, new Entry { Id = component }, sense);
        await DataModel.AddChange(ClientId, new AddEntryComponentChange(link), Meta());

        (await Changes(sense)).Should().ContainSingle().Which.Should().BeOfType<CreateSenseChange>();
        (await Changes(link.Id)).Should().ContainSingle().Which.Should().BeOfType<AddEntryComponentChange>();
    }

    // Before, the side effect gave a row without a change, and reading that row threw
    [Fact]
    public async Task GetHistory_OfASenseDeletedWithItsEntry_ListsItsChanges()
    {
        var entry = await CreateEntry("bird");
        var sense = await CreateSense(entry, "animal", 1);
        await DataModel.AddChange(ClientId, new DeleteChange<Entry>(entry), Meta());

        (await Changes(sense)).Should().ContainSingle().Which.Should().BeOfType<CreateSenseChange>();
    }

    [Fact]
    public async Task GetHistory_OfABigCommit_ListsOnlyTheEntrysOwnChangesInOrder()
    {
        var entry = new Entry { Id = Guid.NewGuid(), LexemeForm = new() { ["en"] = "bird" } };
        List<IChange> changes = [new CreateEntryChange(entry)];
        for (var i = 0; i < 300; i++)
        {
            var complexForm = new Entry { Id = Guid.NewGuid(), LexemeForm = new() { ["en"] = $"bird {i}" } };
            changes.Add(new CreateEntryChange(complexForm));
            changes.Add(new AddEntryComponentChange(ComplexFormComponent.FromEntries(complexForm, entry)));
        }
        await DataModel.AddChanges(ClientId, changes, commitMetadata: Meta());

        var history = await Service.GetHistory(entry.Id);

        history.Should().HaveCount(301);
        history.Select(h => h.changeIndex).Should().BeInAscendingOrder();
        history.Skip(1).Should().OnlyContain(h => h.change.Change is AddEntryComponentChange);
    }

    [Fact]
    public async Task ProjectActivity_FiltersAndPaging_GiveEveryCommitOnce()
    {
        for (var i = 0; i < 5; i++)
        {
            await CreateEntry($"word {i}");
            await AddNewPublicationCommit(Meta(), $"book {i}");
            await AddEntryCommit(new CommitMetadata { AuthorName = "B", AuthorId = "b" }, $"other {i}");
        }
        var query = new ActivityQuery(AuthorFilterKeys: ["a"], ChangeTypeKeys: ["CreateEntryChange"]);

        var all = await Service.ProjectActivity(0, 100, query);
        List<Guid> paged = [];
        for (var skip = 0; skip < 6; skip += 2)
            paged.AddRange((await Service.ProjectActivity(skip, 2, query)).Select(a => a.CommitId));

        all.Should().HaveCount(5);
        paged.Should().Equal(all.Select(a => a.CommitId));
    }
}
