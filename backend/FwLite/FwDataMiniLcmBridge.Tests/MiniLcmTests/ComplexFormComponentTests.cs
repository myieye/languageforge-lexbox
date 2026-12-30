using FwDataMiniLcmBridge.Api;
using FwDataMiniLcmBridge.LcmUtils;
using FwDataMiniLcmBridge.Tests.Fixtures;
using MiniLcm.Models;
using SIL.LCModel;

namespace FwDataMiniLcmBridge.Tests.MiniLcmTests;

[Collection(ProjectLoaderFixture.Name)]
public class ComplexFormComponentTests(ProjectLoaderFixture fixture): ComplexFormComponentTestsBase
{
    protected override Task<IMiniLcmApi> NewApi()
    {
        return Task.FromResult<IMiniLcmApi>(fixture.NewProjectApi("complex-form-component-test", "en", "en"));
    }

    private FwDataMiniLcmApi FwDataApi => (FwDataMiniLcmApi)BaseApi;

    private async Task<Entry> CreateEntryWithSense(string headword) => await Api.CreateEntry(new()
    {
        LexemeForm = { { "en", headword } },
        Senses = [new Sense { Gloss = { { "en", headword } } }]
    });

    [Theory]
    [InlineData(true, 0, 1, 2)]
    [InlineData(true, 1, 0, 2)]
    [InlineData(false, 0, 2, 1)]
    [InlineData(false, 1, 2, 0)]
    [InlineData(false, 2, 0, 1)]
    [InlineData(false, 2, 1, 0)]
    public async Task ALoopThroughASense_IsOnlyPossibleInSomeOrders(bool possible, params int[] order)
    {
        var a = await CreateEntryWithSense("a");
        var b = await CreateEntryWithSense("b");
        var c = await CreateEntryWithSense("c");
        ComplexFormComponent[] links =
        [
            ComplexFormComponent.FromEntries(a, b, b.Senses[0].Id),
            ComplexFormComponent.FromEntries(b, c),
            ComplexFormComponent.FromEntries(c, a)
        ];
        await FwDataApi.CreateComplexFormComponent(links[order[0]]);
        await FwDataApi.CreateComplexFormComponent(links[order[1]]);
        var last = links[order[2]];

        // liblcm itself decides the same
        var addDirectly = () => FwDataApi.Cache.DoUsingNewOrCurrentUOW("Add component", "Remove component", () =>
        {
            ICmObject target = last.ComponentSenseId is { } senseId
                ? FwDataApi.SenseRepository.GetObject(senseId)
                : FwDataApi.EntriesRepository.GetObject(last.ComponentEntryId);
            FwDataApi.EntriesRepository.GetObject(last.ComplexFormEntryId).AddComponent(target);
            return ValueTask.CompletedTask;
        }).AsTask();

        if (possible)
        {
            await FwDataApi.SubmitCreateComplexFormComponent(last);
            (await Api.GetEntry(last.ComplexFormEntryId))!.Components.Should().ContainSingle();
            await FwDataApi.DeleteComplexFormComponent(last);
            await addDirectly.Should().NotThrowAsync();
            return;
        }

        await FwDataApi.SubmitCreateComplexFormComponent(last);
        (await Api.GetEntry(last.ComplexFormEntryId))!.Components.Should().BeEmpty();
        await FwDataApi.Invoking(api => api.CreateComplexFormComponent(last)).Should().ThrowAsync<FluentValidation.ValidationException>();
        await addDirectly.Should().ThrowAsync<ArgumentException>();
    }

    [Fact]
    public async Task UpdateEntry_ThrowsWhenANewComponentIsAVariantOfTheEntry()
    {
        var main = await CreateEntryWithSense("main");
        var variant = await CreateEntryWithSense("variant");
        await FwDataApi.Cache.DoUsingNewOrCurrentUOW("Add variant", "Remove variant", () =>
        {
            FwDataApi.EntriesRepository.GetObject(variant.Id).MakeVariantOf(FwDataApi.EntriesRepository.GetObject(main.Id), null);
            return ValueTask.CompletedTask;
        });
        var after = main.Copy();
        after.Components.Add(ComplexFormComponent.FromEntries(main, variant));

        await Api.Invoking(api => api.UpdateEntry(main, after)).Should().ThrowAsync<FluentValidation.ValidationException>();

        (await Api.GetEntry(main.Id))!.Components.Should().BeEmpty();
    }

    [Fact]
    public async Task ReorderingAComponentInALoop_LeavesItInPlaceWhenLiblcmRefuses()
    {
        var a = await CreateEntryWithSense("a");
        var b = await CreateEntryWithSense("b");
        var c = await CreateEntryWithSense("c");
        var d = await CreateEntryWithSense("d");
        var bToC = ComplexFormComponent.FromEntries(b, c);
        var bToD = ComplexFormComponent.FromEntries(b, d);
        await FwDataApi.CreateComplexFormComponent(ComplexFormComponent.FromEntries(a, b, b.Senses[0].Id));
        await FwDataApi.CreateComplexFormComponent(bToC);
        await FwDataApi.CreateComplexFormComponent(bToD);
        await FwDataApi.CreateComplexFormComponent(ComplexFormComponent.FromEntries(c, a));

        await FwDataApi.SubmitMoveComplexFormComponent(bToC, new(bToD, null));

        (await Api.GetEntry(b.Id))!.Components.Select(l => l.ComponentEntryId).Should().Equal(c.Id, d.Id);
        await FwDataApi.CreateComplexFormComponent(bToC);

        var before = (await Api.GetEntry(b.Id))!;
        var after = before.Copy();
        after.Components.Reverse();
        after.LexemeForm["en"] = "changed";
        await Api.Invoking(api => api.UpdateEntry(before, after)).Should().ThrowAsync<FluentValidation.ValidationException>();
        (await Api.GetEntry(b.Id))!.LexemeForm["en"].Should().Be("b", "nothing is saved");
    }

    [Fact]
    public async Task UpdateEntry_ThrowsWhenTwoNewLinksLoopThroughAVariant()
    {
        var main = await CreateEntryWithSense("main");
        var variant = await CreateEntryWithSense("variant");
        var entry = await CreateEntryWithSense("entry");
        await FwDataApi.Cache.DoUsingNewOrCurrentUOW("Add variant", "Remove variant", () =>
        {
            FwDataApi.EntriesRepository.GetObject(variant.Id).MakeVariantOf(FwDataApi.EntriesRepository.GetObject(main.Id), null);
            return ValueTask.CompletedTask;
        });
        var after = entry.Copy();
        after.Components.Add(ComplexFormComponent.FromEntries(entry, variant));
        after.ComplexForms.Add(ComplexFormComponent.FromEntries(main, entry));

        await Api.Invoking(api => api.UpdateEntry(entry, after)).Should().ThrowAsync<FluentValidation.ValidationException>();

        (await Api.GetEntry(entry.Id))!.Components.Should().BeEmpty();
    }

    /// <summary>FLEx deletes such a reference too, when the user goes to another word</summary>
    [Theory]
    [InlineData("nothing", true, 0)]
    [InlineData("nothing", false, 0)]
    [InlineData("a component", true, 1)]
    [InlineData("another type", true, 1)]
    [InlineData("another type", false, 1)]
    [InlineData("a comment", true, 1)]
    [InlineData("a comment", false, 1)]
    [InlineData("a cleared comment", true, 0)]
    [InlineData("hidden", true, 1)]
    public async Task AComplexFormReference_GoesWhenNothingIsLeftOfIt(string left, bool typeLast, int references)
    {
        var fwApi = (FwDataMiniLcmApi)BaseApi;
        var type = await Api.CreateComplexFormType(new() { Id = Guid.NewGuid(), Name = new() { { "en", "type" } } });
        var other = await Api.CreateComplexFormType(new() { Id = Guid.NewGuid(), Name = new() { { "en", "other" } } });
        await fwApi.AddComplexFormType(_complexFormEntryId, type.Id);
        if (left == "another type") await fwApi.AddComplexFormType(_complexFormEntryId, other.Id);
        var component = await fwApi.CreateComplexFormComponent(ComplexFormComponent.FromEntries((await Api.GetEntry(_complexFormEntryId))!, (await Api.GetEntry(_componentEntryId))!));
        var entry = fwApi.EntriesRepository.GetObject(_complexFormEntryId);
        var reference = entry.EntryRefsOS.Single();
        fwApi.Do(() =>
        {
            if (left is "a comment" or "a cleared comment") reference.Summary.SetAnalysisDefaultWritingSystem("a comment");
            if (left == "a cleared comment") reference.Summary.SetAnalysisDefaultWritingSystem("");
            if (left == "hidden") reference.HideMinorEntry = 1;
        });

        if (!typeLast) await fwApi.RemoveComplexFormType(_complexFormEntryId, type.Id);
        if (left != "a component") await fwApi.DeleteComplexFormComponent(component);
        if (typeLast) await fwApi.RemoveComplexFormType(_complexFormEntryId, type.Id);

        entry.EntryRefsOS.Should().HaveCount(references);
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
