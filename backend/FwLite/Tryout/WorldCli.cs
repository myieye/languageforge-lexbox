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
            case "json": Console.WriteLine(await w.Crdt(a[0])); break;
            case "fwloop":
                for (var i = 0; i < 60; i++)
                {
                    var t = "loop" + i; w.Fw(c => Fw(c, ["note", "maji", t]));
                    if (!File.ReadAllText(w.FwFile).Contains(t)) Console.WriteLine($"{i}: not in the file");
                }
                break;
            case "fw": w.Fw(c => Fw(c, a)); break;
            default: throw new ArgumentException(step);
        }
    }

    private static void Fw(LcmCache c, string[] a)
    {
        var e = World.Word(c, a[1]); var en = c.DefaultAnalWs;
        switch (a[0])
        {
            case "merge": World.Word(c, a[2]).MergeObject(e, true); break;
            case "delete": e.Delete(); break;
            case "gloss": e.SensesOS[0].Gloss.set_String(en, TsStringUtils.MakeString(a[2], en)); break;
            case "note": e.Comment.set_String(en, TsStringUtils.MakeString(a[2], en)); break;
            case "elder": var f = ((SIL.LCModel.Infrastructure.IFwMetaDataCacheManaged)c.MetaDataCacheAccessor).GetFieldId2(LexEntryTags.kClassId, "Elder", true); c.DomainDataByFlid.SetString(e.Hvo, f, TsStringUtils.MakeString(a[2], en)); break;
            case "sense": var s = c.ServiceLocator.GetInstance<ILexSenseFactory>().Create(); e.SensesOS.Add(s); s.Gloss.set_String(en, TsStringUtils.MakeString(a[2], en)); break;
            default: throw new ArgumentException(a[0]);
        }
    }
}
