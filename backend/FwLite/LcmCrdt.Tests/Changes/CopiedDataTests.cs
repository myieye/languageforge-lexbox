using LcmCrdt.Changes;
using LcmCrdt.Changes.Dynamic;
using LcmCrdt.Changes.Entries;
using MiniLcm.SyncHelpers;
using SIL.Harmony.Changes;
using SystemTextJsonPatch;
using ComplexFormType = MiniLcm.Models.ComplexFormType;

namespace LcmCrdt.Tests.Changes;

/// <summary>
/// Data copied from one entity onto another must match its source: a change that copies reads the source as it is
/// when the change applies, and a reaction updates the copies when the source changes. See backend/FwLite/AGENTS.md.
/// </summary>
public class CopiedDataTests(MiniLcmApiFixture fixture) : IClassFixture<MiniLcmApiFixture>
{
    private async Task<(Entry entry, Sense sense)> CreateEntryWithSense()
    {
        var entry = await fixture.Api.CreateEntry(new()
        {
            LexemeForm = { { "en", "entry" } },
            Senses = [new() { Gloss = { { "en", "sense" } } }],
        });
        return (entry, entry.Senses.Single());
    }

    private async Task<SemanticDomain> CreateSemanticDomain(string name)
    {
        return await fixture.Api.CreateSemanticDomain(new()
        {
            Id = Guid.NewGuid(), Name = { { "en", name } }, Code = name,
        });
    }

    [Fact]
    public async Task AddingASemanticDomainCopiesItsCurrentState()
    {
        var (entry, sense) = await CreateEntryWithSense();
        var semanticDomain = await CreateSemanticDomain("old");
        var authorsCopy = semanticDomain.Copy();
        await fixture.Api.UpdateSemanticDomain(semanticDomain.Id,
            new UpdateObjectInput<SemanticDomain>().Set(sd => sd.Name["en"], "new"));

        await fixture.DataModel.AddChange(Guid.NewGuid(), new AddSemanticDomainChange(authorsCopy, sense.Id));

        var actual = await fixture.Api.GetSense(entry.Id, sense.Id);
        actual!.SemanticDomains.Should().ContainSingle().Which.Name["en"].Should().Be("new");
    }

    [Fact]
    public async Task CreatingASenseCopiesItsSemanticDomainsCurrentState()
    {
        var entry = await fixture.Api.CreateEntry(new() { LexemeForm = { { "en", "entry" } } });
        var semanticDomain = await CreateSemanticDomain("old");
        var authorsCopy = semanticDomain.Copy();
        await fixture.Api.UpdateSemanticDomain(semanticDomain.Id,
            new UpdateObjectInput<SemanticDomain>().Set(sd => sd.Name["en"], "new"));
        var sense = new Sense { Id = Guid.NewGuid(), SemanticDomains = [authorsCopy] };

        await fixture.DataModel.AddChange(Guid.NewGuid(), new CreateSenseChange(sense, entry.Id));

        var actual = await fixture.Api.GetSense(entry.Id, sense.Id);
        actual!.SemanticDomains.Should().ContainSingle().Which.Name["en"].Should().Be("new");
    }

    [Fact]
    public async Task AddingAPublicationCopiesItsCurrentState()
    {
        var entry = await fixture.Api.CreateEntry(new() { LexemeForm = { { "en", "entry" } } });
        var publication = await fixture.Api.CreatePublication(new() { Id = Guid.NewGuid(), Name = { { "en", "old" } } });
        var authorsCopy = publication.Copy();
        await fixture.Api.UpdatePublication(publication.Id,
            new UpdateObjectInput<Publication>().Set(p => p.Name["en"], "new"));

        await fixture.DataModel.AddChange(Guid.NewGuid(), new AddPublicationChange(entry.Id, authorsCopy));

        var actual = await fixture.Api.GetEntry(entry.Id);
        actual!.PublishIn.Should().ContainSingle(p => p.Id == publication.Id).Which.Name["en"].Should().Be("new");
    }

    [Fact]
    public async Task AddingAComplexFormTypeCopiesItsCurrentState()
    {
        var entry = await fixture.Api.CreateEntry(new() { LexemeForm = { { "en", "entry" } } });
        var complexFormType = await fixture.Api.CreateComplexFormType(new() { Id = Guid.NewGuid(), Name = new() { { "en", "old" } } });
        var authorsCopy = complexFormType.Copy();
        await fixture.Api.UpdateComplexFormType(complexFormType.Id,
            new UpdateObjectInput<ComplexFormType>().Set(t => t.Name["en"], "new"));

        await fixture.DataModel.AddChange(Guid.NewGuid(), new AddComplexFormTypeChange(entry.Id, authorsCopy));

        var actual = await fixture.Api.GetEntry(entry.Id);
        actual!.ComplexFormTypes.Should().ContainSingle().Which.Name["en"].Should().Be("new");
    }

    [Fact]
    public async Task DeletingAComplexFormTypeRemovesItFromEntries()
    {
        var complexFormType = await fixture.Api.CreateComplexFormType(new() { Id = Guid.NewGuid(), Name = new() { { "en", "type" } } });
        var entry = await fixture.Api.CreateEntry(new() { LexemeForm = { { "en", "entry" } }, ComplexFormTypes = [complexFormType] });

        await fixture.Api.DeleteComplexFormType(complexFormType.Id);

        var actual = await fixture.Api.GetEntry(entry.Id);
        actual!.ComplexFormTypes.Should().BeEmpty();
    }

    [Fact]
    public async Task RenamingASemanticDomainUpdatesTheSensesThatUseIt()
    {
        var semanticDomain = await CreateSemanticDomain("old");
        var (entry, sense) = await CreateEntryWithSense();
        await fixture.Api.AddSemanticDomainToSense(sense.Id, semanticDomain);

        await fixture.Api.UpdateSemanticDomain(semanticDomain.Id,
            new UpdateObjectInput<SemanticDomain>().Set(sd => sd.Name["en"], "new"));

        var actual = await fixture.Api.GetSense(entry.Id, sense.Id);
        actual!.SemanticDomains.Should().ContainSingle().Which.Name["en"].Should().Be("new");
        await AssertSameAfterRegeneration(sense.Id);
    }

    [Fact]
    public async Task RenamingAPartOfSpeechUpdatesTheSensesCopy()
    {
        var partOfSpeech = await fixture.Api.CreatePartOfSpeech(new() { Id = Guid.NewGuid(), Name = { { "en", "old" } } });
        var (_, sense) = await CreateEntryWithSense();
        await fixture.DataModel.AddChange(Guid.NewGuid(), new SetPartOfSpeechChange(sense.Id, partOfSpeech.Id));

        await fixture.Api.UpdatePartOfSpeech(partOfSpeech.Id,
            new UpdateObjectInput<PartOfSpeech>().Set(p => p.Name["en"], "new"));

        // reads join the part of speech, so the copy only shows in the snapshot, which history reads
        var snapshot = await fixture.DataModel.GetLatest<Sense>(sense.Id);
        snapshot!.PartOfSpeech!.Name["en"].Should().Be("new");
        await AssertSameAfterRegeneration(sense.Id);
    }

    [Fact]
    public async Task RenamingAPublicationUpdatesTheEntriesInIt()
    {
        var publication = await fixture.Api.CreatePublication(new() { Id = Guid.NewGuid(), Name = { { "en", "old" } } });
        var entry = await fixture.Api.CreateEntry(new() { LexemeForm = { { "en", "entry" } }, PublishIn = [publication] });

        await fixture.Api.UpdatePublication(publication.Id,
            new UpdateObjectInput<Publication>().Set(p => p.Name["en"], "new"));

        var actual = await fixture.Api.GetEntry(entry.Id);
        actual!.PublishIn.Should().ContainSingle(p => p.Id == publication.Id).Which.Name["en"].Should().Be("new");
        await AssertSameAfterRegeneration(entry.Id);
    }

    [Fact]
    public async Task RenamingAComplexFormTypeUpdatesTheEntriesOfThatType()
    {
        var complexFormType = await fixture.Api.CreateComplexFormType(new() { Id = Guid.NewGuid(), Name = new() { { "en", "old" } } });
        var entry = await fixture.Api.CreateEntry(new() { LexemeForm = { { "en", "entry" } }, ComplexFormTypes = [complexFormType] });

        await fixture.Api.UpdateComplexFormType(complexFormType.Id,
            new UpdateObjectInput<ComplexFormType>().Set(t => t.Name["en"], "new"));

        var actual = await fixture.Api.GetEntry(entry.Id);
        actual!.ComplexFormTypes.Should().ContainSingle().Which.Name["en"].Should().Be("new");
        await AssertSameAfterRegeneration(entry.Id);
    }

    [Fact]
    public async Task EditingAnEntryUpdatesTheHeadwordsItsComplexFormLinksCopy()
    {
        var complexForm = await fixture.Api.CreateEntry(new() { LexemeForm = { { "en", "coat rack" } } });
        var component = await fixture.Api.CreateEntry(new() { LexemeForm = { { "en", "coat" } } });
        var link = await fixture.Api.CreateComplexFormComponent(ComplexFormComponent.FromEntries(complexForm, component));

        await fixture.Api.UpdateEntry(component.Id, new UpdateObjectInput<Entry>().Set(e => e.LexemeForm["en"], "jacket"));
        await fixture.Api.UpdateEntry(complexForm.Id, new UpdateObjectInput<Entry>().Set(e => e.LexemeForm["en"], "jacket rack"));

        // reads compute headwords live, so the copies only show in the snapshot, which history reads
        var snapshot = await fixture.DataModel.GetLatest<ComplexFormComponent>(link.Id);
        snapshot!.ComponentHeadword.Should().Be("jacket");
        snapshot.ComplexFormHeadword.Should().Be("jacket rack");
        await AssertSameAfterRegeneration(link.Id);
    }

    /// <summary>a deleted object keeps its copies as they were, and a restore only clears the deletion</summary>
    [Fact]
    public async Task ARestoredEntryAndItsSensesHaveTheCurrentNames()
    {
        var semanticDomain = await CreateSemanticDomain("old");
        var partOfSpeech = await fixture.Api.CreatePartOfSpeech(new() { Id = Guid.NewGuid(), Name = { { "en", "old" } } });
        var publication = await fixture.Api.CreatePublication(new() { Id = Guid.NewGuid(), Name = { { "en", "old" } } });
        var complexFormType = await fixture.Api.CreateComplexFormType(new() { Id = Guid.NewGuid(), Name = new() { { "en", "old" } } });
        var (entry, sense) = await CreateEntryWithSense();
        await fixture.Api.AddSemanticDomainToSense(sense.Id, semanticDomain);
        await fixture.Api.SetSensePartOfSpeech(sense.Id, partOfSpeech.Id);
        await fixture.Api.AddPublication(entry.Id, publication.Id);
        await fixture.Api.AddComplexFormType(entry.Id, complexFormType.Id);
        await fixture.Api.DeleteEntry(entry.Id);

        await fixture.Api.UpdateSemanticDomain(semanticDomain.Id, new UpdateObjectInput<SemanticDomain>().Set(d => d.Name["en"], "new"));
        await fixture.Api.UpdatePartOfSpeech(partOfSpeech.Id, new UpdateObjectInput<PartOfSpeech>().Set(p => p.Name["en"], "new"));
        await fixture.Api.UpdatePublication(publication.Id, new UpdateObjectInput<Publication>().Set(p => p.Name["en"], "new"));
        await fixture.Api.UpdateComplexFormType(complexFormType.Id, new UpdateObjectInput<ComplexFormType>().Set(t => t.Name["en"], "new"));
        await fixture.DataModel.AddChanges(Guid.NewGuid(),
        [
            new JsonPatchChange<Entry>(entry.Id, new JsonPatchDocument<Entry>().Replace(e => e.DeletedAt, null)),
            new JsonPatchChange<Sense>(sense.Id, new JsonPatchDocument<Sense>().Replace(s => s.DeletedAt, null)),
        ]);

        var restored = await fixture.DataModel.GetLatest<Entry>(entry.Id);
        restored!.DeletedAt.Should().BeNull();
        restored.PublishIn.Should().ContainSingle(p => p.Id == publication.Id).Which.Name["en"].Should().Be("new");
        restored.ComplexFormTypes.Should().ContainSingle().Which.Name["en"].Should().Be("new");
        var restoredSense = await fixture.DataModel.GetLatest<Sense>(sense.Id);
        restoredSense!.DeletedAt.Should().BeNull();
        restoredSense.SemanticDomains.Should().ContainSingle().Which.Name["en"].Should().Be("new");
        restoredSense.PartOfSpeech!.Name["en"].Should().Be("new");
        await AssertSameAfterRegeneration(entry.Id);
        await AssertSameAfterRegeneration(sense.Id);
    }

    [Fact]
    public async Task MovingASenseMovesTheComplexFormLinksToIt()
    {
        var complexForm = await fixture.Api.CreateEntry(new() { LexemeForm = { { "en", "coat rack" } } });
        var (oldEntry, sense) = await CreateEntryWithSense();
        var newEntry = await fixture.Api.CreateEntry(new() { LexemeForm = { { "en", "new entry" } } });
        var link = await fixture.Api.CreateComplexFormComponent(ComplexFormComponent.FromEntries(complexForm, oldEntry, sense.Id));

        await fixture.Api.MoveSense(newEntry.Id, sense.Id, new BetweenPosition(null, null), MoveKind.Reparent);

        var actual = (await fixture.Api.GetEntry(complexForm.Id))!.Components.Should().ContainSingle().Subject;
        actual.Id.Should().Be(link.Id, "whoever deletes or reorders the link later means this one");
        actual.ComponentEntryId.Should().Be(newEntry.Id);
        actual.ComponentSenseId.Should().Be(sense.Id);
        (await fixture.Api.GetEntry(oldEntry.Id))!.ComplexForms.Should().BeEmpty();
        (await fixture.Api.GetEntry(newEntry.Id))!.ComplexForms.Should().ContainSingle().Which.Id.Should().Be(link.Id);
        (await fixture.DataModel.GetLatest<ComplexFormComponent>(link.Id))!.ComponentHeadword.Should().Be("new entry");
        await AssertSameAfterRegeneration(link.Id);
    }

    /// <summary>
    /// Before links followed their sense, a sync that saw a sense move recorded its own fix-up: an add of a link to the
    /// new entry and a delete of the old link, in either order. People then went on working with the new link.
    /// </summary>
    [Theory]
    [InlineData("move, add new, delete old", true)]
    [InlineData("move, delete old, add new", true)]
    [InlineData("move, add new, delete old, delete new", false)]
    [InlineData("move, delete old, add new, delete new", false)]
    [InlineData("move, delete old", false)]
    [InlineData("delete old, move", false)]
    // both links were made for the word the sense was in, so the late one is a duplicate, as it is without a move
    [InlineData("move, add late", true)]
    [InlineData("move, add late, delete old", false)]
    [InlineData("move, delete old, add late", true)]
    // the sense moved once more before the sync's fix-up for the first move arrived
    [InlineData("move, move on, add new, delete old", true)]
    [InlineData("move, move on, add new, delete old, delete new", false)]
    [InlineData("move, add late, delete old, delete late", false)]
    [InlineData("move, add late, add new, delete old", true)]
    [InlineData("move, add late, add new, delete old, delete late", true)]
    [InlineData("move, add late, add new, delete old, delete late, delete new", false)]
    public async Task ALinkSurvivesAnOldSyncFixUpAndStaysDeletedAfterADelete(string history, bool linked)
    {
        var complexForm = await fixture.Api.CreateEntry(new() { LexemeForm = { { "en", "coat rack" } } });
        var (oldEntry, sense) = await CreateEntryWithSense();
        var newEntry = await fixture.Api.CreateEntry(new() { LexemeForm = { { "en", "new entry" } } });
        var link = await fixture.Api.CreateComplexFormComponent(ComplexFormComponent.FromEntries(complexForm, oldEntry, sense.Id));
        var thirdEntry = await fixture.Api.CreateEntry(new() { LexemeForm = { { "en", "third entry" } } });
        var moveOnTo = newEntry;
        Guid newLink = Guid.NewGuid(), lateLink = Guid.NewGuid();
        var clientId = Guid.NewGuid();

        foreach (var step in history.Split(", "))
        {
            await fixture.DataModel.AddChange(clientId, step switch
            {
                "move" => new MoveSenseToEntryChange(sense.Id, newEntry.Id, 1),
                "move on" => new MoveSenseToEntryChange(sense.Id, (moveOnTo = thirdEntry).Id, 1),
                "add new" => new AddEntryComponentChange(newLink, link.Order, complexForm.Id, newEntry.Id, sense.Id),
                // by someone who didn't know about the move
                "add late" => new AddEntryComponentChange(lateLink, link.Order, complexForm.Id, oldEntry.Id, sense.Id),
                "delete old" => new DeleteChange<ComplexFormComponent>(link.Id),
                "delete new" => new DeleteChange<ComplexFormComponent>(newLink),
                "delete late" => new DeleteChange<ComplexFormComponent>(lateLink),
                _ => throw new ArgumentOutOfRangeException(nameof(history), step, null),
            });
        }

        await AssertLinked();
        await fixture.DataModel.RegenerateSnapshots();
        await AssertLinked();

        async Task AssertLinked()
        {
            var components = (await fixture.Api.GetEntry(complexForm.Id))!.Components;
            components.Should().HaveCount(linked ? 1 : 0);
            components.Should().OnlyContain(c => c.ComponentEntryId == moveOnTo.Id && c.ComponentSenseId == sense.Id);
            (await fixture.Api.GetEntry(oldEntry.Id))!.ComplexForms.Should().BeEmpty();
        }
    }

    [Fact]
    public async Task ADescriptionStaysOffSensesAndEditingItLeavesThemAlone()
    {
        var domain = await fixture.Api.CreateSemanticDomain(new()
        {
            Id = Guid.NewGuid(), Name = { { "en", "old" } }, Code = "1", Description = { { "en", new RichString("a long text", "en") } },
        });
        var (entry, sense) = await CreateEntryWithSense();
        await fixture.Api.AddSemanticDomainToSense(sense.Id, domain);
        var before = await fixture.DataModel.GetLatestSnapshotByObjectId(sense.Id);

        await fixture.Api.UpdateSemanticDomain(domain.Id,
            new UpdateObjectInput<SemanticDomain>().Set(sd => sd.Description["en"], new RichString("another long text", "en")));

        (await fixture.DataModel.GetLatestSnapshotByObjectId(sense.Id)).Id.Should().Be(before.Id, "the sense didn't change");

        await fixture.Api.UpdateSemanticDomain(domain.Id, new UpdateObjectInput<SemanticDomain>().Set(sd => sd.Name["en"], "new"));

        var copy = (await fixture.Api.GetSense(entry.Id, sense.Id))!.SemanticDomains.Should().ContainSingle().Subject;
        copy.Name["en"].Should().Be("new");
        copy.Description.Should().BeEmpty();
        await AssertSameAfterRegeneration(sense.Id);
    }

    [Fact]
    public async Task MovingASenseIntoTheComplexFormThatUsesItAndOutAgainKeepsTheLink()
    {
        var complexForm = await fixture.Api.CreateEntry(new() { LexemeForm = { { "en", "coat rack" } } });
        var (oldEntry, sense) = await CreateEntryWithSense();
        var link = await fixture.Api.CreateComplexFormComponent(ComplexFormComponent.FromEntries(complexForm, oldEntry, sense.Id));

        await fixture.Api.MoveSense(complexForm.Id, sense.Id, new BetweenPosition(null, null), MoveKind.Reparent);

        // as in FieldWorks, which refuses to add such a link, but keeps it. It isn't shown
        (await fixture.Api.GetEntry(complexForm.Id))!.Components.Should().BeEmpty();
        (await fixture.DataModel.GetLatest<ComplexFormComponent>(link.Id))!.DeletedAt.Should().BeNull();
        await fixture.Api.DeleteEntry(oldEntry.Id);
        var newEntry = await fixture.Api.CreateEntry(new() { LexemeForm = { { "en", "new entry" } } });
        await fixture.Api.MoveSense(newEntry.Id, sense.Id, new BetweenPosition(null, null), MoveKind.Reparent);

        var actual = (await fixture.Api.GetEntry(complexForm.Id))!.Components.Should().ContainSingle().Subject;
        (actual.Id, actual.ComponentEntryId).Should().Be((link.Id, newEntry.Id));
        await AssertSameAfterRegeneration(link.Id);
    }

    /// <summary>a full replay derives the same state as the incremental one: dynamic changes are replayed, not stored</summary>
    private async Task AssertSameAfterRegeneration(Guid entityId)
    {
        var before = await fixture.DataModel.GetLatestSnapshotByObjectId(entityId);
        await fixture.DataModel.RegenerateSnapshots();
        var after = await fixture.DataModel.GetLatestSnapshotByObjectId(entityId);
        after.Entity.DbObject.Should().BeEquivalentTo(before.Entity.DbObject);
        after.CommitId.Should().Be(before.CommitId);
    }
}
