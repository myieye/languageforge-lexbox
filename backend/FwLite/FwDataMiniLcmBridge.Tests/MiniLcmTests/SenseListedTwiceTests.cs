using FwDataMiniLcmBridge.Api;
using FwDataMiniLcmBridge.Tests.Fixtures;
using MiniLcm.Models;
using SIL.LCModel;
using SIL.LCModel.Infrastructure;

namespace FwDataMiniLcmBridge.Tests.MiniLcmTests;

[Collection(ProjectLoaderFixture.Name)]
public class SenseListedTwiceTests(ProjectLoaderFixture fixture) : IDisposable
{
    private readonly FwDataMiniLcmApi _api = fixture.NewProjectApi("sense-listed-twice", "en", "en");

    public void Dispose() => _api.Dispose();

    [Fact]
    public async Task ASenseThatIsListedTwice_IsReadOnce()
    {
        var entry = await _api.CreateEntry(new Entry
        {
            LexemeForm = { ["en"] = "word" },
            Senses = [new Sense { Gloss = { ["en"] = "one" } }, new Sense { Gloss = { ["en"] = "two" } }]
        });
        var ids = entry.Senses.Select(s => s.Id).ToArray();
        var lexEntry = _api.Cache.ServiceLocator.GetInstance<ILexEntryRepository>().GetObject(entry.Id);
        // Liblcm lists one that is last already a second time
        NonUndoableUnitOfWorkHelper.Do(_api.Cache.ActionHandlerAccessor, () => lexEntry.SensesOS.Add(lexEntry.SensesOS.Last()));
        lexEntry.AllSenses.Should().HaveCount(3);

        (await _api.GetEntry(entry.Id))!.Senses.Select(s => s.Id).Should().Equal(ids);
        (await _api.GetEntries().ToArrayAsync()).Single(e => e.Id == entry.Id).Senses.Select(s => s.Id).Should().Equal(ids);
    }
}
