// A big generated project: words in the FieldWorks file, then a long history of separate edits by several people.
using LcmCrdt;
using MiniLcm;
using MiniLcm.Models;
using SIL.LCModel;
using SIL.LCModel.Core.KernelInterfaces;
using SIL.LCModel.Core.Text;
using SIL.LCModel.DomainServices;

public static class Huge
{
    static readonly string[] On = ["b","ch","d","dz","f","g","j","k","kh","l","m","mb","n","ng","ny","p","s","t","ts","w","z","ŋ"], Vo = ["a","e","i","o","u","á","ẽ"];
    static readonly string[] Ar = ["ب","ت","ج","ح","د","ر","س","ش","ع","ف","ق","ك","ل","م","ن","ه","و","ي","ا"];
    static readonly string[] Adj = ["big","small","old","young","red","white","black","long","short","hot","cold","dry","wet","sweet","bitter","fast","slow","heavy","light","round","flat","sharp","soft","hard","wild","tame","empty","full","deep","high"];
    static readonly string[] Noun = ["house","goat","fire","water","child","meat","sun","moon","path","chicken","fish","tree","stone","knife","rain","wind","star","mountain","river","hand","leg","eye","ear","food","basket","drum","field","maize","canoe","net","spear","pot","rope","door","roof","seed","leaf","root","bird","snake"];
    static readonly string[] Verb = ["to cut","to carry","to sing","to cook","to plant","to run","to sleep","to call","to hide","to build"];

    public static string Word(Random r) => string.Concat(Enumerable.Range(0, r.Next(2, 5)).Select(_ => On[r.Next(On.Length)] + Vo[r.Next(Vo.Length)]));
    static string Gloss(Random r) => r.Next(5) == 0 ? $"{Verb[r.Next(Verb.Length)]} {Noun[r.Next(Noun.Length)]}" : $"{Adj[r.Next(Adj.Length)]} {Noun[r.Next(Noun.Length)]}";

    public static void Seed(LcmCache c, string root, int count)
    {
        T F<T>() where T : class => c.ServiceLocator.GetInstance<T>();
        int Ws(string t) => c.WritingSystemFactory.GetWsFromStr(t);
        var (en, seh, fr, ar, aud) = (c.DefaultAnalWs, c.DefaultVernWs, Ws("fr"), Ws("ar"), Ws("seh-Zxxx-x-audio"));
        ITsString S(string t, int ws) => TsStringUtils.MakeString(t, ws);
        var dir = c.LangProject.LinkedFilesRootDir;
        var stem = F<IMoMorphTypeRepository>().GetObject(MoMorphTypeTags.kguidMorphStem);
        var pos = c.LangProject.PartsOfSpeechOA.PossibilitiesOS.OfType<IPartOfSpeech>().ToArray();
        var doms = c.LangProject.SemanticDomainListOA.ReallyReallyAllPossibilities.OfType<ICmSemanticDomain>().ToArray();
        var free = F<ICmPossibilityRepository>().GetObject(CmPossibilityTags.kguidTranFreeTranslation);
        var r = new Random(41); var made = new List<ILexEntry>();
        for (var i = 0; i < count; i++)
        {
            var w = Word(r);
            var e = F<ILexEntryFactory>().Create(stem, S(w, seh), Gloss(r), new SandboxGenericMSA { MsaType = MsaType.kStem, MainPOS = i % 6 == 0 ? null : pos[r.Next(pos.Length)] });
            made.Add(e);
            if (i % 2 == 0) e.LexemeFormOA.Form.set_String(ar, S(string.Concat(Enumerable.Range(0, r.Next(3, 7)).Select(_ => Ar[r.Next(Ar.Length)])), ar));
            if (i % 11 == 0) e.CitationForm.set_String(seh, S("ku" + w, seh));
            if (i % 7 == 0) e.Comment.set_String(en, S($"note about {w}, heard {1950 + i % 70}", en));
            if (i % 40 == 0) { File.Copy(Path.Combine(root, "media", "tone.wav"), Path.Combine(dir, "AudioVisual", $"big{i}.wav"), true); e.LexemeFormOA.Form.set_String(aud, S($"big{i}.wav", aud)); }
            for (var k = 0; k < (i % 10 == 0 ? 3 : i % 4 == 0 ? 2 : 1); k++)
            {
                var s = k == 0 ? e.SensesOS[0] : F<ILexSenseFactory>().Create();
                if (k > 0) { e.SensesOS.Add(s); s.Gloss.set_String(en, S(Gloss(r), en)); }
                if (i % 9 == 0 && k == 0) s.Gloss.set_String(en, null);
                if (i % 3 != 0) s.Gloss.set_String(fr, S("fr " + Gloss(r), fr));
                if (i % 3 == 0) s.Definition.set_String(en, S($"A kind of {Gloss(r)} that people use near the {Noun[r.Next(Noun.Length)]}; compare {w}.", en));
                if (i % 2 == 0 && doms.Length > 0) s.SemanticDomainsRC.Add(doms[r.Next(doms.Length)]);
                for (var x = 0; x < (i % 5 == 0 ? 2 : i % 3 == 0 ? 1 : 0); x++)
                {
                    var ex = F<ILexExampleSentenceFactory>().Create(Guid.NewGuid(), s);
                    ex.Example.set_String(seh, S($"{Word(r)} {w} {Word(r)} {Word(r)}.", seh));
                    F<ICmTranslationFactory>().Create(ex, free).Translation.set_String(en, S($"The {Gloss(r)} is here.", en));
                }
                if (i % 50 == 0 && k == 0)
                {
                    var p = F<ICmPictureFactory>().Create(); s.PicturesOS.Add(p);
                    var file = Path.Combine(dir, "Pictures", $"big{i}.png"); File.WriteAllBytes(file, [.. File.ReadAllBytes(Path.Combine(root, "media", "photo.png")), .. BitConverter.GetBytes(i)]);
                    p.PictureFileRA = DomainObjectServices.FindOrCreateFile(DomainObjectServices.FindOrCreateFolder(c, LangProjectTags.kflidPictures, CmFolderTags.LocalPictures), file);
                    p.Caption.set_String(en, S("picture of " + w, en));
                }
            }
            if (i % 60 == 59)
            {
                var er = F<ILexEntryRefFactory>().Create(); e.EntryRefsOS.Add(er); er.RefType = i % 120 == 59 ? LexEntryRefTags.krtComplexForm : LexEntryRefTags.krtVariant;
                er.ComponentLexemesRS.Add(made[i - 1]); if (i % 120 == 59) er.ComponentLexemesRS.Add(made[i - 2]);
            }
        }
    }

    /// <summary>Every edit is a commit of its own, as in the app</summary>
    public static async Task History(CrdtMiniLcmApi api, int seed, int count, Action<int> tick)
    {
        var r = new Random(seed); var ids = new List<Guid>();
        await foreach (var e in api.GetEntries(new QueryOptions(Count: 100000))) ids.Add(e.Id);
        ids.Sort(); var busy = ids.Take(200).ToArray();
        var pos = new List<PartOfSpeech>(); await foreach (var p in api.GetPartsOfSpeech()) pos.Add(p);
        var made = 0; var done = 0;
        for (var i = 0; i < count; i++)
        {
            tick(i);
            // some words are changed again and again
            var id = r.Next(4) == 0 ? busy[r.Next(busy.Length)] : ids[r.Next(ids.Count)];
            var e = await api.GetEntry(id); if (e is null) continue;
            done++;
            var s = e.Senses.FirstOrDefault(); var after = s?.Copy();
            switch (r.Next(12))
            {
                case 0: { var w = Word(r); var n = new Entry { Id = Guid.NewGuid(), LexemeForm = { ["seh"] = w } }; n.Senses.Add(new Sense { Id = Guid.NewGuid(), EntryId = n.Id, Gloss = { ["en"] = Gloss(r) } }); await api.CreateEntry(n); ids.Add(n.Id); made++; break; }
                case 1: { var a = e.Copy(); a.Note["en"] = new RichString($"note changed {seed}/{i}", "en"); await api.UpdateEntry(e, a); break; }
                case 2: { var a = e.Copy(); a.LexemeForm["seh"] = e.LexemeForm["seh"] + Vo[r.Next(Vo.Length)]; await api.UpdateEntry(e, a); break; }
                case 3: await api.CreateSense(id, new Sense { Id = Guid.NewGuid(), EntryId = id, Gloss = { ["en"] = Gloss(r) } }); break;
                case 4 when s is not null: await api.SetSensePartOfSpeech(s.Id, pos[r.Next(pos.Count)].Id); break;
                case 5 or 6 when s is not null: await api.CreateExampleSentence(id, s.Id, new ExampleSentence { Id = Guid.NewGuid(), SenseId = s.Id, Sentence = { ["seh"] = new RichString($"{Word(r)} {Word(r)} {Word(r)}.", "seh") } }); break;
                case 7 when s is { ExampleSentences.Count: > 0 }: await api.DeleteExampleSentence(id, s.Id, s.ExampleSentences[0].Id); break;
                case 8 when r.Next(4) == 0: await api.DeleteEntry(id); ids.Remove(id); break;
                case 9 or 10 when s is not null: after!.Definition["en"] = new RichString($"{Gloss(r)}, {Gloss(r)} ({seed}/{i})", "en"); await api.UpdateSense(id, s, after); break;
                default: if (s is null) break; after!.Gloss["en"] = Gloss(r); await api.UpdateSense(id, s, after); break;
            }
        }
        Console.WriteLine($"history {done}, new words {made}");
    }

    /// <summary>Somebody works in FieldWorks: texts, meanings, examples, order, deletions, merges</summary>
    public static void FieldWorks(LcmCache c, int seed, int count)
    {
        T F<T>() where T : class => c.ServiceLocator.GetInstance<T>();
        var r = new Random(seed); var (en, seh) = (c.DefaultAnalWs, c.DefaultVernWs);
        ITsString S(string t, int ws) => TsStringUtils.MakeString(t, ws);
        var all = F<ILexEntryRepository>().AllInstances().OrderBy(e => e.Guid).ToList(); // the words at the top of the list, where the robots of the two devices work
        var busy = all.OrderBy(e => e.LexemeFormOA?.Form.get_String(seh).Text ?? "zz", StringComparer.Ordinal).Take(200).ToList();
        for (var i = 0; i < count; i++)
        {
            var e = r.Next(4) == 0 ? busy[r.Next(busy.Count)] : all[r.Next(all.Count)]; if (!e.IsValidObject) continue;
            var s = e.SensesOS.FirstOrDefault();
            switch (r.Next(20))
            {
                case 0 or 1 or 2 or 3: s?.Definition.set_String(en, S($"fw {Gloss(r)} ({seed}/{i})", en)); break;
                case 4 or 5 or 6 or 7: s?.Gloss.set_String(en, S($"fw{seed}x{i} {Gloss(r)}", en)); break;
                case 8 or 9 or 10: e.Comment.set_String(en, S($"fw note {seed}/{i}", en)); break;
                case 11 or 12: { var n = F<ILexSenseFactory>().Create(); e.SensesOS.Insert(0, n); n.Gloss.set_String(en, S($"fw first {i}", en)); break; }
                case 13 or 14: if (s is not null) { var x = F<ILexExampleSentenceFactory>().Create(Guid.NewGuid(), s); x.Example.set_String(seh, S($"fw {Word(r)} {Word(r)}.", seh)); } break;
                case 15: if (e.SensesOS.Count > 1) e.SensesOS.MoveTo(0, 0, e.SensesOS, e.SensesOS.Count); break;
                case 16: if (e.SensesOS.Count > 1) e.SensesOS.RemoveAt(e.SensesOS.Count - 1); break;
                case 17: e.Delete(); break;
                case 18: { var o = all[r.Next(all.Count)]; if (o.IsValidObject && o != e) e.MergeObject(o, true); break; }
                case 19: e.CitationForm.set_String(seh, S("fw" + Word(r), seh)); break;
            }
        }
    }

    /// <summary>Starts days ago and goes on by a few minutes with every edit</summary>
    public sealed class Clock : TimeProvider
    {
        public static DateTimeOffset? Now;
        public override DateTimeOffset GetUtcNow() => Now ?? base.GetUtcNow();
    }
}
