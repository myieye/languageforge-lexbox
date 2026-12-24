using FwDataMiniLcmBridge.Api;
using FwDataMiniLcmBridge.Tests.Fixtures;
using MiniLcm.Models;
using SIL.LCModel;
using SIL.LCModel.Infrastructure;

namespace FwDataMiniLcmBridge.Tests.MiniLcmTests;

[Collection(ProjectLoaderFixture.Name)]
public class SenseTests(ProjectLoaderFixture fixture) : SenseTestsBase
{
    protected override Task<IMiniLcmApi> NewApi()
    {
        return Task.FromResult<IMiniLcmApi>(fixture.NewProjectApi("SenseTests", "en", "en"));
    }

    // Subsenses only exist in FwData; MiniLcm sees a flat list.
    private async Task<ILexEntry> CreateEntryWithSubsenses(Guid parentId, Guid[] subsenseIds, Guid afterId)
    {
        var entry = await Api.CreateEntry(new Entry
        {
            LexemeForm = { { "en", "entry" } },
            Senses =
            [
                new Sense { Id = parentId, Gloss = { { "en", "parent" } } },
                new Sense { Id = afterId, Gloss = { { "en", "after" } } }
            ]
        });
        var fwApi = (FwDataMiniLcmApi)BaseApi;
        var lexEntry = fwApi.EntriesRepository.GetObject(entry.Id);
        AddSubsenses(lexEntry.SensesOS[0], subsenseIds);
        return lexEntry;
    }

    private void AddSubsenses(ILexSense parent, params Guid[] subsenseIds)
    {
        var fwApi = (FwDataMiniLcmApi)BaseApi;
        UndoableUnitOfWorkHelper.DoUsingNewOrCurrentUOW("Add subsenses",
            "Remove subsenses",
            fwApi.Cache.ServiceLocator.ActionHandler,
            () =>
            {
                var factory = fwApi.Cache.ServiceLocator.GetInstance<ILexSenseFactory>();
                foreach (var id in subsenseIds) parent.SensesOS.Add(factory.Create(id));
            });
    }

    [Fact]
    public async Task DeleteSense_KeepsSubsensesInPlace()
    {
        Guid parentId = Guid.NewGuid(), child1Id = Guid.NewGuid(), child2Id = Guid.NewGuid(), afterId = Guid.NewGuid();
        var grandchildId = Guid.NewGuid();
        var lexEntry = await CreateEntryWithSubsenses(parentId, [child1Id, child2Id], afterId);
        AddSubsenses(lexEntry.SensesOS[0].SensesOS[0], grandchildId);

        await Api.DeleteSense(lexEntry.Guid, parentId);

        lexEntry.SensesOS.Select(s => s.Guid).Should().Equal(child1Id, child2Id, afterId);
        var entry = (await Api.GetEntry(lexEntry.Guid))!;
        entry.Senses.Select(s => s.Id).Should().Equal(child1Id, grandchildId, child2Id, afterId);
    }

    [Fact]
    public async Task DeleteSense_MovesSubsensesUpToGrandparent()
    {
        Guid grandparentId = Guid.NewGuid(), parentId = Guid.NewGuid(), childId = Guid.NewGuid(), siblingId = Guid.NewGuid();
        var lexEntry = await CreateEntryWithSubsenses(grandparentId, [parentId, siblingId], Guid.NewGuid());
        AddSubsenses(lexEntry.SensesOS[0].SensesOS[0], childId);

        await Api.DeleteSense(lexEntry.Guid, parentId);

        lexEntry.SensesOS[0].SensesOS.Select(s => s.Guid).Should().Equal(childId, siblingId);
    }

    [Fact]
    public async Task DeleteSense_ParentThenSubsense_DeletesBoth()
    {
        Guid parentId = Guid.NewGuid(), childId = Guid.NewGuid(), afterId = Guid.NewGuid();
        var lexEntry = await CreateEntryWithSubsenses(parentId, [childId], afterId);

        await Api.DeleteSense(lexEntry.Guid, parentId);
        await Api.DeleteSense(lexEntry.Guid, childId);

        lexEntry.AllSenses.Select(s => s.Guid).Should().Equal(afterId);
    }
}
