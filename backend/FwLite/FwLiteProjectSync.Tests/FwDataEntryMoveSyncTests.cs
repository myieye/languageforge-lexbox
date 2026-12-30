using FwLiteProjectSync.Tests.Fixtures;
using MiniLcm;
using MiniLcm.Models;
using SIL.LCModel;
using SIL.LCModel.Infrastructure;

namespace FwLiteProjectSync.Tests;

public class FwDataEntryMoveSyncTests(ExtraWritingSystemsSyncFixture fixture) : EntryMoveSyncTestsBase(fixture)
{
    protected override IMiniLcmApi GetApi(SyncFixture fixture)
    {
        return fixture.FwDataApi;
    }

    /// <summary>FW Lite only knows free translations, so one that is created again loses its type</summary>
    [Theory]
    [InlineData(0, 1, false)]
    [InlineData(1, 0, false)]
    [InlineData(0, 1, true)]
    [InlineData(1, 0, true)]
    public async Task AMovedTranslation_KeepsItsType(int from, int to, bool oldExampleIsDeleted)
    {
        var translation = NewTranslation("translation");
        ExampleSentence[] examples = from == 0 ? [NewExample("one", translation), NewExample("two")] : [NewExample("one"), NewExample("two", translation)];
        var entry = await CreateEntry("entry", NewSense("gloss", examples));
        var services = _fixture.FwDataApi.Cache.ServiceLocator;
        var literal = services.GetInstance<ICmPossibilityRepository>().GetObject(CmPossibilityTags.kguidTranLiteralTranslation);
        ICmTranslation Moved() => services.GetInstance<ICmTranslationRepository>().GetObject(translation.Id);
        UndoableUnitOfWorkHelper.DoUsingNewOrCurrentUOW("Change type", "Undo", services.ActionHandler, () => Moved().TypeRA = literal);

        var after = entry.Copy();
        (after.Senses[0].ExampleSentences[from].Translations, after.Senses[0].ExampleSentences[to].Translations) = ([], after.Senses[0].ExampleSentences[from].Translations);
        if (oldExampleIsDeleted) after.Senses[0].ExampleSentences.RemoveAt(from);
        await Sync(entry, after);

        Moved().Owner.Guid.Should().Be(examples[to].Id);
        Moved().TypeRA.Should().Be(literal);
    }
}
