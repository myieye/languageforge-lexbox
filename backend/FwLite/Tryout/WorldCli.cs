using SIL.LCModel.Core.KernelInterfaces;
using MiniLcm;
using MiniLcm.Models;
using SIL.LCModel;
using SIL.LCModel.Core.Text;

/// <summary>One step at a time, beside a running app</summary>
public static class WorldCli
{
    public static async Task Run(string name, string step, string[] a, World w, Action seed)
    {
        switch (step)
        {
            case "create": await w.Create(seed); break;
            case "sync": for (var i = 0; i < 3; i++) { var r = await w.SyncServer(); Console.WriteLine($"sync {r.Crdt}/{r.FwData}"); } break;
            case "check": await w.Remember(); await w.Check(); break;
            case "show": await w.Show(a[0], a[1..]); break;
            case "replay":
            {
                // the same data after rebuilding all snapshots from the commits; on a copy of the file
                var old = await w.Crdt(a[0]);
                var fresh = await w.Replayed(a[0]);
                if (old == fresh) { Console.WriteLine($"replay {a[0]} same"); break; }
                File.WriteAllText($"{Environment.GetEnvironmentVariable("TRYOUT_ROOT")}/replay-old.json", old); File.WriteAllText($"{Environment.GetEnvironmentVariable("TRYOUT_ROOT")}/replay-new.json", fresh);
                Console.WriteLine($"<<<<< replay {a[0]} DIFFERS"); break;
            }
            case "json": Console.WriteLine(await w.Crdt(a[0])); break;
            case "fwloop":
                for (var i = 0; i < 60; i++)
                {
                    var t = "loop" + i; w.Fw(c => Fw(c, ["note", "maji", t]));
                    if (!File.ReadAllText(w.FwFile).Contains(t)) Console.WriteLine($"{i}: not in the file");
                }
                break;
            case "fw": w.Fw(c => { if (a[0] == "op29") Seed29.Op(c, a[1..]); else Fw(c, a); }); break;
            case "labseed": w.Fw(World.LabSeed); break;
            default: throw new ArgumentException(step);
        }
    }

    private static void Fw(LcmCache c, string[] a)
    {
        var en = c.DefaultAnalWs; var seh = c.DefaultVernWs;
        ITsString T(string t, int? ws = null) => TsStringUtils.MakeString(t, ws ?? en);
        if (a[0] == "all") { foreach (var line in File.ReadAllLines(a[1])) if (line.Trim() != "") Fw(c, line.Split('|')); return; }
        if (a[0] is "renamefield" or "delfield")
        {
            var fd = FieldDescription.FieldDescriptors(c).First(x => x.IsCustomField && x.Userlabel == a[1]);
            if (a[0] == "delfield") fd.MarkForDeletion = true; else fd.Userlabel = a[2];
            fd.UpdateCustomField(); FieldDescription.ClearDataAbout(); return;
        }
        if (a[0] == "addfield")
        {
            var nf = new FieldDescription(c) { Class = a[1] == "sense" ? LexSenseTags.kClassId : a[1] == "example" ? LexExampleSentenceTags.kClassId : LexEntryTags.kClassId, Name = a[2], Userlabel = a[2], HelpString = "", Type = SIL.LCModel.Core.Cellar.CellarPropertyType.MultiUnicode, WsSelector = a.Length > 3 ? SIL.LCModel.DomainServices.WritingSystemServices.kwsVerns : SIL.LCModel.DomainServices.WritingSystemServices.kwsAnals };
            nf.UpdateCustomField(); FieldDescription.ClearDataAbout(); return;
        }
        ILexSense Sn(ILexEntry x, string g) => x.AllSenses.First(y => y.Gloss.get_String(en).Text == g);
        if (a[0] == "rev") // rev|form|sub or empty|word|gloss
        {
            var index = c.ServiceLocator.GetInstance<IReversalIndexRepository>().FindOrCreateIndexForWs(en);
            var top = index.FindOrCreateReversalEntry(a[2] == "" ? a[1] : a[1] + ": " + a[2]);
            if (a.Length > 3) top.SensesRS.Add(Sn(World.Word(c, a[3]), a[4])); return;
        }
        if (a[0] == "delrev") { c.ServiceLocator.GetInstance<IReversalIndexEntryRepository>().AllInstances().First(x => x.ReversalForm.get_String(en).Text == a[1]).Delete(); return; }
        if (a[0] == "renamerev") { c.ServiceLocator.GetInstance<IReversalIndexEntryRepository>().AllInstances().First(x => x.ReversalForm.get_String(en).Text == a[1]).ReversalForm.set_String(en, T(a[2])); return; }
        var e = World.Word(c, a[1]);
        switch (a[0])
        {
            // meaning a[2] (by gloss) of a[1] into word a[3]
            case "movesense": { var s1 = e.SensesOS.First(x => x.Gloss.get_String(en).Text == a[2]); World.Word(c, a[3]).SensesOS.Add(s1); break; }
            case "mergesense": { var s1 = e.SensesOS.First(x => x.Gloss.get_String(en).Text == a[2]); e.SensesOS.First(x => x.Gloss.get_String(en).Text == a[3]).MergeObject(s1, true); break; }
            case "delsense": e.SensesOS.Remove(e.SensesOS.First(x => x.Gloss.get_String(en).Text == a[2])); break;
            case "def": e.SensesOS[0].Definition.set_String(en, T(a[2])); break;
            case "lexeme": e.LexemeFormOA.Form.set_String(seh, T(a[2], seh)); break;
            case "said": { var f = ((SIL.LCModel.Infrastructure.IFwMetaDataCacheManaged)c.MetaDataCacheAccessor).GetFieldId2(LexEntryTags.kClassId, "Said by elder", true); var aud = c.WritingSystemFactory.GetWsFromStr("seh-Zxxx-x-audio"); var d = Path.Combine(c.LangProject.LinkedFilesRootDir, "AudioVisual"); File.Copy(Path.Combine(d, "nyumba.wav"), Path.Combine(d, a[2]), true); c.DomainDataByFlid.SetMultiStringAlt(e.Hvo, f, aud, T(a[2], aud)); break; }
            case "tip": { var ff = ((SIL.LCModel.Infrastructure.IFwMetaDataCacheManaged)c.MetaDataCacheAccessor).GetFieldId2(LexSenseTags.kClassId, "Usage tips", true); c.DomainDataByFlid.SetMultiStringAlt(e.SensesOS[0].Hvo, ff, en, T(a[2])); break; }
            case "merge": World.Word(c, a[2]).MergeObject(e, true); break;
            case "delete": e.Delete(); break;
            case "sub": { var n = c.ServiceLocator.GetInstance<ILexSenseFactory>().Create(); Sn(e, a[2]).SensesOS.Add(n); n.Gloss.set_String(en, T(a[3])); break; }
            // meaning a[2] below meaning a[3], or to the top without
            case "nest": { var n = Sn(e, a[2]); if (a.Length > 3) Sn(e, a[3]).SensesOS.Add(n); else e.SensesOS.Add(n); break; }
            case "delany": { var n = Sn(e, a[2]); if (n.Owner is ILexSense o) o.SensesOS.Remove(n); else e.SensesOS.Remove(n); break; }
            case "glossof": Sn(e, a[2]).Gloss.set_String(en, T(a[3])); break;
            case "tree": { void P(IEnumerable<ILexSense> l, string i) { foreach (var x in l) { Console.WriteLine($"   {i}{x.Gloss.get_String(en).Text} | {x.Definition.get_String(en).Text} | ex {x.ExamplesOS.Count} pic {x.PicturesOS.Count} | rev {string.Join(",", x.ReferringReversalIndexEntries.Select(r => r.LongName))}"); P(x.SensesOS, i + "  "); } } Console.WriteLine("   fw " + a[1] + " note " + e.Comment.get_String(en).Text); P(e.SensesOS, "  "); break; }
            case "gloss": e.SensesOS[0].Gloss.set_String(en, TsStringUtils.MakeString(a[2], en)); break;
            case "note": e.Comment.set_String(en, TsStringUtils.MakeString(a[2], en)); break;
            case "elder": { var f = ((SIL.LCModel.Infrastructure.IFwMetaDataCacheManaged)c.MetaDataCacheAccessor).GetFieldId2(LexEntryTags.kClassId, "Elder", true); c.DomainDataByFlid.SetString(e.Hvo, f, TsStringUtils.MakeString(a[2], en)); break; }
            case "sense": var s = c.ServiceLocator.GetInstance<ILexSenseFactory>().Create(); e.SensesOS.Add(s); s.Gloss.set_String(en, TsStringUtils.MakeString(a[2], en)); break;
            default: throw new ArgumentException(a[0]);
        }
    }
}
