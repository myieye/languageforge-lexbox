using FwDataMiniLcmBridge.Api;
using FwDataMiniLcmBridge.Tests.Fixtures;
using MiniLcm.Models;
using SIL.LCModel;
using SIL.LCModel.Core.Text;
using SIL.LCModel.Infrastructure;

namespace FwDataMiniLcmBridge.Tests;

// What LibLCM does by itself with reversal indexes. FW Lite's model relies on this, so a LibLCM update that changes it
// should fail here.
[Collection(ProjectLoaderFixture.Name)]
public class ReversalIndexLcmBehaviourTests(ProjectLoaderFixture fixture)
{
    private FwDataMiniLcmApi NewApi(string name) => fixture.NewProjectApi("reversal-behaviour-" + name, "en", "en");

    private static void Uow(FwDataMiniLcmApi api, Action action) =>
        UndoableUnitOfWorkHelper.DoUsingNewOrCurrentUOW("test", "undo test", api.Cache.ServiceLocator.ActionHandler, action);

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
    public void AnIndexHasItsOwnPartOfSpeechList()
    {
        var api = NewApi("index");
        IReversalIndex index = null!;
        Uow(api, () => index = Index(api));
        index.PartsOfSpeechOA.Should().NotBeNull();
        index.PartsOfSpeechOA.Should().NotBe(api.Cache.LangProject.PartsOfSpeechOA);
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
        fruit.SensesRS.Should().Equal(a, a);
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
        index.EntriesOC.Select(e => e.LongName).Should().BeEquivalentTo("shared", "only a", "only b");
        index.EntriesOC.Should().OnlyContain(e => e.SensesRS.Contains(a));
        index.EntriesOC.Single(e => e.LongName == "shared").SensesRS.Should().Equal(a, a);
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
        fruit.LongName.Should().Be("fruit fruta");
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
        Uow(api, () => fruit.PartOfSpeechRA = main);
        fruit.PartOfSpeechRA.Should().Be(main);
    }

    [Fact]
    public async Task SubentriesKeepTheirStoredOrder()
    {
        var api = NewApi("order");
        var (a, _, _, _) = await TwoSenses(api);
        Type(api, a, "fruit: pear; fruit: apple");
        Index(api).EntriesOC.Single().SubentriesOS.Select(e => e.ShortName).Should().Equal("pear", "apple");
    }

    [Fact]
    public async Task AddingAnEntry_ChangesTheDateOfTheIndex()
    {
        var api = NewApi("date-modified");
        var (a, _, _, _) = await TwoSenses(api);
        var index = Index(api);
        var before = index.DateModified;
        Type(api, a, "new");
        index.DateModified.Should().NotBe(before);
    }
}
