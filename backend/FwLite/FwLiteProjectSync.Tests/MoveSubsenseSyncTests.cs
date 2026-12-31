using FwDataMiniLcmBridge.Api;
using FwLiteProjectSync.Tests.Fixtures;
using LcmCrdt;
using LexCore.Sync;
using MiniLcm;
using MiniLcm.Models;
using MiniLcm.SyncHelpers;
using SIL.LCModel;
using SIL.LCModel.Infrastructure;

namespace FwLiteProjectSync.Tests;

public class MoveSubsenseSyncTests : IAsyncLifetime
{
    private readonly SyncFixture _fixture = new();
    private FwDataMiniLcmApi FwDataApi => _fixture.FwDataApi;
    private CrdtMiniLcmApi CrdtApi => _fixture.CrdtApi;

    public Task InitializeAsync() => _fixture.InitializeAsync();
    public Task DisposeAsync() => _fixture.DisposeAsync();

    public enum SubsenseEdit { None, Gloss, NewExample, Reorder, NewComponent, ComponentOfNewEntry, Delete, DeleteOldEntry, MoveAlong, MoveAbove }

    public static TheoryData<SubsenseEdit, bool> SubsenseEdits()
    {
        var data = new TheoryData<SubsenseEdit, bool>();
        foreach (var edit in Enum.GetValues<SubsenseEdit>())
        {
            data.Add(edit, true);
            data.Add(edit, false);
        }
        return data;
    }

    [Fact]
    [Trait("Category", "Integration")]
    public async Task ParentMovedBetweenItsSubsensesInCrdt_GetsItsFieldWorksPlaceBack()
    {
        var entry = await CreateEntryWithSenseTree([-1, 0, 0]);
        await _fixture.SyncService.Import(CrdtApi, FwDataApi);
        var snapshot = await _fixture.RegenerateAndGetSnapshot();
        var ids = entry.Senses.Select(s => s.Id).ToArray();

        await CrdtApi.MoveSense(entry.Id, ids[0], new BetweenPosition(ids[1], ids[2]));
        await SyncOnce(snapshot);

        (await CrdtApi.GetEntry(entry.Id))!.Senses.Select(s => s.Id).Should().Equal(ids);
        FwDataApi.EntriesRepository.GetObject(entry.Id).SensesOS.Should().ContainSingle()
            .Which.SensesOS.Select(s => s.Guid).Should().Equal(ids[1], ids[2]);
    }

    [Fact]
    [Trait("Category", "Integration")]
    public async Task ParentDeletedInCrdt_KeepsASenseThatWasMovedBetweenItsSubsenses()
    {
        var entry = await CreateEntryWithSenseTree([-1, 0, 0, -1]);
        await _fixture.SyncService.Import(CrdtApi, FwDataApi);
        var snapshot = await _fixture.RegenerateAndGetSnapshot();
        var ids = entry.Senses.Select(s => s.Id).ToArray();

        await CrdtApi.MoveSense(entry.Id, ids[3], new BetweenPosition(ids[1], ids[2]));
        await CrdtApi.DeleteSense(entry.Id, ids[0]);
        await SyncOnce(snapshot);

        Guid[] expected = [ids[1], ids[3], ids[2]];
        (await CrdtApi.GetEntry(entry.Id))!.Senses.Select(s => s.Id).Should().Equal(expected);
        (await FwDataApi.GetEntry(entry.Id))!.Senses.Select(s => s.Id).Should().Equal(expected);
    }

    [Fact]
    [Trait("Category", "Integration")]
    public async Task RandomSenseMovesInCrdt_Converge()
    {
        var entries = new List<Entry>();
        for (var seed = 0; seed < 40; seed++) entries.Add(await CreateEntryWithRandomSenseTree(new Random(seed)));
        await _fixture.SyncService.Import(CrdtApi, FwDataApi);
        var snapshot = await _fixture.RegenerateAndGetSnapshot();

        for (var seed = 0; seed < entries.Count; seed++)
        {
            var random = new Random(seed);
            var senses = entries[seed].Senses.Select(s => s.Id).ToList();
            for (var i = 0; i < 4; i++) await MoveRandomSense(random, entries[seed].Id, senses);
        }

        await SyncOnce(snapshot);

        for (var seed = 0; seed < entries.Count; seed++)
        {
            var crdtSenses = (await CrdtApi.GetEntry(entries[seed].Id))!.Senses;
            (await FwDataApi.GetEntry(entries[seed].Id))!.Senses.Select(s => s.Id).Should().Equal(crdtSenses.Select(s => s.Id), $"seed {seed}");
            crdtSenses.Select(DescribeContent).Should().BeEquivalentTo(entries[seed].Senses.Select(DescribeContent), $"seed {seed}");
        }

        static string DescribeContent(Sense sense) => $"{sense.Id} {sense.Gloss["en"]} {string.Join(",", sense.ExampleSentences.Select(e => e.Id))}";
    }

    [Theory]
    [Trait("Category", "Integration")]
    [MemberData(nameof(SubsenseEdits))]
    public async Task ParentMovedToAnotherEntryInCrdt_LeavesItsSubsensesBehind(SubsenseEdit edit, bool targetFirst)
    {
        // the sync goes through the entries in this order, so the edit comes before or after the move
        var target = targetFirst ? await CreateEntryWithSenseTree([-1]) : null;
        var source = await CreateEntryWithSenseTree([-1, 0, 0, -1]);
        target ??= await CreateEntryWithSenseTree([-1]);
        var complexForm = await CreateEntryWithSenseTree([-1]);
        // otherwise FieldWorks adds a type to a new complex form, which the next sync brings to the CRDT
        var type = await FwDataApi.CreateComplexFormType(new ComplexFormType { Name = new() { { "en", "type" } } });
        foreach (var id in new[] { target.Id, complexForm.Id }) await FwDataApi.AddComplexFormType(id, type.Id);
        await _fixture.SyncService.Import(CrdtApi, FwDataApi);
        var snapshot = await _fixture.RegenerateAndGetSnapshot();
        var (parent, subsense1, subsense2, other) = (source.Senses[0].Id, source.Senses[1].Id, source.Senses[2].Id, source.Senses[3].Id);
        var existing = target.Senses[0].Id;
        List<Guid> expectedSource = [subsense1, subsense2, other];
        List<Guid> expectedTarget = [existing, parent];

        await CrdtApi.MoveSense(target.Id, parent, new BetweenPosition(existing, null), MoveKind.Reparent);
        switch (edit)
        {
            case SubsenseEdit.Gloss:
                await CrdtApi.UpdateSense(source.Id, subsense1, new UpdateObjectInput<Sense>().Set(s => s.Gloss["en"], "edited"));
                break;
            case SubsenseEdit.NewExample:
                await CrdtApi.CreateExampleSentence(source.Id, subsense1, new ExampleSentence { Sentence = { { "en", new RichString("new", "en") } } });
                break;
            case SubsenseEdit.Reorder:
                await CrdtApi.MoveSense(source.Id, subsense1, new BetweenPosition(other, null));
                expectedSource = [subsense2, other, subsense1];
                break;
            case SubsenseEdit.NewComponent:
                await CrdtApi.CreateComplexFormComponent(ComplexFormComponent.FromEntries(complexForm, source, subsense1));
                break;
            case SubsenseEdit.ComponentOfNewEntry:
                await CrdtApi.CreateComplexFormComponent(ComplexFormComponent.FromEntries(target, source, subsense1));
                break;
            case SubsenseEdit.Delete:
                await CrdtApi.DeleteSense(source.Id, subsense1);
                expectedSource.Remove(subsense1);
                break;
            case SubsenseEdit.DeleteOldEntry:
                await CrdtApi.DeleteEntry(source.Id);
                break;
            case SubsenseEdit.MoveAlong:
                await CrdtApi.MoveSense(target.Id, subsense1, new BetweenPosition(parent, null), MoveKind.Reparent);
                await CrdtApi.MoveSense(target.Id, subsense2, new BetweenPosition(subsense1, null), MoveKind.Reparent);
                expectedSource = [other];
                expectedTarget = [existing, parent, subsense1, subsense2];
                break;
            case SubsenseEdit.MoveAbove:
                await CrdtApi.MoveSense(target.Id, subsense1, new BetweenPosition(existing, parent), MoveKind.Reparent);
                expectedSource.Remove(subsense1);
                expectedTarget = [existing, subsense1, parent];
                break;
        }
        var expected = await GetSenses(CrdtApi);
        await SyncOnce(snapshot);

        (await GetSenses(CrdtApi)).Should().BeEquivalentTo(expected);
        (await GetSenses(FwDataApi)).Should().BeEquivalentTo(expected);
        foreach (var api in new IMiniLcmApi[] { CrdtApi, FwDataApi })
        {
            (await api.GetEntry(target.Id))!.Senses.Select(s => s.Id).Should().Equal(expectedTarget);
            if (edit == SubsenseEdit.DeleteOldEntry) (await api.GetEntry(source.Id)).Should().BeNull();
            else (await api.GetEntry(source.Id))!.Senses.Select(s => s.Id).Should().Equal(expectedSource);
        }
        if (edit == SubsenseEdit.MoveAlong)
        {
            FwDataApi.EntriesRepository.GetObject(target.Id).SensesOS[1].SensesOS.Select(s => s.Guid).Should().Equal(subsense1, subsense2);
        }
        if (edit is SubsenseEdit.NewComponent or SubsenseEdit.ComponentOfNewEntry)
        {
            var component = (await FwDataApi.GetEntry(edit == SubsenseEdit.NewComponent ? complexForm.Id : target.Id))!.Components.Should().ContainSingle().Subject;
            component.ComponentSenseId.Should().Be(subsense1);
            component.ComponentEntryId.Should().Be(source.Id);
        }
    }

    /// <summary>
    /// The order can differ from what FW Lite had, because its moves can go between a sense and its subsenses. Senses with the same parent keep theirs.
    /// </summary>
    [Theory]
    [Trait("Category", "Integration")]
    [InlineData(1)]
    [InlineData(2)]
    public async Task RandomMovesBetweenEntries_AreTheSameOnBothSidesAfterOneSync(int seed)
    {
        const int pairs = 12;
        var random = new Random(seed);
        var entries = new List<Guid>();
        for (var i = 0; i < pairs * 2; i++) entries.Add((await CreateEntryWithRandomSenseTree(random)).Id);
        var type = await FwDataApi.CreateComplexFormType(new ComplexFormType { Name = new() { { "en", "type" } } });
        foreach (var id in entries) await FwDataApi.AddComplexFormType(id, type.Id);
        await _fixture.SyncService.Import(CrdtApi, FwDataApi);
        var snapshot = await _fixture.RegenerateAndGetSnapshot();

        for (var round = 0; round < 5; round++)
        {
            var expected = new Dictionary<Guid, string>();
            for (var pair = 0; pair < pairs; pair++)
            {
                Guid[] ids = [entries[pair * 2], entries[pair * 2 + 1]];
                IMiniLcmApi editedApi;
                if (random.Next(3) == 0)
                {
                    editedApi = FwDataApi;
                    MoveRandomSenseInFieldWorks(random, ids);
                }
                else
                {
                    editedApi = CrdtApi;
                    await EditRandomlyInCrdt(random, ids);
                }
                foreach (var (id, senses) in await GetSenses(editedApi)) if (ids.Contains(id)) expected[id] = senses;
            }

            var treeBefore = GetTree();
            snapshot = await SyncOnce(snapshot);

            var actual = await GetSenses(CrdtApi);
            (await GetSenses(FwDataApi)).Should().BeEquivalentTo(actual, $"round {round}");
            actual.ToDictionary(e => e.Key, e => e.Value.Split('\n').Order()).Should().BeEquivalentTo(expected.ToDictionary(e => e.Key, e => e.Value.Split('\n').Order()), $"round {round}");
            var tree = GetTree();
            foreach (var (id, senses) in expected)
            {
                var expectedIds = senses.Split('\n').Where(l => l.Length > 0 && !l.StartsWith("component", StringComparison.Ordinal)).Select(l => Guid.Parse(l[..36]));
                foreach (var siblings in expectedIds.GroupBy(s => tree[s].Owner))
                {
                    tree.Where(s => s.Value.Owner == siblings.Key).Select(s => s.Key).Should().Equal(siblings, $"round {round}");
                }
            }
            foreach (var (sense, (entry, owner)) in treeBefore)
            {
                // only what FW Lite separated may lose its place in the tree
                var stayed = tree.TryGetValue(sense, out var after) && after.Entry == entry;
                var ownerStayed = owner == entry || (tree.TryGetValue(owner, out var ownerAfter) && ownerAfter.Entry == entry);
                if (stayed && ownerStayed) after.Owner.Should().Be(owner, $"round {round}");
            }
        }

        Dictionary<Guid, (Guid Entry, Guid Owner)> GetTree() => entries
            .Where(id => FwDataApi.EntriesRepository.TryGetObject(id, out _))
            .SelectMany(id => FwDataApi.EntriesRepository.GetObject(id).AllSenses)
            .ToDictionary(s => s.Guid, s => (s.Entry.Guid, s.Owner.Guid));
    }

    /// <param name="ids">two entries; only the first one gets senses of the other one as components</param>
    private async Task EditRandomlyInCrdt(Random random, Guid[] ids)
    {
        var moved = new HashSet<Guid>();
        for (var i = random.Next(1, 6); i > 0; i--)
        {
            var from = random.Next(2);
            var (entry, other) = (await CrdtApi.GetEntry(ids[from]), await CrdtApi.GetEntry(ids[1 - from]));
            if (entry is null || other is null || entry.Senses.Count == 0) return;
            var sense = entry.Senses[random.Next(entry.Senses.Count)];
            switch (random.Next(10))
            {
                case < 4 when !other.Components.Any(c => c.ComponentSenseId == sense.Id) && moved.Add(sense.Id):
                    await CrdtApi.MoveSense(other.Id, sense.Id, RandomPosition(other.Senses), MoveKind.Reparent);
                    if (random.Next(10) == 0) await CrdtApi.DeleteEntry(entry.Id);
                    break;
                case 4 when moved.Contains(sense.Id):
                    await CrdtApi.MoveSense(entry.Id, sense.Id, RandomPosition([.. entry.Senses.Where(s => s.Id != sense.Id)]));
                    break;
                case 5:
                    await CrdtApi.UpdateSense(entry.Id, sense.Id, new UpdateObjectInput<Sense>().Set(s => s.Gloss["en"], $"edited {random.Next()}"));
                    break;
                case 6:
                    await CrdtApi.DeleteSense(entry.Id, sense.Id);
                    break;
                case 7:
                    await CrdtApi.CreateSense(entry.Id, new Sense { Gloss = { { "en", $"new {random.Next()}" } } }, RandomPosition(entry.Senses));
                    break;
                case 8:
                    await CrdtApi.CreateExampleSentence(entry.Id, sense.Id, new ExampleSentence { Sentence = { { "en", new RichString("new", "en") } } });
                    break;
                case 9 when from == 1 && !other.Components.Any(c => c.ComponentSenseId == sense.Id):
                    await CrdtApi.CreateComplexFormComponent(ComplexFormComponent.FromEntries(other, entry, sense.Id));
                    break;
            }
        }

        BetweenPosition RandomPosition(List<Sense> senses)
        {
            var index = random.Next(senses.Count + 1);
            return new BetweenPosition(senses.ElementAtOrDefault(index - 1)?.Id, senses.ElementAtOrDefault(index)?.Id);
        }
    }

    private void MoveRandomSenseInFieldWorks(Random random, Guid[] ids)
    {
        var entries = ids.Where(id => FwDataApi.EntriesRepository.TryGetObject(id, out _)).Select(FwDataApi.EntriesRepository.GetObject).ToArray();
        var senses = entries.SelectMany(e => e.AllSenses).ToArray();
        if (senses.Length == 0) return;
        var sense = senses[random.Next(senses.Length)];
        // an entry can't have itself as a component
        if (sense.AllSenses.Any(s => entries.Any(e => e.EntryRefsOS.Any(r => r.ComponentLexemesRS.Contains(s))))) return;
        ILcmOwningSequence<ILexSense>[] places = [.. entries.Select(e => e.SensesOS), .. senses.Except(sense.AllSenses).Select(s => s.SensesOS)];
        var place = places[random.Next(places.Length)];
        UndoableUnitOfWorkHelper.DoUsingNewOrCurrentUOW("Move sense", "Move sense back", FwDataApi.Cache.ServiceLocator.ActionHandler,
            () => place.Insert(random.Next(place.Count + 1), sense));
    }

    private static async Task<Dictionary<Guid, string>> GetSenses(IMiniLcmApi api)
    {
        return await api.GetAllEntries().ToDictionaryAsync(e => e.Id, e => string.Join("\n",
        [
            .. e.Senses.Select(s => $"{s.Id} {s.Gloss["en"]}: {string.Join(", ", s.ExampleSentences.Select(x => $"{x.Id} {x.Sentence["en"].GetPlainText()}"))}"),
            .. e.Components.Select(c => $"component {c.ComponentEntryId} {c.ComponentSenseId}").Order()
        ]));
    }

    /// <returns>the snapshot for the next sync</returns>
    private async Task<ProjectSnapshot> SyncOnce(ProjectSnapshot snapshot)
    {
        await Sync(snapshot);
        snapshot = await _fixture.RegenerateAndGetSnapshot();
        (await Sync(snapshot)).Should().Be(new SyncResult(0, 0));
        return snapshot;
    }

    // a sense inside itself makes LCM loop forever without ever awaiting, so xunit's own timeout wouldn't fire
    private async Task<SyncResult> Sync(ProjectSnapshot snapshot)
    {
        var result = await Task.Run(() => _fixture.SyncService.Sync(CrdtApi, FwDataApi, snapshot)).WaitAsync(TimeSpan.FromMinutes(2));
        (await GetParents(CrdtApi)).Should().Equal(await GetParents(FwDataApi), "FW Lite has a copy of FieldWorks' tree after every sync");
        return result;

        static async Task<IEnumerable<(Guid, Guid?)>> GetParents(IMiniLcmApi api) =>
            (await api.GetAllEntries().ToArrayAsync()).SelectMany(e => e.Senses).Select(s => (s.Id, s.ParentSenseId)).Order();
    }

    private async Task MoveRandomSense(Random random, Guid entryId, List<Guid> senses)
    {
        var senseId = senses[random.Next(senses.Count)];
        senses.Remove(senseId);
        var index = random.Next(senses.Count + 1);
        var between = new BetweenPosition(index == 0 ? null : senses[index - 1], index == senses.Count ? null : senses[index]);
        senses.Insert(index, senseId);
        await CrdtApi.MoveSense(entryId, senseId, between);
    }

    private Task<Entry> CreateEntryWithRandomSenseTree(Random random)
    {
        return CreateEntryWithSenseTree([.. Enumerable.Range(0, random.Next(2, 8)).Select(i => random.Next(-1, i))]);
    }

    /// <param name="parents">for each sense the index of its parent, or -1</param>
    private async Task<Entry> CreateEntryWithSenseTree(int[] parents)
    {
        // no homographs: FieldWorks renumbers those when one is deleted, which takes a second sync
        var entry = await FwDataApi.CreateEntry(new Entry { LexemeForm = { { "en", $"entry {Guid.NewGuid()}" } } });
        UndoableUnitOfWorkHelper.DoUsingNewOrCurrentUOW("Add senses",
            "Remove senses",
            FwDataApi.Cache.ServiceLocator.ActionHandler,
            () =>
            {
                var lexEntry = FwDataApi.EntriesRepository.GetObject(entry.Id);
                var senses = new List<ILexSense>();
                foreach (var parent in parents)
                {
                    var sense = FwDataApi.Cache.ServiceLocator.GetInstance<ILexSenseFactory>().Create(Guid.NewGuid());
                    (parent < 0 ? lexEntry.SensesOS : senses[parent].SensesOS).Add(sense);
                    sense.Gloss.set_String(FwDataApi.Cache.DefaultAnalWs, $"sense {senses.Count}");
                    senses.Add(sense);
                    var example = FwDataApi.Cache.ServiceLocator.GetInstance<ILexExampleSentenceFactory>().Create();
                    sense.ExamplesOS.Add(example);
                    example.Example.set_String(FwDataApi.Cache.DefaultVernWs, $"example {senses.Count}");
                }
            });
        return (await FwDataApi.GetEntry(entry.Id))!;
    }
}
