using FluentAssertions.Execution;
using FwLiteProjectSync.Tests.Fixtures;
using LcmCrdt;
using LcmCrdt.Changes;
using LcmCrdt.Tests.Utils;
using LexCore.Sync;
using Microsoft.Extensions.DependencyInjection;
using MiniLcm;
using MiniLcm.Models;
using SIL.Harmony;
using SIL.Harmony.Changes;
using SIL.LCModel;
using SIL.LCModel.Infrastructure;
using SystemTextJsonPatch;

namespace FwLiteProjectSync.Tests;

/// <summary>
/// LCM and the CRDT number homographs by the same rules, so one sync is enough and the next one has nothing to change.
/// </summary>
public class HomographSyncTests(SyncFixture fixture) : IClassFixture<SyncFixture>, IAsyncLifetime
{
    private readonly CrdtFwdataProjectSyncService _syncService = fixture.SyncService;

    public Task InitializeAsync()
    {
        fixture.DeleteSyncSnapshot();
        return Task.CompletedTask;
    }

    public async Task DisposeAsync()
    {
        await foreach (var entry in fixture.FwDataApi.GetAllEntries()) await fixture.FwDataApi.DeleteEntry(entry.Id);
        if ((await fixture.CrdtApi.GetWritingSystems()).Vernacular.Length > 0)
        {
            foreach (var entry in await fixture.CrdtApi.GetAllEntries().ToArrayAsync()) await fixture.CrdtApi.DeleteEntry(entry.Id);
        }
        fixture.DeleteSyncSnapshot();
    }

    [Fact]
    [Trait("Category", "Integration")]
    public async Task EditingLexemeFormOfHomographInCrdt_DoesNotEcho()
    {
        var (snapshot, a, b, c) = await CreateSyncedHomographs("run");

        await EditInCrdt(a.Id, e => e.LexemeForm["en"] = "jog");
        var secondSync = await SyncTwice(snapshot);

        (await fixture.FwDataApi.GetEntry(a.Id))!.LexemeForm["en"].Should().Be("jog");

        await AssertHomographNumbersMatch(secondSync, a.Id, b.Id, c.Id);
    }

    [Fact]
    [Trait("Category", "Integration")]
    public async Task EditingCitationFormOfHomographInCrdt_DoesNotEcho()
    {
        var (snapshot, a, b, c) = await CreateSyncedHomographs("run");

        await EditInCrdt(b.Id, e => e.CitationForm["en"] = "sprint");
        var secondSync = await SyncTwice(snapshot);

        (await fixture.FwDataApi.GetEntry(b.Id))!.CitationForm["en"].Should().Be("sprint");

        await AssertHomographNumbersMatch(secondSync, a.Id, b.Id, c.Id);
    }

    [Fact]
    [Trait("Category", "Integration")]
    public async Task DeletingMiddleHomographInCrdt_DoesNotEcho()
    {
        var (snapshot, a, b, c) = await CreateSyncedHomographs("run");

        await fixture.CrdtApi.DeleteEntry(b.Id);
        var secondSync = await SyncTwice(snapshot);

        (await fixture.FwDataApi.GetEntry(b.Id)).Should().BeNull();

        await AssertHomographNumbersMatch(secondSync, a.Id, c.Id);
    }

    /// <summary>One word each, at the same time</summary>
    [Fact]
    [Trait("Category", "Integration")]
    public async Task TheSameWordAddedOnBothSides_GetsTheSameNumbers()
    {
        await _syncService.Import(fixture.CrdtApi, fixture.FwDataApi);
        var snapshot = await fixture.RegenerateAndGetSnapshot();
        var a = await fixture.CrdtApi.CreateEntry(new() { LexemeForm = { { "en", "run" } } });
        var b = await fixture.FwDataApi.CreateEntry(new() { LexemeForm = { { "en", "run" } } });

        await AssertHomographNumbersMatch(await SyncTwice(snapshot), a.Id, b.Id);
        new[] { await NumberInCrdt(a.Id), await NumberInCrdt(b.Id) }.Should().BeEquivalentTo([1, 2]);
    }

    /// <summary>
    /// liblcm counts a word without a morph type (n) in every group when it numbers a new one, but as a stem when one is changed or deleted.
    /// So its numbers depend on the order, and the CRDT, which counts it as a stem, has to take them over. s is a stem, p a prefix.
    /// </summary>
    [Theory]
    [InlineData("n p")]
    [InlineData("p n")]
    [InlineData("n p s")]
    [InlineData("n s p")]
    [InlineData("s n p")]
    [InlineData("p s n")]
    [InlineData("n p p")]
    [Trait("Category", "Integration")]
    public async Task WordsWithoutAMorphType_HaveTheNumbersOfFieldWorks(string morphTypes)
    {
        await _syncService.Import(fixture.CrdtApi, fixture.FwDataApi);
        foreach (var deleteInLite in new[] { false, true })
        {
            var snapshot = await fixture.RegenerateAndGetSnapshot();
            var ids = morphTypes.Split(' ').Select(CreateInFwData).ToList();
            await AssertHomographNumbersMatch(await SyncTwice(snapshot), [.. ids]);

            snapshot = await fixture.RegenerateAndGetSnapshot();
            // Another word joins in FW Lite
            var added = (await fixture.CrdtApi.CreateEntry(new() { LexemeForm = { { "en", "run" } } })).Id;
            await AssertHomographNumbersMatch(await SyncTwice(snapshot), [.. ids, added]);

            while (ids.Count > 0)
            {
                snapshot = await fixture.RegenerateAndGetSnapshot();
                await (deleteInLite ? (IMiniLcmApi)fixture.CrdtApi : fixture.FwDataApi).DeleteEntry(ids[^1]);
                ids.RemoveAt(ids.Count - 1);
                await AssertHomographNumbersMatch(await SyncTwice(snapshot), [.. ids, added]);
            }
            snapshot = await fixture.RegenerateAndGetSnapshot();
            await fixture.FwDataApi.DeleteEntry(added);
            await SyncTwice(snapshot);
        }

        Guid CreateInFwData(string morphType)
        {
            var services = fixture.FwDataApi.Cache.ServiceLocator;
            ILexEntry entry = null!;
            // As FLEx does it, see LexEntryFactory.Create: numbered when it has its form and morph type
            NonUndoableUnitOfWorkHelper.Do(fixture.FwDataApi.Cache.ActionHandlerAccessor, () =>
            {
                var type = morphType switch
                {
                    "s" => services.GetInstance<IMoMorphTypeRepository>().GetObject(MoMorphTypeTags.kguidMorphStem),
                    "p" => services.GetInstance<IMoMorphTypeRepository>().GetObject(MoMorphTypeTags.kguidMorphPrefix),
                    _ => null
                };
                entry = services.GetInstance<ILexEntryFactory>().Create();
                IMoForm form = morphType == "p" ? services.GetInstance<IMoAffixAllomorphFactory>().Create() : services.GetInstance<IMoStemAllomorphFactory>().Create();
                entry.LexemeFormOA = form;
                form.MorphTypeRA = type;
                form.Form.SetVernacularDefaultWritingSystem("run");
            });
            return entry.Guid;
        }
    }

    /// <summary>liblcm corrects a number as soon as it is set, so a new order needs all of them at once</summary>
    [Fact]
    [Trait("Category", "Integration")]
    public async Task AnOrderChosenInFieldWorks_IsKept_AlsoWhenOthersComeAndGo()
    {
        var (snapshot, a, b, c) = await CreateSyncedHomographs("run");
        SetNumbersInFwData((a.Id, 3), (b.Id, 1), (c.Id, 2));
        var d = await fixture.CrdtApi.CreateEntry(new() { LexemeForm = { { "en", "run" } } });

        await AssertHomographNumbersMatch(await SyncTwice(snapshot), a.Id, b.Id, c.Id, d.Id);
        new[] { await NumberInCrdt(a.Id), await NumberInCrdt(b.Id), await NumberInCrdt(c.Id), await NumberInCrdt(d.Id) }.Should().Equal(3, 1, 2, 4);

        snapshot = await fixture.RegenerateAndGetSnapshot();
        await fixture.CrdtApi.DeleteEntry(c.Id);
        await AssertHomographNumbersMatch(await SyncTwice(snapshot), a.Id, b.Id, d.Id);
        new[] { await NumberInCrdt(a.Id), await NumberInCrdt(b.Id), await NumberInCrdt(d.Id) }.Should().Equal(2, 1, 3);
    }

    /// <summary>FieldWorks gets them in another order, and liblcm would number them in that one</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    [Trait("Category", "Integration")]
    public async Task WordsRenamedInLite_KeepTheOrderOfTheRenames(bool reverse)
    {
        var (snapshot, a, b, c) = await CreateSyncedHomographs("run");
        List<Guid> others = [];
        foreach (var form in new[] { "sprint", "walk", "jog" }) others.Add((await fixture.CrdtApi.CreateEntry(new() { LexemeForm = { { "en", form } } })).Id);
        await _syncService.Sync(fixture.CrdtApi, fixture.FwDataApi, snapshot);
        snapshot = await fixture.RegenerateAndGetSnapshot();
        if (reverse) others.Reverse();
        foreach (var id in others) await EditInCrdt(id, entry => entry.LexemeForm["en"] = "run");

        await AssertHomographNumbersMatch(await SyncTwice(snapshot), [a.Id, b.Id, c.Id, .. others]);
        new[] { await NumberInCrdt(others[0]), await NumberInCrdt(others[1]), await NumberInCrdt(others[2]) }.Should().Equal(4, 5, 6);
    }

    /// <summary>The number that it has in FieldWorks belongs to its headword there</summary>
    [Fact]
    [Trait("Category", "Integration")]
    public async Task AWordRenamedInLite_DoesNotPushItselfBeforeOthers_WhenFieldWorksGaveItANumber()
    {
        var (snapshot, a, b, c) = await CreateSyncedHomographs("run");
        var d = await fixture.CrdtApi.CreateEntry(new() { LexemeForm = { { "en", "walk" } } });
        var e = await fixture.CrdtApi.CreateEntry(new() { LexemeForm = { { "en", "walk" } } });
        await _syncService.Sync(fixture.CrdtApi, fixture.FwDataApi, snapshot);
        snapshot = await fixture.RegenerateAndGetSnapshot();
        SetNumbersInFwData((d.Id, 2), (e.Id, 1));
        await EditInCrdt(e.Id, entry => entry.LexemeForm["en"] = "run");

        await AssertHomographNumbersMatch(await SyncTwice(snapshot), a.Id, b.Id, c.Id, d.Id, e.Id);
        new[] { await NumberInCrdt(a.Id), await NumberInCrdt(b.Id), await NumberInCrdt(c.Id), await NumberInCrdt(d.Id), await NumberInCrdt(e.Id) }
            .Should().Equal(1, 2, 3, 0, 4);
    }

    /// <summary>
    /// Send/Receive can leave the same number on several words. Then FieldWorks doesn't say which comes first, but FW Lite still knows
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    [Trait("Category", "Integration")]
    public async Task WhenFieldWorksHasTheSameNumberTwice_TheOrderStays(bool reverse)
    {
        var (snapshot, a, b, c) = await CreateSyncedHomographs("run");
        Guid[] order = reverse ? [c.Id, b.Id, a.Id] : [a.Id, b.Id, c.Id];
        SetNumbersInFwData([.. order.Select((id, i) => (id, i + 1))]);
        await SyncTwice(snapshot);
        snapshot = await fixture.RegenerateAndGetSnapshot();
        SetNumbersInFwData([.. order.Select((id, i) => (id, i == 2 ? 2 : 1))]);

        await AssertHomographNumbersMatch(await SyncTwice(snapshot), order);
        foreach (var (i, id) in order.Index()) (await NumberInCrdt(id)).Should().Be(i + 1);
    }

    /// <summary>
    /// A word deleted with an app from before leaves the others as they were, also after the upgrade. The next sync corrects this group,
    /// because FieldWorks doesn't accept such numbers
    /// </summary>
    [Fact]
    [Trait("Category", "Integration")]
    public async Task NumbersThatAnOlderAppLeftWrong_AreCorrectedInTheNextSync()
    {
        var (snapshot, a, b, c) = await CreateSyncedHomographs("run");
        var commit = SyncedCommit.Create(DateTimeOffset.UtcNow.AddSeconds(1), new DeleteChange<Entry>(a.Id));
        commit.ChangeEntities.Single().AuthoredModelVersion = LcmCrdtKernel.HomographsModelVersion - 1;
        await ((ISyncable)fixture.Services.GetRequiredService<DataModel>()).AddRangeFromSync([commit]);
        new[] { await NumberInCrdt(b.Id), await NumberInCrdt(c.Id) }.Should().Equal(2, 3);

        await AssertHomographNumbersMatch(await SyncTwice(snapshot), b.Id, c.Id);
        new[] { await NumberInCrdt(b.Id), await NumberInCrdt(c.Id) }.Should().Equal(1, 2);
    }

    /// <summary>Send/Receive or an old import can leave zeros and gaps. What an import copies stays until the group changes, new words are numbered at once</summary>
    [Theory]
    [InlineData(true, 0, 0)]
    [InlineData(true, 0, 1)]
    [InlineData(true, 2, 0)]
    [InlineData(true, 3, 3)]
    [InlineData(false, 0, 0)]
    [InlineData(false, 0, 1)]
    [InlineData(false, 2, 0)]
    [InlineData(false, 3, 3)]
    [Trait("Category", "Integration")]
    public async Task WrongNumbersInFieldWorks(bool imported, int first, int second)
    {
        if (!imported) await _syncService.Import(fixture.CrdtApi, fixture.FwDataApi);
        var snapshot = imported ? null : await fixture.RegenerateAndGetSnapshot();
        var a = await fixture.FwDataApi.CreateEntry(new() { LexemeForm = { { "en", "run" } } });
        var b = await fixture.FwDataApi.CreateEntry(new() { LexemeForm = { { "en", "run" } } });
        var alone = await fixture.FwDataApi.CreateEntry(new() { LexemeForm = { { "en", "walk" } } });
        SetNumbersInFwData((a.Id, first), (b.Id, second), (alone.Id, first));

        if (imported)
        {
            await _syncService.Import(fixture.CrdtApi, fixture.FwDataApi);
            new[] { await NumberInCrdt(a.Id), await NumberInCrdt(b.Id), await NumberInCrdt(alone.Id) }.Should().Equal(first, second, first);
            await fixture.Services.GetRequiredService<DataModel>().RegenerateSnapshots();
            new[] { await NumberInCrdt(a.Id), await NumberInCrdt(b.Id), await NumberInCrdt(alone.Id) }.Should().Equal(first, second, first);
            await AssertHomographNumbersMatch(await SyncTwice(await fixture.RegenerateAndGetSnapshot()), a.Id, b.Id, alone.Id);
            snapshot = await fixture.RegenerateAndGetSnapshot();
        }

        var c = await fixture.CrdtApi.CreateEntry(new() { LexemeForm = { { "en", "run" } } });
        await AssertHomographNumbersMatch(await SyncTwice(snapshot!), a.Id, b.Id, c.Id, alone.Id);
        new[] { await NumberInCrdt(a.Id), await NumberInCrdt(b.Id), await NumberInCrdt(c.Id) }.Should().BeEquivalentTo([1, 2, 3]);
        await fixture.Services.GetRequiredService<DataModel>().RegenerateSnapshots();
        new[] { await NumberInCrdt(a.Id), await NumberInCrdt(b.Id), await NumberInCrdt(c.Id) }.Should().BeEquivalentTo([1, 2, 3]);
    }

    /// <summary>Old projects have words without a headword that still have a number. Writing it again would only change their date</summary>
    [Fact]
    [Trait("Category", "Integration")]
    public async Task WhenFieldWorksClearsTheNumbersOfWordsWithoutAHeadword_TheyAreNotWrittenAgain()
    {
        var a = await fixture.FwDataApi.CreateEntry(new() { CitationForm = { { "en", "run" } } });
        var b = await fixture.FwDataApi.CreateEntry(new() { CitationForm = { { "en", "run" } } });
        foreach (var entry in new[] { a, b }) await fixture.FwDataApi.UpdateEntry(entry, entry with { CitationForm = new() });
        SetNumbersInFwData((a.Id, 1), (b.Id, 2));
        await _syncService.Import(fixture.CrdtApi, fixture.FwDataApi);
        var snapshot = await fixture.RegenerateAndGetSnapshot();
        (await NumberInCrdt(b.Id)).Should().Be(2);

        SetNumbersInFwData((a.Id, 0), (b.Id, 0));
        var repository = fixture.FwDataApi.Cache.ServiceLocator.GetInstance<ILexEntryRepository>();
        var modified = repository.GetObject(b.Id).DateModified;
        (await _syncService.Sync(fixture.CrdtApi, fixture.FwDataApi, snapshot)).FwdataChanges.Should().Be(0);

        repository.GetObject(b.Id).DateModified.Should().Be(modified);
        (await NumberInCrdt(b.Id)).Should().Be(0);
        var secondSync = await _syncService.Sync(fixture.CrdtApi, fixture.FwDataApi, await fixture.RegenerateAndGetSnapshot());
        await AssertHomographNumbersMatch(secondSync, a.Id, b.Id);
    }

    /// <summary>The others move up when it leaves them, and it goes behind them when it comes back</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    [Trait("Category", "Integration")]
    public async Task AWordThatLosesItsHeadword_AndGetsItBack(bool inLite)
    {
        var (snapshot, a, b, c) = await CreateSyncedHomographs("run");
        Guid[] ids = [a.Id, b.Id, c.Id];

        await SetHeadword(b.Id, new(), inLite);
        if (inLite) (await Task.WhenAll(ids.Select(NumberInCrdt))).Should().Equal(1, 0, 2);
        await AssertHomographNumbersMatch(await SyncTwice(snapshot), ids);
        (await Task.WhenAll(ids.Select(NumberInCrdt))).Should().Equal(1, 0, 2);

        snapshot = await fixture.RegenerateAndGetSnapshot();
        await SetHeadword(b.Id, new() { { "en", "run" } }, inLite);
        await AssertHomographNumbersMatch(await SyncTwice(snapshot), ids);
        (await Task.WhenAll(ids.Select(NumberInCrdt))).Should().Equal(1, 3, 2);
    }

    /// <summary>The old numbers mean nothing once the words have a headword, whichever side gives it to them and whether or not FieldWorks took them out</summary>
    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    [Trait("Category", "Integration")]
    public async Task WordsWithAnOldNumberAndNoHeadword_GetOne(bool inLite, bool clearedInFieldWorks)
    {
        var a = await fixture.FwDataApi.CreateEntry(new() { CitationForm = { { "en", "run" } } });
        var b = await fixture.FwDataApi.CreateEntry(new());
        var c = await fixture.FwDataApi.CreateEntry(new());
        SetNumbersInFwData((b.Id, 1), (c.Id, 2));
        await _syncService.Import(fixture.CrdtApi, fixture.FwDataApi);
        Guid[] ids = [a.Id, b.Id, c.Id];
        (await Task.WhenAll(ids.Select(NumberInCrdt))).Should().Equal(0, 1, 2);
        // Nothing changed, so the old numbers stay
        (await _syncService.Sync(fixture.CrdtApi, fixture.FwDataApi, await fixture.RegenerateAndGetSnapshot())).Should().Be(new SyncResult(0, 0));
        (await Task.WhenAll(ids.Select(NumberInCrdt))).Should().Equal(0, 1, 2);

        var snapshot = await fixture.RegenerateAndGetSnapshot();
        if (clearedInFieldWorks) SetNumbersInFwData((b.Id, 0), (c.Id, 0));
        foreach (var id in new[] { c.Id, b.Id }) await SetHeadword(id, new() { { "en", "run" } }, inLite);
        var sync = await _syncService.Sync(fixture.CrdtApi, fixture.FwDataApi, snapshot);
        // What FieldWorks cleared is out of date
        if (inLite) sync.CrdtChanges.Should().Be(0);

        await AssertHomographNumbersMatch(await _syncService.Sync(fixture.CrdtApi, fixture.FwDataApi, await fixture.RegenerateAndGetSnapshot()), ids);
        (await Task.WhenAll(ids.Select(NumberInCrdt))).Should().Equal(1, 3, 2);
    }

    private async Task SetHeadword(Guid id, MultiString form, bool inLite)
    {
        IMiniLcmApi api = inLite ? fixture.CrdtApi : fixture.FwDataApi;
        var entry = (await api.GetEntry(id))!;
        await api.UpdateEntry(entry, entry with { LexemeForm = form });
        (await api.GetEntry(id))!.LexemeForm["en"].Should().Be(form["en"]);
    }

    /// <summary>
    /// FieldWorks asks which writing system to number by when the default changes. If it isn't the default one, the two sides group differently.
    /// FieldWorks' numbers win, in the same sync, and stay
    /// </summary>
    [Fact]
    [Trait("Category", "Integration")]
    public async Task WhenFieldWorksNumbersByAnotherWritingSystem_ItsNumbersWin()
    {
        await fixture.FwDataApi.CreateWritingSystem(new WritingSystem { Id = Guid.NewGuid(), WsId = "fr", Name = "fr", Abbreviation = "fr", Font = "Arial", Type = WritingSystemType.Vernacular });
        await _syncService.Import(fixture.CrdtApi, fixture.FwDataApi);
        var homographWs = fixture.FwDataApi.Cache.LangProject.HomographWs;
        var snapshot = await fixture.RegenerateAndGetSnapshot();
        var a = await fixture.FwDataApi.CreateEntry(new() { LexemeForm = { { "en", "run" }, { "fr", "courir" } } });
        var b = await fixture.FwDataApi.CreateEntry(new() { LexemeForm = { { "en", "run" }, { "fr", "couler" } } });
        try
        {
            SetHomographWs("fr");
            await AssertHomographNumbersMatch(await SyncTwice(snapshot), a.Id, b.Id);
            new[] { await NumberInCrdt(a.Id), await NumberInCrdt(b.Id) }.Should().Equal(0, 0);

            snapshot = await fixture.RegenerateAndGetSnapshot();
            var c = await fixture.CrdtApi.CreateEntry(new() { LexemeForm = { { "en", "run" }, { "fr", "courir" } } });
            new[] { await NumberInCrdt(a.Id), await NumberInCrdt(b.Id), await NumberInCrdt(c.Id) }.Should().BeEquivalentTo([1, 2, 3]);

            await AssertHomographNumbersMatch(await SyncTwice(snapshot), a.Id, b.Id, c.Id);
            (await NumberInCrdt(b.Id)).Should().Be(0);

            // Two groups in FieldWorks are one here, so the same numbers are there twice
            snapshot = await fixture.RegenerateAndGetSnapshot();
            var d = await fixture.FwDataApi.CreateEntry(new() { LexemeForm = { { "en", "run" }, { "fr", "couler" } } });
            fixture.FwDataApi.Cache.ServiceLocator.GetInstance<ILexEntryRepository>().ResetHomographs(null);
            await AssertHomographNumbersMatch(await SyncTwice(snapshot), a.Id, b.Id, c.Id, d.Id);
            new[] { await NumberInCrdt(a.Id), await NumberInCrdt(b.Id), await NumberInCrdt(c.Id), await NumberInCrdt(d.Id) }.Order().Should().Equal(1, 1, 2, 2);
        }
        finally
        {
            SetHomographWs(homographWs);
        }
    }

    /// <summary>Lite sees two words without homographs there, and liblcm would number two zeros in its own order</summary>
    [Fact]
    [Trait("Category", "Integration")]
    public async Task AnOrderChosenInFieldWorks_IsKept_WhenItNumbersByAnotherWritingSystem()
    {
        await fixture.FwDataApi.CreateWritingSystem(new WritingSystem { Id = Guid.NewGuid(), WsId = "de", Name = "de", Abbreviation = "de", Font = "Arial", Type = WritingSystemType.Vernacular });
        await _syncService.Import(fixture.CrdtApi, fixture.FwDataApi);
        var homographWs = fixture.FwDataApi.Cache.LangProject.HomographWs;
        try
        {
            SetHomographWs("de");
            var a = await fixture.FwDataApi.CreateEntry(new() { LexemeForm = { { "en", "run" }, { "de", "laufen" } } });
            var b = await fixture.FwDataApi.CreateEntry(new() { LexemeForm = { { "en", "walk" }, { "de", "laufen" } } });
            var c = await fixture.FwDataApi.CreateEntry(new() { LexemeForm = { { "en", "go" }, { "de", "laufen" } } });
            var d = await fixture.FwDataApi.CreateEntry(new() { LexemeForm = { { "en", "go" }, { "de", "gehen" } } });
            SetHomographWs("de"); // liblcm keeps the homographs by the default writing system until it reads them again, as when the project is opened
            SetNumbersInFwData((a.Id, 1), (b.Id, 2), (c.Id, 3), (d.Id, 0));
            await _syncService.Sync(fixture.CrdtApi, fixture.FwDataApi, await fixture.RegenerateAndGetSnapshot());
            var snapshot = await fixture.RegenerateAndGetSnapshot();

            foreach (var order in new int[][] { [3, 2, 1], [2, 3, 1], [1, 3, 2] })
            {
                SetNumbersInFwData((a.Id, order[0]), (b.Id, order[1]), (c.Id, order[2]));
                await AssertHomographNumbersMatch(await SyncTwice(snapshot), a.Id, b.Id, c.Id, d.Id);
                new[] { await NumberInCrdt(a.Id), await NumberInCrdt(b.Id), await NumberInCrdt(c.Id) }.Should().Equal(order);
                snapshot = await fixture.RegenerateAndGetSnapshot();

                foreach (var id in new[] { a.Id, b.Id, c.Id }) await EditInCrdt(id, e => e.LexemeForm["en"] += "s");
                await AssertHomographNumbersMatch(await SyncTwice(snapshot), a.Id, b.Id, c.Id);
                new[] { await NumberInCrdt(a.Id), await NumberInCrdt(b.Id), await NumberInCrdt(c.Id) }.Should().Equal(order);
                snapshot = await fixture.RegenerateAndGetSnapshot();
            }
        }
        finally
        {
            SetHomographWs(homographWs);
        }
    }

    /// <summary>Each group in Lite then has one word of each group in FieldWorks, so numbering it again would take FieldWorks' order apart</summary>
    [Fact]
    [Trait("Category", "Integration")]
    public async Task AnOrderChosenInFieldWorks_IsKept_WhenBothSidesHaveOtherHomographs()
    {
        await fixture.FwDataApi.CreateWritingSystem(new WritingSystem { Id = Guid.NewGuid(), WsId = "es", Name = "es", Abbreviation = "es", Font = "Arial", Type = WritingSystemType.Vernacular });
        await _syncService.Import(fixture.CrdtApi, fixture.FwDataApi);
        var homographWs = fixture.FwDataApi.Cache.LangProject.HomographWs;
        try
        {
            SetHomographWs("es");
            List<Guid> ids = [];
            // Several, because what goes wrong depends on the order of the ids
            for (var i = 0; i < 6; i++)
            {
                foreach (var (en, es) in new[] { ("run", "ir"), ("run", "andar"), ("walk", "ir"), ("walk", "andar") })
                    ids.Add((await fixture.FwDataApi.CreateEntry(new() { LexemeForm = { { "en", en + i }, { "es", es + i } } })).Id);
            }
            SetHomographWs("es"); // see above
            foreach (var order in new int[][] { [1, 1, 2, 2], [2, 2, 1, 1], [1, 2, 2, 1], [2, 1, 1, 2], [1, 1, 2, 2] })
            {
                var snapshot = await fixture.RegenerateAndGetSnapshot();
                int[] numbers = [.. Enumerable.Repeat(order, 6).SelectMany(o => o)];
                SetNumbersInFwData([.. ids.Zip(numbers)]);
                await AssertHomographNumbersMatch(await SyncTwice(snapshot), [.. ids]);
                (await Task.WhenAll(ids.Select(NumberInCrdt))).Should().Equal(numbers);
            }
        }
        finally
        {
            SetHomographWs(homographWs);
        }
    }

    /// <summary>Both have the number they had before, so only the headword tells. Lite gets the renames in another order</summary>
    [Fact]
    [Trait("Category", "Integration")]
    public async Task HomographsFromTwoOthersInFieldWorks_KeepTheirOrder()
    {
        await _syncService.Import(fixture.CrdtApi, fixture.FwDataApi);
        List<Guid> ids = [];
        foreach (var form in new[] { "walk", "walk", "jog", "jog" }) ids.Add((await fixture.FwDataApi.CreateEntry(new() { LexemeForm = { { "en", form } } })).Id);
        await _syncService.Sync(fixture.CrdtApi, fixture.FwDataApi, await fixture.RegenerateAndGetSnapshot());
        var snapshot = await fixture.RegenerateAndGetSnapshot();

        foreach (var id in new[] { ids[0], ids[3] })
        {
            var entry = (await fixture.FwDataApi.GetEntry(id))!;
            var before = entry.Copy();
            entry.LexemeForm["en"] = "run";
            await fixture.FwDataApi.UpdateEntry(before, entry);
        }
        await AssertHomographNumbersMatch(await SyncTwice(snapshot), [.. ids]);
        (await Task.WhenAll(ids.Select(NumberInCrdt))).Should().Equal(1, 0, 0, 2);
    }

    [Fact]
    [Trait("Category", "Integration")]
    public async Task AWordRestoredInLite_GetsItsPlaceBack_AlsoWhenFieldWorksChangedTheOthers()
    {
        var (snapshot, a, b, c) = await CreateSyncedHomographs("run");
        await fixture.CrdtApi.DeleteEntry(a.Id);
        await _syncService.Sync(fixture.CrdtApi, fixture.FwDataApi, snapshot);
        snapshot = await fixture.RegenerateAndGetSnapshot();

        await fixture.Services.GetRequiredService<DataModel>().AddChange(Guid.NewGuid(), new JsonPatchChange<Entry>(a.Id, new JsonPatchDocument<Entry>().Replace(e => e.DeletedAt, null)));
        SetNumbersInFwData((b.Id, 2), (c.Id, 1));
        await AssertHomographNumbersMatch(await SyncTwice(snapshot), a.Id, b.Id, c.Id);
        new[] { await NumberInCrdt(a.Id), await NumberInCrdt(b.Id), await NumberInCrdt(c.Id) }.Should().Equal(1, 3, 2);
    }

    private async Task<int> NumberInCrdt(Guid id) => (await fixture.CrdtApi.GetEntry(id))!.HomographNumber;

    /// <summary>As FieldWorks' writing system dialog does it</summary>
    private void SetHomographWs(string ws)
    {
        var cache = fixture.FwDataApi.Cache;
        NonUndoableUnitOfWorkHelper.Do(cache.ActionHandlerAccessor, () => cache.LangProject.HomographWs = ws);
        cache.ServiceLocator.GetInstance<ILexEntryRepository>().ResetHomographs(null);
    }

    private void SetNumbersInFwData(params (Guid Id, int Number)[] numbers) =>
        NonUndoableUnitOfWorkHelper.Do(fixture.FwDataApi.Cache.ActionHandlerAccessor, () =>
        {
            foreach (var (id, number) in numbers) fixture.FwDataApi.Cache.ServiceLocator.GetInstance<ILexEntryRepository>().GetObject(id).HomographNumber = number;
        });

    private async Task<(ProjectSnapshot, Entry, Entry, Entry)> CreateSyncedHomographs(string form)
    {
        await _syncService.Import(fixture.CrdtApi, fixture.FwDataApi);
        var snapshot = await fixture.RegenerateAndGetSnapshot();
        var a = await fixture.CrdtApi.CreateEntry(new() { LexemeForm = { { "en", form } } });
        var b = await fixture.CrdtApi.CreateEntry(new() { LexemeForm = { { "en", form } } });
        var c = await fixture.CrdtApi.CreateEntry(new() { LexemeForm = { { "en", form } } });
        await _syncService.Sync(fixture.CrdtApi, fixture.FwDataApi, snapshot);
        return (await fixture.RegenerateAndGetSnapshot(), a, b, c);
    }

    private async Task EditInCrdt(Guid entryId, Action<Entry> edit)
    {
        var entry = (await fixture.CrdtApi.GetEntry(entryId))!;
        var before = entry.Copy();
        edit(entry);
        await fixture.CrdtApi.UpdateEntry(before, entry);
    }

    private async Task<SyncResult> SyncTwice(ProjectSnapshot snapshot)
    {
        await _syncService.Sync(fixture.CrdtApi, fixture.FwDataApi, snapshot);
        snapshot = await fixture.RegenerateAndGetSnapshot();
        return await _syncService.Sync(fixture.CrdtApi, fixture.FwDataApi, snapshot);
    }

    private async Task AssertHomographNumbersMatch(SyncResult secondSync, params Guid[] entryIds)
    {
        using var _ = new AssertionScope();
        foreach (var id in entryIds)
        {
            (await fixture.CrdtApi.GetEntry(id))!.HomographNumber.Should().Be((await fixture.FwDataApi.GetEntry(id))!.HomographNumber);
        }
        secondSync.Should().Be(new SyncResult(0, 0));
    }
}
