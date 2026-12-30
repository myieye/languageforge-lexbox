using FwDataMiniLcmBridge.Tests.MiniLcmTests;
using FwLiteProjectSync.Tests.Fixtures;
using LexCore.Sync;
using MiniLcm;
using MiniLcm.Models;
using SIL.LCModel;
using SIL.LCModel.Core.Text;

namespace FwLiteProjectSync.Tests;

public class GuessTable(SyncFixture fixture) : MergeSyncTestsBase(fixture)
{
    private int _i;
    private static readonly Guid Domain = Guid.NewGuid();

    private void Gloss(string s, string t) => LexSense(s).Gloss.set_String(FwData.Cache.DefaultAnalWs, t);
    private void Def(string s, string t) => LexSense(s).Definition.set_String(FwData.Cache.DefaultAnalWs, TsStringUtils.MakeString(t, FwData.Cache.DefaultAnalWs));
    private void M(string s, string into) => LexSense(into).MergeObject(LexSense(s), true);
    private void ME(string s, string into) => LexEntry(into).MergeObject(LexEntry(s), true);
    private void Del(string s) => ((ICmObject)LexSense(s)).Delete();
    private void Move(string s, string e) => LexEntry(e).SensesOS.Add(LexSense(s));
    private void NewSense(string e, string t) { var s = Create<ILexSenseFactory>().Create(); LexEntry(e).SensesOS.Add(s); s.Gloss.set_String(FwData.Cache.DefaultAnalWs, t); }

    [Fact]
    public async Task Run()
    {
        await FwData.CreateSemanticDomain(new() { Id = Domain, Code = "9.9.9", Name = { { "en", "dom" } } });
        FwData.Do(() => { var d = FwData.Cache.ServiceLocator.GetInstance<ICmSemanticDomainRepository>().GetObject(Domain); d.Abbreviation.set_String(FwData.Cache.DefaultAnalWs, "9.9.9"); });
        (string, bool, Action)[] fw =
        [
            ("M a2>a1", true, () => M("a2", "a1")),
            ("M a2>a3", true, () => M("a2", "a3")),
            ("M a2>a1,a3>a1", true, () => { M("a2", "a1"); M("a3", "a1"); }),
            ("M a3>a1,a2>a1", true, () => { M("a3", "a1"); M("a2", "a1"); }),
            ("M a2>a3>a1", true, () => { M("a2", "a3"); M("a3", "a1"); }),
            ("M a2>a4(no texts)", true, () => M("a2", "a4")),
            ("M a2>a1, tidied ,", true, () => { M("a2", "a1"); Gloss("a1", "a1, a2"); }),
            ("M a2>a1, gloss edited", true, () => { M("a2", "a1"); Gloss("a1", "else"); }),
            ("M a2>a1, more text", true, () => { M("a2", "a1"); Gloss("a1", LexSense("a1").Gloss.AnalysisDefaultWritingSystem.Text + "; more"); }),
            ("M A>B, a2>b2", true, () => { ME("A", "B"); M("a2", "b2"); }),
            ("M A>B, a2>b1 a3>b1", true, () => { ME("A", "B"); M("a2", "b1"); M("a3", "b1"); }),
            ("M a2 to B then >b2", true, () => { Move("a2", "B"); M("a2", "b2"); }),
            ("M same text a5>a6", true, () => { M("a5", "a6"); }),
            ("M a3>a7(has its text)", true, () => M("a3", "a7")),
            ("M a3>a7, a2>a7", true, () => { M("a3", "a7"); M("a2", "a7"); }),
            ("M a2>a1, a4 'a2'", true, () => { M("a2", "a1"); Gloss("a4", "a2"); }),
            ("D a2", false, () => Del("a2")),
            ("D a2, a1='a1; a2'", false, () => { Del("a2"); Gloss("a1", "a1; a2"); }),
            ("D a2, a1='a1; a2' + def", false, () => { Del("a2"); Gloss("a1", "a1; a2"); Def("a1", "def a2"); }),
            ("D a2, a1='a1, a2'", false, () => { Del("a2"); Gloss("a1", "a1, a2"); }),
            ("D a2, a1='a2; a1'", false, () => { Del("a2"); Gloss("a1", "a2; a1"); }),
            ("D a2, a1='a2'", false, () => { Del("a2"); Gloss("a1", "a2"); }),
            ("D a2, a1='not a2 but x'", false, () => { Del("a2"); Gloss("a1", "not a2 but x"); }),
            ("D a2, a1='not a2', def", false, () => { Del("a2"); Gloss("a1", "not a2"); Def("a1", "no def a2 here"); }),
            ("D a2, a4='a2'", false, () => { Del("a2"); Gloss("a4", "a2"); }),
            ("D a2, new a2", false, () => { Del("a2"); NewSense("A", "a2"); }),
            ("D a2, b1='b1; a2'", false, () => { Del("a2"); Gloss("b1", "b1; a2"); }),
            ("D a3 (gloss only), a1='a1; a3'", false, () => { Del("a3"); Gloss("a1", "a1; a3"); }),
            ("D a3 (gloss only), a1='a1, a3'", false, () => { Del("a3"); Gloss("a1", "a1, a3"); }),
            ("D a3 (gloss only), a1='not a3'", false, () => { Del("a3"); Gloss("a1", "not a3"); }),
            ("D a3 (gloss only), a4='a3'", false, () => { Del("a3"); Gloss("a4", "a3"); }),
            ("D a3, dom only", false, () => { Del("a2"); Gloss("a1", "a1; a2"); Def("a1", "def a1; def a2"); }),
            ("D a2 a3, a1='a1; a2; a3'", false, () => { Del("a3"); Del("a2"); Gloss("a1", "a1; a2; a3"); }),
            ("Move a2 to B", false, () => Move("a2", "B")),
            ("Move a3 to B, delete, b1='b1; a3'", false, () => { Move("a3", "B"); Del("a3"); Gloss("b1", "b1; a3"); }),
            ("Split: a2,a3 new word", false, () => { var e = Create<ILexEntryFactory>().Create(); Names[e.Guid] = New0(); e.SensesOS.Add(LexSense("a2")); e.SensesOS.Add(LexSense("a3")); }),
            ("Split, a1 copies a3", false, () => { var e = Create<ILexEntryFactory>().Create(); Names[e.Guid] = New0(); e.SensesOS.Add(LexSense("a2")); Gloss("a1", "a1; a3"); Del("a3"); }),
            ("M A>B, D a3", false, () => { ME("A", "B"); Del("a3"); }),
            ("M A>B, D a3, b1='b1, a3'", false, () => { ME("A", "B"); Del("a3"); Gloss("b1", "b1, a3"); }),
        ];
        Task Late(string s) => Crdt.CreateExampleSentence(Id("A"), Id(s), new() { Id = New("late" + s), Sentence = { { "en", new RichString("late" + s, "en") } } });
        async Task LiteGloss(string e, string s, string t) => await Edit(Crdt, e, x => x.Senses.Single(y => y.Id == Id(s)).Gloss["en"] = t);
        (string, Func<Task>)[] lite =
        [
            ("nothing", () => Task.CompletedTask),
            ("example in a2,a3,a5", async () => { await Late("a2"); await Late("a3"); await Late("a5"); }),
            ("comment a2 a3", async () => { await Comment("a2", "ca2"); await Comment("a3", "ca3"); }),
            ("gloss a2,a3", async () => { await LiteGloss("A", "a2", "a2 lite"); await LiteGloss("A", "a3", "a3 lite"); }),
            ("gloss a1", () => LiteGloss("A", "a1", "a1 lite")),
            ("deletes a2", () => Crdt.DeleteSense(Id("A"), Id("a2"))),
            ("deletes a1", () => Crdt.DeleteSense(Id("A"), Id("a1"))),
            ("combines a2>a1", () => Crdt.Merges.SubmitCombineSenses(Id("a2"), Id("a1"))),
            ("combines a3>a2", () => Crdt.Merges.SubmitCombineSenses(Id("a3"), Id("a2"))),
            ("merges A>B", () => MergeInLite("A", "B")),
            ("moves a2 a3 to B", async () => { await Crdt.MoveSense(Id("B"), Id("a2"), new(null, null), MoveKind.Reparent); await Crdt.MoveSense(Id("B"), Id("a3"), new(null, null), MoveKind.Reparent); }),
        ];
        if (Environment.GetEnvironmentVariable("GT_SHORT") is not null) { fw = fw[..1]; lite = lite[..2]; }
        var modes = (Environment.GetEnvironmentVariable("GT_MODES") ?? "0,1").Split(',').Select(int.Parse).ToArray();
        var file = Environment.GetEnvironmentVariable("GT_OUT") ?? "/tmp/run/mr2-table.txt";
        await using var w = new StreamWriter(file) { AutoFlush = true };
        foreach (var (fwName, isMerge, act) in fw)
            foreach (var (liteName, edit) in lite)
            {
                await w.WriteLineAsync($"## {(isMerge ? "" : "NOT ")}{fwName} | {liteName}");
                foreach (var mode in modes)
                {
                    MergedEntries.Rule = mode;
                    string line;
                    try
                    {
                        Names.Clear();
                        await CreateEntry(FwData, "A", Full("a1", "ea"), Full("a2"), Sense("a3"), new Sense { Id = New("a4") }, new Sense { Id = New("a5"), Gloss = { ["en"] = "same" } }, new Sense { Id = New("a6"), Gloss = { ["en"] = "same" } }, new Sense { Id = New("a7"), Gloss = { ["en"] = "x; a3" } });
                        await CreateEntry(FwData, "B", Sense("b1", "eb"), Sense("b2"));
                        await FwData.AddSemanticDomainToSense(Id("a2"), new() { Id = Domain, Code = "9.9.9" });
                        await Import();
                        await edit();
                        FwData.Do(() => act());
                        var r = await Sync();
                        var shown = await Texts(FwData);
                        var other = await Texts(Crdt);
                        var next = await Sync();
                        line = shown + (shown == other ? "" : "\n   CRDT " + other) + (next == new SyncResult(0, 0) ? "" : $"\n   NEXT {next} {await Texts(FwData)}");
                        foreach (var c in Names.Values.Where(n => n[0] == 'c' && n.Length == 3).ToArray()) line += $" {c}@{await SubjectOf(c) ?? "-"}";
                    }
                    catch (Exception e) { while (e.InnerException is { } inner) e = inner; line = "FAILED " + e.GetType().Name + " " + e.Message.ReplaceLineEndings(" "); }
                    await w.WriteLineAsync($"{mode} {line}");
                    await DisposeAsync();
                }
            }
    }

    private string New0() => "N" + ++_i;
    private Sense Full(string name, params string[] examples)
    {
        var s = Sense(name, examples);
        s.Definition["en"] = new RichString("def " + name, "en");
        return s;
    }

    private async Task<string> Texts(IMiniLcmApi api)
    {
        var entries = (await api.GetAllEntries().ToArrayAsync()).OrderBy(e => N(e.Id), StringComparer.Ordinal);
        return string.Join(" ", entries.Select(e => $"{N(e.Id)}({string.Join(" | ", e.Senses.Select(s =>
            $"{N(s.Id)}'{(s.Gloss.Values.TryGetValue("en", out var g) ? g : "")}'{(s.Definition.TryGetValue("en", out var d) ? "=" + d.GetPlainText() : "")}{(s.SemanticDomains.Count > 0 ? "#" : "")}{string.Concat(s.ExampleSentences.Select(x => ":" + N(x.Id)))}"))})"));
        string N(Guid id) => Names.GetValueOrDefault(id, "?");
    }
}
