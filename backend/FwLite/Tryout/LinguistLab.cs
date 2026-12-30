using LcmCrdt;
using Microsoft.Extensions.DependencyInjection;
using MiniLcm;
using MiniLcm.Models;
using SIL.LCModel;
using SIL.LCModel.Core.KernelInterfaces;
using SIL.LCModel.Core.Text;

/// <summary>
/// What a linguist does: variants, complex forms, merges and taking them back, older versions, custom fields, subsenses and allomorphs in FieldWorks.
/// "keep" leaves out what may take a text away, so that each one has to be found again; without it only agreement is checked.
/// </summary>
public class LinguistLab(World w, int seed, bool keep)
{
    private readonly Random _random = new(seed);
    private readonly List<string> _log = [];
    private readonly HashSet<string> _added = [];
    private readonly HashSet<Guid> _merged = [], _deleted = [];
    private int _n;
    private string New(string kind) { var t = $"{kind}{seed}x{++_n}z"; _added.Add(t); return t; }
    private T Pick<T>(IReadOnlyList<T> items) => items[_random.Next(items.Count)];
    private static string N(Entry e) => (e.LexemeForm["seh"] ?? "") + "/" + e.Id.ToString()[..4];

    public async Task<bool> Run(Action seedProject)
    {
        await w.Create(seedProject); await w.Remember();
        try
        {
            for (var round = 0; round < int.Parse(Environment.GetEnvironmentVariable("LAB_ROUNDS") ?? "4"); round++)
            {
                foreach (var device in World.Devices) await w.Lite(device, async (api, s) => { for (var i = _random.Next(2, 8); i > 0; i--) await LiteOp(device, api, s); return 0; });
                if (_random.Next(4) > 0) { for (var i = _random.Next(1, 4); i > 0; i--) w.Fw(FwOp); if (_random.Next(2) == 0) w.Classic(async api => { for (var i = _random.Next(1, 5); i > 0; i--) await LiteOp("opened FW", api, null); }); }
                await w.Exchange(); _log.Add($"sync 1 {await w.SyncServer()}"); _log.Add($"sync 2 {await w.SyncServer()}"); var again = await w.SyncServer(); _log.Add($"sync 3 {again}"); await w.Exchange();
                if (again is not { Crdt: 0, FwData: 0 }) throw new InvalidOperationException($"not done: {again}");
                var lite = await w.Crdt("srv");
                foreach (var d in World.Devices) if (await w.Crdt(d) != lite) throw new InvalidOperationException(d + " differs from the server");
                if (await w.Replayed("srv") != lite) throw new InvalidOperationException("a replay differs");
                var writer = new StringWriter(); var old = Console.Out; Console.SetOut(writer); try { await w.Check(); } finally { Console.SetOut(old); }
                var bad = string.Join("\n", writer.ToString().Split('\n').Where(l => l.Contains("<<<<<"))); if (bad != "") throw new InvalidOperationException(bad);
                if (keep) { var fw = File.ReadAllText(w.FwFile); var gone = _added.Where(t => !lite.Contains(t) || !fw.Contains(t)).ToArray(); if (gone.Length > 0) throw new InvalidOperationException("gone: " + string.Join(", ", gone.Select(t => t + (lite.Contains(t) ? "(fw)" : fw.Contains(t) ? "(lite)" : "(both)")))); }
            }
            Console.WriteLine($"seed {seed} ok, {_added.Count} things"); w.Delete(); return true;
        }
        catch (Exception e) { w.Commits($"L{seed}"); Console.WriteLine($"<<<<< seed {seed}: {e.ToString()[..Math.Min(1800, e.ToString().Length)]}\n  " + string.Join("\n  ", _log)); return false; }
    }

    private async Task LiteOp(string d, IMiniLcmApi api, IServiceProvider? s)
    {
        var entries = await api.GetAllEntries().OrderBy(e => e.Id).ToArrayAsync(); var e = Pick(entries); var o = Pick(entries); var sense = e.Senses.Count > 0 ? Pick(e.Senses) : null;
        void L(string t) => _log.Add($"{d}: {t} {N(e)}");
        try
        {
            switch (_random.Next(keep ? 10 : 15))
            {
                case 0 or 1:
                    if (o.Id == e.Id || entries.Length < 5) return;
                    var combine = sense is not null && o.Senses.Count > 0 && _random.Next(2) == 0 ? new Dictionary<Guid, Guid> { [sense.Id] = Pick(o.Senses).Id } : null;
                    L($"merge {(combine is null ? "" : "combining ")}into {N(o)}");
                    var result = o.Copy(); Join(result.Note, e.Note); if (combine is not null) { var into = result.Senses.Single(x => x.Id == combine.Values.Single()); foreach (var (ws, t) in sense!.Gloss.Values) into.Gloss[ws] = into.Gloss.Values.TryGetValue(ws, out var g) ? g + "; " + t : t; Join(into.Definition, sense.Definition); }
                    if (e.CustomFields is not null) { result.CustomFields ??= new(); foreach (var (f, t) in e.CustomFields.Texts) { if (!result.CustomFields.Texts.TryGetValue(f, out var x)) result.CustomFields.Texts[f] = x = new(); Join(x, t); } }
                    if (combine is not null && sense!.CustomFields is not null) { var into = result.Senses.Single(x => x.Id == combine.Values.Single()); into.CustomFields ??= new(); foreach (var (f, t) in sense.CustomFields.Texts) { if (!into.CustomFields.Texts.TryGetValue(f, out var x)) into.CustomFields.Texts[f] = x = new(); Join(x, t); } }
                    await api.MergeEntries(e, o, result, combine); _merged.Add(e.Id); return;
                case 2: if (o.Id == e.Id || e.VariantOf.Any(v => v.MainEntryId == o.Id)) return; L($"variant of {N(o)}:");
                {
                    var c = $"variant{seed}x{++_n}z"; var a = e.Copy(); var types = await api.GetVariantTypes().ToArrayAsync(); var type = Pick(types);
                    a.VariantOf.Add(new() { VariantEntryId = e.Id, MainEntryId = o.Id, MainSenseId = o.Senses.Count > 0 && _random.Next(3) == 0 ? Pick(o.Senses).Id : null, Types = [new() { Id = type.Id }], Comment = new() { ["en"] = new RichString(c, "en") } });
                    try { await api.UpdateEntry(e, a); } catch { throw; } return;
                }
                case 3: if (o.Id == e.Id) return; L($"component {N(o)} of");
                    await api.CreateComplexFormComponent(new() { Id = Guid.NewGuid(), ComplexFormEntryId = e.Id, ComponentEntryId = o.Id, ComponentSenseId = o.Senses.Count > 0 && _random.Next(3) == 0 ? Pick(o.Senses).Id : null }); return;
                case 4: { if (keep && HasText(e.Note)) return; var t = New("note"); L(t); var a = e.Copy(); a.Note["en"] = new RichString(t, "en"); await api.UpdateEntry(e, a); return; }
                case 5: { if (sense is null) return; var t = New("sense"); L(t); await api.CreateSense(e.Id, new Sense { Id = Guid.NewGuid(), Gloss = new() { ["en"] = t } }); return; }
                case 6: { if (sense is null) return; var t = New("example"); L(t); await api.CreateExampleSentence(e.Id, sense.Id, new() { Id = Guid.NewGuid(), Sentence = new() { ["seh"] = new RichString(t, "seh") } }); return; }
                case 7: { var t = $"word{seed}x{++_n}z"; L(t); await api.CreateEntry(new Entry { Id = Guid.NewGuid(), LexemeForm = { ["seh"] = t }, Senses = [new Sense { Id = Guid.NewGuid(), Gloss = { ["en"] = New("sense") } }] }); return; }
                case 8: { if (e.Senses.Count < 2) return; var a = e.Copy(); var i = _random.Next(a.Senses.Count); var x = a.Senses[i]; a.Senses.RemoveAt(i); a.Senses.Insert(_random.Next(a.Senses.Count + 1), x); L("reorder"); await api.UpdateEntry(e, a); return; }
                case 9: { if (s is null) return; var ids = _merged.Concat(_deleted).Order().ToArray(); if (ids.Length == 0) return; var id = Pick(ids); if (await api.GetEntry(id) is not null) return;
                    try { await s.GetRequiredService<EntryRestoreService>().RestoreEntry(id); _log.Add($"{d}: restore {id.ToString()[..4]}"); } catch (MiniLcm.Exceptions.NotFoundException) { } return; }
                case 10 or 11:
                {
                    if (s is null) return;
                    // an older version of the word or of a meaning
                    var id = sense is not null && _random.Next(2) == 0 ? sense.Id : e.Id; var h = await s.GetRequiredService<HistoryService>().GetHistory(id); if (h.Length < 2) return;
                    var line = Pick(h); var undo = _random.Next(3) == 0; var v = s.GetRequiredService<VersionRestoreService>(); var r = await v.GetVersionRestores(line.CommitId, id); var x = undo ? r.Undo : r.Restore; if (x is null) return;
                    L($"{(undo ? "undo" : "version")} {line.ChangeName} of {(id == e.Id ? "word" : "meaning")}"); await v.RestoreVersion(line.CommitId, id, undo, x.CurrentSnapshotId); return;
                }
                case 12: if (entries.Length < 6 || _random.Next(2) == 0) return; L("delete"); await api.DeleteEntry(e.Id); _deleted.Add(e.Id); return;
                case 13: if (e.Senses.Count < 2) return; L("delete meaning " + sense!.Gloss["en"]); await api.DeleteSense(e.Id, sense.Id); return;
                default:
                {
                    var a = e.Copy(); L("remove a link"); if (a.VariantOf.Count > 0) a.VariantOf.RemoveAt(0); else if (a.Components.Count > 0) a.Components.RemoveAt(0); else return; await api.UpdateEntry(e, a); return;
                }
            }
        }
        catch (Exception ex) when (ex.Message.Contains("circular", StringComparison.OrdinalIgnoreCase) || ex.GetType().Name.Contains("Validation") || ex is MiniLcm.Exceptions.NotFoundException && ex.Message.Contains("ComplexFormComponent") || ex is MiniLcm.Exceptions.DuplicateObjectException) { _log.Add($"   refused: {ex.Message.Split('\n')[0]}"); }
    }
    private static bool HasText(RichMultiString m) => m.Any(x => x.Value.GetPlainText() != "");
    private static void Join(RichMultiString own, RichMultiString other) { foreach (var (ws, t) in other) own[ws] = own.TryGetValue(ws, out var o) && o.GetPlainText() != "" ? new RichString(o.GetPlainText() + "; " + t.GetPlainText(), ws) : t; }

    private void FwOp(LcmCache c)
    {
        var entries = c.ServiceLocator.GetInstance<ILexEntryRepository>().AllInstances().OrderBy(e => e.Guid).ToArray(); var e = Pick(entries); var o = Pick(entries); var en = c.DefaultAnalWs; var seh = c.DefaultVernWs;
        string F(ILexEntry x) => (x.LexemeFormOA?.Form.VernacularDefaultWritingSystem.Text ?? "") + "/" + x.Guid.ToString()[..4]; void L(string t) => _log.Add($"FLEx: {t} {F(e)}");
        var senses = e.AllSenses; var sense = senses.Count > 0 ? Pick(senses) : null; ITsString T(string t, int ws) => TsStringUtils.MakeString(t, ws);
        switch (_random.Next(8))
        {
            case 0: { var t = $"allo{seed}x{++_n}z"; L(t); var stem = c.ServiceLocator.GetInstance<IMoStemAllomorphFactory>().Create(); e.AlternateFormsOS.Add(stem); stem.Form.set_String(seh, T(t, seh)); return; }
            case 1: { if (sense is null) return; var t = New("subsense"); L(t + " below " + sense.Gloss.get_String(en).Text); var n = c.ServiceLocator.GetInstance<ILexSenseFactory>().Create(); sense.SensesOS.Add(n); n.Gloss.set_String(en, T(t, en)); return; }
            case 2: { if (e == o || entries.Length < 5) return; L($"merge {F(o)} into"); _merged.Add(o.Guid); e.MergeObject(o, true); return; }
            case 3: { if (e == o || o.ComplexFormEntries.Contains(e) || !e.AllAllomorphs.Any()) return; if (e.EntryRefsOS.Any() || o.EntryRefsOS.Any()) return; var t = $"variant{seed}x{++_n}z"; L($"{t} of {F(o)}:"); var r = c.ServiceLocator.GetInstance<ILexEntryRefFactory>().Create(); e.EntryRefsOS.Add(r); r.RefType = LexEntryRefTags.krtVariant; r.ComponentLexemesRS.Add(o); r.Summary.set_String(en, T(t, en)); return; }
            case 4: { if (sense is null || e == o) return; if (sense.Owner != e || e.SensesOS.Count < 2) return; L($"move meaning {sense.Gloss.get_String(en).Text} to {F(o)} from"); o.SensesOS.Add(sense); return; }
            case 5: { if (e.SensesOS.Count < 2) return; var a = e.SensesOS[0]; var b = Pick(e.SensesOS.Skip(1).ToArray()); L($"{a.Gloss.get_String(en).Text} below {b.Gloss.get_String(en).Text} in"); b.SensesOS.Add(a); return; }
            case 6: { var t = New("sense"); L(t); var s = c.ServiceLocator.GetInstance<ILexSenseFactory>().Create(); e.SensesOS.Insert(_random.Next(e.SensesOS.Count + 1), s); s.Gloss.set_String(en, T(t, en)); return; }
            default: { if (sense is null) return; var f = ((SIL.LCModel.Infrastructure.IFwMetaDataCacheManaged)c.MetaDataCacheAccessor).GetFieldId2(LexSenseTags.kClassId, "Usage tips", true); if (c.DomainDataByFlid.get_MultiStringAlt(sense.Hvo, f, en).Length > 0) return; var t = New("tip"); L(t); c.DomainDataByFlid.SetMultiStringAlt(sense.Hvo, f, en, T(t, en)); return; }
        }
    }
}
