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

    public enum SubsenseEdit { None, Gloss, NewExample, EditedExample, Reorder, NewComponent, Delete, DeleteOldEntry }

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
        await SyncUntilQuiet(snapshot);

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
        await SyncUntilQuiet(snapshot);

        Guid[] expected = [ids[1], ids[3], ids[2]];
        (await CrdtApi.GetEntry(entry.Id))!.Senses.Select(s => s.Id).Should().Equal(expected);
        (await FwDataApi.GetEntry(entry.Id))!.Senses.Select(s => s.Id).Should().Equal(expected);
    }

    [Theory]
    [Trait("Category", "Integration")]
    [MemberData(nameof(SubsenseEdits))]
    public async Task ParentMovedToAnotherEntryInCrdt_IsFollowedByItsSubsenses(SubsenseEdit edit, bool targetFirst)
    {
        // the sync goes through the entries in this order, so the edit comes before or after the move
        var target = targetFirst ? await CreateEntryWithSenseTree([-1]) : null;
        var source = await CreateEntryWithSenseTree([-1, 0, 0, -1]);
        target ??= await CreateEntryWithSenseTree([-1]);
        var complexForm = await CreateEntryWithSenseTree([-1]);
        await _fixture.SyncService.Import(CrdtApi, FwDataApi);
        var snapshot = await _fixture.RegenerateAndGetSnapshot();
        var (parent, subsense1, subsense2, other) = (source.Senses[0], source.Senses[1], source.Senses[2], source.Senses[3]);

        await CrdtApi.MoveSense(target.Id, parent.Id, new BetweenPosition(target.Senses[0].Id, null), MoveKind.Reparent);
        var example = subsense1.ExampleSentences[0];
        switch (edit)
        {
            case SubsenseEdit.Gloss:
                await CrdtApi.UpdateSense(source.Id, subsense1.Id, new UpdateObjectInput<Sense>().Set(s => s.Gloss["en"], "edited"));
                break;
            case SubsenseEdit.NewExample:
                await CrdtApi.CreateExampleSentence(source.Id, subsense1.Id, new ExampleSentence { Sentence = { { "en", new RichString("new", "en") } } });
                break;
            case SubsenseEdit.EditedExample:
                await CrdtApi.UpdateExampleSentence(source.Id, subsense1.Id, example.Id,
                    new UpdateObjectInput<ExampleSentence>().Set(e => e.Sentence["en"], new RichString("edited", "en")));
                break;
            case SubsenseEdit.Reorder:
                await CrdtApi.MoveSense(source.Id, subsense1.Id, new BetweenPosition(other.Id, null));
                break;
            case SubsenseEdit.NewComponent:
                await CrdtApi.CreateComplexFormComponent(ComplexFormComponent.FromEntries(complexForm, source, subsense1.Id));
                break;
            case SubsenseEdit.Delete:
                await CrdtApi.DeleteSense(source.Id, subsense1.Id);
                break;
            case SubsenseEdit.DeleteOldEntry:
                await CrdtApi.DeleteEntry(source.Id);
                break;
        }
        await SyncUntilQuiet(snapshot);

        var senses = (await CrdtApi.GetEntry(target.Id))!.Senses;
        senses.Should().BeEquivalentTo((await FwDataApi.GetEntry(target.Id))!.Senses, options => options.Excluding(s => s.Order).For(s => s.ExampleSentences).Exclude(e => e.Order).WithStrictOrdering());
        // reordered while still in the old entry, it no longer is a subsense when the parent leaves
        var staysBehind = edit == SubsenseEdit.Reorder && !targetFirst;
        Guid[] subsenses = edit == SubsenseEdit.Delete || staysBehind ? [subsense2.Id] : [subsense1.Id, subsense2.Id];
        senses.Select(s => s.Id).Should().Equal([target.Senses[0].Id, parent.Id, .. subsenses]);
        FwDataApi.EntriesRepository.GetObject(target.Id).SensesOS[1].SensesOS.Select(s => s.Guid).Should().Equal(subsenses);
        senses.Should().AllSatisfy(s => s.ExampleSentences.Should().NotBeEmpty());
        if (staysBehind) (await CrdtApi.GetEntry(source.Id))!.Senses.Select(s => s.Id).Should().Equal(other.Id, subsense1.Id);
        var synced = senses.SingleOrDefault(s => s.Id == subsense1.Id);
        if (edit == SubsenseEdit.Gloss) synced!.Gloss["en"].Should().Be("edited");
        if (edit == SubsenseEdit.NewExample) synced!.ExampleSentences.Should().HaveCount(2);
        if (edit == SubsenseEdit.NewComponent)
        {
            var component = (await CrdtApi.GetEntry(complexForm.Id))!.Components.Should().ContainSingle().Subject;
            component.ComponentSenseId.Should().Be(subsense1.Id);
            component.ComponentEntryId.Should().Be(target.Id);
        }
        if (edit == SubsenseEdit.EditedExample) synced!.ExampleSentences.Single().Sentence["en"].GetPlainText().Should().Be("edited");
    }

    [Fact]
    [Trait("Category", "Integration")]
    public async Task RandomSenseMovesInCrdt_Converge()
    {
        // consecutive entries are a pair that senses are moved between
        var entries = new List<Entry>();
        for (var seed = 0; seed < 40; seed++) entries.Add(await CreateEntryWithRandomSenseTree(new Random(seed)));
        await _fixture.SyncService.Import(CrdtApi, FwDataApi);
        var snapshot = await _fixture.RegenerateAndGetSnapshot();

        var senses = entries.ToDictionary(e => e.Id, e => e.Senses.Select(s => s.Id).ToList());
        for (var seed = 0; seed < entries.Count; seed++)
        {
            var random = new Random(seed);
            for (var i = 0; i < 3; i++)
            {
                var toOtherEntry = random.Next(4) == 0;
                await MoveRandomSense(random, senses, entries[seed].Id, entries[toOtherEntry ? seed ^ 1 : seed].Id);
            }
        }

        await SyncUntilQuiet(snapshot);

        for (var seed = 0; seed < entries.Count; seed += 2)
        {
            var before = entries[seed].Senses.Concat(entries[seed + 1].Senses);
            var synced = new List<Sense>();
            foreach (var entry in entries.GetRange(seed, 2))
            {
                var crdtSenses = (await CrdtApi.GetEntry(entry.Id))!.Senses;
                (await FwDataApi.GetEntry(entry.Id))!.Senses.Select(s => s.Id).Should().Equal(crdtSenses.Select(s => s.Id), $"seed {seed}");
                synced.AddRange(crdtSenses);
            }
            synced.Select(DescribeContent).Should().BeEquivalentTo(before.Select(DescribeContent), $"seed {seed}");
        }

        static string DescribeContent(Sense sense) => $"{sense.Id} {sense.Gloss["en"]} {string.Join(",", sense.ExampleSentences.Select(e => e.Id))}";
    }

    /// <summary>
    /// FieldWorks keeps subsenses with their parent, so the first sync can leave the two sides in a different order.
    /// The second one brings FieldWorks' order to the CRDT side and the third has nothing left to do.
    /// </summary>
    private async Task SyncUntilQuiet(ProjectSnapshot snapshot)
    {
        await Sync(snapshot);
        (await Sync(await _fixture.RegenerateAndGetSnapshot())).FwdataChanges.Should().Be(0);
        (await Sync(await _fixture.RegenerateAndGetSnapshot())).Should().Be(new SyncResult(0, 0));
    }

    // a sense inside itself makes LCM loop forever without ever awaiting, so xunit's own timeout wouldn't fire
    private Task<SyncResult> Sync(ProjectSnapshot snapshot)
    {
        return Task.Run(() => _fixture.SyncService.Sync(CrdtApi, FwDataApi, snapshot)).WaitAsync(TimeSpan.FromMinutes(2));
    }

    private async Task MoveRandomSense(Random random, Dictionary<Guid, List<Guid>> senses, Guid fromEntryId, Guid toEntryId)
    {
        var from = senses[fromEntryId];
        var to = senses[toEntryId];
        if (from.Count == 0) return;
        var senseId = from[random.Next(from.Count)];
        from.Remove(senseId);
        var index = random.Next(to.Count + 1);
        var between = new BetweenPosition(index == 0 ? null : to[index - 1], index == to.Count ? null : to[index]);
        to.Insert(index, senseId);
        await CrdtApi.MoveSense(toEntryId, senseId, between, fromEntryId == toEntryId ? MoveKind.Reorder : MoveKind.Reparent);
    }

    private Task<Entry> CreateEntryWithRandomSenseTree(Random random)
    {
        return CreateEntryWithSenseTree([.. Enumerable.Range(0, random.Next(2, 8)).Select(i => random.Next(-1, i))]);
    }

    /// <param name="parents">for each sense the index of its parent, or -1</param>
    private async Task<Entry> CreateEntryWithSenseTree(int[] parents)
    {
        var entry = await FwDataApi.CreateEntry(new Entry { LexemeForm = { { "en", "entry" } } });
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
