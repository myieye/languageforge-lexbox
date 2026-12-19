using LcmCrdt.Changes;
using LcmCrdt.Changes.Entries;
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
}
