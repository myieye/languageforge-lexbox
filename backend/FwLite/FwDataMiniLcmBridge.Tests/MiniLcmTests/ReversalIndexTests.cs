using FwDataMiniLcmBridge.Api;
using FwDataMiniLcmBridge.Tests.Fixtures;
using MiniLcm.Models;
using SIL.LCModel;
using SIL.LCModel.Infrastructure;

namespace FwDataMiniLcmBridge.Tests.MiniLcmTests;

[Collection(ProjectLoaderFixture.Name)]
public class ReversalIndexTests(ProjectLoaderFixture fixture) : ReversalIndexTestsBase
{
    private LcmCache Cache => ((FwDataMiniLcmApi)BaseApi).Cache;

    protected override Task<IMiniLcmApi> NewApi()
    {
        return Task.FromResult<IMiniLcmApi>(fixture.NewProjectApi("reversal-index-test", "en", "en"));
    }

    private void Edit(Action action)
    {
        UndoableUnitOfWorkHelper.DoUsingNewOrCurrentUOW("test", "undo test", Cache.ServiceLocator.ActionHandler, action);
    }

    private IReversalIndex NewIndex(string writingSystem)
    {
        var index = Cache.ServiceLocator.GetInstance<IReversalIndexFactory>().Create();
        Cache.LangProject.LexDbOA.ReversalIndexesOC.Add(index);
        index.WritingSystem = writingSystem;
        return index;
    }

    protected override Task<Guid> CreateReversalEntry(string index, MultiString form, Guid? parentId = null, params Guid[] senseIds)
    {
        IReversalIndexEntry entry = null!;
        Edit(() =>
        {
            entry = Cache.ServiceLocator.GetInstance<IReversalIndexEntryFactory>().Create();
            if (parentId is not null)
                Cache.ServiceLocator.GetInstance<IReversalIndexEntryRepository>().GetObject(parentId.Value).SubentriesOS.Add(entry);
            else
                (Cache.LangProject.LexDbOA.ReversalIndexesOC.FirstOrDefault(i => i.WritingSystem == index) ?? NewIndex(index)).EntriesOC.Add(entry);
            foreach (var (code, text) in form.Values)
            {
                Cache.ServiceLocator.WritingSystemManager.GetOrSet(code.Code, out var ws);
                entry.ReversalForm.set_String(ws.Handle, text);
            }
            foreach (var senseId in senseIds) entry.SensesRS.Add(Cache.ServiceLocator.GetInstance<ILexSenseRepository>().GetObject(senseId));
        });
        return Task.FromResult(entry.Guid);
    }

    /// <summary>FieldWorks makes an index for each analysis language, which often stays empty</summary>
    [Fact]
    public async Task AnEmptyOrDamagedIndexIsLeftOut()
    {
        Edit(() =>
        {
            NewIndex("fr");
            var damaged = NewIndex("not a code!");
            damaged.EntriesOC.Add(Cache.ServiceLocator.GetInstance<IReversalIndexEntryFactory>().Create());
        });
        await CreateReversalEntry("es", new MultiString { { "es", "fruta" } });

        (await Api.GetReversalIndexes()).Should().Equal(new ReversalIndex("es", 1));
    }

    [Fact]
    public async Task TwoIndexesWithTheSameWritingSystemAreOne()
    {
        await CreateReversalEntry("es", new MultiString { { "es", "a" } });
        Edit(() =>
        {
            var entry = Cache.ServiceLocator.GetInstance<IReversalIndexEntryFactory>().Create();
            NewIndex("es").EntriesOC.Add(entry);
        });

        (await Api.GetReversalIndexes()).Should().Equal(new ReversalIndex("es", 2));
        (await Api.FindReversalEntries("es")).Should().HaveCount(2);
    }
}
