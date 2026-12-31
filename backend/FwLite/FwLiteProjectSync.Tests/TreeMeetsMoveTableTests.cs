using FwDataMiniLcmBridge.Api;
using FwLiteProjectSync.Tests.Fixtures;
using LcmCrdt;
using LexCore.Sync;
using Microsoft.Extensions.DependencyInjection;
using MiniLcm;
using MiniLcm.Models;
using MiniLcm.SyncHelpers;
using SIL.Harmony;
using SIL.LCModel;
using SIL.LCModel.Infrastructure;
using Xunit.Abstractions;

namespace FwLiteProjectSync.Tests;

/// <summary>
/// One change of the tree or the order of senses in FieldWorks, and one change of the same word in FW Lite, in every small tree. Neither may be lost.
/// Senses are named a, b, c... in the order of the original list, and a new one is n. Each case is an entry of its own, and all are synced at once.
/// </summary>
[Trait("Category", "Integration")]
public class TreeMeetsMoveTableTests(ITestOutputHelper output) : IAsyncLifetime
{
    private readonly SyncFixture _fixture = new();
    private FwDataMiniLcmApi FwDataApi => _fixture.FwDataApi;
    private CrdtMiniLcmApi CrdtApi => _fixture.CrdtApi;

    public Task InitializeAsync() => _fixture.InitializeAsync();
    public Task DisposeAsync() => _fixture.DisposeAsync();

    public enum Timing
    {
        /// <summary>Both edits are there when the sync starts</summary>
        Together,
        /// <summary>FW Lite's edit was made offline before the sync of FieldWorks' edit, and arrives after it</summary>
        LiteArrivesLater,
        /// <summary>FW Lite's edit was made offline after the sync of FieldWorks' edit, but without having received it</summary>
        LiteEditsLater,
    }

    private sealed class Case(TreeEdits.Tree tree, TreeEdits.Edit flex, TreeEdits.Edit lite)
    {
        public TreeEdits.Tree Tree => tree;
        public TreeEdits.Edit Flex => flex;
        public TreeEdits.Edit Lite => lite;
        public bool FwLiteReordersWithinWhatFieldWorksMoves => flex.Kind is TreeEdits.Kind.Move && lite.Kind is TreeEdits.Kind.Move
            && lite.Sense != flex.Sense && tree.IsWithin(lite.Sense, flex.Sense);
        public Guid EntryId { get; set; }
        public Dictionary<char, Guid> Ids { get; } = [];
        public char Name(Guid id) => Ids.Single(i => i.Value == id).Key;
    }

    [Theory]
    [InlineData(Timing.Together)]
    [InlineData(Timing.LiteArrivesLater)]
    [InlineData(Timing.LiteEditsLater)]
    public async Task NeitherChangeIsLost(Timing timing)
    {
        var cases = TreeEdits.Trees(4).SelectMany(tree => TreeEdits.InFieldWorks(tree)
            .SelectMany(flex => TreeEdits.InFwLite(tree).Select(lite => new Case(tree, flex, lite))))
            // two moves in one list are for OrderHistoriesSyncTests
            .Where(c => !(c.Flex.IsReorder && c.Lite.Kind is TreeEdits.Kind.Move)).ToList();
        // What is put before one that the other side deleted lands last. #370 fixes that, and then these belong here too
        cases.RemoveAll(c => c.Flex.Kind is TreeEdits.Kind.Move && c.Lite is { Kind: TreeEdits.Kind.Delete, Sense: 'a' });
        // all trees of up to 3 senses, and a part of the bigger ones, which take minutes
        // The sync also moves the subsenses of what FieldWorks moved, to put them behind it. So an order of those from FW Lite is only kept when it is there by then
        cases = [.. cases.Where(c => c.Tree.Items.Count < 4),
            .. cases.Where(c => c.Tree.Items.Count == 4).Where((c, i) => i % 11 == (int)timing || (timing is Timing.Together && c.FwLiteReordersWithinWhatFieldWorksMoves))];
        foreach (var c in cases) await Create(c);
        await _fixture.SyncService.Import(CrdtApi, FwDataApi);
        var snapshot = await _fixture.RegenerateAndGetSnapshot();
        var dataModel = _fixture.Services.GetRequiredService<DataModel>();
        await using var device = LcmCrdt.Tests.MiniLcmApiFixture.Create(seedWs: false);
        await device.InitializeAsync();
        await device.DataModel.SyncWith(dataModel);

        if (timing is not Timing.LiteEditsLater) foreach (var c in cases) await EditInFwLite(device.Api, c);
        if (timing is Timing.Together) await device.DataModel.SyncWith(dataModel);
        UndoableUnitOfWorkHelper.DoUsingNewOrCurrentUOW("Edit", "Undo edit", FwDataApi.Cache.ServiceLocator.ActionHandler, () =>
        {
            foreach (var c in cases) EditInFieldWorks(c);
        });
        await Sync(snapshot);
        if (timing is not Timing.Together)
        {
            if (timing is Timing.LiteEditsLater) foreach (var c in cases) await EditInFwLite(device.Api, c);
            snapshot = await _fixture.RegenerateAndGetSnapshot();
            await device.DataModel.SyncWith(dataModel);
            await Sync(snapshot);
        }

        List<string> lost = [];
        foreach (var c in cases)
        {
            var senses = (await FwDataApi.GetEntry(c.EntryId))!.Senses;
            var lite = (await CrdtApi.GetEntry(c.EntryId))!.Senses;
            var description = $"{timing}\t{c.Tree}\t{c.Flex}\t{c.Lite}\t{Write(c, senses)}";
            if (!senses.Select(s => (s.Id, s.ParentSenseId)).SequenceEqual(lite.Select(s => (s.Id, s.ParentSenseId)))) lost.Add($"{description}\tFW Lite has {Write(c, lite)}");
            foreach (var fault in TreeEdits.WhatIsLost(c.Tree, c.Flex, c.Lite, ToList(c, senses)).Where(fault => timing is Timing.Together || !IsByChance(fault, lite))) lost.Add($"{description}\t{fault}");
        }
        output.WriteLine($"{cases.Count} cases, {lost.Count} faults");
        (await Sync(await _fixture.RegenerateAndGetSnapshot())).Should().Be(new SyncResult(0, 0));
        lost.Should().BeEmpty();
    }

    /// <summary>
    /// When neither side knew of the other's move yet, both can have put a sense between the same two. Those share a position, and their ids decide
    /// </summary>
    private static bool IsByChance(string fault, List<Sense> senses) =>
        fault.StartsWith("order", StringComparison.Ordinal) && senses.DistinctBy(s => s.Order).Count() < senses.Count;

    private static List<TreeEdits.Item> ToList(Case c, IEnumerable<Sense> senses) =>
        [.. senses.Select(s => new TreeEdits.Item(c.Name(s.Id), s.ParentSenseId is { } id ? c.Name(id) : null, s.Definition["en"].GetPlainText() is { Length: > 0 }))];
    private static string Write(Case c, IEnumerable<Sense> senses) => TreeEdits.Write(ToList(c, senses));

    private async Task Create(Case c)
    {
        c.EntryId = (await FwDataApi.CreateEntry(new Entry { LexemeForm = { { "en", $"entry {Guid.NewGuid()}" } } })).Id;
        UndoableUnitOfWorkHelper.DoUsingNewOrCurrentUOW("Edit", "Undo edit", FwDataApi.Cache.ServiceLocator.ActionHandler, () =>
        {
            foreach (var item in c.Tree.Items) CreateInFieldWorks(c, item.Name, item.Parent, int.MaxValue);
        });
    }

    private void CreateInFieldWorks(Case c, char name, char? parent, int index)
    {
        var sense = FwDataApi.Cache.ServiceLocator.GetInstance<ILexSenseFactory>().Create(c.Ids[name] = Guid.NewGuid());
        var siblings = Siblings(c, parent);
        siblings.Insert(Math.Min(index, siblings.Count), sense);
        sense.Gloss.set_String(FwDataApi.Cache.DefaultAnalWs, name.ToString());
    }

    private void EditInFieldWorks(Case c)
    {
        var edit = c.Flex;
        switch (edit.Kind)
        {
            case TreeEdits.Kind.Add:
                CreateInFieldWorks(c, edit.Sense, edit.Parent, edit.Index);
                break;
            case TreeEdits.Kind.Delete:
                FwSense(c, edit.Sense).Delete();
                break;
            case TreeEdits.Kind.EditText:
                FwSense(c, edit.Sense).Definition.set_String(FwDataApi.Cache.DefaultAnalWs, "edited");
                break;
            default:
                var siblings = Siblings(c, edit.Parent);
                var sense = FwSense(c, edit.Sense);
                var others = siblings.Where(s => s != sense).ToList();
                siblings.Insert(edit.Index < others.Count ? siblings.IndexOf(others[edit.Index]) : siblings.Count, sense);
                break;
        }
    }

    private static async Task EditInFwLite(IMiniLcmApi api, Case c)
    {
        var edit = c.Lite;
        switch (edit.Kind)
        {
            case TreeEdits.Kind.Add:
                c.Ids[edit.Sense] = Guid.NewGuid();
                await api.CreateSense(c.EntryId, new Sense { Id = c.Ids[edit.Sense], Gloss = { { "en", "new" } } }, Between());
                break;
            case TreeEdits.Kind.Delete:
                await api.DeleteSense(c.EntryId, c.Ids[edit.Sense]);
                break;
            case TreeEdits.Kind.EditText:
                await api.UpdateSense(c.EntryId, c.Ids[edit.Sense], new UpdateObjectInput<Sense>().Set(s => s.Definition["en"], new RichString("edited", "en")));
                break;
            default:
                // the editor moves the subsenses along
                var before = (await api.GetEntry(c.EntryId))!;
                await api.UpdateEntry(before, before with { Senses = [.. edit.Order.Select(name => before.Senses.Single(s => s.Id == c.Ids[name]))] });
                break;
        }

        BetweenPosition Between()
        {
            var i = edit.Order.IndexOf(edit.Sense);
            return new BetweenPosition(i == 0 ? null : c.Ids[edit.Order[i - 1]], i == edit.Order.Length - 1 ? null : c.Ids[edit.Order[i + 1]]);
        }
    }

    private ILcmOwningSequence<ILexSense> Siblings(Case c, char? parent) =>
        parent is { } name ? FwSense(c, name).SensesOS : FwDataApi.EntriesRepository.GetObject(c.EntryId).SensesOS;
    private ILexSense FwSense(Case c, char name) => FwDataApi.Cache.ServiceLocator.GetInstance<ILexSenseRepository>().GetObject(c.Ids[name]);

    // a sense inside itself makes LCM loop forever without ever awaiting, so xunit's own timeout wouldn't fire
    private Task<SyncResult> Sync(ProjectSnapshot snapshot)
    {
        return Task.Run(() => _fixture.SyncService.Sync(CrdtApi, FwDataApi, snapshot)).WaitAsync(TimeSpan.FromMinutes(8));
    }
}
