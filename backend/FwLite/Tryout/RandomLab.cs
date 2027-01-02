using LcmCrdt;
using Microsoft.Extensions.DependencyInjection;
using MiniLcm;
using MiniLcm.Models;
using SIL.LCModel;
using SIL.LCModel.Core.Text;

/// <summary>Only adds things, merges words and restores merged ones: on two devices and in FieldWorks, with recordings and pictures that are sent late. Nothing that was added may go.</summary>
public class RandomLab(World w, int seed)
{
    private readonly Random _random = new(seed);
    private readonly List<string> _log = [];
    private readonly HashSet<string> _added = [];
    private readonly HashSet<Guid> _merged = [];
    private int _n;
    private string New(string kind) { var t = $"{kind}{seed}x{++_n}z"; _added.Add(t); return t; }
    private T Pick<T>(IReadOnlyList<T> items) => items[_random.Next(items.Count)];

    public async Task<bool> Run(Action seedProject)
    {
        await w.Create(seedProject);
        await w.Remember();
        try
        {
            for (var round = 0; round < int.Parse(Environment.GetEnvironmentVariable("LAB_ROUNDS") ?? "4"); round++)
            {
                TableMedia.NoUpload = _random.Next(2) == 0; TableMedia.Unresolved = _random.Next(2) == 0;
                foreach (var device in World.Devices) await w.Lite(device, async (api, s) => { for (var i = _random.Next(1, 6); i > 0; i--) await LiteOp(device, api, s); return 0; });
                if (_random.Next(3) > 0) { var known = _added.ToHashSet(); w.Fw(FwOp); if (_added.Except(known).FirstOrDefault(t => !File.ReadAllText(w.FwFile).Contains(t)) is { } notWritten) Fail("not written by FieldWorks: " + notWritten); }
                if (_random.Next(3) == 0) await w.Exchange(Pick(World.Devices));
                _log.Add("sync"); await w.Exchange(); _log.Add($"sync 1 {await w.SyncServer()}"); _log.Add($"sync 2 {await w.SyncServer()}"); var again = await w.SyncServer(); _log.Add($"sync 3 {again}"); await w.Exchange();
                if (again is not { Crdt: 0, FwData: 0 }) Fail($"not done: {again}");
                await Check();
            }
            TableMedia.NoUpload = TableMedia.Unresolved = false;
            await w.SyncServer(); await w.SyncServer(); await w.Exchange(); await Check();
            Console.WriteLine($"seed {seed} ok, {_added.Count} things" + (Environment.GetEnvironmentVariable("LAB_LOG") is null ? "" : "\n  " + string.Join("\n  ", _log)));
            return true;
        }
        catch (Exception e) { w.Commits($"{seed}-{DateTime.Now:HHmmss}"); Console.WriteLine($"<<<<< seed {seed}: {e.ToString()[..Math.Min(9000, e.ToString().Length)]}\n  " + string.Join("\n  ", _log)); return false; }
    }

    private static void Fail(string what) => throw new InvalidOperationException(what);

    private async Task Check()
    {
        var lite = await w.Crdt("srv");
        foreach (var d in World.Devices) if (await w.Crdt(d) != lite) Fail(d + " differs from the server");
        var gone = _added.Where(t => !lite.Contains(t)).ToArray(); if (gone.Length > 0) Fail($"gone from Lite: {string.Join(", ", gone)}; in the file: {string.Join(", ", gone.Where(File.ReadAllText(w.FwFile).Contains))}{string.Concat(gone.Select(w.Commits))}");
        var fw = File.ReadAllText(w.FwFile);
        gone = [.. _added.Where(t => !t.StartsWith("comment") && !fw.Contains(t))]; if (gone.Length > 0) Fail("gone from .fwdata: " + string.Join(", ", gone));
        var senses = (await w.FwEntries()).SelectMany(e => e.Senses).SelectMany(s => s.Pictures.Select(p => p.Id)).ToArray();
        if (senses.Distinct().Count() != senses.Length) Fail("a picture is there twice");
    }

    private async Task LiteOp(string d, CrdtMiniLcmApi api, IServiceProvider s)
    {
        var entries = await api.GetAllEntries().OrderBy(e => e.LexemeForm["seh"]).ToArrayAsync(); var e = Pick(entries); var name = e.LexemeForm["seh"]; var sense = e.Senses.Count > 0 ? Pick(e.Senses) : null;
        // To see that the check notices a loss
        if (Environment.GetEnvironmentVariable("LAB_DELETES") == "1" && _random.Next(6) == 0) { _log.Add($"{d}: DELETE {name}"); await api.DeleteEntry(e.Id); return; }
        switch (_random.Next(9))
        {
            case 0 or 1:
                var other = Pick(entries); if (other.Id == e.Id || entries.Length < 4) return;
                var combine = sense is not null && other.Senses.Count > 0 && _random.Next(2) == 0 ? new Dictionary<Guid, Guid> { [sense.Id] = Pick(other.Senses).Id } : null;
                _log.Add($"{d}: merge {name} into {other.LexemeForm["seh"]}{(combine is null ? "" : " combining")}");
                var result = other.Copy(); foreach (var (ws, t) in e.Note) result.Note[ws] = result.Note.TryGetValue(ws, out var o) ? new RichString(o.GetPlainText() + "; " + t.GetPlainText(), ws) : t;
                if (combine is not null) { var into = result.Senses.Single(x => x.Id == combine.Values.Single()); foreach (var (ws, t) in sense!.Gloss.Values) into.Gloss[ws] = into.Gloss.Values.TryGetValue(ws, out var o) ? o + "; " + t : t; foreach (var (ws, t) in sense.Definition) into.Definition[ws] = into.Definition.TryGetValue(ws, out var o) ? new RichString(o.GetPlainText() + "; " + t.GetPlainText(), ws) : t; }
                await api.MergeEntries(e, other, result, combine); _merged.Add(e.Id); return;
            case 2:
                if (_merged.Count == 0) return; var id = Pick(_merged.Order().ToArray()); if (await api.GetEntry(id) is not null) return;
                try { await s.GetRequiredService<EntryRestoreService>().RestoreEntry(id); _log.Add($"{d}: restore {id}"); } catch (MiniLcm.Exceptions.NotFoundException) { } return;
            case 3: if (sense is null) return; var c = New("comment"); _log.Add($"{d}: {c} on {name}"); var onSense = _random.Next(2) == 0;
                await api.CreateCommentThread(new() { Id = Guid.NewGuid(), SubjectId = onSense ? sense.Id : e.Id, SubjectType = onSense ? SubjectType.Sense : SubjectType.Entry }, new() { Id = Guid.NewGuid(), Text = c }); return;
            case 4: if (sense is null) return; var p = New("picture"); _log.Add($"{d}: {p} on {name}"); var uri = await api.File(p + ".png", "image/png");
                await api.CreatePicture(e.Id, sense.Id, new Picture { Id = Guid.NewGuid(), MediaUri = uri, Caption = new() { ["seh"] = new RichString(p, "seh") } }); return;
            case 5: if (sense is null) return; var x = New("example"); _log.Add($"{d}: {x} on {name}"); await api.CreateExampleSentence(e.Id, sense.Id, new() { Id = Guid.NewGuid(), Sentence = new() { ["seh"] = new RichString(x, "seh") } }); return;
            case 6 or 7: var g = New("sense"); _log.Add($"{d}: {g} on {name}"); await api.CreateSense(e.Id, new Sense { Id = Guid.NewGuid(), Gloss = new() { ["en"] = g } }); return;
            default: if (sense is null) return; var r = New("example"); _log.Add($"{d}: {r} with a recording on {name}"); var a = await api.File(r + ".wav", "audio/wav");
                await api.CreateExampleSentence(e.Id, sense.Id, new() { Id = Guid.NewGuid(), Sentence = new() { ["seh"] = new RichString(r, "seh"), ["seh-Zxxx-x-audio"] = new RichString(a.ToString(), "seh-Zxxx-x-audio") } }); return;
        }
    }

    private void FwOp(LcmCache c)
    {
        var entries = c.ServiceLocator.GetInstance<ILexEntryRepository>().AllInstances().OrderBy(e => e.LexemeFormOA?.Form.VernacularDefaultWritingSystem.Text).ToArray(); var e = Pick(entries); var name = e.LexemeFormOA.Form.VernacularDefaultWritingSystem.Text;
        var en = c.DefaultAnalWs;
        if (_random.Next(2) == 0)
        {
            var g = New("sense"); _log.Add($"FLEx: {g} on {name}"); var s = c.ServiceLocator.GetInstance<ILexSenseFactory>().Create(); e.SensesOS.Add(s); s.Gloss.set_String(en, TsStringUtils.MakeString(g, en)); return;
        }
        var other = Pick(entries); if (other == e || entries.Length < 4) return;
        _log.Add($"FLEx: merge {name} into {other.LexemeFormOA.Form.VernacularDefaultWritingSystem.Text}"); var id = e.Guid; other.MergeObject(e, true); _merged.Add(id);
    }
}
