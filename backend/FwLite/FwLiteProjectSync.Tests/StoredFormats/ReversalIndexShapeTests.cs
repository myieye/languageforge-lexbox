using FwDataMiniLcmBridge.Api;
using FwLiteProjectSync.Tests.Fixtures;
using LcmCrdt;
using MiniLcm.Models;
using SIL.LCModel;
using SIL.LCModel.Infrastructure;

namespace FwLiteProjectSync.Tests.StoredFormats;

/// <summary>
/// Lab tests for the choice of stored formats (lab-notes/stored-formats): what FieldWorks knows about a reversal index
/// that a project doesn't have once the index is known only by the writing system of its entries.
/// </summary>
[Trait("Category", "Integration")]
public class ReversalIndexShapeTests : IAsyncLifetime
{
    private readonly SyncFixture _fixture = SyncFixture.Create("formats-" + Guid.NewGuid().ToString("N")[..8], nameof(ReversalIndexShapeTests));
    private CrdtMiniLcmApi CrdtApi => _fixture.CrdtApi;
    private FwDataMiniLcmApi FwDataApi => _fixture.FwDataApi;
    private LcmCache Cache => FwDataApi.Cache;

    public Task InitializeAsync() => _fixture.InitializeAsync();

    public async Task DisposeAsync()
    {
        _fixture.DeleteSyncSnapshot();
        await _fixture.DisposeAsync();
    }

    private void Edit(Action action) => UndoableUnitOfWorkHelper.DoUsingNewOrCurrentUOW("test", "undo test", Cache.ServiceLocator.ActionHandler, action);

    private IReversalIndex NewIndex(string writingSystem, string? name = null)
    {
        IReversalIndex index = null!;
        Edit(() =>
        {
            index = Cache.ServiceLocator.GetInstance<IReversalIndexFactory>().Create();
            Cache.LangProject.LexDbOA.ReversalIndexesOC.Add(index);
            index.WritingSystem = writingSystem;
            if (name is not null) index.Name.set_String(Cache.DefaultAnalWs, name);
        });
        return index;
    }

    [Fact]
    public async Task AnIndexWithoutEntries_AndTheNameOfAnIndex_AreNotInTheProject()
    {
        var index = NewIndex("en", "English, as the team calls it");
        index.Name.get_String(Cache.DefaultAnalWs).Text.Should().Be("English, as the team calls it");

        await _fixture.SyncService.Import(CrdtApi, FwDataApi);

        (await CrdtApi.GetReversalEntries().ToArrayAsync()).Should().BeEmpty("the index is known only through its entries");
        typeof(ReversalEntry).GetProperties().Select(p => p.Name).Should().NotContain(["IndexId", "IndexName"]);
    }

    [Fact]
    public async Task ThePartOfSpeechOfAReversalEntry_IsAnIdThatNothingInTheProjectExplains()
    {
        var index = NewIndex("en");
        IPartOfSpeech partOfSpeech = null!;
        IReversalIndexEntry entry = null!;
        Edit(() =>
        {
            index.PartsOfSpeechOA ??= Cache.ServiceLocator.GetInstance<ICmPossibilityListFactory>().Create();
            partOfSpeech = Cache.ServiceLocator.GetInstance<IPartOfSpeechFactory>().Create(Guid.NewGuid(), index.PartsOfSpeechOA);
            partOfSpeech.Name.set_String(Cache.DefaultAnalWs, "noun of the index");
            entry = Cache.ServiceLocator.GetInstance<IReversalIndexEntryFactory>().Create();
            index.EntriesOC.Add(entry);
            entry.ReversalForm.set_String(Cache.DefaultAnalWs, "fruit");
            entry.PartOfSpeechRA = partOfSpeech;
        });

        await _fixture.SyncService.Import(CrdtApi, FwDataApi);

        (await CrdtApi.GetReversalEntry(entry.Guid))!.PartOfSpeechId.Should().Be(partOfSpeech.Guid, "the id is kept");
        (await CrdtApi.GetPartsOfSpeech().ToArrayAsync()).Select(p => p.Id).Should().NotContain(partOfSpeech.Guid, "and its name is only in FieldWorks");
    }
}
