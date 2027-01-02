using FwLiteProjectSync.Tests.Fixtures;
using LexCore.Sync;
using MiniLcm.Models;
using SIL.LCModel;
using SIL.LCModel.Infrastructure;
using Xunit.Abstractions;

namespace FwLiteProjectSync.Tests;

public class EqualHomographNumbersTests(ITestOutputHelper output) : IAsyncLifetime
{
    private readonly SyncFixture _fixture = SyncFixture.Create("equal-homographs-" + Guid.NewGuid().ToString("N")[..8], nameof(EqualHomographNumbersTests));
    public Task InitializeAsync() => _fixture.InitializeAsync();
    public Task DisposeAsync() => _fixture.DisposeAsync();

    /// <summary>
    /// A file can have two homographs with the same number, and liblcm doesn't always notice. They get different ones once something changes in their group.
    /// Until then both sides keep them, because a sync without edits must not write anything.
    /// </summary>
    [Theory]
    [InlineData(false, "")]
    [InlineData(false, "delete 0")]
    [InlineData(true, "delete 0")]
    [InlineData(false, "merge 3 2")]
    [InlineData(true, "merge 3 2")]
    [InlineData(false, "merge 3 2, delete 0, delete 5")]
    [InlineData(true, "merge 3 2, delete 0, delete 5")]
    public async Task HomographsGetDifferentNumbersAgain_WhenTheirGroupChanges(bool alreadySynced, string editsInLite)
    {
        var (crdt, fwData) = (_fixture.CrdtApi, _fixture.FwDataApi);
        var repository = fwData.Cache.ServiceLocator.GetInstance<ILexEntryRepository>();
        List<Guid> ids = [];
        for (var i = 0; i < 7; i++) ids.Add((await fwData.CreateEntry(new Entry { LexemeForm = { ["en"] = "c" } })).Id);
        void SetNumbers() => NonUndoableUnitOfWorkHelper.Do(fwData.Cache.ActionHandlerAccessor, () =>
        {
            foreach (var (id, number) in ids.Zip([1, 2, 3, 3, 4, 5, 6])) repository.GetObject(id).HomographNumber = number;
        });
        if (alreadySynced) SetNumbers();
        await _fixture.SyncService.Import(crdt, fwData);
        var snapshot = await _fixture.RegenerateAndGetSnapshot();
        if (!alreadySynced) SetNumbers();
        output.WriteLine($"FieldWorks {Show(await Numbers(fwData))} Lite {Show(await Numbers(crdt))}");

        foreach (var edit in editsInLite.Split(", ", StringSplitOptions.RemoveEmptyEntries).Select(e => e.Split(' ')))
        {
            var entry = (await crdt.GetEntry(ids[int.Parse(edit[1])]))!;
            if (edit[0] == "delete") await crdt.DeleteEntry(entry.Id);
            else
            {
                var target = (await crdt.GetEntry(ids[int.Parse(edit[2])]))!;
                await crdt.MergeEntries(entry, target, target, new Dictionary<Guid, Guid>());
            }
        }
        output.WriteLine($"edited: Lite {Show(await Numbers(crdt))}");
        await _fixture.SyncService.Sync(crdt, fwData, snapshot);

        var numbers = await Numbers(fwData);
        output.WriteLine($"after: {Show(numbers)} Lite {Show(await Numbers(crdt))}");
        (await Numbers(crdt)).Should().Equal(numbers);
        numbers.Select(n => n.Number).Should().Equal(Enumerable.Range(1, numbers.Length));
        // 2 and 3 had the same number, so either can be the first
        numbers.Select(n => ids.IndexOf(n.Id)).Select(i => i == 3 ? 2 : i).Should().BeInAscendingOrder();
        (await _fixture.SyncService.Sync(crdt, fwData, await _fixture.RegenerateAndGetSnapshot())).Should().Be(new SyncResult(0, 0));

        string Show((Guid Id, int Number)[] all) => string.Join(' ', all.Select(n => $"{ids.IndexOf(n.Id)}={n.Number}"));
    }

    private static async Task<(Guid Id, int Number)[]> Numbers(MiniLcm.IMiniLcmReadApi api) =>
        await api.GetAllEntries().OrderBy(e => e.HomographNumber).ThenBy(e => e.Id).Select(e => (e.Id, e.HomographNumber)).ToArrayAsync();
}
