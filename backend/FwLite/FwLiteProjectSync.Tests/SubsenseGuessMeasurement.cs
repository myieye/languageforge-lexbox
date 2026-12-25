using FwDataMiniLcmBridge.Api;
using FwLiteProjectSync.Tests.Fixtures;
using LcmCrdt;
using MiniLcm;
using MiniLcm.Models;
using MiniLcm.SyncHelpers;
using SIL.LCModel;
using SIL.LCModel.Infrastructure;
using Xunit.Abstractions;

namespace FwLiteProjectSync.Tests;

/// <summary>
/// Experiment: how often does today's guess (FwDataMiniLcmApi.InsertSense) give a sense another parent in FieldWorks?
/// Doesn't assert numbers, it prints them. Made-up trees, about half of the senses are nested.
/// </summary>
public class SubsenseGuessMeasurement(ITestOutputHelper output) : IAsyncLifetime
{
    private readonly SyncFixture _fixture = new();
    private FwDataMiniLcmApi FwDataApi => _fixture.FwDataApi;
    private CrdtMiniLcmApi CrdtApi => _fixture.CrdtApi;

    public Task InitializeAsync() => _fixture.InitializeAsync();
    public Task DisposeAsync() => _fixture.DisposeAsync();

    [Theory]
    [Trait("Category", "Integration")]
    [InlineData("add at the end")]
    [InlineData("add anywhere")]
    [InlineData("reorder one")]
    [InlineData("1 to 3 mixed edits")]
    public async Task MeasureWrongParents(string scenario)
    {
        const int entryCount = 500;
        var entries = new List<Guid>();
        for (var seed = 0; seed < entryCount; seed++) entries.Add(CreateRandomTree(new Random(seed)));
        await _fixture.SyncService.Import(CrdtApi, FwDataApi);
        var snapshot = await _fixture.RegenerateAndGetSnapshot();
        var before = Parents(entries);

        var added = new HashSet<Guid>();
        var moved = new HashSet<Guid>();
        for (var i = 0; i < entryCount; i++)
        {
            var random = new Random(1000 + i);
            var edits = scenario == "1 to 3 mixed edits" ? random.Next(1, 4) : 1;
            for (; edits > 0; edits--)
            {
                var senses = (await CrdtApi.GetEntry(entries[i]))!.Senses;
                var add = scenario.StartsWith("add") || (scenario != "reorder one" && random.Next(2) == 0);
                if (add)
                {
                    var index = scenario == "add at the end" ? senses.Count : random.Next(senses.Count + 1);
                    var sense = await CrdtApi.CreateSense(entries[i], new Sense { Gloss = { { "en", "new" } } }, Position(senses, index));
                    added.Add(sense.Id);
                }
                else
                {
                    var from = random.Next(senses.Count);
                    var sense = senses[from];
                    senses.RemoveAt(from);
                    var to = random.Next(senses.Count);
                    if (to >= from) to++;
                    await CrdtApi.MoveSense(entries[i], sense.Id, Position(senses, to));
                    moved.Add(sense.Id);
                }
            }
        }
        moved.ExceptWith(added);

        // a sense inside itself makes liblcm loop forever without awaiting, so xunit's timeout wouldn't fire
        await Task.Run(() => _fixture.SyncService.Sync(CrdtApi, FwDataApi, snapshot)).WaitAsync(TimeSpan.FromMinutes(5));

        var after = Parents(entries);
        var untouched = before.Keys.Except(moved).ToArray();
        output.WriteLine($"{scenario}: {entryCount} entries, {before.Count} senses, {Share(before.Values.Count(p => p is not null), before.Count)} nested");
        output.WriteLine($"  new sense became a subsense: {Share(added.Count(id => after[id] is not null), added.Count)}");
        output.WriteLine($"  reordered sense got another parent: {Share(moved.Count(id => after[id] != before[id]), moved.Count)}");
        output.WriteLine($"  untouched sense got another parent: {Share(untouched.Count(id => after[id] != before[id]), untouched.Length)}");
        output.WriteLine($"  moves next to its own subsense, which hang without the guard: {FwDataApi.MovesIntoItself}");
        after.Should().HaveCount(before.Count + added.Count, "no sense is lost");
    }

    private static string Share(int count, int of) => of == 0 ? "-" : $"{count} of {of} = {100.0 * count / of:0.0}%";

    private static BetweenPosition Position(List<Sense> senses, int index) =>
        new(senses.ElementAtOrDefault(index - 1)?.Id, senses.ElementAtOrDefault(index)?.Id);

    private Dictionary<Guid, Guid?> Parents(IEnumerable<Guid> entries) => entries
        .SelectMany(id => FwDataApi.EntriesRepository.GetObject(id).AllSenses)
        .ToDictionary(s => s.Guid, s => (s.Owner as ILexSense)?.Guid);

    private Guid CreateRandomTree(Random random)
    {
        var factory = FwDataApi.Cache.ServiceLocator.GetInstance<ILexSenseFactory>();
        var entryId = FwDataApi.CreateEntry(new Entry { LexemeForm = { { "en", $"word {random.Next()}" } } }).GetAwaiter().GetResult().Id;
        UndoableUnitOfWorkHelper.DoUsingNewOrCurrentUOW("Create senses", "Remove senses", FwDataApi.Cache.ServiceLocator.ActionHandler, () =>
        {
            var entry = FwDataApi.EntriesRepository.GetObject(entryId);
            for (var i = random.Next(2, 8); i > 0; i--)
            {
                var all = entry.AllSenses;
                var owner = all.Count == 0 || random.Next(5) < 2 ? entry.SensesOS : all[random.Next(all.Count)].SensesOS;
                owner.Insert(random.Next(owner.Count + 1), factory.Create(Guid.NewGuid()));
            }
        });
        return entryId;
    }
}
