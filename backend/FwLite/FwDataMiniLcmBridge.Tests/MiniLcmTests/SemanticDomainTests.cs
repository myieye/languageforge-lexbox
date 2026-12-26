using FwDataMiniLcmBridge.Api;
using FwDataMiniLcmBridge.Tests.Fixtures;
using MiniLcm.Models;
using SIL.LCModel;
using SIL.LCModel.Infrastructure;

namespace FwDataMiniLcmBridge.Tests.MiniLcmTests;

[Collection(ProjectLoaderFixture.Name)]
public class SemanticDomainTests(ProjectLoaderFixture fixture) : SemanticDomainTestsBase
{
    protected override Task<IMiniLcmApi> NewApi()
    {
        return Task.FromResult<IMiniLcmApi>(fixture.NewProjectApi("semantic-domain-test", "en", "en"));
    }

    // Nested semantic domains only exist in FwData (CmPossibility.SubPossibilities); MiniLcm sees a flat list.
    private ICmSemanticDomain CreateLcmSemanticDomain(string code, ICmSemanticDomain? parent = null)
    {
        var fwApi = (FwDataMiniLcmApi)BaseApi;
        ICmSemanticDomain? domain = null;
        UndoableUnitOfWorkHelper.DoUsingNewOrCurrentUOW("Create semantic domain",
            "Remove semantic domain",
            fwApi.Cache.ServiceLocator.ActionHandler,
            () =>
            {
                var factory = fwApi.Cache.ServiceLocator.GetInstance<ICmSemanticDomainFactory>();
                domain = parent is null
                    ? factory.Create(Guid.NewGuid(), fwApi.Cache.LangProject.SemanticDomainListOA)
                    : factory.Create(Guid.NewGuid(), parent);
                domain.Name.set_String(fwApi.Cache.DefaultAnalWs, $"domain {code}");
                domain.Abbreviation.set_String(fwApi.Cache.DefaultAnalWs, code);
            });
        return domain!;
    }

    [Fact]
    public async Task DeleteSemanticDomain_KeepsSubDomainsInPlace()
    {
        var fwApi = (FwDataMiniLcmApi)BaseApi;
        var topLevel = fwApi.Cache.LangProject.SemanticDomainListOA.PossibilitiesOS;
        var before = CreateLcmSemanticDomain("97");
        var parent = CreateLcmSemanticDomain("98");
        var after = CreateLcmSemanticDomain("99");
        var child1 = CreateLcmSemanticDomain("98.1", parent);
        var child2 = CreateLcmSemanticDomain("98.2", parent);
        var grandchild = CreateLcmSemanticDomain("98.1.1", child1);
        var entry = await Api.CreateEntry(new Entry
        {
            LexemeForm = { { "en", "test" } },
            Senses =
            [
                new Sense
                {
                    Gloss = { { "en", "test gloss" } },
                    SemanticDomains = [(await Api.GetSemanticDomain(parent.Guid))!, (await Api.GetSemanticDomain(child1.Guid))!]
                }
            ]
        });

        await Api.DeleteSemanticDomain(parent.Guid);

        (await Api.GetSemanticDomain(parent.Guid)).Should().BeNull();
        topLevel.Select(d => d.Guid).Should().ContainInConsecutiveOrder(before.Guid, child1.Guid, child2.Guid, after.Guid);
        child1.SubPossibilitiesOS.Select(d => d.Guid).Should().Equal(grandchild.Guid);
        (await Api.GetSemanticDomain(child1.Guid))!.Code.Should().Be("98.1");
        var sense = (await Api.GetEntry(entry.Id))!.Senses.Single();
        sense.SemanticDomains.Select(d => d.Id).Should().Equal(child1.Guid);
    }

    [Fact]
    public async Task DeleteSemanticDomain_MovesSubDomainsUpToGrandparent()
    {
        var grandparent = CreateLcmSemanticDomain("98");
        var parent = CreateLcmSemanticDomain("98.1", grandparent);
        var child = CreateLcmSemanticDomain("98.1.1", parent);

        await Api.DeleteSemanticDomain(parent.Guid);

        (await Api.GetSemanticDomain(child.Guid)).Should().NotBeNull();
        grandparent.SubPossibilitiesOS.Select(d => d.Guid).Should().Equal(child.Guid);
    }

    [Fact]
    public async Task DeleteSemanticDomain_ParentThenSubDomain_DeletesBoth()
    {
        var parent = CreateLcmSemanticDomain("98");
        var child = CreateLcmSemanticDomain("98.1", parent);

        await Api.DeleteSemanticDomain(parent.Guid);
        await Api.DeleteSemanticDomain(child.Guid);

        (await Api.GetSemanticDomain(parent.Guid)).Should().BeNull();
        (await Api.GetSemanticDomain(child.Guid)).Should().BeNull();
    }
}
