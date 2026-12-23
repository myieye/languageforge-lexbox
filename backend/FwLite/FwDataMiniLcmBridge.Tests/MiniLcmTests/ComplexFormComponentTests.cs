using FwDataMiniLcmBridge.Api;
using FwDataMiniLcmBridge.LcmUtils;
using FwDataMiniLcmBridge.Api;
using FwDataMiniLcmBridge.Tests.Fixtures;
using MiniLcm.Models;
using SIL.LCModel;
using SIL.LCModel.Infrastructure;

namespace FwDataMiniLcmBridge.Tests.MiniLcmTests;

[Collection(ProjectLoaderFixture.Name)]
public class ComplexFormComponentTests(ProjectLoaderFixture fixture): ComplexFormComponentTestsBase
{
    protected override Task<IMiniLcmApi> NewApi()
    {
        return Task.FromResult<IMiniLcmApi>(fixture.NewProjectApi("complex-form-component-test", "en", "en"));
    }

    // Nested complex form types only exist in FwData (CmPossibility.SubPossibilities); MiniLcm sees a flat list.
    private ILexEntryType CreateLcmComplexFormType(string name, ILexEntryType? parent = null)
    {
        var fwApi = (FwDataMiniLcmApi)BaseApi;
        ILexEntryType? type = null;
        UndoableUnitOfWorkHelper.DoUsingNewOrCurrentUOW("Create complex form type",
            "Remove complex form type",
            fwApi.Cache.ServiceLocator.ActionHandler,
            () =>
            {
                type = fwApi.Cache.ServiceLocator.GetInstance<ILexEntryTypeFactory>().Create(Guid.NewGuid());
                var siblings = parent?.SubPossibilitiesOS ?? fwApi.Cache.LangProject.LexDbOA.ComplexEntryTypesOA.PossibilitiesOS;
                siblings.Add(type);
                type.Name.set_String(fwApi.Cache.DefaultAnalWs, name);
            });
        return type!;
    }

    [Fact]
    public async Task DeleteComplexFormType_KeepsSubTypesInPlace()
    {
        var fwApi = (FwDataMiniLcmApi)BaseApi;
        var topLevel = fwApi.Cache.LangProject.LexDbOA.ComplexEntryTypesOA.PossibilitiesOS;
        var before = CreateLcmComplexFormType("before");
        var parent = CreateLcmComplexFormType("parent");
        var after = CreateLcmComplexFormType("after");
        var child1 = CreateLcmComplexFormType("child 1", parent);
        var child2 = CreateLcmComplexFormType("child 2", parent);
        var entry = await Api.CreateEntry(new Entry
        {
            LexemeForm = { { "en", "test" } },
            ComplexFormTypes = [(await Api.GetComplexFormType(child1.Guid))!]
        });

        await Api.DeleteComplexFormType(parent.Guid);

        (await Api.GetComplexFormType(parent.Guid)).Should().BeNull();
        topLevel.Select(t => t.Guid).Should().ContainInConsecutiveOrder(before.Guid, child1.Guid, child2.Guid, after.Guid);
        (await Api.GetEntry(entry.Id))!.ComplexFormTypes.Select(t => t.Id).Should().Equal(child1.Guid);
    }

    [Fact]
    public async Task DeleteComplexFormType_MovesSubTypesUpToGrandparent()
    {
        var grandparent = CreateLcmComplexFormType("grandparent");
        var parent = CreateLcmComplexFormType("parent", grandparent);
        var child = CreateLcmComplexFormType("child", parent);

        await Api.DeleteComplexFormType(parent.Guid);

        grandparent.SubPossibilitiesOS.Select(t => t.Guid).Should().Equal(child.Guid);
    }

    [Fact]
    public async Task DeleteComplexFormType_ParentThenSubType_DeletesBoth()
    {
        var parent = CreateLcmComplexFormType("parent");
        var child = CreateLcmComplexFormType("child", parent);

        await Api.DeleteComplexFormType(parent.Guid);
        await Api.DeleteComplexFormType(child.Guid);

        (await Api.GetComplexFormType(parent.Guid)).Should().BeNull();
        (await Api.GetComplexFormType(child.Guid)).Should().BeNull();
    }
}

/// <summary>
/// used to test the case where FwData has multiple ComplexFormEntryRefs in ILexEntry
/// </summary>
[Collection(ProjectLoaderFixture.Name)]
public class ComplexFormComponentTestsMultipleRefs(ProjectLoaderFixture fixture): ComplexFormComponentTestsBase
{
    protected override Task<IMiniLcmApi> NewApi()
    {
        return Task.FromResult<IMiniLcmApi>(fixture.NewProjectApi("complex-form-component-test-multipleRefs", "en", "en"));
    }

    public override async Task InitializeAsync()
    {
        await base.InitializeAsync();
        var fwDataApi = (FwDataMiniLcmApi)BaseApi;
        var complexFormEntry = fwDataApi.EntriesRepository.GetObject(_complexFormEntryId);
        await fwDataApi.Cache.DoUsingNewOrCurrentUOW("Add ComplexFormEntryRef",
            "Remove ComplexFormEntryRef",
            () =>
            {
                //the entry is not a complex form yet, so we need to add 2
                fwDataApi.AddComplexFormLexEntryRef(complexFormEntry);
                fwDataApi.AddComplexFormLexEntryRef(complexFormEntry);
                return ValueTask.CompletedTask;
            });
    }

    [Fact]
    public async Task DuplicateComplexFormComponents_AreNotDuplicated()
    {
        await AddDuplicateComponent();

        var entry = await Api.GetEntry(_complexFormEntryId);
        entry.Should().NotBeNull();
        entry.Components.Should().HaveCount(1);
        var component = await Api.GetEntry(_componentEntryId);
        component.Should().NotBeNull();
        component.ComplexForms.Should().HaveCount(1);
    }


    [Fact]
    public async Task DuplicateComplexFormComponents_BothAreRemoved()
    {
        await AddDuplicateComponent();

        var entry = await Api.GetEntry(_complexFormEntryId);
        await Api.DeleteComplexFormComponent(entry!.Components.Single());

        entry = await Api.GetEntry(_complexFormEntryId);
        entry.Should().NotBeNull();
        entry.Components.Should().BeEmpty();
    }

    private async Task AddDuplicateComponent()
    {
        var fwDataApi = (FwDataMiniLcmApi)BaseApi;
        var complexFormEntry = fwDataApi.EntriesRepository.GetObject(_complexFormEntryId);
        var componentEntry = fwDataApi.EntriesRepository.GetObject(_componentEntryId);
        await fwDataApi.Cache.DoUsingNewOrCurrentUOW("Add ComplexFormEntryRef",
            "Remove ComplexFormEntryRef",
            () =>
            {
                complexFormEntry.EntryRefsOS[0].ComponentLexemesRS.Add(componentEntry);
                complexFormEntry.EntryRefsOS[1].ComponentLexemesRS.Add(componentEntry);
                return ValueTask.CompletedTask;
            });
    }

    [Fact]
    public async Task DuplicateComplexFormTypes_AreNotDuplicated()
    {
        await AddDuplicateFormType();

        var entry = await Api.GetEntry(_complexFormEntryId);
        entry.Should().NotBeNull();
        entry.ComplexFormTypes.Should().HaveCount(1);
    }

    [Fact]
    public async Task DuplicateComplexFormTypes_BothAreRemoved()
    {
        await AddDuplicateFormType();

        var entry = await Api.GetEntry(_complexFormEntryId);
        await Api.RemoveComplexFormType(_complexFormEntryId, entry!.ComplexFormTypes.Single().Id);

        entry = await Api.GetEntry(_complexFormEntryId);
        entry.Should().NotBeNull();
        entry.ComplexFormTypes.Should().BeEmpty();
    }

    private async Task AddDuplicateFormType()
    {
        var fwDataApi = (FwDataMiniLcmApi)BaseApi;
        var complexFormEntry = fwDataApi.EntriesRepository.GetObject(_complexFormEntryId);
        var complexFormType = fwDataApi.ComplexFormTypesFlattened.First();
        await fwDataApi.Cache.DoUsingNewOrCurrentUOW("Add ComplexFormEntryRef",
            "Remove ComplexFormEntryRef",
            () =>
            {
                complexFormEntry.EntryRefsOS[0].ComplexEntryTypesRS.Add(complexFormType);
                complexFormEntry.EntryRefsOS[1].ComplexEntryTypesRS.Add(complexFormType);
                return ValueTask.CompletedTask;
            });
    }
}
