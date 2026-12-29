using FwDataMiniLcmBridge.Api;
using FwLiteProjectSync.Tests.Fixtures;
using LcmCrdt;
using LcmCrdt.Changes;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using MiniLcm;
using MiniLcm.Models;
using SIL.Harmony;
using SIL.Harmony.Db;
using SIL.LCModel;
using SIL.LCModel.Infrastructure;

namespace FwLiteProjectSync.Tests;

[Trait("Category", "Integration")]
public class ReversalEntrySyncTests : IAsyncLifetime
{
    private readonly SyncFixture _fixture = SyncFixture.Create("reversal-" + Guid.NewGuid().ToString("N")[..8], nameof(ReversalEntrySyncTests));
    private CrdtMiniLcmApi CrdtApi => _fixture.CrdtApi;
    private FwDataMiniLcmApi FwDataApi => _fixture.FwDataApi;
    private LcmCache Cache => FwDataApi.Cache;
    private ILexSense[] _senses = [];
    private ProjectSnapshot? _snapshot;

    public async Task InitializeAsync()
    {
        await _fixture.InitializeAsync();
        var entry = await FwDataApi.CreateEntry(new Entry
        {
            LexemeForm = { { "en", "word" } },
            Senses = [.. Enumerable.Range(0, 4).Select(i => new Sense { Gloss = { { "en", "gloss" + i } } })]
        });
        _senses = [.. entry.Senses.Select(s => Cache.ServiceLocator.GetInstance<ILexSenseRepository>().GetObject(s.Id))];
    }

    public async Task DisposeAsync()
    {
        _fixture.DeleteSyncSnapshot();
        await _fixture.DisposeAsync();
    }

    private void Edit(Action action)
    {
        UndoableUnitOfWorkHelper.DoUsingNewOrCurrentUOW("test", "undo test", Cache.ServiceLocator.ActionHandler, action);
    }

    private IReversalIndex NewIndex(string writingSystem)
    {
        IReversalIndex index = null!;
        Edit(() =>
        {
            index = Cache.ServiceLocator.GetInstance<IReversalIndexFactory>().Create();
            Cache.LangProject.LexDbOA.ReversalIndexesOC.Add(index);
            index.WritingSystem = writingSystem;
        });
        return index;
    }

    private IReversalIndexEntry NewEntry(IReversalIndex index, string? form, params ILexSense[] senses) => NewEntry(index.EntriesOC.Add, form, senses);
    private IReversalIndexEntry NewSubentry(IReversalIndexEntry parent, string? form, params ILexSense[] senses) => NewEntry(parent.SubentriesOS.Add, form, senses);
    private IReversalIndexEntry NewEntry(Action<IReversalIndexEntry> addToOwner, string? form, ILexSense[] senses)
    {
        IReversalIndexEntry entry = null!;
        Edit(() =>
        {
            entry = Cache.ServiceLocator.GetInstance<IReversalIndexEntryFactory>().Create();
            addToOwner(entry);
            if (form is not null) entry.ReversalForm.set_String(Cache.DefaultAnalWs, form);
            foreach (var sense in senses) entry.SensesRS.Add(sense);
        });
        return entry;
    }

    /// <summary>Syncs, and once more: that must find nothing to do, on either side.</summary>
    /// <returns>Changes of the first sync</returns>
    private async Task<(int Crdt, int FwData)> Sync()
    {
        // The first time imports the project
        if (_snapshot is null)
        {
            await _fixture.SyncService.Import(CrdtApi, FwDataApi);
            _snapshot = await _fixture.RegenerateAndGetSnapshot();
        }
        var reversalsBefore = await ReadFwData();
        var result = await _fixture.SyncService.Sync(CrdtApi, FwDataApi, _snapshot);
        _snapshot = await _fixture.RegenerateAndGetSnapshot();
        await ShouldBeQuiet();
        (await ReadFwData()).Select(e => e.Id).Should().BeEquivalentTo(reversalsBefore.Select(e => e.Id), "FW Lite doesn't write reversal entries to FieldWorks");
        return (result.CrdtChanges, result.FwdataChanges);
    }

    private async Task ShouldBeQuiet()
    {
        var commits = await CountCommits();
        var second = await _fixture.SyncService.Sync(CrdtApi, FwDataApi, _snapshot!);
        (second.CrdtChanges, second.FwdataChanges).Should().Be((0, 0));
        (await CountCommits()).Should().Be(commits);
    }

    private async Task<int> CountCommits()
    {
        await using var dbContext = await _fixture.Services.GetRequiredService<IDbContextFactory<LcmCrdtDbContext>>().CreateDbContextAsync();
        return await ((ICrdtDbContext)dbContext).Commits.CountAsync();
    }

    private async Task<ReversalEntry[]> ReadFwData() => await FwDataApi.GetReversalEntries().ToArrayAsync();

    private async Task ShouldBeEqual()
    {
        var fwData = await ReadFwData();
        var crdt = await CrdtApi.GetReversalEntries().ToArrayAsync();
        crdt.Should().BeEquivalentTo(fwData, options => options.Excluding(e => e.Order).ComparingByValue<WritingSystemId>().WithStrictOrderingFor(e => e.SenseIds));
        // the order of subentries, without their numbers
        SubentryOrder(crdt).Should().BeEquivalentTo(SubentryOrder(fwData), options => options.WithStrictOrdering());

        static Dictionary<Guid, Guid[]> SubentryOrder(ReversalEntry[] entries) => entries.Where(e => e.ParentId is not null)
            .GroupBy(e => e.ParentId!.Value, e => e.Id).OrderBy(g => g.Key).ToDictionary(g => g.Key, g => g.ToArray());
    }

    [Fact]
    public async Task ImportAndEveryKindOfEdit()
    {
        var index = NewIndex("en");
        var fruit = NewEntry(index, "fruit", _senses[0]);
        var pear = NewSubentry(fruit, "pear");
        var apple = NewSubentry(fruit, "apple", _senses[1], _senses[2]);
        var fig = NewSubentry(fruit, "fig");
        var empty = NewEntry(index, null);
        var sameForm = NewEntry(index, "fruit");
        await _fixture.SyncService.Import(CrdtApi, FwDataApi);
        _snapshot = await _fixture.RegenerateAndGetSnapshot();
        await ShouldBeEqual();
        (await ReadFwData()).Should().HaveCount(6);
        await ShouldBeQuiet();

        Edit(() =>
        {
            pear.ReversalForm.set_String(Cache.DefaultAnalWs, "green pear");
            index.PartsOfSpeechOA ??= Cache.ServiceLocator.GetInstance<ICmPossibilityListFactory>().Create();
            pear.PartOfSpeechRA = Cache.ServiceLocator.GetInstance<IPartOfSpeechFactory>().Create(Guid.NewGuid(), index.PartsOfSpeechOA);
            apple.SensesRS.Replace(0, 2, [_senses[2], _senses[3], _senses[1]]);
        });
        var plum = NewEntry(e => fruit.SubentriesOS.Insert(1, e), "plum", []);
        (await Sync()).Should().Be((3, 0));
        await ShouldBeEqual();
        (await CrdtApi.GetReversalEntry(apple.Guid))!.SenseIds.Should().Equal(_senses[2].Guid, _senses[3].Guid, _senses[1].Guid);

        Edit(() =>
        {
            pear.PartOfSpeechRA = null;
            fruit.SubentriesOS.MoveTo(2, 2, fruit.SubentriesOS, 0); // apple first
            fig.SubentriesOS.Add(plum);
            index.EntriesOC.Add(fig);
            apple.SensesRS.Clear();
            index.EntriesOC.Remove(empty);
        });
        await Sync();
        await ShouldBeEqual();
    }

    [Fact]
    public async Task AnEntryAndItsSubentrySwapPlaces_AndTheirParentIsDeleted()
    {
        var index = NewIndex("en");
        var a = NewEntry(index, "a");
        var b = NewSubentry(a, "b", _senses[0]);
        var c = NewSubentry(b, "c");
        await Sync();
        await ShouldBeEqual();

        Edit(() =>
        {
            index.EntriesOC.Add(c);
            c.SubentriesOS.Add(b);
            b.SubentriesOS.Add(a);
        });
        await Sync();
        await ShouldBeEqual();

        Edit(() =>
        {
            index.EntriesOC.Add(a);
            index.EntriesOC.Remove(c); // with b
        });
        await Sync();
        await ShouldBeEqual();
        (await CrdtApi.GetReversalEntries().ToArrayAsync()).Should().ContainSingle().Which.Id.Should().Be(a.Guid);
    }

    /// <summary>As after a delete that was synced and then taken back in FieldWorks, for example by a Mercurial merge</summary>
    [Fact]
    public async Task EntriesThatFwLiteHasAsDeleted_ComeBack()
    {
        var parent = NewEntry(NewIndex("en"), "a", _senses[0]);
        var subentry = NewSubentry(parent, "b", _senses[1]);
        await Sync();
        await CrdtApi.DeleteReversalEntries([parent.Guid]);
        await CrdtApi.DeleteReversalEntries([subentry.Guid]);

        (await Sync()).Should().Be((2, 0));
        await ShouldBeEqual();

        await CrdtApi.DeleteReversalEntries([parent.Guid]);
        await Sync();
        await ShouldBeEqual();
    }

    [Fact]
    public async Task ADeletedSense_OnEitherSide()
    {
        var entry = NewEntry(NewIndex("en"), "fruit", _senses);
        await Sync();
        var ids = _senses.Select(s => s.Guid).ToArray();
        var entryId = _senses[0].Entry.Guid;

        await CrdtApi.DeleteSense(entryId, ids[0]);
        // only the sense itself, on the FieldWorks side
        (await Sync()).Should().Be((0, 1));
        await FwDataApi.DeleteSense(entryId, ids[1]);
        await Sync();

        await ShouldBeEqual();
        (await CrdtApi.GetReversalEntry(entry.Guid))!.SenseIds.Should().Equal(ids[2], ids[3]);
    }

    /// <summary>
    /// The sync in between deleted the sense in FieldWorks, and its link there with it. FieldWorks owns the links until the sync goes both ways,
    /// so FW Lite ends up without it too.
    /// </summary>
    [Fact]
    public async Task ASenseRestoredInFwLiteAfterASync_HasNoLinksAsInFieldWorks()
    {
        var entry = NewEntry(NewIndex("en"), "fruit", _senses[0], _senses[1]);
        await Sync();
        var sense = (await CrdtApi.GetSense(_senses[0].Guid))!;
        await CrdtApi.DeleteSense(sense.EntryId, sense.Id);
        await Sync();

        await CrdtApi.SubmitCreateSense(sense.EntryId, sense);
        (await CrdtApi.GetReversalEntry(entry.Guid))!.SenseIds.Should().Contain(sense.Id);
        await Sync();

        await ShouldBeEqual();
        (await CrdtApi.GetReversalEntry(entry.Guid))!.SenseIds.Should().Equal(_senses[1].Guid);
        (await FwDataApi.GetSense(sense.Id)).Should().NotBeNull();
    }

    [Fact]
    public async Task ASenseThatIsThereTwiceAfterAMergeCountsOnce()
    {
        var entry = NewEntry(NewIndex("en"), "shared", _senses[0], _senses[1]);
        Edit(() => _senses[0].MergeObject(_senses[1], true));
        entry.SensesRS.Count.Should().Be(2, "otherwise this test doesn't cover the duplicate");

        await Sync();

        await ShouldBeEqual();
        (await CrdtApi.GetReversalEntry(entry.Guid))!.SenseIds.Should().Equal(_senses[0].Guid);
    }

    [Fact]
    public async Task FirstSyncOfAnOldProject_CreatesTheEntriesOnce()
    {
        await _fixture.SyncService.Import(CrdtApi, FwDataApi);
        // From before reversal entries were synced: FieldWorks has them, FW Lite and the snapshot file don't
        var parent = NewEntry(NewIndex("en"), "a", _senses[0]);
        NewSubentry(parent, "b", _senses[1]);
        var snapshotWithout = await _fixture.RegenerateAndGetSnapshot() with { ReversalEntries = null };
        await ProjectSnapshotService.SaveProjectSnapshot(FwDataApi.Project, snapshotWithout);
        _snapshot = await _fixture.Services.GetRequiredService<ProjectSnapshotService>().GetProjectSnapshot(FwDataApi.Project);
        _snapshot!.ReversalEntries.Should().BeNull();

        (await Sync()).Should().Be((2, 0));
        await ShouldBeEqual();

        // The same again, as after a sync that stopped before it wrote the snapshot, or after an old FwHeadless wrote it
        _snapshot = snapshotWithout;
        (await Sync()).Should().Be((0, 0));
        await ShouldBeEqual();
    }

    [Theory]
    [InlineData("")]
    [InlineData("not a code!")]
    public async Task ADamagedIndexLosesNothing_AndDoesNotStopTheSync(string damagedCode)
    {
        var english = NewIndex("en");
        var parent = NewEntry(english, "a", _senses[0]);
        NewSubentry(parent, "b");
        var french = NewIndex("fr");
        var other = NewEntry(french, "c");
        var deleted = NewEntry(french, "d");
        await Sync();
        var before = await CrdtApi.GetReversalEntries("en").ToArrayAsync();
        before.Should().HaveCount(2);

        Edit(() =>
        {
            english.WritingSystem = damagedCode;
            other.ReversalForm.set_String(Cache.DefaultAnalWs, "edited");
            french.EntriesOC.Remove(deleted);
        });
        NewEntry(english, "new");
        (await Sync()).Should().Be((2, 0));
        (await CrdtApi.GetReversalEntries("en").ToArrayAsync()).Should().BeEquivalentTo(before);
        (await CrdtApi.GetReversalEntries("fr").ToArrayAsync()).Should().ContainSingle().Which.Form["en"].Should().Be("edited");

        Edit(() => english.WritingSystem = "en");
        (await Sync()).Should().Be((1, 0));
        await ShouldBeEqual();
    }

    [Fact]
    public async Task AProjectWithADamagedIndexCanBeImported()
    {
        NewEntry(NewIndex("not a code!"), "unread");
        NewEntry(NewIndex("fr"), "a", _senses[0]);

        await Sync();

        (await CrdtApi.GetReversalEntries().ToArrayAsync()).Should().ContainSingle().Which.WritingSystem.Code.Should().Be("fr");
    }

    [Fact]
    public async Task TwoIndexesWithTheSameWritingSystem_AreOneInFwLite()
    {
        var (first, second) = (NewIndex("es-MX"), NewIndex("es-mx"));
        var a = NewEntry(first, "fruit", _senses[0]);
        var b = NewEntry(second, "fruit", _senses[0]);
        NewSubentry(b, "apple");
        await Sync();
        await ShouldBeEqual();
        (await CrdtApi.GetReversalEntries("es-MX").ToArrayAsync()).Should().HaveCount(3);

        // FieldWorks can't tell them apart either, so this isn't a change
        Edit(() => first.EntriesOC.Add(b));
        (await Sync()).Should().Be((0, 0));
        Edit(() => first.EntriesOC.Remove(a));
        (await Sync()).Should().Be((1, 0));
        await ShouldBeEqual();
    }

    [Fact]
    public async Task TheWritingSystemOfAnIndexChanges()
    {
        var index = NewIndex("es");
        NewSubentry(NewEntry(index, "a"), "b");
        await Sync();

        Edit(() => index.WritingSystem = "es-MX");
        (await Sync()).Should().Be((2, 0));

        await ShouldBeEqual();
        (await CrdtApi.GetReversalEntries("es").ToArrayAsync()).Should().BeEmpty();
    }

    [Fact]
    public async Task DryRun_ReportsTheChangesAndMakesNone()
    {
        var entry = NewEntry(NewIndex("en"), "a", _senses[0]);
        await Sync();
        var commits = await CountCommits();
        Edit(() => entry.ReversalForm.set_String(Cache.DefaultAnalWs, "b"));
        var created = NewSubentry(entry, "c");

        var result = await _fixture.SyncService.SyncDryRun(CrdtApi, FwDataApi, _snapshot!);

        result.CrdtDryRunRecords.Select(r => r.Method).Should().Equal(nameof(IMiniLcmWriteApi.CreateReversalEntries), nameof(IMiniLcmWriteApi.UpdateReversalEntries));
        result.CrdtDryRunRecords[0].Description.Should().Contain(created.Guid.ToString());
        result.FwDataDryRunRecords.Should().BeEmpty();
        (await CountCommits()).Should().Be(commits);
    }

    /// <summary>In a dry run FieldWorks still has the sense, and its link</summary>
    [Fact]
    public async Task DryRun_DoesNotLinkASenseThatFwLiteDeleted()
    {
        NewEntry(NewIndex("en"), "a", _senses[0], _senses[1]);
        await Sync();
        await CrdtApi.DeleteSense(_senses[0].Entry.Guid, _senses[0].Guid);

        var result = await _fixture.SyncService.SyncDryRun(CrdtApi, FwDataApi, _snapshot!);

        result.CrdtDryRunRecords.Should().BeEmpty();
        result.FwDataDryRunRecords.Should().ContainSingle().Which.Method.Should().Be(nameof(IMiniLcmWriteApi.DeleteSense));
    }

    /// <summary>Only another version could write them today. FieldWorks wins, and it doesn't get anything from FW Lite</summary>
    [Fact]
    public async Task EntriesThatFieldWorksDoesNotHave_AreRemoved()
    {
        NewEntry(NewIndex("en"), "a");
        await Sync();
        var a = (await CrdtApi.GetReversalEntries().ToArrayAsync()).Single();
        var hidden = new ReversalEntry { Id = Guid.NewGuid(), WritingSystem = "en" };
        await _fixture.Services.GetRequiredService<DataModel>().AddChanges(Guid.NewGuid(),
            [new CreateReversalEntryChange(hidden), new SetReversalEntryParentChange(a.Id, hidden.Id)]);

        await Sync();

        await ShouldBeEqual();
    }

    [Fact]
    public async Task ASubentryLeavesForADamagedIndex_AndItsFormerGrandparentMovesBelowItLater()
    {
        var (english, french) = (NewIndex("en"), NewIndex("fr"));
        var grandparent = NewEntry(english, "g");
        var parent = NewSubentry(grandparent, "p");
        var subentry = NewSubentry(parent, "s");
        await Sync();

        Edit(() =>
        {
            french.WritingSystem = "";
            french.EntriesOC.Add(subentry);
            parent.Delete();
        });
        await Sync();
        Edit(() => french.WritingSystem = "fr");
        await Sync();
        await ShouldBeEqual();

        Edit(() => subentry.SubentriesOS.Add(grandparent));
        await Sync();
        await ShouldBeEqual();
    }

    [Fact]
    public async Task ASubentryLeavesForADamagedIndex_AndItsFormerParentChangesItsIndex()
    {
        var (english, french) = (NewIndex("en"), NewIndex("fr"));
        var parent = NewEntry(english, "p");
        var subentry = NewSubentry(parent, "s");
        await Sync();

        Edit(() =>
        {
            french.WritingSystem = "";
            french.EntriesOC.Add(subentry);
            english.WritingSystem = "de";
        });
        await Sync();
        Edit(() => french.WritingSystem = "fr");
        await Sync();
        await ShouldBeEqual();

        Edit(() => subentry.SubentriesOS.Add(parent));
        await Sync();
        await ShouldBeEqual();
    }

    [Fact]
    public async Task TheSensesOfAnEntryOnlyChangePlaces()
    {
        var entry = NewEntry(NewIndex("en"), "fruit", _senses[0], _senses[1], _senses[2]);
        await Sync();

        Edit(() => entry.SensesRS.Replace(0, 3, [_senses[2], _senses[0], _senses[1]]));
        (await Sync()).Should().Be((1, 0));
        await ShouldBeEqual();
        (await CrdtApi.GetReversalEntry(entry.Guid))!.SenseIds.Should().Equal(_senses[2].Guid, _senses[0].Guid, _senses[1].Guid);
    }
}
