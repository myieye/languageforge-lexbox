using LcmCrdt;
using Microsoft.Extensions.DependencyInjection;
using MiniLcm;
using MiniLcm.Models;
using SIL.LCModel;
using SIL.LCModel.Core.Text;

public static class Scenarios
{
    private static readonly Dictionary<string, Func<World, Task>> All = new()
    {
        ["basic"] = async w =>
        {
            await w.Lite("A", async a => { await a.Comment("nyumba", "comment on the word"); await a.Comment("nyumba", "comment on the meaning", true); });
            await w.Round("comments");
            await w.Lite("A", a => a.Merge("nyumba", "mbuzi"));
            await w.Round("merged"); await w.Show("srv", "mbuzi", "nyama", "mwana");
            await w.Lite("B", (_, s) => Restore(s, "nyumba"));
            await w.Round("restored on B"); await w.Show("srv", "nyumba", "mbuzi", "nyama", "mwana");
        },
        ["undo-first"] = async w =>
        {
            await w.Lite("A", async a => { await a.Comment("nyumba", "comment on the word"); await a.Merge("nyumba", "mbuzi"); });
            await w.Lite("A", (_, s) => Restore(s, "nyumba"));
            await w.Round("undone before a sync"); await w.Show("srv", "nyumba", "mbuzi", "nyama", "mwana");
        },
        ["nocombine"] = async w =>
        {
            await w.Lite("A", a => a.Merge("nyumba", "mbuzi", combine: false));
            await w.Round("merged"); await w.Show("srv", "mbuzi");
            await w.Lite("B", (_, s) => Restore(s, "nyumba"));
            await w.Round("restored"); await w.Show("srv", "nyumba", "mbuzi", "nyama", "mwana");
        },
        ["unsent"] = Unsent(false),
        ["unresolved"] = Unsent(true),
        ["unsent-synced-before"] = async w =>
        {
            TableMedia.NoUpload = true;
            await w.Lite("A", async a => { await a.Record("moto", "moto-A.wav"); await a.AddPicture("moto", "moto-A.png"); });
            await w.Round("unsent recording");
            await w.Lite("A", a => a.Merge("moto", "maji"));
            await w.Round("merged"); await w.Show("srv", "maji");
            await w.Lite("A", (_, s) => Restore(s, "moto"));
            await w.Round("restored"); await w.Show("srv", "moto", "maji");
        },
        ["offline-edits"] = async w =>
        {
            await w.Lite("A", a => a.Merge("nyumba", "mbuzi"));
            await w.Lite("B", async b =>
            {
                await b.Comment("nyumba", "B comments on the word"); await b.Comment("nyumba", "B comments on the meaning", true);
                await b.AddPicture("nyumba", "B.png"); await b.Record("nyumba", "B.wav");
                var fields = await b.GetCustomFieldDefinitions().ToArrayAsync();
                var e = await b.Word("nyumba");
                await b.SetCustomFieldTexts<Entry>(e.Id, e.Id, [new(fields.Single(f => f.Name == "Elder").Id, "en", new RichString("elder by B", "en"))]);
                await b.SetCustomFieldTexts<Sense>(e.Id, e.Senses[0].Id, [new(fields.Single(f => f.Name == "Usage tips").Id, "fr", new RichString("tip by B", "fr"))]);
                await b.CreateExampleSentence(e.Id, e.Senses[0].Id, new() { Id = Guid.NewGuid(), Sentence = new() { ["seh"] = new RichString("example by B", "seh") } });
                await b.Edit("nyumba", x => { x.Note["en"] = new RichString("note by B", "en"); x.Senses[0].Gloss["en"] = "gloss by B"; });
            });
            await w.Round("B edited what A merged"); await w.Show("srv", "nyumba", "mbuzi");
            await w.Lite("A", (_, s) => Restore(s, "nyumba"));
            await w.Round("restored"); await w.Show("srv", "nyumba", "mbuzi");
        },
        ["fw-edits"] = async w =>
        {
            await w.Lite("A", a => a.Merge("nyumba", "mbuzi"));
            w.Fw(c =>
            {
                var e = World.Word(c, "nyumba"); var en = c.DefaultAnalWs; var s = e.SensesOS[0]; var seh = c.DefaultVernWs;
                e.Comment.set_String(en, TsStringUtils.MakeString("note from flex", en)); s.Gloss.set_String(en, TsStringUtils.MakeString("gloss from flex", en));
                s.PicturesOS[0].Caption.set_String(seh, TsStringUtils.MakeString("caption from flex", seh));
                s.GrammarNote.set_String(en, TsStringUtils.MakeString("grammar from flex", en));
                e.SensesOS.Add(c.ServiceLocator.GetInstance<ILexSenseFactory>().Create()); e.SensesOS[1].Gloss.set_String(en, TsStringUtils.MakeString("new sense from flex", en));
                c.ServiceLocator.GetInstance<IReversalIndexRepository>().FindOrCreateIndexForWs(en).FindOrCreateReversalEntry("rev from flex").SensesRS.Add(s);
            });
            await w.Round("edited in FieldWorks while merged"); await w.Show("srv", "nyumba", "mbuzi");
            await w.Lite("A", (_, s) => Restore(s, "nyumba"));
            await w.Round("restored"); await w.Show("srv", "nyumba", "mbuzi");
        },
        ["restore-partner"] = async w =>
        {
            // nyama is a variant of nyumba, mwana has nyumba as a component
            await w.Lite("A", async a => { await a.DeleteEntry((await a.Word("nyama")).Id); await a.DeleteEntry((await a.Word("mwana")).Id); });
            await w.Round("deleted");
            await w.Lite("A", a => a.Merge("nyumba", "mbuzi"));
            await w.Round("merged");
            await w.Lite("B", (_, s) => Restore(s, "nyama")); await w.Lite("B", (_, s) => Restore(s, "mwana"));
            await w.Round("restored"); await w.Show("srv", "nyama", "mwana", "mbuzi");
        },
        ["delete-target"] = async w =>
        {
            await w.Lite("A", async a => { await a.Comment("nyumba", "comment on the word"); await a.Merge("nyumba", "mbuzi"); });
            await w.Round("merged");
            await w.Lite("A", async a => await a.DeleteEntry((await a.Word("mbuzi")).Id));
            await w.Round("deleted");
            await w.Lite("B", (_, s) => Restore(s, "mbuzi"));
            await w.Round("target restored"); await w.Show("srv", "mbuzi");
            await w.Lite("B", (_, s) => Restore(s, "nyumba"));
            await w.Round("merged word restored"); await w.Show("srv", "nyumba", "mbuzi", "nyama", "mwana");
        },
        ["delete-target-restore-source"] = async w =>
        {
            await w.Lite("A", async a => { await a.Comment("nyumba", "comment on the word"); await a.Merge("nyumba", "mbuzi"); });
            await w.Round("merged");
            await w.Lite("A", async a => await a.DeleteEntry((await a.Word("mbuzi")).Id));
            await w.Round("deleted");
            await w.Lite("B", (_, s) => Restore(s, "nyumba"));
            await w.Round("merged word restored"); await w.Show("srv", "nyumba", "nyama", "mwana");
            await w.Lite("B", (_, s) => Restore(s, "mbuzi"));
            await w.Round("target restored"); await w.Show("srv", "nyumba", "mbuzi", "nyama", "mwana");
        },
        ["restored-then-merged"] = async w =>
        {
            await w.Lite("A", async a => await a.DeleteEntry((await a.Word("nyumba")).Id));
            await w.Round("deleted");
            await w.Lite("A", (_, s) => Restore(s, "nyumba"));
            await w.Lite("A", a => a.Merge("nyumba", "mbuzi"));
            await w.Round("restored and merged at once"); await w.Show("srv", "mbuzi", "nyama", "mwana");
            await w.Lite("A", (_, s) => Restore(s, "nyumba"));
            await w.Round("undone"); await w.Show("srv", "nyumba", "mbuzi", "nyama", "mwana");
        },
        ["chain"] = async w =>
        {
            await w.Lite("A", a => a.Merge("nyumba", "mbuzi")); await w.Round("1"); await w.Lite("B", b => b.Merge("mbuzi", "moto")); await w.Round("2");
            await w.Show("srv", "moto");
            await w.Lite("A", (_, s) => Restore(s, "nyumba")); await w.Round("nyumba back"); await w.Lite("B", (_, s) => Restore(s, "mbuzi")); await w.Round("mbuzi back");
            await w.Show("srv", "nyumba", "mbuzi", "moto", "nyama", "mwana");
        },
        ["turn-on-audio"] = async w =>
        {
            await w.Lite("A", async a =>
            {
                foreach (var ws in AudioWritingSystems.FindMissing(await a.GetWritingSystems())) { await a.TurnOnAudio(ws.WsId); Console.WriteLine("  turned on " + ws.WsId + " " + ws.Type); }
                var def = await a.File("def.wav", "audio/wav"); var gl = await a.File("gloss.wav", "audio/wav");
                await a.Edit("nyumba", e => { e.Senses[0].Definition["en-Zxxx-x-audio"] = new RichString(def.ToString(), "en-Zxxx-x-audio"); e.Senses[0].Gloss["en-Zxxx-x-audio"] = gl.ToString(); e.Note["en-Zxxx-x-audio"] = new RichString(def.ToString(), "en-Zxxx-x-audio"); });
                await a.Merge("nyumba", "mbuzi");
            });
            await w.Round("audio on and merged"); await w.Show("srv", "mbuzi");
            await w.Lite("A", (_, s) => Restore(s, "nyumba")); await w.Round("back"); await w.Show("srv", "nyumba", "mbuzi");
        },
        ["b-deletes"] = async w =>
        {
            await w.Lite("A", a => a.Merge("nyumba", "mbuzi")); await w.Lite("B", async b => await b.DeleteEntry((await b.Word("nyumba")).Id));
            await w.Round("A merges, B deletes the same word"); await w.Show("srv", "nyumba", "mbuzi", "nyama");
        },
        ["b-deletes-target"] = async w =>
        {
            await w.Lite("A", a => a.Merge("nyumba", "mbuzi")); await w.Lite("B", async b => await b.DeleteEntry((await b.Word("mbuzi")).Id));
            await w.Round("A merges, B deletes the target"); await w.Show("srv", "nyumba", "mbuzi", "nyama");
            await w.Lite("A", (_, s) => Restore(s, "nyumba")); await w.Round("back"); await w.Show("srv", "nyumba", "mbuzi", "nyama");
        },
        ["double-picture"] = async w =>
        {
            // The remaining word is deleted; the merged one comes back first, then the remaining one
            await w.Lite("A", a => a.Merge("nyumba", "mbuzi")); await w.Round("merged");
            await w.Lite("A", async a => await a.DeleteEntry((await a.Word("mbuzi")).Id)); await w.Round("deleted");
            await w.Lite("A", (_, s) => Restore(s, "nyumba")); await w.Round("nyumba back"); await w.Show("srv", "nyumba");
            await w.Lite("A", (_, s) => Restore(s, "mbuzi")); await w.Round("mbuzi back");
            await w.Round("third"); await w.Round("fourth"); await w.Show("srv", "nyumba", "mbuzi");
            await w.Lite("A", async a => { var e = await a.Word("nyumba"); await a.DeletePicture(e.Id, e.Senses[0].Id, e.Senses[0].Pictures[0].Id); });
            await w.Round("picture removed from nyumba"); await w.Show("srv", "nyumba", "mbuzi");
        },
        ["double-picture-no-sync"] = async w =>
        {
            await w.Lite("A", async a => { await a.Merge("nyumba", "mbuzi"); await a.DeleteEntry((await a.Word("mbuzi")).Id); });
            await w.Lite("A", (_, s) => Restore(s, "nyumba")); await w.Lite("A", (_, s) => Restore(s, "mbuzi"));
            await w.Round("all on one device"); await w.Round("again"); await w.Show("srv", "nyumba", "mbuzi");
        },
        ["undo-after-example-by-b"] = async w =>
        {
            await w.Lite("A", async a => { await a.Comment("nyumba", "comment on the meaning", true); }); await w.Round("comment");
            await w.Lite("A", a => a.Merge("nyumba", "mbuzi"));
            await w.Lite("B", async b => { var e = await b.Word("nyumba"); await b.CreateExampleSentence(e.Id, e.Senses[0].Id, new() { Id = Guid.NewGuid(), Sentence = new() { ["seh"] = new RichString("example by B", "seh") } }); });
            await w.Round("merged, B added an example"); await w.Show("srv", "nyumba", "mbuzi", "mwana");
            await w.Lite("A", (_, s) => Restore(s, "nyumba")); await w.Round("undone"); await w.Show("srv", "nyumba", "mbuzi", "mwana");
        },
        ["turn-on-audio-2"] = async w =>
        {
            await w.Lite("A", async a =>
            {
                await a.CreateWritingSystem(new() { Id = Guid.NewGuid(), WsId = "ny", Name = "Nyanja", Abbreviation = "ny", Font = "Arial", Type = WritingSystemType.Vernacular });
                foreach (var ws in AudioWritingSystems.FindMissing(await a.GetWritingSystems())) { await a.TurnOnAudio(ws.WsId); Console.WriteLine("  turned on " + ws.WsId + " " + ws.Type); }
                var uri = await a.File("ny.wav", "audio/wav");
                await a.Edit("nyumba", e => { e.CitationForm["ny"] = "nyumba in ny"; e.CitationForm["ny-Zxxx-x-audio"] = uri.ToString(); });
                await a.Merge("nyumba", "mbuzi");
            });
            await w.Round("audio on and merged"); await w.Show("srv", "mbuzi");
            await w.Lite("A", (_, s) => Restore(s, "nyumba")); await w.Round("back"); await w.Show("srv", "nyumba", "mbuzi");
        },
        ["turn-on-audio-both"] = async w =>
        {
            // On two devices at once, and B records in the word that A merges
            await w.Lite("A", async a => await a.CreateWritingSystem(new() { Id = Guid.NewGuid(), WsId = "ny", Name = "Nyanja", Abbreviation = "ny", Font = "Arial", Type = WritingSystemType.Vernacular }));
            await w.Round("ny");
            foreach (var d in World.Devices) await w.Lite(d, async a =>
            {
                await a.TurnOnAudio("ny-Zxxx-x-audio"); var uri = await a.File(d + ".wav", "audio/wav");
                await a.Edit(d == "A" ? "nyumba" : "mbuzi", e => e.CitationForm["ny-Zxxx-x-audio"] = uri.ToString());
            });
            await w.Lite("A", a => a.Merge("nyumba", "mbuzi"));
            await w.Round("both"); await w.Show("srv", "mbuzi");
            await w.Lite("A", (_, s) => Restore(s, "nyumba")); await w.Round("back"); await w.Show("srv", "nyumba", "mbuzi");
        },
        ["fw-merges-unsent"] = FwMerges(false),
        ["fw-merges-unresolved"] = FwMerges(true),
        ["again-and-again"] = async w =>
        {
            for (var i = 0; i < 3; i++)
            {
                await w.Lite("A", a => a.Merge("nyumba", "mbuzi")); await w.Round("merge " + i);
                await w.Lite("B", (_, s) => Restore(s, "nyumba")); if (i == 1) await w.Lite("A", (_, s) => Restore(s, "nyumba")); await w.Round("undo " + i);
            }
            await w.Show("srv", "nyumba", "mbuzi", "nyama", "mwana");
        },
        ["single-text-recording"] = async w =>
        {
            await w.Lite("A", async a =>
            {
                var f = (await a.GetCustomFieldDefinitions().ToArrayAsync()).Single(x => x.Name == "Elder"); var uri = await a.File("elder.wav", "audio/wav"); var e = await a.Word("mbuzi");
                await a.SetCustomFieldTexts<Entry>(e.Id, e.Id, [new(f.Id, "seh-Zxxx-x-audio", new RichString(uri.ToString(), "seh-Zxxx-x-audio"))]);
            });
            await w.Round("recording in Elder"); await w.Show("srv", "mbuzi");
            await w.Lite("A", a => a.Merge("nyumba", "mbuzi")); await w.Round("merged"); await w.Show("srv", "mbuzi"); File.Copy(w.FwFile, w.FwFile + ".merged");
            await w.Lite("A", (_, s) => Restore(s, "nyumba")); await w.Round("back"); await w.Show("srv", "nyumba", "mbuzi");
        },
        ["classic"] = async w =>
        {
            w.Classic(a => a.Merge("nyumba", "mbuzi")); await w.Round("merged in a Classic project"); await w.Show("srv", "mbuzi", "nyama", "mwana");
            await w.Lite("A", (_, s) => Restore(s, "nyumba")); await w.Round("undone in the CRDT"); await w.Show("srv", "nyumba", "mbuzi", "nyama", "mwana");
        },
        ["fw-merges-recordings"] = async w =>
        {
            // One recording in each field of a word and its meaning that somebody merges in FieldWorks meanwhile
            const string aud = "seh-Zxxx-x-audio";
            await w.Lite("A", async a =>
            {
                var uris = new List<string>(); foreach (var f in new[] { "lexeme", "citation", "note", "literal", "gloss", "definition" }) { var u = (await a.File(f + ".wav", "audio/wav")).ToString(); uris.Add(u); Console.WriteLine($"  {f} {u}"); }
                await a.Edit("moto", e => { e.LexemeForm[aud] = uris[0]; e.CitationForm[aud] = uris[1]; e.CitationForm["seh"] = "typed citation"; e.Note[aud] = new RichString(uris[2], aud); e.LiteralMeaning[aud] = new RichString(uris[3], aud); });
            });
            w.Fw(c => World.Word(c, "maji").MergeObject(World.Word(c, "moto"), true));
            await w.Round("merged in FieldWorks"); await w.Show("srv", "moto", "maji");
        },
        ["lite-merges-fw-recording"] = async w =>
        {
            await w.Lite("A", a => a.Merge("moto", "maji"));
            w.Fw(c => { var aud = c.WritingSystemFactory.GetWsFromStr("seh-Zxxx-x-audio"); World.Word(c, "moto").CitationForm.set_String(aud, TsStringUtils.MakeString("nyumba.wav", aud)); World.Word(c, "moto").LexemeFormOA.Form.set_String(aud, TsStringUtils.MakeString("mbuzi.wav", aud)); });
            await w.Round("recorded in FieldWorks, merged in Lite"); await w.Show("srv", "moto", "maji");
        },
        ["undo-after-picture-by-b"] = async w =>
        {
            await w.Lite("A", a => a.Comment("nyumba", "comment on the meaning", true)); await w.Round("comment");
            await w.Lite("A", a => a.Merge("nyumba", "mbuzi")); await w.Lite("B", b => b.AddPicture("nyumba", "B.png"));
            await w.Round("merged, B added a picture"); await w.Show("srv", "nyumba", "mbuzi");
            await w.Lite("A", (_, s) => Restore(s, "nyumba")); await w.Round("undone"); await w.Show("srv", "nyumba", "mbuzi", "nyama", "mwana");
        },
        ["chosen"] = async w =>
        {
            // What somebody chose on the merge page is what everybody has after the sync, and after a chain of merges
            var pairs = new[] { ("nyumba", "mbuzi"), ("moto", "maji"), ("mwezi", "dzuwa"), ("njira", "nkhuku"), ("mwana", "nyama"), ("maji", "mbuzi"), ("nkhuku", "dzuwa") };
            for (var turn = 0; turn < pairs.Length; turn++)
            {
                var (from, into) = pairs[turn];
                await w.Lite("A", async a =>
                {
                    var (s, t) = (await a.Word(from), await a.Word(into)); var result = t.Copy();
                    Choose(result, s, turn); if (turn % 2 == 0) Choose(result.Senses[0], s.Senses[0], turn / 2 + 1);
                    await a.MergeEntries(s, t, result, turn % 2 == 0 ? new Dictionary<Guid, Guid> { [s.Senses[0].Id] = t.Senses[0].Id } : null, customTextsChosen: true);
                });
                var before = await w.Lite("A", async (a, _) => Show(await a.Word(into)));
                await w.Round($"{from} into {into}");
                foreach (var d in new[] { "A", "B", "srv" }) { var after = await w.Lite(d, async (a, _) => Show(await a.Word(into))); if (after != before) Console.WriteLine($"  <<<<< {d}: {before}\n      became {after}"); }
                Console.WriteLine($"  {before}");
            }
            static void Choose<T>(T into, T from, int which) where T : IHasCustomFields { if (which % 3 == 1) into.CustomFields = from.CustomFields?.Copy(); else if (which % 3 == 2) into.CustomFields!.Texts.Clear(); }
            static string Show(Entry e) => string.Join(" | ", new IHasCustomFields[] { e }.Concat(e.Senses).Select(o => string.Join("+", (o.CustomFields?.Texts ?? []).SelectMany(t => t.Value).Select(t => t.Value.GetPlainText()))));
        },
        ["ui"] = _ => Task.CompletedTask, ["ui-phone"] = _ => Task.CompletedTask,
        ["control-fw-deletes"] = async w =>
        {
            await w.Lite("A", a => a.Record("moto", "moto-A.wav")); w.Fw(c => World.Word(c, "moto").Delete());
            await w.Round("control: only deleted in FieldWorks"); await w.Show("srv", "moto", "maji");
        },
    };

    private static Func<World, Task> FwMerges(bool unresolved) => async w =>
    {
        TableMedia.NoUpload = true; TableMedia.Unresolved = unresolved;
        await w.Lite("A", async a => { await a.Record("moto", "moto-A.wav"); await a.AddPicture("moto", "moto-A.png"); await a.Comment("moto", "comment moto"); });
        w.Fw(c => { World.Word(c, "maji").MergeObject(World.Word(c, "moto"), true); World.Word(c, "maji").SensesOS[0].MergeObject(World.Word(c, "maji").SensesOS[1], true); });
        await w.Round("merged in FieldWorks while A recorded"); await w.Show("srv", "moto", "maji");
        TableMedia.NoUpload = TableMedia.Unresolved = false;
        await w.Round("sent"); await w.Show("srv", "moto", "maji");
    };

    private static Func<World, Task> Unsent(bool unresolved) => async w =>
    {
        TableMedia.NoUpload = true; TableMedia.Unresolved = unresolved;
        await w.Lite("A", async a =>
        {
            await a.Record("moto", "moto-A.wav"); await a.AddPicture("moto", "moto-A.png");
            await a.Merge("moto", "maji");
        });
        await w.Round("unsent recording and picture, merged"); await w.Show("srv", "moto", "maji");
        TableMedia.NoUpload = TableMedia.Unresolved = false;
        await w.Round("sent"); await w.Show("srv", "moto", "maji");
        await w.Lite("A", (_, s) => Restore(s, "moto"));
        await w.Round("restored"); await w.Show("srv", "moto", "maji");
    };

    private static async Task<int> Restore(IServiceProvider s, string word)
    {
        var id = Ids[word];
        var r = await s.GetRequiredService<EntryRestoreService>().RestoreEntry(id);
        if (r.LeftOut.Length > 0) Console.WriteLine($"  restore {word} left out: " + string.Join(", ", r.LeftOut.Select(l => l.ToString())));
        return 0;
    }
    private static Dictionary<string, Guid> Ids = [];

    public static async Task Run(string[] names, string root, Func<string, ServiceProvider> services, Action seed)
    {
        if (names is ["again", var same, var times])
        {
            for (var i = 0; i < int.Parse(times); i++)
            {
                TableMedia.NoUpload = TableMedia.Unresolved = false;
                var world = new World(root, "again" + i, services);
                if (await new RandomLab(world, int.Parse(same)).Run(seed)) world.Delete();
                else Console.WriteLine($"FAILED again{i}");
            }
            return;
        }
        if (names is ["random", var first, var count])
        {
            for (var seed_ = int.Parse(first); seed_ < int.Parse(first) + int.Parse(count); seed_++)
            {
                TableMedia.NoUpload = TableMedia.Unresolved = false;
                await new RandomLab(new World(root, "random", services), seed_).Run(seed);
            }
            return;
        }
        foreach (var name in names is ["all"] ? All.Keys.ToArray() : names)
        {
            TableMedia.NoUpload = TableMedia.Unresolved = false;
            Console.WriteLine($"=== {name}");
            var w = new World(root, name, services);
            try
            {
                await w.Create(seed);
                Ids = await w.Lite("srv", async (a, _) => await a.GetAllEntries().ToDictionaryAsync(e => e.LexemeForm["seh"], e => e.Id));
                await w.Remember();
                await All[name](w);
            }
            catch (Exception e) { Console.WriteLine("  <<<<< THREW " + e); }
        }
    }
}
