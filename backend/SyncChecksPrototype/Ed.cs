using LexCore.Sync;
using System.Diagnostics; using System.Text.Json; using System.Text.Json.Nodes; using System.Text.RegularExpressions; using System.Xml;
using FwDataMiniLcmBridge; using FwDataMiniLcmBridge.Api; using FwLiteProjectSync; using LcmCrdt;
using Microsoft.Extensions.DependencyInjection; using MiniLcm; using MiniLcm.Models; using MiniLcm.Normalization;
using SIL.LCModel; using SIL.LCModel.Core.KernelInterfaces; using SIL.LCModel.Core.Text; using SIL.LCModel.Infrastructure; using SIL.LCModel.DomainServices;
using Obj = (string Cls, string Owner, System.Collections.Generic.Dictionary<string, string> P);

class Ed(IServiceProvider s, string work, string only) {
  readonly Stopwatch sw = Stopwatch.StartNew(); FwDataMiniLcmApi fw = null!; IMiniLcmApi crdt = null!; CrdtFwdataProjectSyncService sync = null!; ProjectSnapshot snap = null!; string file = ""; LcmCache C => fw.Cache;
  // Which past bug is switched back on. The product-side switches (MiniLcm/Plant.cs) read the same variable.
  static bool Planted(string bug) => Environment.GetEnvironmentVariable("PLANT") == bug;
  void Out(string m) => Console.WriteLine(m);
  static Dictionary<string, Obj> Xml(string f) {
    var d = new Dictionary<string, Obj>(); using var r = XmlReader.Create(f, new() { IgnoreWhitespace = true });
    while (r.ReadToFollowing("rt")) { var c = r.GetAttribute("class")!; var g = r.GetAttribute("guid")!; var o = r.GetAttribute("ownerguid") ?? ""; var p = new Dictionary<string, string>();
      using var sub = r.ReadSubtree(); sub.Read(); sub.Read();
      while (!sub.EOF) { if (sub.NodeType == XmlNodeType.Element) { var n = sub.Name == "Custom" ? "Custom:" + sub.GetAttribute("name") : sub.Name; p[n] = sub.ReadOuterXml(); } else sub.Read(); }
      d[g] = (c, o, p); } return d; }
  static IEnumerable<string> Delta(Dictionary<string, Obj> a, Dictionary<string, Obj> b) {
    foreach (var (g, o) in b) if (!a.ContainsKey(g)) yield return "new " + o.Cls;
    foreach (var (g, o) in a) if (!b.TryGetValue(g, out var n)) yield return "del " + o.Cls; else {
      if (o.Owner != n.Owner) yield return $"moved {o.Cls}";
      foreach (var k in o.P.Keys.Union(n.P.Keys)) if (o.P.GetValueOrDefault(k) != n.P.GetValueOrDefault(k) && !k.StartsWith("Date")) {
        var shared = o.Cls.EndsWith("Msa") && a.Values.Count(x => x.Cls == "LexSense" && x.P.GetValueOrDefault("MorphoSyntaxAnalysis")?.Contains(g) == true) > 1 ? " (used by several senses)" : "";
        yield return $"chg {o.Cls}.{k}{shared}"; } } }
  static Dictionary<string, JsonNode> Flat(ProjectSnapshot p) { var d = new Dictionary<string, JsonNode>(); void A<T>(string n, IEnumerable<T> x, Func<T, string> id) { foreach (var i in x) d[n + "/" + id(i)] = JsonSerializer.SerializeToNode(i, J)!; }
    A("Entry", p.Entries, e => e.Id + ""); A("Pos", p.PartsOfSpeech, e => e.Id + ""); A("Pub", p.Publications, e => e.Id + ""); A("Cft", p.ComplexFormTypes, e => e.Id + ""); 
    A("Vern", p.WritingSystems.Vernacular.Select((w, i) => new { i, w.WsId.Code, w.Name, w.Abbreviation, Dis = typeof(WritingSystem).GetProperty("IsDisabled")?.GetValue(w)?.ToString() }), w => w.Code); A("Anal", p.WritingSystems.Analysis.Select((w, i) => new { i, w.WsId.Code, w.Name, w.Abbreviation, Dis = typeof(WritingSystem).GetProperty("IsDisabled")?.GetValue(w)?.ToString() }), w => w.Code); return d; }
  static List<string> Cmp(ProjectSnapshot x, ProjectSnapshot y) { var o = new List<string>(); var a = Flat(x); var b = Flat(y);
    foreach (var k in a.Keys.Except(b.Keys)) o.Add("only-left " + k.Split('/')[0]); foreach (var k in b.Keys.Except(a.Keys)) o.Add("only-right " + k.Split('/')[0]);
    void W(JsonNode? m, JsonNode? n, string p) { if (JsonNode.DeepEquals(m, n)) return; if (m is JsonObject q && n is JsonObject r) { foreach (var k in q.Select(z => z.Key).Union(r.Select(z => z.Key))) if (k is not ("Order" or "DeletedAt") && !(k == "Id" && p.Contains("Compo")) && !(k == "Id" && p.Contains("ComplexForms"))) W(q[k], r[k], p + "." + k); }
      else if (m is JsonArray s && n is JsonArray t) { if (s.Count != t.Count) o.Add(p + " count"); else for (var i = 0; i < s.Count; i++) W(s[i], t[i], p + "[]"); } else o.Add(p); }
    foreach (var k in a.Keys.Intersect(b.Keys)) W(a[k], b[k], k.Split('/')[0]); return o; }
  static string G(IEnumerable<string> l) => string.Join("; ", l.GroupBy(x => x).Select(g => g.Count() > 1 ? $"{g.Key} x{g.Count()}" : g.Key).Take(9));
  async Task<SyncResult> Sync() { File.WriteAllText(Program.SnapPathPublic(fw.Project), "{}"); var r = await sync.Sync(crdt, fw, snap); snap = Planted("1912") ? await fw.TakeProjectSnapshot() : await crdt.TakeProjectSnapshot(); return r; }
  void Save() { fw.Save(); var asm = typeof(LcmCache).Assembly; var st = asm.GetTypes().First(x => x.IsInterface && x.GetMethod("CompleteAllCommits") != null); var o = C.ServiceLocator.GetInstance(st); st.GetMethod("CompleteAllCommits")!.Invoke(o, null); }
  static readonly JsonSerializerOptions J = new() { TypeInfoResolver = new System.Text.Json.Serialization.Metadata.DefaultJsonTypeInfoResolver { Modifiers = { ti => { if (ti.Type == typeof(ComplexFormComponent) || ti.Type == typeof(WritingSystem)) for (var i = ti.Properties.Count - 1; i >= 0; i--) if (ti.Properties[i].Name is "Id" or "MaybeId") ti.Properties.RemoveAt(i); } } } };
  Dictionary<string, List<string>> Written() { var d = new Dictionary<string, List<string>>(); using var c = new Microsoft.Data.Sqlite.SqliteConnection($"Data Source={Directory.GetFiles(Path.Combine(work, "crdt"), "*.sqlite")[0]}"); c.Open(); using var q = c.CreateCommand(); q.CommandText = "select json_extract(Change,'$.$type'), EntityId from ChangeEntities"; using var x = q.ExecuteReader(); while (x.Read()) { var k = x.GetString(0); if (!d.TryGetValue(k, out var l)) d[k] = l = []; l.Add(x.GetValue(1).ToString()!); } return d; }
  static int Total(Dictionary<string, List<string>> d) => d.Values.Sum(l => l.Count);
  void Lcm(Action a) { UndoableUnitOfWorkHelper.Do("u", "r", C.ActionHandlerAccessor, a); }
  // side: "lite" = edit made in FwLite, "flex" = edit made in FLEx data, "none" = no edit
  async Task Step(string name, string side, string allowed, Func<Task> edit) {
    if (only != "" && !only.Split(',').Contains(name.Split(' ')[0]) && (name != "noop" || Environment.GetEnvironmentVariable("SKIPNOOP") == "1")) return;
    var bad = new List<string>(); try {
      Save(); var x0 = Xml(file); var c0 = await crdt.TakeProjectSnapshot(); var f0 = await fw.TakeProjectSnapshot();
      await edit(); Save(); var xe = side == "lite" ? x0 : Xml(file); var ce = await crdt.TakeProjectSnapshot(); var fe = await fw.TakeProjectSnapshot();
      var flexChanged = side == "flex" ? Delta(x0, xe).ToList() : [];
      var w0 = Written(); var r1 = await Sync(); Save(); var w1 = Written();
      foreach (var (k, wl) in w1.Where(z => z.Key.StartsWith("SetOrder"))) { var n = wl.Count - (w0.GetValueOrDefault(k)?.Count ?? 0); var fresh = w1.Where(z => z.Key.StartsWith("Create") || z.Key.StartsWith("Add")).SelectMany(z => z.Value.Except(w0.GetValueOrDefault(z.Key) ?? [])).ToHashSet(); if (n > 0 && wl.Except(w0.GetValueOrDefault(k) ?? []).Any(fresh.Contains)) bad.Add($"POINTLESS CHANGES: {k} on an object created in the same sync"); } var x1 = Xml(file); var c1 = await crdt.TakeProjectSnapshot(); var f1 = await fw.TakeProjectSnapshot();
      if (side == "flex" && flexChanged.Count > 0 && r1.CrdtChanges == 0) bad.Add($"NOT CARRIED OVER: {G(flexChanged)}");
      var fp = Delta(xe, x1).Where(d => side != "lite" || !Regex.IsMatch(d, "^(" + allowed + ")$")).ToList(); if (fp.Count > 0) bad.Add($"FOOTPRINT: {G(fp)}");
      if (side != "flex" && Cmp(ce, c1) is { Count: > 0 } l) bad.Add($"USER'S EDIT ALTERED: {G(l)}");
      if (side == "flex" && Cmp(fe, f1) is { Count: > 0 } l2) bad.Add($"FLEX EDIT ALTERED: {G(l2)}");
      if (Cmp(c1, f1) is { Count: > 0 } v) bad.Add($"SIDES DIFFER: {G(v)}");
      var r2 = await Sync(); var c2 = await crdt.TakeProjectSnapshot(); if (Total(Written()) != Total(w1) && r2.CrdtChanges == 0) bad.Add($"SECOND SYNC WROTE {Total(Written()) - Total(w1)} UNREPORTED CHANGES"); if (r2.CrdtChanges + r2.FwdataChanges > 0) bad.Add($"SECOND SYNC NOT EMPTY: crdt={r2.CrdtChanges} fwdata={r2.FwdataChanges} [{G(Cmp(c1, c2))}]");
    } catch (Exception e) { var i = e; while (i.InnerException != null) i = i.InnerException; bad.Add($"CRASH: {i.GetType().Name}: {i.Message.Split('\n')[0]} @ {i.StackTrace?.Split('\n').FirstOrDefault(l => l.Contains("Api") || l.Contains("Sync"))?.Trim().Split(" in ")[0]}"); snap = await crdt.TakeProjectSnapshot(); }
    Out($"{(bad.Count == 0 ? "pass" : "FAIL")} | {name} | {sw.Elapsed.TotalSeconds:F0}s{string.Concat(bad.Select(b => "\n      " + (b.Length > 420 ? b[..420] : b)))}");
  }
  public async Task Run() {
    var f = s.GetRequiredService<FwDataFactory>(); var pr = new FwDataProject("p", Path.Combine(work, "fw")); file = Path.Combine(work, "fw", "p", "p.fwdata"); fw = f.GetFwDataMiniLcmApi(pr, false); sync = s.GetRequiredService<CrdtFwdataProjectSyncService>();
    var raw = await s.OpenCrdtProject(await s.GetRequiredService<CrdtProjectsService>().CreateProject(new("p", "p", FwProjectId: fw.ProjectId))); crdt = raw;
    await s.GetRequiredService<MiniLcmImport>().ImportProject(crdt, fw, fw.EntryCount); snap = Planted("1912") ? await fw.TakeProjectSnapshot() : await crdt.TakeProjectSnapshot(); Out($"imported {fw.EntryCount} entries in {sw.Elapsed.TotalSeconds:F0}s, planted='{Environment.GetEnvironmentVariable("PLANT")}'");
    var user = s.GetRequiredService<MiniLcmApiWriteNormalizationWrapperFactory>().Create(crdt); if (Planted("2318")) user = crdt;
    var entries = C.ServiceLocator.GetInstance<ILexEntryRepository>().AllInstances().OrderBy(e => e.Guid).ToList(); var used = new HashSet<Guid>(); ILexEntry Pick(Func<ILexEntry, bool> p) { var e = entries.First(x => x.IsValidObject && !used.Contains(x.Guid) && p(x)); used.Add(e.Guid); return e; }
    var poss = C.LangProject.PartsOfSpeechOA.ReallyReallyAllPossibilities.OfType<IPartOfSpeech>().ToList(); var vern = C.DefaultVernWs; var anal = C.DefaultAnalWs; var vtag = C.ServiceLocator.WritingSystems.DefaultVernacularWritingSystem.Id; var atag = C.ServiceLocator.WritingSystems.DefaultAnalysisWritingSystem.Id;
    bool Simple(ILexEntry e) => e.EntryRefsOS.Count == 0 && e.HomographNumber == 0 && !e.ComplexFormEntries.Any() && e.SensesOS.Count > 0 && e.LexemeFormOA?.Form.get_String(vern).Length > 0;
    IPartOfSpeech Other(IPartOfSpeech? p) => poss.First(x => x != p && x.SubPossibilitiesOS.Count == 0);
    string msa = "chg LexSense.MorphoSyntaxAnalysis|chg LexEntry.MorphoSyntaxAnalyses|new MoStemMsa|del MoStemMsa|chg MoStemMsa.PartOfSpeech";
    await Step("noop", "none", "", () => Task.CompletedTask);
    await Step("gloss (control)", "lite", "chg LexSense.Gloss", async () => { var e = Pick(Simple); var a = (await crdt.GetEntry(e.Guid))!; var b = a.Copy(); b.Senses[0].Gloss[atag] = "spike gloss"; await user.UpdateEntry(a, b); });
    await Step("posOwn (control)", "lite", msa, async () => { var e = Pick(x => Simple(x) && x.SensesOS.Count == 1 && x.SensesOS[0].MorphoSyntaxAnalysisRA is IMoStemMsa { PartOfSpeechRA: not null }); await user.SetSensePartOfSpeech(e.SensesOS[0].Guid, Other(((IMoStemMsa)e.SensesOS[0].MorphoSyntaxAnalysisRA).PartOfSpeechRA).Guid); });
    await Step("posShared f111", "lite", msa, async () => { var e = Pick(x => x.SensesOS.Count > 1 && x.SensesOS[0].MorphoSyntaxAnalysisRA is IMoStemMsa { PartOfSpeechRA: not null } && x.SensesOS[1].MorphoSyntaxAnalysisRA == x.SensesOS[0].MorphoSyntaxAnalysisRA); await user.SetSensePartOfSpeech(e.SensesOS[0].Guid, Other(((IMoStemMsa)e.SensesOS[0].MorphoSyntaxAnalysisRA).PartOfSpeechRA).Guid); });
    await Step("homograph f89", "lite", "chg MoStemAllomorph.Form|chg LexEntry.HomographNumber", async () => { var e = Pick(Simple); var o = Pick(x => Simple(x) && x.CitationForm.get_String(vern).Length == 0 && x.LexemeFormOA.MorphTypeRA == e.LexemeFormOA.MorphTypeRA); var a = (await crdt.GetEntry(e.Guid))!; var b = a.Copy(); b.CitationForm.Values.Clear(); b.LexemeForm[vtag] = o.LexemeFormOA.Form.get_String(vern).Text; await user.UpdateEntry(a, b); });
    await Step("firstComponent f87", "lite", "new LexEntryRef|chg LexEntry.EntryRefs", async () => { var e = Pick(x => Simple(x) && x.LexemeFormOA.MorphTypeRA?.Guid == MoMorphTypeTags.kguidMorphStem || Simple(x)); var o = Pick(Simple); await user.CreateComplexFormComponent(ComplexFormComponent.FromEntries((await crdt.GetEntry(e.Guid))!, (await crdt.GetEntry(o.Guid))!)); });
    await Step("morphType f87", "lite", "chg MoStemAllomorph.MorphType", async () => { var e = Pick(Simple); var a = (await crdt.GetEntry(e.Guid))!; var b = a.Copy(); b.MorphType = a.MorphType == MorphTypeKind.Phrase ? MorphTypeKind.Stem : MorphTypeKind.Phrase; await user.UpdateEntry(a, b); });
    await Step("nfc 2318", "lite", "chg LexSense.Gloss", async () => { var e = Pick(Simple); var a = (await crdt.GetEntry(e.Guid))!; var b = a.Copy(); b.Senses[0].Gloss[atag] = "caf\u00e9"; await user.UpdateEntry(a, b); });
    await Step("emptyRef 2035", "lite", "new LexExampleSentence|chg LexSense.Examples|new CmTranslation", async () => { var e = Pick(Simple); await user.CreateExampleSentence(e.Guid, e.SensesOS[0].Guid, new ExampleSentence { Id = Guid.NewGuid(), Sentence = { { vtag, new RichString("spike", vtag) } }, Reference = new RichString([]) }); });
    await Step("unmodelledPosAbbr 3091", "flex", "", () => { Lcm(() => poss[0].Abbreviation.set_String(anal, TsStringUtils.MakeString("spk", anal))); return Task.CompletedTask; });
    await Step("moveExample 2577", "flex", "", () => { /* with 2577 on, the example is only lost if its new entry syncs first */ var o = Pick(Simple); var e = Pick(x => x.Guid.CompareTo(o.Guid) > 0 && x.SensesOS.Count > 0 && x.SensesOS[0].ExamplesOS.Count > 0); Lcm(() => o.SensesOS[0].ExamplesOS.Add(e.SensesOS[0].ExamplesOS[0])); return Task.CompletedTask; });
    await Step("moveSense 2252", "flex", "", () => { var e = Pick(x => x.SensesOS.Count > 1); var o = Pick(Simple); Lcm(() => o.SensesOS.Add(e.SensesOS[1])); return Task.CompletedTask; });
    await Step("wsOrder 1887", "flex", "", async () => { var w = (await fw.GetWritingSystems()).Vernacular; await fw.MoveWritingSystem(w[^1].WsId, WritingSystemType.Vernacular, new(w[0].WsId, w[1].WsId)); });
    var cf = Guid.NewGuid(); if (only.Contains("deleteComplexForm")) { var comp = Pick(Simple); var n = await user.CreateEntry(new Entry { Id = cf, LexemeForm = { { vtag, "spikecf" } } }); await user.CreateComplexFormComponent(ComplexFormComponent.FromEntries(n, (await crdt.GetEntry(comp.Guid))!)); await Sync(); await Sync(); }
    if (only.Contains("rollback2052")) { Save(); var e = Pick(Simple); var a = (await crdt.GetEntry(e.Guid))!; var b = a.Copy(); b.Senses[0].Gloss[atag] = "must survive"; await user.UpdateEntry(a, b); File.Copy(file, file + ".old", true); var oldSnap = snap; var id = e.Guid;
      await Sync(); Save(); await f.CloseProjectAsync(pr); File.Copy(file + ".old", file, true); if (!Planted("2052")) snap = oldSnap; fw = f.GetFwDataMiniLcmApi(pr, false);
      await Sync(); var got = (await crdt.GetEntry(id))!.Senses[0].Gloss[atag]; var got2 = (await fw.GetEntry(id))!.Senses[0].Gloss[atag]; Out($"{(got == "must survive" && got2 == got ? "pass" : "FAIL")} | rollback 2052 | edit after a rolled-back Send/Receive: FwLite='{got}' FLEx='{got2}'"); return; }
    await Step("deleteComplexForm 2374", "lite", "del .*|chg LexEntry.*|chg LexSense.*|chg LexReference.*", async () => { await user.DeleteEntry(cf); });
    await Step("deleteParentPos 3145", "lite", "del PartOfSpeech|chg CmPossibilityList.Possibilities|chg PartOfSpeech.*|moved PartOfSpeech|chg Mo.*|chg WfiAnalysis.Category.*|del St.*|del Mo.*|del Cm.*", async () => { var p = poss.First(x => x.IsValidObject && x.SubPossibilitiesOS.Count > 0); await user.DeletePartOfSpeech(p.Guid); });
    await Step("componentRevisit 2304", "flex", "", async () => { var a = Pick(Simple); var n = await fw.CreateEntry(new Entry { Id = Guid.NewGuid(), LexemeForm = { { vtag, "spikecomplexform" } } }); await fw.CreateComplexFormComponent(ComplexFormComponent.FromEntries(n, (await fw.GetEntry(a.Guid))!)); });
    await Step("orphanSenseLink 3237", "lite", "new LexEntryRef|chg LexEntry.EntryRefs|chg LexEntryRef.*", async () => { var e = Pick(Simple); var o = Pick(Simple); var z = Pick(Simple); await user.CreateComplexFormComponent(new ComplexFormComponent { ComplexFormEntryId = e.Guid, ComponentEntryId = o.Guid, ComponentSenseId = z.SensesOS[0].Guid }); });
    await Step("editDeleted 2367", "lite", "del .*|chg LexDb.*", async () => { var e = Pick(Simple); Lcm(() => e.CitationForm.set_String(vern, TsStringUtils.MakeString("spikecf", vern))); await crdt.DeleteEntry(e.Guid); });
    await Step("noIdTranslations 2868", "lite", "new .*|chg LexSense.*|chg LexEntry.*", async () => { ExampleSentence X() => new() { Id = Guid.NewGuid(), Sentence = { { vtag, new RichString("x", vtag) } }, Translations = [new Translation { Text = { { atag, new RichString("t", atag) } } }] }; var n = await user.CreateEntry(new Entry { Id = Guid.NewGuid(), LexemeForm = { { vtag, "spiketr" } }, Senses = [new Sense { Id = Guid.NewGuid(), Gloss = { { atag, "g" } }, ExampleSentences = [X(), X()] }] }); var b = n.Copy(); b.Senses[0].Gloss[atag] = "h"; await user.UpdateEntry(n, b); });
    if (only.Contains("sharedWs")) { Lcm(() => C.LangProject.AddToCurrentAnalysisWritingSystems(C.LangProject.DefaultVernacularWritingSystem)); await Sync(); }
    await Step("sharedWs 2770", "lite", "", async () => { await user.UpdateWritingSystem(new WritingSystemId(vtag), WritingSystemType.Vernacular, new UpdateObjectInput<WritingSystem>().Set(w => w.Abbreviation, "spk")); });
    await Step("hideWs 3204", "flex", "", () => { var c = C.LangProject.CurrentVernacularWritingSystems; if (c.Count < 2) return Task.CompletedTask; var w = c.Last(); Lcm(() => C.LangProject.CurrentVernacularWritingSystems.Remove(w)); return Task.CompletedTask; });
    await Step("clearDigitWs new", "flex", "", () => { foreach (var w in C.ServiceLocator.WritingSystems.AllWritingSystems.Where(w => char.IsDigit(w.Id[^1]))) { var e = entries.FirstOrDefault(x => x.IsValidObject && x.LexemeFormOA?.Form.get_String(w.Handle).Length > 0); if (e == null) continue; Lcm(() => e.LexemeFormOA.Form.set_String(w.Handle, TsStringUtils.EmptyString(w.Handle))); return Task.CompletedTask; } Out("      (no such writing system in use)"); return Task.CompletedTask; });
    if (only == "" || only.Contains("flexjudge")) foreach (var (n, g, m) in new[] { ("stem", MoMorphTypeTags.kguidMorphStem, MorphTypeKind.Stem), ("prefix", MoMorphTypeTags.kguidMorphPrefix, MorphTypeKind.Prefix), ("circumfix", MoMorphTypeTags.kguidMorphCircumfix, MorphTypeKind.Circumfix) }) {
      var form = m == MorphTypeKind.Circumfix ? "zz- -yy" : "zz" + n; ILexEntry flex = null!; Lcm(() => flex = C.ServiceLocator.GetInstance<ILexEntryFactory>().Create(C.ServiceLocator.GetInstance<IMoMorphTypeRepository>().GetObject(g), TsStringUtils.MakeString(form, vern), "gl", SandboxGenericMSA.Create(m is MorphTypeKind.Stem ? MsaType.kStem : MsaType.kUnclassified, null)));
      var lite = C.ServiceLocator.GetInstance<ILexEntryRepository>().GetObject((await fw.CreateEntry(new Entry { Id = Guid.NewGuid(), MorphType = m, LexemeForm = { { vtag, form } }, Senses = [new Sense { Id = Guid.NewGuid(), Gloss = { { atag, "gl" } } }] })).Id);
      string H(ILexEntry e) => string.Join(" ", e.AllOwnedObjects.GroupBy(o => o.ClassName).OrderBy(x => x.Key).Select(x => $"{x.Key}:{x.Count()}")); Out($"{(H(flex) == H(lite) ? "pass" : "FAIL")} | FLEx-as-judge create {n}\n      FLEx:   {H(flex)}\n      FwLite: {H(lite)}"); }
    if (only == "") return; // the scenarios below change the project's writing systems, so each needs a run of its own
    var vws = C.LangProject.CurrentVernacularWritingSystems; var second = vws.Last(); var etic = second.Id;
    void Hide() => Lcm(() => C.LangProject.CurrentVernacularWritingSystems.Remove(second));
    string Ws(WritingSystems w) => string.Join(" ", w.Vernacular.Select(x => x.WsId.Code + (typeof(WritingSystem).GetProperty("IsDisabled")?.GetValue(x) is true ? "(hidden)" : "")));
    async Task Show(string when) => Out($"      {when}: FwLite=[{Ws(await crdt.GetWritingSystems())}] FLEx=[{Ws(await fw.GetWritingSystems())}]");
    if (only == "reshowWs") { Hide(); await Sync(); await Show("before"); }
    await Step("reshowWs", "flex", "", () => { Lcm(() => C.LangProject.CurrentVernacularWritingSystems.Add(second)); return Task.CompletedTask; });
    await Step("hideDefaultWs", "flex", "", () => { Lcm(() => C.LangProject.CurrentVernacularWritingSystems.Remove(vws.First())); return Task.CompletedTask; });
    await Step("swapDefaultWs", "flex", "", () => { Lcm(() => { var l = C.LangProject.CurrentVernacularWritingSystems; var x = l.First(); l.Remove(x); l.Add(x); }); return Task.CompletedTask; });
    if (only is "swapDefaultWs" or "hideDefaultWs") { var cs = (await crdt.TakeProjectSnapshot()).Entries.ToDictionary(e => e.Id); var n = 0; foreach (var fe in (await fw.TakeProjectSnapshot()).Entries) foreach (var (x, y) in fe.Components.Zip(cs[fe.Id].Components)) if (x.ComponentHeadword != y.ComponentHeadword && n++ < 3) Out($"      headword: FLEx={x.ComponentHeadword} FwLite={y.ComponentHeadword}"); }
    await Step("deleteWs", "flex", "", () => { Lcm(() => WritingSystemServices.DeleteWritingSystem(C, second)); C.ServiceLocator.WritingSystemManager.Save(); return Task.CompletedTask; });
    if (only == "staleHide") { var old = snap; Hide(); await Sync(); snap = old; }
    await Step("staleHide", "none", "", () => Task.CompletedTask);
    if (only == "staleDelete") { var old = snap; Lcm(() => WritingSystemServices.DeleteWritingSystem(C, second)); C.ServiceLocator.WritingSystemManager.Save(); await Sync(); snap = old; }
    await Step("staleDelete", "none", "", () => Task.CompletedTask);
    if (only == "deleteWsUnsynced") { var e = Pick(Simple); Lcm(() => WritingSystemServices.DeleteWritingSystem(C, second)); C.ServiceLocator.WritingSystemManager.Save();
      await Step("deleteWsUnsynced", "lite", "chg MoStemAllomorph.Form", async () => { var a = (await crdt.GetEntry(e.Guid))!; var b = a.Copy(); b.LexemeForm[etic] = "unsynced"; await user.UpdateEntry(a, b); });
      Out($"      new text: FwLite='{(await crdt.GetEntry(e.Guid))!.LexemeForm[etic]}' FLEx='{(await fw.GetEntry(e.Guid))!.LexemeForm[etic]}'"); }
#if HAS_DISABLED_WS
    if (only == "editHiddenText") { Hide(); await Sync(); }
    await Step("editHiddenText", "lite", "chg MoStemAllomorph.Form", async () => { var e = Pick(Simple); var a = (await crdt.GetEntry(e.Guid))!; var b = a.Copy(); b.LexemeForm[etic] = "hidden edit"; await user.UpdateEntry(a, b); });
    await Step("hideWsLite", "lite", "chg LangProject.CurVernWss", async () => { await user.UpdateWritingSystem(etic, WritingSystemType.Vernacular, new UpdateObjectInput<WritingSystem>().Set(w => w.IsDisabled, true)); });
#endif
    if (only != "") await Show("after");
  }
  public async Task Up(string phase, string when) {
    var f = s.GetRequiredService<FwDataFactory>(); var pr = new FwDataProject("p", Path.Combine(work, "fw")); file = Path.Combine(work, "fw", "p", "p.fwdata"); fw = f.GetFwDataMiniLcmApi(pr, false); sync = s.GetRequiredService<CrdtFwdataProjectSyncService>();
    var ps = s.GetRequiredService<ProjectSnapshotService>(); var projects = s.GetRequiredService<CrdtProjectsService>();
    string Ws(WritingSystems w) => string.Join(" ", w.Vernacular.Select(x => x.WsId.Code + (typeof(WritingSystem).GetProperty("IsDisabled")?.GetValue(x) is true ? "(hidden)" : "")));
    void Hide() { Lcm(() => C.LangProject.CurrentVernacularWritingSystems.Remove(C.LangProject.CurrentVernacularWritingSystems.Last())); Save(); }
    if (phase == "old") {
      if (when == "before") Hide();
      crdt = await s.OpenCrdtProject(await projects.CreateProject(new("p", "p", FwProjectId: fw.ProjectId)));
      await s.GetRequiredService<MiniLcmImport>().ImportProject(crdt, fw, fw.EntryCount); await ps.RegenerateProjectSnapshot(crdt, pr, false); Save();
      var id = C.ServiceLocator.GetInstance<ILexEntryRepository>().AllInstances().Where(x => x.SensesOS.Count > 0).Min(x => x.Guid); var a = (await crdt.GetEntry(id))!; var b = a.Copy(); b.Note["en"] = new RichString("must survive", "en"); await crdt.UpdateEntry(a, b);
      if (when == "after") { Hide(); try { await sync.Sync(crdt, fw, (await ps.GetProjectSnapshot(pr))!); Out("old build synced"); } catch (Exception e) { Out("old build: " + e.GetType().Name + ": " + e.Message); } }
      Out($"old build done ({when}): FwLite=[{Ws(await crdt.GetWritingSystems())}] FLEx=[{Ws(await fw.GetWritingSystems())}]"); return; }
    crdt = await s.OpenCrdtProject(projects.GetProject("p")!); var x0 = Xml(file);
    var eid = C.ServiceLocator.GetInstance<ILexEntryRepository>().AllInstances().Where(x => x.SensesOS.Count > 0).Min(x => x.Guid);
    var r1 = await sync.Sync(crdt, fw, (await ps.GetProjectSnapshot(pr))!); Save(); await ps.RegenerateProjectSnapshot(crdt, pr, false);
    Out($"new build: sync 1 crdt={r1.CrdtChanges} fwdata={r1.FwdataChanges}; raw FLEx changes: [{G(Delta(x0, Xml(file)))}]");
    Out($"  sides differ: [{G(Cmp(await crdt.TakeProjectSnapshot(), await fw.TakeProjectSnapshot()))}]; pending edit in FLEx: '{(await fw.GetEntry(eid))!.Note["en"].GetPlainText()}'");
    var r2 = await sync.Sync(crdt, fw, (await ps.GetProjectSnapshot(pr))!); Out($"  sync 2 crdt={r2.CrdtChanges} fwdata={r2.FwdataChanges}");
    Out($"  FwLite=[{Ws(await crdt.GetWritingSystems())}] FLEx=[{Ws(await fw.GetWritingSystems())}]");
  }
}
partial class Program { public static string SnapPathPublic(FwDataProject p) => SnapPath(p); }
