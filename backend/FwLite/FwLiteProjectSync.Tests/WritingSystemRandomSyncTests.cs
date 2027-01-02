using FwDataMiniLcmBridge.Api;
using FwLiteProjectSync.Tests.Fixtures;
using LcmCrdt;
using Microsoft.Extensions.DependencyInjection;
using MiniLcm;
using MiniLcm.Models;
using MiniLcm.SyncHelpers;
using SIL.LCModel;
using SIL.LCModel.Core.WritingSystems;
using SIL.LCModel.Infrastructure;
using Xunit.Abstractions;

namespace FwLiteProjectSync.Tests;

/// <summary>
/// Random writing system edits on both sides, with syncs that stop half way. Checks FieldWorks' raw lists, not just the API.
/// The seed is in the test name, and the history is in the output.
/// </summary>
public class WritingSystemRandomSyncTests(ITestOutputHelper output)
{
    private static readonly string[] Codes =
        ["es", "fr", "en-Zxxx-x-audio", "qaa-x-abc", "qaa-Zxxx-x-abc-audio"];

    public static TheoryData<int> Seeds => [.. Enumerable.Range(1, int.TryParse(Environment.GetEnvironmentVariable("WS_SYNC_SEEDS"), out var count) ? count : 12)];

    private record RawLists(string Vernacular, string CurrentVernacular, string Analysis, string CurrentAnalysis);

    private SyncFixture _fixture = null!;
    private FwDataMiniLcmApi Fw => _fixture.FwDataApi;
    private CrdtMiniLcmApi Crdt => _fixture.CrdtApi;
    private ILangProject LangProject => Fw.Cache.LangProject;
    private RawLists Raw => new(LangProject.VernWss, LangProject.CurVernWss, LangProject.AnalysisWss, LangProject.CurAnalysisWss);

    [Theory]
    [MemberData(nameof(Seeds))]
    public async Task RandomWritingSystemEdits_SettleAndKeepFieldWorksLists(int seed)
    {
        var random = new Random(seed);
        _fixture = SyncFixture.Create($"ws-random-{seed}-{Guid.NewGuid().ToString("N")[..8]}", "ws-random");
        await _fixture.InitializeAsync();
        try
        {
            var snapshots = _fixture.Services.GetRequiredService<ProjectSnapshotService>();
            var entryId = Guid.NewGuid();
            await Fw.CreateEntry(new() { Id = entryId, LexemeForm = { ["en"] = "apple" } });
            await _fixture.SyncService.Import(Crdt, Fw);
            await snapshots.RegenerateProjectSnapshot(Crdt, Fw.Project, keepBackup: false);

            for (var round = 0; round < 4; round++)
            {
                var litePerRound = random.Next(4);
                var liteReordered = false;
                for (var i = random.Next(4); i > 0; i--) EditFieldWorks(random);
                for (var i = litePerRound; i > 0; i--) liteReordered |= await EditFwLite(random);

                var before = Raw;
                var fwBefore = await Fw.GetWritingSystems();
                var crdtBefore = await Crdt.GetWritingSystems();
                var snapshot = (await snapshots.GetProjectSnapshot(Fw.Project))!;
                switch (random.Next(4))
                {
                    case 0:
                        output.WriteLine("sync stops before FieldWorks is written");
                        await WritingSystemSync.Sync(snapshot.WritingSystems, fwBefore, Crdt);
                        break;
                    case 1:
                        output.WriteLine("sync stops before the snapshot is written");
                        await _fixture.SyncService.Sync(Crdt, Fw, snapshot);
                        break;
                }
                await Sync();
                Order(await Fw.GetWritingSystems()).Should().Equal(Order(await CrdtWithoutHidden()));
                AssertLists(before, Raw, litePerRound == 0, liteReordered);
                AssertFieldWorksDetailsWin(fwBefore, await Fw.GetWritingSystems(), snapshot.WritingSystems, crdtBefore);

                await Sync(); // can still bring a FieldWorks detail to FW Lite
                var settled = Raw;
                (await Sync()).Should().Be((0, 0));
                Raw.Should().Be(settled);
                var crdt = await CrdtWithoutHidden();
                var fw = await Fw.GetWritingSystems();
                // Only the sorting of texts is synced
                foreach (var ws in crdt.Vernacular.Concat(crdt.Analysis).Concat(fw.Vernacular).Concat(fw.Analysis).Where(ws => ws.IsAudio))
                    (ws.IcuCollationRules, ws.SystemCollationLocale) = (null, null);
                crdt.Should().BeEquivalentTo(fw, options => options.WithStrictOrdering()
                    .Excluding(member => member.Name == nameof(WritingSystem.Order) || member.Name == nameof(WritingSystem.Exemplars)
                        || member.Name == nameof(WritingSystem.Id) || member.Name == nameof(WritingSystem.MaybeId)));
                AssertHidden(before.Vernacular, before.CurrentVernacular, settled.CurrentVernacular, crdtBefore.Vernacular, snapshot.WritingSystems.Vernacular);
                AssertHidden(before.Analysis, before.CurrentAnalysis, settled.CurrentAnalysis, crdtBefore.Analysis, snapshot.WritingSystems.Analysis);
                (await Crdt.GetEntry(entryId))!.LexemeForm["en"].Should().Be("apple");
            }

            async Task<(int, int)> Sync()
            {
                var result = await _fixture.SyncService.Sync(Crdt, Fw, (await snapshots.GetProjectSnapshot(Fw.Project))!);
                await snapshots.RegenerateProjectSnapshot(Crdt, Fw.Project, keepBackup: false);
                output.WriteLine($"synced {result.CrdtChanges}/{result.FwdataChanges}: {Raw}");
                return (result.CrdtChanges, result.FwdataChanges);
            }
        }
        finally
        {
            await _fixture.DisposeAsync();
        }
    }

    /// <summary>FW Lite still shows those that FieldWorks has hidden</summary>
    private async Task<WritingSystems> CrdtWithoutHidden()
    {
        var (all, raw) = (await Crdt.GetWritingSystems(), Raw);
        return new()
        {
            Vernacular = [.. all.Vernacular.ExceptBy(Hidden(raw.Vernacular, raw.CurrentVernacular), ws => ws.WsId.Code)],
            Analysis = [.. all.Analysis.ExceptBy(Hidden(raw.Analysis, raw.CurrentAnalysis), ws => ws.WsId.Code)],
        };
    }

    private static string[] Split(string list) => list.Split(' ', StringSplitOptions.RemoveEmptyEntries);

    private static IEnumerable<string> Hidden(string all, string current) => Split(all).Except(Split(current));

    /// <summary>Those that FieldWorks hid after a sync stay hidden, and all others of FW Lite are shown</summary>
    private static void AssertHidden(string all, string current, string currentAfter, WritingSystem[] crdtBefore, WritingSystem[] snapshot)
    {
        var hidden = Hidden(all, current).Intersect(snapshot.Select(ws => ws.WsId.Code)).ToArray();
        hidden.Intersect(Split(currentAfter)).Should().BeEmpty();
        crdtBefore.Select(ws => ws.WsId.Code).Except(hidden).Except(Split(currentAfter)).Should().BeEmpty();
    }

    private static IEnumerable<string> Order(WritingSystems all) =>
        all.Vernacular.Concat(all.Analysis).Select(ws => $"{ws.Type} {ws.WsId}");

    // Mostly vernacular ones, so both sides often pick the same
    private static WritingSystemType PickType(Random random) => random.Next(4) == 0 ? WritingSystemType.Analysis : WritingSystemType.Vernacular;

    private static void AssertLists(RawLists before, RawLists after, bool liteUntouched, bool liteReordered)
    {
        foreach (var (all, current, allAfter, currentAfter) in new[]
                 {
                     (before.Vernacular, before.CurrentVernacular, after.Vernacular, after.CurrentVernacular),
                     (before.Analysis, before.CurrentAnalysis, after.Analysis, after.CurrentAnalysis),
                 })
        {
            Split(allAfter).Should().OnlyHaveUniqueItems().And.Contain(Split(all)).And.Contain(Split(currentAfter));
            Split(currentAfter).Should().OnlyHaveUniqueItems().And.Contain(Split(current));
            if (liteReordered) continue;
            // FieldWorks' own order stays, whatever is added in between
            Split(currentAfter).Intersect(Split(current)).Should().Equal(Split(current));
            // nothing to add, so the lists are untouched
            if (liteUntouched && Split(all).Length == Split(current).Length)
                (allAfter, currentAfter).Should().Be((all, current));
        }
    }

    private static void AssertFieldWorksDetailsWin(WritingSystems before, WritingSystems after, WritingSystems snapshot, WritingSystems crdt)
    {
        foreach (var ws in before.Vernacular.Concat(before.Analysis))
        {
            var lastSynced = snapshot.Vernacular.Concat(snapshot.Analysis).Where(other => other.WsId == ws.WsId).ToArray();
            // Only FW Lite changed it, so its change is meant to arrive
            if (lastSynced.Any(other => other.Abbreviation == ws.Abbreviation)
                && crdt.Vernacular.Concat(crdt.Analysis).Any(other => other.WsId == ws.WsId && other.Abbreviation != ws.Abbreviation)) continue;
            after.Vernacular.Concat(after.Analysis).First(other => other.WsId == ws.WsId).Abbreviation.Should().Be(ws.Abbreviation);
        }
    }

    private void EditFieldWorks(Random random)
    {
        var type = PickType(random);
        var container = Fw.Cache.ServiceLocator.WritingSystems;
        var current = type == WritingSystemType.Vernacular ? container.CurrentVernacularWritingSystems : container.CurrentAnalysisWritingSystems;
        var all = type == WritingSystemType.Vernacular ? container.VernacularWritingSystems : container.AnalysisWritingSystems;
        var ws = current[random.Next(current.Count)];
        switch (random.Next(5))
        {
            case 0 or 1:
                var code = Codes[random.Next(Codes.Length)];
                if (current.Any(other => other.Id == code)) return;
                var index = random.Next(current.Count + 1);
                output.WriteLine($"FieldWorks adds {type} {code} at {index}");
                Change(() =>
                {
                    Fw.Cache.ServiceLocator.WritingSystemManager.GetOrSet(code, out var added);
                    added.Abbreviation = "F" + random.Next(100);
                    if (string.IsNullOrEmpty(added.LanguageName)) added.Language = new(added.Language, "Unlisted");
                    if (!all.Contains(added)) all.Add(added);
                    current.Insert(index, added);
                });
                break;
            case 2:
                if (current.Count == 1) return;
                output.WriteLine($"FieldWorks hides {type} {ws.Id}");
                Change(() => current.Remove(ws));
                break;
            case 3:
                var target = random.Next(current.Count);
                output.WriteLine($"FieldWorks moves {type} {ws.Id} to {target}");
                Change(() =>
                {
                    Move(current, ws, target);
                    Move(all, ws, target);
                });
                break;
            case 4:
                output.WriteLine($"FieldWorks renames {ws.Id}");
                Change(() => ws.Abbreviation = "F" + random.Next(100));
                break;
        }

        static void Move(ICollection<CoreWritingSystemDefinition> list, CoreWritingSystemDefinition ws, int index)
        {
            var items = list.Where(other => other != ws).ToList();
            items.Insert(index, ws);
            list.Clear();
            foreach (var item in items) list.Add(item);
        }
    }

    private void Change(Action change) => UndoableUnitOfWorkHelper.DoUsingNewOrCurrentUOW("Edit", "Undo", Fw.Cache.ActionHandlerAccessor, change);

    /// <returns>whether the order in FieldWorks is expected to change</returns>
    private async Task<bool> EditFwLite(Random random)
    {
        var all = await Crdt.GetWritingSystems();
        var type = PickType(random);
        var list = type == WritingSystemType.Vernacular ? all.Vernacular : all.Analysis;
        var ws = list[random.Next(list.Length)];
        switch (random.Next(5))
        {
            case 0 or 1:
                if (AudioWritingSystems.FindMissing(all) is not [_, ..] missing) return false;
                var audio = missing[random.Next(missing.Length)];
                output.WriteLine($"FW Lite turns on {audio.WsId}");
                await Crdt.TurnOnAudio(audio.WsId);
                return false;
            case 2:
                var code = Codes[random.Next(Codes.Length)];
                if (list.Any(other => other.WsId == code)) return false;
                output.WriteLine($"FW Lite adds {type} {code}");
                await Crdt.CreateWritingSystem(new()
                {
                    Id = Guid.NewGuid(), Type = type, WsId = code, Name = "Lite", Abbreviation = "L" + random.Next(100), Font = "Arial",
                });
                return false;
            case 3:
                var others = list.Where(other => other.WsId != ws.WsId).ToArray();
                if (others.Length == 0) return false;
                var index = random.Next(others.Length + 1);
                output.WriteLine($"FW Lite moves {type} {ws.WsId} to {index}");
                await Crdt.MoveWritingSystem(ws.WsId, type, new BetweenPosition<WritingSystemId?>(
                    index == 0 ? new WritingSystemId?() : others[index - 1].WsId,
                    index == others.Length ? new WritingSystemId?() : others[index].WsId));
                return true;
            default:
                output.WriteLine($"FW Lite renames {type} {ws.WsId}");
                var renamed = ws.Copy();
                renamed.Abbreviation = "L" + random.Next(100);
                await Crdt.UpdateWritingSystem(ws, renamed);
                return false;
        }
    }
}
