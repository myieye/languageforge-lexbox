using FwDataMiniLcmBridge.Api;
using FwLiteProjectSync.Tests.Fixtures;
using LcmCrdt;
using Microsoft.Extensions.DependencyInjection;
using MiniLcm;
using MiniLcm.Models;
using MiniLcm.SyncHelpers;
using SIL.LCModel;
using SIL.LCModel.Infrastructure;

namespace FwLiteProjectSync.Tests;

/// <summary>
/// A deleted word or meaning that comes back has its reversal entries again, as after undoing the delete in FieldWorks.
/// </summary>
[Trait("Category", "Integration")]
public class RestoredReversalLinksTests : IAsyncLifetime
{
    public enum Side { Lite, FieldWorks }
    public enum Part { Word, Meaning }

    private readonly SyncFixture _fixture = SyncFixture.Create("restored-links-" + Guid.NewGuid().ToString("N")[..8], nameof(RestoredReversalLinksTests));
    private CrdtMiniLcmApi Lite => _fixture.CrdtApi;
    private FwDataMiniLcmApi FieldWorks => _fixture.FwDataApi;
    private LcmCache Cache => FieldWorks.Cache;

    private ProjectSnapshot _snapshot = null!;
    private IReversalIndex _index = null!;
    private Entry _word = null!;
    private Guid _meaning;
    private Guid _otherMeaning;
    private Guid _wordB;
    private Guid[] _meaningsOfB = [];

    public async Task InitializeAsync()
    {
        await _fixture.InitializeAsync();
        _word = await FieldWorks.CreateEntry(Word("a", 2));
        (_meaning, _otherMeaning) = (_word.Senses[0].Id, _word.Senses[1].Id);
        var wordB = await FieldWorks.CreateEntry(Word("b", 2));
        _wordB = wordB.Id;
        _meaningsOfB = [.. wordB.Senses.Select(s => s.Id)];
        Edit(() =>
        {
            _index = Cache.ServiceLocator.GetInstance<IReversalIndexFactory>().Create();
            Cache.LangProject.LexDbOA.ReversalIndexesOC.Add(_index);
            _index.WritingSystem = "en";
        });

        static Entry Word(string form, int meanings) => new()
        {
            LexemeForm = { { "en", form } },
            Senses = [.. Enumerable.Range(0, meanings).Select(i => new Sense { Gloss = { { "en", form + i } } })]
        };
    }

    public async Task DisposeAsync()
    {
        _fixture.DeleteSyncSnapshot();
        await _fixture.DisposeAsync();
    }

    private void Edit(Action action) =>
        UndoableUnitOfWorkHelper.DoUsingNewOrCurrentUOW("test", "undo test", Cache.ServiceLocator.ActionHandler, action);

    private ILexSense LcmSense(Guid id) => Cache.ServiceLocator.GetInstance<ILexSenseRepository>().GetObject(id);

    private IReversalIndexEntry NewReversal(string form, params Guid[] senses) => NewReversal(_index.EntriesOC.Add, form, senses);
    private IReversalIndexEntry NewReversal(Action<IReversalIndexEntry> addToOwner, string form, params Guid[] senses)
    {
        IReversalIndexEntry entry = null!;
        Edit(() =>
        {
            entry = Cache.ServiceLocator.GetInstance<IReversalIndexEntryFactory>().Create();
            addToOwner(entry);
            entry.ReversalForm.set_String(Cache.DefaultAnalWs, form);
            foreach (var sense in senses) entry.SensesRS.Add(LcmSense(sense));
        });
        return entry;
    }

    private async Task Import()
    {
        await _fixture.SyncService.Import(Lite, FieldWorks);
        _snapshot = await _fixture.RegenerateAndGetSnapshot();
    }

    private async Task Sync()
    {
        await _fixture.SyncService.Sync(Lite, FieldWorks, _snapshot);
        _snapshot = await _fixture.RegenerateAndGetSnapshot();
    }

    /// <summary>What each reversal entry in FieldWorks leads to</summary>
    private Dictionary<string, Guid[]> Links() => _index.AllEntries.ToDictionary(e => e.LongName, e => e.SensesRS.Select(s => s.Guid).ToArray());

    private async Task ShouldBe(Dictionary<string, Guid[]> links)
    {
        Links().Should().BeEquivalentTo(links, options => options.WithStrictOrderingFor(e => e.Path.StartsWith("[")));
        (await Lite.GetReversalEntries().ToArrayAsync()).Should().BeEquivalentTo(await FieldWorks.GetReversalEntries().ToArrayAsync(),
            options => options.Excluding(e => e.Order).ComparingByValue<WritingSystemId>().WithStrictOrderingFor(e => e.SenseIds));
        var again = await _fixture.SyncService.Sync(Lite, FieldWorks, _snapshot);
        (again.CrdtChanges, again.FwdataChanges).Should().Be((0, 0));
    }

    private async Task Delete(Side side, Part part)
    {
        IMiniLcmApi api = side is Side.Lite ? Lite : FieldWorks;
        if (part is Part.Word) await api.DeleteEntry(_word.Id);
        else await api.DeleteSense(_word.Id, _meaning);
    }

    private async Task RestoreWord(Guid id) =>
        (await _fixture.Services.GetRequiredService<EntryRestoreService>().RestoreEntry(id)).LeftOut.Should().BeEmpty();

    private async Task RestoreInLite(Part part)
    {
        if (part is Part.Word) await RestoreWord(_word.Id);
        else (await _fixture.Services.GetRequiredService<EntryRestoreService>().RestorePart(_meaning)).LeftOut.Should().BeEmpty();
    }

    /// <summary>The delete was saved, so FieldWorks can't undo it any more. But Send/Receive can bring the objects back, links included</summary>
    private async Task BringBackInFieldWorks(Part part, Dictionary<string, Guid[]> links)
    {
        if (part is Part.Word) await FieldWorks.CreateEntry(_word.Copy());
        else await FieldWorks.CreateSense(_word.Id, _word.Senses[0].Copy(), new BetweenPosition(null, _otherMeaning));
        Edit(() =>
        {
            foreach (var entry in _index.AllEntries) entry.SensesRS.Replace(0, entry.SensesRS.Count, links[entry.LongName].Select(LcmSense));
        });
    }

    public static TheoryData<Part, Side, bool, Side, bool> EveryCase()
    {
        var sides = Enum.GetValues<Side>();
        bool[] yesAndNo = [true, false];
        var cases = new TheoryData<Part, Side, bool, Side, bool>();
        // Without a sync the other side still has it, so there is nothing to restore
        var all =
            from part in Enum.GetValues<Part>()
            from deleted in sides
            from syncBetween in yesAndNo
            from restored in sides
            from shared in yesAndNo
            where syncBetween || deleted == restored
            select (part, deleted, syncBetween, restored, shared);
        foreach (var (part, deleted, syncBetween, restored, shared) in all) cases.Add(part, deleted, syncBetween, restored, shared);
        return cases;
    }

    [Theory]
    [MemberData(nameof(EveryCase))]
    public async Task HasItsLinksAgain(Part part, Side deleted, bool syncBetween, Side restored, bool shared)
    {
        var fruit = shared
            ? NewReversal("fruit", _meaningsOfB[0], _meaning, _otherMeaning, _meaningsOfB[1])
            : NewReversal("fruit", _meaning);
        NewReversal(fruit.SubentriesOS.Add, "apple", _meaning);
        await Import();
        FieldWorks.Save(); // so that an undo only undoes the delete
        var before = Links();

        await Delete(deleted, part);
        if (syncBetween)
        {
            await Sync();
            await ShouldBe(before.ToDictionary(l => l.Key, l => l.Value
                .Where(id => id != _meaning && (part is Part.Meaning || id != _otherMeaning)).ToArray()));
        }
        if (restored is Side.Lite) await RestoreInLite(part);
        else if (syncBetween) await BringBackInFieldWorks(part, before);
        else Cache.ActionHandlerAccessor.Undo();
        await Sync();

        await ShouldBe(before);
    }

    [Fact]
    public async Task DeletedAndRestoredTwice()
    {
        NewReversal("fruit", _meaningsOfB[0], _meaning, _otherMeaning);
        await Import();
        var before = Links();

        for (var i = 0; i < 2; i++)
        {
            await Delete(Side.Lite, Part.Word);
            await Sync();
            await RestoreInLite(Part.Word);
            await Sync();
            await ShouldBe(before);
        }
    }

    /// <summary>What FieldWorks changed before the sync that deleted the word there. An undo in FieldWorks would bring back the links as they were just before the delete</summary>
    [Fact]
    public async Task FieldWorksEditedTheLinksWhileTheWordWasDeletedInLite()
    {
        var renamed = NewReversal("renamed", _meaning);
        var unlinked = NewReversal("unlinked", _meaningsOfB[0], _meaning);
        var reordered = NewReversal("reordered", _meaning, _otherMeaning, _meaningsOfB[0]);
        var deleted = NewReversal("deleted", _meaning);
        var existing = NewReversal("existing", _meaningsOfB[0]);
        await Import();

        await Delete(Side.Lite, Part.Word);
        Edit(() =>
        {
            renamed.ReversalForm.set_String(Cache.DefaultAnalWs, "new name");
            unlinked.SensesRS.Remove(LcmSense(_meaning));
            reordered.SensesRS.Replace(0, 3, new[] { _otherMeaning, _meaningsOfB[0], _meaning }.Select(LcmSense));
            _index.EntriesOC.Remove(deleted);
            existing.SensesRS.Add(LcmSense(_otherMeaning));
        });
        NewReversal("new", _meaning);
        var edited = Links();
        await Sync();
        Links()["new"].Should().BeEmpty();
        await RestoreInLite(Part.Word);
        await Sync();

        await ShouldBe(edited);
        edited["unlinked"].Should().Equal(_meaningsOfB[0]);
    }

    [Theory]
    [InlineData(Side.Lite)]
    [InlineData(Side.FieldWorks)]
    public async Task FieldWorksEditedTheReversalEntriesAfterTheDelete(Side deletedOn)
    {
        var parent = NewReversal("parent");
        var renamed = NewReversal("renamed", _meaning);
        var moved = NewReversal("moved", _meaning);
        var extended = NewReversal("extended", _meaning, _meaningsOfB[0]);
        var deleted = NewReversal("deleted", _meaning);
        await Import();

        await Delete(deletedOn, Part.Word);
        await Sync();
        Edit(() =>
        {
            renamed.ReversalForm.set_String(Cache.DefaultAnalWs, "new name");
            parent.SubentriesOS.Add(moved);
            extended.SensesRS.Insert(0, LcmSense(_meaningsOfB[1]));
            _index.EntriesOC.Remove(deleted);
        });
        await Sync();
        await RestoreInLite(Part.Word);
        await Sync();

        await ShouldBe(new()
        {
            ["parent"] = [],
            ["new name"] = [_meaning],
            [moved.LongName] = [_meaning],
            ["extended"] = [_meaningsOfB[1], _meaning, _meaningsOfB[0]],
        });
    }

    /// <summary>The reversal entry changes in the same sync that brings the word back</summary>
    [Fact]
    public async Task FieldWorksEditedTheReversalEntriesTogetherWithTheRestore()
    {
        var fruit = NewReversal("fruit", _meaningsOfB[0], _meaning);
        var deleted = NewReversal("deleted", _meaning);
        await Import();
        await Delete(Side.Lite, Part.Word);
        await Sync();

        await RestoreInLite(Part.Word);
        Edit(() =>
        {
            fruit.ReversalForm.set_String(Cache.DefaultAnalWs, "new name");
            fruit.SensesRS.Replace(0, 1, [LcmSense(_meaningsOfB[1])]);
            _index.EntriesOC.Remove(deleted);
        });
        await Sync();

        Links().Should().ContainSingle().Which.Value.Should().BeEquivalentTo([_meaning, _meaningsOfB[1]]);
        await ShouldBe(Links());
    }

    /// <summary>The other word goes while the first one is deleted, and stays deleted</summary>
    [Fact]
    public async Task ASharedEntryWhoseOtherWordIsDeletedMeanwhile()
    {
        NewReversal("fruit", _meaningsOfB[0], _meaning, _meaningsOfB[1], _otherMeaning);
        await Import();
        await Delete(Side.Lite, Part.Word);
        await Sync();
        await FieldWorks.DeleteEntry(_wordB);
        await Sync();
        await RestoreInLite(Part.Word);
        await Sync();

        await ShouldBe(new() { ["fruit"] = [_meaning, _otherMeaning] });
    }

    [Fact]
    public async Task ADryRunReportsTheLinksAndChangesNothing()
    {
        NewReversal("fruit", _meaning);
        await Import();
        await Delete(Side.Lite, Part.Word);
        await Sync();
        await RestoreInLite(Part.Word);

        var result = await _fixture.SyncService.SyncDryRun(Lite, FieldWorks, _snapshot);

        result.FwDataDryRunRecords.Should().Contain(r => r.Description.Contains("fruit"));
        result.CrdtChanges.Should().Be(0);
        Links()["fruit"].Should().BeEmpty();
        (await Lite.GetReversalEntries().SingleAsync()).SenseIds.Should().Equal(_meaning);
    }

    /// <summary>
    /// Deletes and restores words on both sides between edits of the links in FieldWorks. A link goes only when FieldWorks removes it or its entry,
    /// so <c>links</c> also has those of deleted words.
    /// </summary>
    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    [InlineData(6)]
    public async Task RandomHistories(int seed)
    {
        var random = new Random(seed);
        var words = new[] { _word, (await FieldWorks.GetEntry(_wordB))! };
        var deleted = new HashSet<Guid>();
        var links = Enumerable.Range(0, 3).Select(i => NewReversal("entry" + i)).ToDictionary(e => e, _ => new HashSet<Guid>());
        foreach (var _ in Enumerable.Range(0, 6)) Toggle();
        await Import();

        for (var round = 0; round < 12; round++)
        {
            // First, because what FieldWorks edited since the last sync and then deleted never gets to FW Lite
            if (random.Next(4) == 0 && Pick(words) is var word && deleted.Add(word.Id)) await FieldWorks.DeleteEntry(word.Id);
            var deletedInFieldWorks = deleted.ToHashSet();
            foreach (var _ in Enumerable.Range(0, random.Next(1, 5)))
            {
                switch (random.Next(8))
                {
                    case < 3:
                        Toggle();
                        break;
                    case 3 when Pick(words) is var w && deleted.Add(w.Id):
                        await Lite.DeleteEntry(w.Id);
                        break;
                    // what only FieldWorks deleted can't be restored before the sync
                    case < 7 when words.FirstOrDefault(w => deleted.Contains(w.Id) && !deletedInFieldWorks.Contains(w.Id)) is { } w:
                        await RestoreWord(w.Id);
                        deleted.Remove(w.Id);
                        break;
                    case 7 when links.Count > 1:
                        var removed = Pick([.. links.Keys]);
                        Edit(() => _index.EntriesOC.Remove(removed));
                        links.Remove(removed);
                        break;
                }
            }
            await Sync();
            await ShouldBeAsExpected();

            if (deletedInFieldWorks.Count > 0 && random.Next(2) == 0)
            {
                foreach (var w in words.Where(w => deleted.Remove(w.Id))) await RestoreWord(w.Id);
                await Sync();
                await ShouldBeAsExpected();
            }
        }

        T Pick<T>(T[] items) => items[random.Next(items.Length)];

        void Toggle()
        {
            var (entry, links_) = links.ElementAt(random.Next(links.Count));
            var senses = words.SelectMany(w => w.Senses).Select(s => s.Id)
                .Where(id => Cache.ServiceLocator.GetInstance<ILexSenseRepository>().TryGetObject(id, out _)).ToArray();
            if (senses.Length == 0) return;
            var sense = Pick(senses);
            Edit(() =>
            {
                if (links_.Remove(sense)) entry.SensesRS.Remove(LcmSense(sense));
                else if (links_.Add(sense)) entry.SensesRS.Insert(random.Next(entry.SensesRS.Count + 1), LcmSense(sense));
            });
        }

        async Task ShouldBeAsExpected()
        {
            var alive = words.Where(w => !deleted.Contains(w.Id)).SelectMany(w => w.Senses).Select(s => s.Id).ToHashSet();
            foreach (var (entry, expected) in links)
                entry.SensesRS.Select(s => s.Guid).Should().BeEquivalentTo(expected.Where(alive.Contains));
            await ShouldBe(Links());
        }
    }
}
