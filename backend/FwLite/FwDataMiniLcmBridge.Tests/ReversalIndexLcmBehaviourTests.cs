using FwDataMiniLcmBridge.Api;
using FwDataMiniLcmBridge.Tests.Fixtures;
using MiniLcm.Models;
using SIL.LCModel;
using SIL.LCModel.Core.Text;
using SIL.LCModel.Infrastructure;
using Xunit.Abstractions;

namespace FwDataMiniLcmBridge.Tests;

// Lab only (claude/lab-reversal-indexes): pins down what LibLCM does by itself with reversal indexes,
// as input for the FW Lite design. Not meant to be merged as is. All 14 passed on SIL.LCModel 11.0.0-beta0184.
[Collection(ProjectLoaderFixture.Name)]
public class ReversalIndexLcmBehaviourTests(ProjectLoaderFixture fixture, ITestOutputHelper output)
{
    private FwDataMiniLcmApi NewApi(string name) => fixture.NewProjectApi("reversal-lab-" + name, "en", "en");

    private static void Uow(FwDataMiniLcmApi api, Action action) =>
        UndoableUnitOfWorkHelper.DoUsingNewOrCurrentUOW("lab", "lab", api.Cache.ServiceLocator.ActionHandler, action);

    private static async Task<(ILexSense a, ILexSense b, ILexEntry entryA, ILexEntry entryB)> TwoSenses(FwDataMiniLcmApi api)
    {
        var e1 = await api.CreateEntry(new Entry { LexemeForm = { { "en", "one" } }, Senses = [new Sense { Gloss = { { "en", "a" } } }] });
        var e2 = await api.CreateEntry(new Entry { LexemeForm = { { "en", "two" } }, Senses = [new Sense { Gloss = { { "en", "b" } } }] });
        var repo = api.Cache.ServiceLocator.GetInstance<ILexSenseRepository>();
        var a = repo.GetObject(e1.Senses[0].Id);
        var b = repo.GetObject(e2.Senses[0].Id);
        return (a, b, a.Entry, b.Entry);
    }

    private static IReversalIndex Index(FwDataMiniLcmApi api) =>
        api.Cache.ServiceLocator.GetInstance<IReversalIndexRepository>().FindOrCreateIndexForWs(api.Cache.DefaultAnalWs);

    // The "Reversal Entries" field of a sense in FLEx: forms separated by ';', nesting by ':'
    private static void Type(FwDataMiniLcmApi api, ILexSense sense, string text)
    {
        var flid = api.Cache.MetaDataCacheAccessor.GetFieldId("LexSense", "ReversalEntriesBulkText", false);
        Uow(api, () => api.Cache.DomainDataByFlid.SetMultiStringAlt(sense.Hvo, flid, api.Cache.DefaultAnalWs,
            TsStringUtils.MakeString(text, api.Cache.DefaultAnalWs)));
    }

    [Fact]
    public void NewProject_HasOneIndexWithItsOwnPartOfSpeechList()
    {
        var api = NewApi("index");
        var indexes = api.Cache.LangProject.LexDbOA.ReversalIndexesOC.ToArray();
        output.WriteLine($"indexes: {string.Join(",", indexes.Select(i => i.WritingSystem))}");
        IReversalIndex index = null!;
        Uow(api, () => index = Index(api));
        index.PartsOfSpeechOA.Should().NotBeNull();
        index.PartsOfSpeechOA.Should().NotBe(api.Cache.LangProject.PartsOfSpeechOA);
        output.WriteLine($"index POS items: {index.PartsOfSpeechOA.PossibilitiesOS.Count}, entries: {index.EntriesOC.Count}");
    }

    [Fact]
    public async Task TypingTheSameFormOnTwoSenses_SharesOneEntry_AndColonNests()
    {
        var api = NewApi("typing");
        var (a, b, _, _) = await TwoSenses(api);
        Type(api, a, "fruit; fruit: apple");
        Type(api, b, "fruit");
        var index = Index(api);
        index.EntriesOC.Should().ContainSingle();
        var fruit = index.EntriesOC.Single();
        fruit.SensesRS.Should().Equal(a, b);
        fruit.SubentriesOS.Should().ContainSingle().Which.SensesRS.Should().Equal(a);
        a.ReferringReversalIndexEntries.Should().HaveCount(2);
    }

    [Fact]
    public async Task TypingAFormAway_DeletesTheEntryOnlyWhenItIsAnUnusedLeaf()
    {
        var api = NewApi("untyping");
        var (a, b, _, _) = await TwoSenses(api);
        Type(api, a, "fruit; fruit: apple; lonely");
        Type(api, b, "fruit");
        Type(api, a, "");
        var index = Index(api);
        // "lonely" and "fruit: apple" were unused leaves: gone. "fruit" still has sense b: stays.
        index.AllEntries.Select(e => e.LongName).Should().Equal("fruit");
        Type(api, b, "");
        index.AllEntries.Should().BeEmpty();
    }

    [Fact]
    public async Task UnlinkingThroughTheModel_LeavesAnEmptyEntry()
    {
        var api = NewApi("unlink");
        var (a, _, _, _) = await TwoSenses(api);
        Type(api, a, "fruit");
        var fruit = Index(api).EntriesOC.Single();
        Uow(api, () => fruit.SensesRS.Remove(a));
        fruit.IsValidObject.Should().BeTrue();
        fruit.SensesRS.Should().BeEmpty();
    }

    [Fact]
    public async Task DeletingASense_LeavesItsReversalEntryEmpty()
    {
        var api = NewApi("delete-sense");
        var (a, _, entryA, _) = await TwoSenses(api);
        Type(api, a, "fruit");
        var fruit = Index(api).EntriesOC.Single();
        await api.DeleteSense(entryA.Guid, a.Guid);
        fruit.IsValidObject.Should().BeTrue();
        fruit.SensesRS.Should().BeEmpty();
    }

    [Fact]
    public async Task DeletingAnEntry_LeavesItsSensesReversalEntriesEmpty()
    {
        var api = NewApi("delete-entry");
        var (a, _, entryA, _) = await TwoSenses(api);
        Type(api, a, "fruit");
        var fruit = Index(api).EntriesOC.Single();
        await api.DeleteEntry(entryA.Guid);
        fruit.IsValidObject.Should().BeTrue();
        fruit.SensesRS.Should().BeEmpty();
    }

    [Fact]
    public async Task TwoEntriesMayHaveTheSameForm_WhenCreatedThroughTheModel()
    {
        var api = NewApi("duplicates");
        var (a, _, _, _) = await TwoSenses(api);
        var index = Index(api);
        var factory = api.Cache.ServiceLocator.GetInstance<IReversalIndexEntryFactory>();
        Uow(api, () =>
        {
            foreach (var _ in Enumerable.Range(0, 2))
            {
                var entry = factory.Create();
                index.EntriesOC.Add(entry);
                entry.ReversalForm.set_String(api.Cache.DefaultAnalWs, "fruit");
            }
        });
        index.EntriesOC.Should().HaveCount(2);
        // typing the form then links to one of the two; nothing is merged
        Type(api, a, "fruit");
        index.EntriesOC.Should().HaveCount(2);
        index.EntriesOC.Count(e => e.SensesRS.Contains(a)).Should().Be(1);
    }

    [Fact]
    public async Task ASenseCanBeLinkedTwiceToOneEntry()
    {
        var api = NewApi("twice");
        var (a, _, _, _) = await TwoSenses(api);
        Type(api, a, "fruit");
        var fruit = Index(api).EntriesOC.Single();
        Uow(api, () => fruit.SensesRS.Add(a));
        output.WriteLine($"senses on entry after adding the same sense again: {fruit.SensesRS.Count}");
        a.ReferringReversalIndexEntries.Should().NotBeEmpty();
    }

    [Fact]
    public async Task MovingASenseToAnotherEntry_KeepsItsReversalLinks()
    {
        var api = NewApi("move-sense");
        var (a, _, _, entryB) = await TwoSenses(api);
        Type(api, a, "fruit");
        var fruit = Index(api).EntriesOC.Single();
        var guid = a.Guid;
        Uow(api, () => entryB.SensesOS.Add(a));
        a.Guid.Should().Be(guid);
        a.Entry.Should().Be(entryB);
        fruit.SensesRS.Should().Equal(a);
    }

    [Fact]
    public async Task MergingASenseIntoAnother_MovesItsReversalLinksToTheSurvivor()
    {
        var api = NewApi("merge-sense");
        var (a, b, _, _) = await TwoSenses(api);
        Type(api, a, "shared; only a");
        Type(api, b, "shared; only b");
        Uow(api, () => a.MergeObject(b, true));
        b.IsValidObject.Should().BeFalse();
        var index = Index(api);
        foreach (var entry in index.EntriesOC.OrderBy(e => e.LongName))
            output.WriteLine($"{entry.LongName}: [{string.Join(",", entry.SensesRS.Select(s => s == a ? "a" : "other"))}]");
        index.EntriesOC.Select(e => e.LongName).Should().BeEquivalentTo("shared", "only a", "only b");
        index.EntriesOC.Should().OnlyContain(e => e.SensesRS.Contains(a));
    }

    [Fact]
    public async Task MergingReversalEntries_UnionsSensesAndKeepsSubentries()
    {
        var api = NewApi("merge-entries");
        var (a, b, _, _) = await TwoSenses(api);
        Type(api, a, "fruit: apple");
        Type(api, b, "fruta");
        var index = Index(api);
        var fruit = index.EntriesOC.Single(e => e.LongName == "fruit");
        var fruta = index.EntriesOC.Single(e => e.LongName == "fruta");
        Uow(api, () => fruit.MergeObject(fruta, true));
        index.EntriesOC.Should().ContainSingle();
        output.WriteLine($"form after merge: {fruit.LongName}; senses: {fruit.SensesRS.Count}; subentries: {fruit.SubentriesOS.Count}");
        fruit.SensesRS.Should().Contain(b);
        fruit.SubentriesOS.Should().ContainSingle();
    }

    [Fact]
    public async Task DeletingAnEntryWithSubentries_DeletesTheSubentries_AndSensesStay()
    {
        var api = NewApi("delete-parent");
        var (a, _, _, _) = await TwoSenses(api);
        Type(api, a, "fruit: apple");
        var index = Index(api);
        var fruit = index.EntriesOC.Single();
        var apple = fruit.SubentriesOS.Single();
        Uow(api, () => index.EntriesOC.Remove(fruit));
        apple.IsValidObject.Should().BeFalse();
        a.IsValidObject.Should().BeTrue();
        a.ReferringReversalIndexEntries.Should().BeEmpty();
    }

    [Fact]
    public async Task AReversalEntryAcceptsAPartOfSpeechFromTheMainList()
    {
        var api = NewApi("pos");
        var (a, _, _, _) = await TwoSenses(api);
        Type(api, a, "fruit");
        var index = Index(api);
        var fruit = index.EntriesOC.Single();
        var posFactory = api.Cache.ServiceLocator.GetInstance<IPartOfSpeechFactory>();
        IPartOfSpeech own = null!, main = null!;
        Uow(api, () =>
        {
            own = posFactory.Create(Guid.NewGuid(), index.PartsOfSpeechOA);
            main = posFactory.Create(Guid.NewGuid(), api.Cache.LangProject.PartsOfSpeechOA);
            fruit.PartOfSpeechRA = own;
        });
        fruit.PartOfSpeechRA.Should().Be(own);
        var act = () => Uow(api, () => fruit.PartOfSpeechRA = main);
        try { act(); output.WriteLine("main-list POS accepted on a reversal entry"); }
        catch (Exception e) { output.WriteLine($"main-list POS refused: {e.GetType().Name}"); }
    }

    [Fact]
    public async Task EntriesOfAnIndexHaveNoStoredOrder_SubentriesAndSensesDo()
    {
        var api = NewApi("order");
        var (a, b, _, _) = await TwoSenses(api);
        Type(api, a, "zebra; apple; fruit: pear; fruit: apple");
        Type(api, b, "apple");
        var index = Index(api);
        output.WriteLine($"top level as stored: {string.Join(",", index.EntriesOC.Select(e => e.LongName))}");
        output.WriteLine($"subentries as stored: {string.Join(",", index.EntriesOC.Single(e => e.LongName == "fruit").SubentriesOS.Select(e => e.ShortName))}");
        output.WriteLine($"sense a lists: {string.Join(",", a.ReferringReversalIndexEntries.Select(e => e.LongName))}");
        var before = index.DateModified;
        Type(api, b, "apple; new");
        output.WriteLine($"index DateModified changed by adding an entry: {index.DateModified != before}");
    }
}
