using LcmCrdt.Changes;
using LcmCrdt.Changes.Dynamic;
using LcmCrdt.Changes.Entries;
using MiniLcm.SyncHelpers;
using SIL.Harmony.Changes;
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

    [Fact]
    public async Task MovingASenseMovesTheComplexFormLinksToIt()
    {
        var complexForm = await fixture.Api.CreateEntry(new() { LexemeForm = { { "en", "coat rack" } } });
        var (oldEntry, sense) = await CreateEntryWithSense();
        var newEntry = await fixture.Api.CreateEntry(new() { LexemeForm = { { "en", "new entry" } } });
        var link = await fixture.Api.CreateComplexFormComponent(ComplexFormComponent.FromEntries(complexForm, oldEntry, sense.Id));

        await fixture.Api.MoveSense(newEntry.Id, sense.Id, new BetweenPosition(null, null), MoveKind.Reparent);

        // the link is replaced, see RefreshComplexFormComponentChange
        var movedLinkId = RefreshComplexFormComponentChange.MovedLinkId(link.Id, newEntry.Id);
        var actual = (await fixture.Api.GetEntry(complexForm.Id))!.Components.Should().ContainSingle().Subject;
        actual.Id.Should().Be(movedLinkId);
        actual.ComponentEntryId.Should().Be(newEntry.Id);
        actual.ComponentSenseId.Should().Be(sense.Id);
        (await fixture.Api.GetEntry(oldEntry.Id))!.ComplexForms.Should().BeEmpty();
        (await fixture.Api.GetEntry(newEntry.Id))!.ComplexForms.Should().ContainSingle().Which.Id.Should().Be(movedLinkId);
        (await fixture.DataModel.GetLatest<ComplexFormComponent>(link.Id))!.DeletedAt.Should().NotBeNull();
        (await fixture.DataModel.GetLatest<ComplexFormComponent>(movedLinkId))!.ComponentHeadword.Should().Be("new entry");
        await AssertSameAfterRegeneration(movedLinkId);
    }

    [Fact]
    public async Task ReplayingAnOldSyncFixUpAfterASenseMoveKeepsOneLink()
    {
        // Before reactions, a sync that saw a sense move recorded its own fix-up: an add of a link to the new entry,
        // then a delete of the old link. Replayed now, the reaction has already replaced the old link.
        var complexForm = await fixture.Api.CreateEntry(new() { LexemeForm = { { "en", "coat rack" } } });
        var (oldEntry, sense) = await CreateEntryWithSense();
        var newEntry = await fixture.Api.CreateEntry(new() { LexemeForm = { { "en", "new entry" } } });
        var link = await fixture.Api.CreateComplexFormComponent(ComplexFormComponent.FromEntries(complexForm, oldEntry, sense.Id));
        var clientId = Guid.NewGuid();

        await fixture.DataModel.AddChange(clientId, new MoveSenseToEntryChange(sense.Id, newEntry.Id, 1));
        var fixUpLinkId = Guid.NewGuid();
        await fixture.DataModel.AddChange(clientId, new AddEntryComponentChange(fixUpLinkId, link.Order, complexForm.Id, newEntry.Id, sense.Id));
        await fixture.DataModel.AddChange(clientId, new DeleteChange<ComplexFormComponent>(link.Id));

        var components = (await fixture.Api.GetEntry(complexForm.Id))!.Components;
        components.Should().ContainSingle().Which.ComponentEntryId.Should().Be(newEntry.Id);
        (await fixture.Api.GetEntry(newEntry.Id))!.ComplexForms.Should().ContainSingle();
        await AssertSameAfterRegeneration(components.Single().Id);
    }

    [Fact]
    public async Task MovingASenseIntoTheComplexFormThatUsesItDeletesTheLink()
    {
        var complexForm = await fixture.Api.CreateEntry(new() { LexemeForm = { { "en", "coat rack" } } });
        var (oldEntry, sense) = await CreateEntryWithSense();
        var link = await fixture.Api.CreateComplexFormComponent(ComplexFormComponent.FromEntries(complexForm, oldEntry, sense.Id));

        await fixture.Api.MoveSense(complexForm.Id, sense.Id, new BetweenPosition(null, null), MoveKind.Reparent);

        // a complex form can't use one of its own senses, which is what creating this link would throw for
        (await fixture.Api.GetEntry(complexForm.Id))!.Components.Should().BeEmpty();
        (await fixture.DataModel.GetLatest<ComplexFormComponent>(link.Id))!.DeletedAt.Should().NotBeNull();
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
