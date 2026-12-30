using System.Text.Json;
using FwDataMiniLcmBridge.Api;
using FwLiteProjectSync.Tests.Fixtures;
using LcmCrdt;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using MiniLcm;
using MiniLcm.Models;
using SIL.Harmony.Changes;
using SIL.Harmony.Core;
using SIL.Harmony.Db;
using SIL.LCModel;
using SIL.LCModel.Infrastructure;
using Xunit.Abstractions;

namespace FwLiteProjectSync.Tests;

/// <summary>
/// Two meanings are combined in FW Lite, a sync repeats that in FieldWorks, and then somebody undoes it in FW Lite. The meaning that comes back gets its
/// reversal links again. The other one (B) keeps those it only got through the merge: a limit, not a wish. Nothing tells them for certain from links
/// that a person made, so FieldWorks is left alone.
/// </summary>
[Trait("Category", "Integration")]
public class ReversalLinksOfUndoneMergeTests(ITestOutputHelper output) : IAsyncLifetime
{
    private readonly SyncFixture _fixture = SyncFixture.Create("undo-links-" + Guid.NewGuid().ToString("N")[..8], nameof(ReversalLinksOfUndoneMergeTests));
    private CrdtMiniLcmApi Lite => _fixture.CrdtApi;
    private FwDataMiniLcmApi FieldWorks => _fixture.FwDataApi;
    private LcmCache Cache => FieldWorks.Cache;
    private ProjectSnapshot _snapshot = null!;

    public Task InitializeAsync() => _fixture.InitializeAsync();
    public Task DisposeAsync() => _fixture.DisposeAsync();

    private class History(string start, string beforeSync, bool undoEarly, string afterSync, string later)
    {
        public string Name => $"start [{start}] | FW before sync: {beforeSync} | {(undoEarly ? "undo before the sync" : $"FW after sync: {afterSync} | sync | FW later: {later}")}";
        public string Start => start; public string BeforeSync => beforeSync; public bool UndoEarly => undoEarly; public string AfterSync => afterSync; public string Later => later;
        public Dictionary<char, Guid> Senses = []; public Dictionary<char, Guid> Entries = [];
        public IReversalIndex Index = null!; public IReversalIndexEntry R = null!; public Guid RId;
        /// <summary>Links that a person made or kept in their own right</summary>
        public HashSet<char> Made = [.. start];
        public string? Seen; public string? Dates; public bool Invalid; public string RawBefore = ""; public DateTime SyncEnd;
        public string NameOf(Guid id) => Senses.Concat(Entries.Select(e => KeyValuePair.Create((char)(e.Key + 32), e.Value))).FirstOrDefault(s => s.Value == id) is { Key: not '\0' } s ? s.Key.ToString() : "?";
    }

    private void Edit(Action action) => UndoableUnitOfWorkHelper.DoUsingNewOrCurrentUOW("t", "u", Cache.ServiceLocator.ActionHandler, action);
    private ILexSense? Sense(Guid id) => Cache.ServiceLocator.GetInstance<ILexSenseRepository>().TryGetObject(id, out var s) ? s : null;
    private IReversalIndexEntry NewR(History h, string form, IEnumerable<char> senses)
    {
        var entry = Cache.ServiceLocator.GetInstance<IReversalIndexEntryFactory>().Create();
        h.Index.EntriesOC.Add(entry);
        entry.ReversalForm.set_String(Cache.DefaultAnalWs, form);
        foreach (var s in senses) entry.SensesRS.Add(Sense(h.Senses[s])!);
        return entry;
    }
    private string Raw(History h) => h.R.IsValidObject ? string.Concat(h.R.SensesRS.Select(s => h.NameOf(s.Guid))) : "gone";

    private async Task Do(History h, string op)
    {
        if (h.Invalid) return;
        var b = h.R.IsValidObject ? Sense(h.Senses['B']) : null; var a = Sense(h.Senses['A']);
        if (op == "-") return;
        if (b is null) { h.Invalid = true; return; }
        var links = h.R.SensesRS;
        switch (op)
        {
            case "+A" when a is not null && !links.Contains(a): Edit(() => links.Add(a)); h.Made.Add('A'); return;
            case "-A" when a is not null && links.Contains(a): Edit(() => links.Remove(a)); h.Made.Remove('A'); return;
            case "+B" when !links.Contains(b): Edit(() => links.Add(b)); h.Made.Add('B'); return;
            case "+B behind A" when a is not null && links.Contains(a) && !links.Contains(b): Edit(() => links.Insert(links.IndexOf(a) + 1, b)); h.Made.Add('B'); return;
            case "-B" when links.Contains(b): Edit(() => { while (links.Contains(b)) links.Remove(b); }); h.Made.Remove('B'); return;
            case "A becomes B" when a is not null && links.Contains(a) && !links.Contains(b): Edit(() => links.Replace(links.IndexOf(a), 1, [b])); h.Made.Remove('A'); h.Made.Add('B'); return;
            case "-B +B" when links.Contains(b): Edit(() => { while (links.Contains(b)) links.Remove(b); }); Edit(() => links.Add(b)); h.Made.Add('B'); return;
            case "one of two B away" when links.Count(l => l == b) == 2: Edit(() => links.Remove(b)); return;
            case "rename": Edit(() => h.R.ReversalForm.set_String(Cache.DefaultAnalWs, "new")); return;
            case "merge other reversal with B into it":
                Edit(() => { var r2 = NewR(h, "fruit", "B"); });
                var other = h.Index.EntriesOC.Single(e => e != h.R);
                Edit(() => h.R.MergeObject(other, true)); h.Made.Add('B'); return;
            case "delete A" when a is not null: await FieldWorks.DeleteSense(h.Entries['A'], h.Senses['A']); h.Made.Remove('A'); return;
            case "delete A, +B" when a is not null && links.Contains(a) && !links.Contains(b):
                await FieldWorks.DeleteSense(h.Entries['A'], h.Senses['A']); Edit(() => links.Add(b)); h.Made.Add('B'); h.Made.Remove('A'); return;
            case "merge A into B" when a is not null: Edit(() => b.Entry.MergeObject(a.Entry, true)); Edit(() => b.MergeObject(a, true)); return;
            default: h.Invalid = true; return;
        }
    }

    /// <summary>Every history has words, an index and a reversal entry of its own, and all go through the same syncs. A is merged into B, X is another meaning</summary>
    [Fact]
    public async Task NoLinkIsRemoved_BecauseTheSameThingsAreSeenWhenAPersonMadeIt()
    {
        // With "", "B", "BA", "AX" and "XA" too it takes 3 minutes, and 6 of 181 sets of evidence are ambiguous
        string[] starts = ["A", "AB"];
        string[] befores = ["-", "+A", "-A", "+B", "+B behind A", "-B", "A becomes B", "delete A", "delete A, +B", "merge A into B"];
        string[] afters = ["-", "+B", "-B", "-B +B", "one of two B away", "rename", "merge other reversal with B into it"];
        string[] laters = ["-", "+B", "-B"];
        List<History> all = [
            .. from s in starts from b in befores from a in afters from l in laters select new History(s, b, false, a, l),
            .. from s in starts from b in befores select new History(s, b, true, "-", "-")];
        foreach (var (i, h) in all.Index())
        {
            foreach (var c in "ABX")
            {
                var e = await FieldWorks.CreateEntry(new() { LexemeForm = { { "en", $"{c}{i}" } }, Senses = [new() { Gloss = { { "en", $"{c}{i}" } } }, new() { Gloss = { { "en", $"{c}{i} 2" } } }] });
                h.Entries[c] = e.Id; h.Senses[c] = e.Senses[0].Id;
            }
            Edit(() =>
            {
                h.Index = Cache.ServiceLocator.GetInstance<IReversalIndexFactory>().Create();
                Cache.LangProject.LexDbOA.ReversalIndexesOC.Add(h.Index);
                h.Index.WritingSystem = "en";
                h.R = NewR(h, "fruit", h.Start);
                h.RId = h.R.Guid;
            });
        }
        await _fixture.SyncService.Import(Lite, FieldWorks);
        _snapshot = await _fixture.RegenerateAndGetSnapshot();
        foreach (var h in all) await Do(h, h.BeforeSync);
        all.RemoveAll(h => h.Invalid);
        output.WriteLine($"{all.Count} after the first edits");
        foreach (var h in all)
        {
            var (source, target) = ((await Lite.GetEntry(h.Entries['A']))!, (await Lite.GetEntry(h.Entries['B']))!);
            await Lite.MergeEntries(source, target, target.Copy(), new Dictionary<Guid, Guid> { [h.Senses['A']] = h.Senses['B'] });
        }
        foreach (var h in all.Where(h => h.UndoEarly)) await Lite.UndoMergeEntries(h.Entries['A']);
        await Sync();
        foreach (var h in all.Where(h => !h.UndoEarly)) await Do(h, h.AfterSync);
        await Task.Delay(1100);
        await Sync();
        foreach (var h in all.Where(h => !h.UndoEarly)) await Do(h, h.Later);
        foreach (var h in all.Where(h => !h.UndoEarly && !h.Invalid)) try { await Lite.UndoMergeEntries(h.Entries['A']); } catch (Exception e) { h.Dates += e.GetType().Name; }
        var changes = await _fixture.Services.GetRequiredService<IDbContextFactory<LcmCrdtDbContext>>().CreateDbContextAsync();
        var commits = await ((ICrdtDbContext)changes).Commits.AsNoTracking().Include(c => c.ChangeEntities).ToArrayAsync();
        var byEntity = commits.DefaultOrder().Index().SelectMany(c => c.Item.ChangeEntities.Select(e => (Number: c.Index, Entity: e))).ToLookup(c => c.Entity.EntityId);
        var options = _fixture.Services.GetRequiredService<Microsoft.Extensions.Options.IOptions<SIL.Harmony.Config.HarmonyConfig>>().Value.JsonSerializerOptions;
        foreach (var h in all.Where(h => !h.Invalid))
        {
            h.RawBefore = Raw(h);
            var history = new[] { h.RId }.Concat(h.Senses.Values).Concat(h.Entries.Values).SelectMany(id => byEntity[id]).OrderBy(c => c.Number).ThenBy(c => c.Entity.Index)
                .Select(c => Named(h, JsonSerializer.Serialize<IChange>(c.Entity.Change, options)));
            h.Seen = $"FW [{h.RawBefore}] A in FW {Sense(h.Senses['A']) is not null}; A back {await Lite.GetSense(h.Senses['A']) is not null}\n   " + string.Join("\n   ", history);
            h.Dates += $"index {(h.Index.DateModified > h.SyncEnd ? "touched" : "same")}, word {(Sense(h.Senses['B'])?.Entry.DateModified > h.SyncEnd ? "touched" : "same")}";
        }
        await Sync();
        all.RemoveAll(h => h.Invalid);

        foreach (var h in all) output.WriteLine($"{h.Name} => FW [{h.RawBefore}], person's [{string.Concat(h.Made.Order())}], after undo and sync [{Raw(h)}], {h.Dates}");
        foreach (var h in all.Where(h => h.R.IsValidObject)) Raw(h).Replace("A", "").Should().Be(h.RawBefore.Replace("A", ""), h.Name);

        // Of the links to B, those that only the merge made should go, and the others stay. Does what the sync can see tell which?
        var evidence = all.Where(h => h.RawBefore.Contains('B')).GroupBy(h => h.Seen!).ToArray();
        var ambiguous = evidence.Where(g => g.Select(h => h.Made.Contains('B')).Distinct().Count() > 1).ToArray();
        output.WriteLine($"{all.Count} histories, {evidence.Length} sets of evidence, {ambiguous.Length} ambiguous");
        ambiguous.SelectMany(g => g).Should().Contain(h => h.Start == "A" && h.BeforeSync == "-" && h.AfterSync == "-" && h.Later == "-", "that is the usual case");

        async Task Sync()
        {
            await _fixture.SyncService.Sync(Lite, FieldWorks, _snapshot);
            _snapshot = await _fixture.RegenerateAndGetSnapshot();
            await Task.Delay(1100); // the date of an index says whether somebody changed it since. OfflineReversalLinkTests shows why that is no proof
            foreach (var h in all.Where(h => h.SyncEnd == default)) h.SyncEnd = DateTime.Now;
            await Task.Delay(1100);
        }
    }

    private static string Named(History h, string json)
    {
        foreach (var (c, id) in h.Senses) json = json.Replace(id.ToString(), $"sense{c}");
        foreach (var (c, id) in h.Entries) json = json.Replace(id.ToString(), $"entry{c}");
        json = System.Text.RegularExpressions.Regex.Replace(json.Replace(h.RId.ToString(), "R"), "([ABX])\\d+( 2)?\"", "$1$2\"");
        return System.Text.RegularExpressions.Regex.Replace(json, "[0-9a-f]{8}-[0-9a-f-]{27}", "id");
    }
}
