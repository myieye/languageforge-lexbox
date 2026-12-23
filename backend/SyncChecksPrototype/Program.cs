using System.Diagnostics;
using FwDataMiniLcmBridge; using FwDataMiniLcmBridge.Api; using FwDataMiniLcmBridge.LcmUtils;
using FwHeadless.Services; using FwLiteProjectSync; using LcmCrdt;
using Microsoft.Extensions.Configuration; using Microsoft.Extensions.DependencyInjection; using Microsoft.Extensions.Logging;
using MiniLcm; using MiniLcm.Models; using SIL.LCModel; using SIL.LCModel.Core.Text; using SIL.LCModel.Infrastructure;

var work = Path.GetFullPath(args[1]); var sw = Stopwatch.StartNew();
void Log(string m) => Console.WriteLine($"[{sw.Elapsed.TotalSeconds,6:F1}s] {m}");
ServiceProvider Services(string root) {
  var s = new ServiceCollection();
  s.AddSingleton<IConfiguration>(new ConfigurationBuilder().Build());
  s.AddLogging(b => b.AddConsole().SetMinimumLevel(LogLevel.Error)).AddMemoryCache();
  s.AddLcmCrdtClientCore().AddFwDataBridge(ServiceLifetime.Scoped).AddFwLiteProjectSync();
  s.AddSingleton<MiniLcm.Project.IServerHttpClientProvider, Offline>();
  s.Configure<FwDataBridgeConfig>(c => { c.ProjectsFolder = Path.Combine(root, "fw"); c.TemplatesFolder = Path.Combine(AppContext.BaseDirectory, "Templates"); });
  s.Configure<LcmCrdtConfig>(c => c.ProjectPath = Path.Combine(root, "crdt"));
  Directory.CreateDirectory(Path.Combine(root, "fw")); Directory.CreateDirectory(Path.Combine(root, "crdt"));
  return s.BuildServiceProvider();
}
if (args[0] == "sr") {
  var hub = new Uri(work + "/hub/").AbsoluteUri;
  FwDataProject P(string who) => new("sena-3", Path.Combine(work, who));
  async Task Clone(string who) { Directory.CreateDirectory(Path.Combine(work, who)); var r = await SendReceiveHelpers.CloneProject(P(who), "sena-3", hub); Log($"{who} clone success={r.Success}: {r.Output.Trim()}"); }
  async Task SR(string who) { await Task.Yield(); var pr = new SIL.Progress.ConsoleProgress { ShowVerbose = args.Length > 2 }; FlexBridgeMetadataCache.Reset();
    LfMergeBridge.LfMergeBridge.Execute("Language_Forge_Send_Receive", pr, new Dictionary<string,string> { {"fullPathToProject", P(who).ProjectFolder}, {"fwdataFilename","sena-3.fwdata"}, {"fdoDataModelVersion","7000072"}, {"languageDepotRepoName","hub"}, {"languageDepotRepoUri", work + "/hub/sena-3"}, {"deleteRepoIfNoSuchBranch","false"}, {"user", who} }, out var o); Log($"{who} S/R error={pr.ErrorEncountered}: {o.Trim()}"); }
  void Lcm(string who, Action<LcmCache> a, bool write) {
    using var sp = Services(Path.Combine(work, who + "-svc")); using var scope = sp.CreateScope();
    using var cache = scope.ServiceProvider.GetRequiredService<IProjectLoader>().LoadCache(P(who));
    if (!write) { a(cache); return; }
    UndoableUnitOfWorkHelper.Do("u", "r", cache.ActionHandlerAccessor, () => a(cache)); cache.ActionHandlerAccessor.Commit();
  }
  ILexEntry Pick(LcmCache c) => c.LangProject.LexDbOA.Entries.Where(e => e.SensesOS.Count > 0).OrderBy(e => e.Guid).First();
  await Task.WhenAll(Task.CompletedTask); await Clone("flex"); await Clone("headless");
  Lcm("flex", c => { Pick(c).Comment.SetAnalysisDefaultWritingSystem("spike comment from FLEx"); }, true); Log("flex edited");
  Lcm("headless", c => { Pick(c).SensesOS[0].Gloss.SetAnalysisDefaultWritingSystem("spike gloss from headless"); }, true); Log("headless edited");
  await SR("flex"); await SR("headless"); await SR("flex");
  foreach (var who in new[]{"flex","headless"}) Lcm(who, c => Log($"{who}: comment='{Pick(c).Comment.AnalysisDefaultWritingSystem.Text}' gloss='{Pick(c).SensesOS[0].Gloss.AnalysisDefaultWritingSystem.Text}'"), false);
} else if (args[0] == "ed") { var sp = Services(work); var scope = sp.CreateAsyncScope(); await new Ed(scope.ServiceProvider, work, args.Length > 2 ? args[2] : "").Run(); Environment.Exit(0);
} else if (args[0] == "up") { var sp = Services(work); var scope = sp.CreateAsyncScope(); await new Ed(scope.ServiceProvider, work, "").Up(args[2], args[3]); Environment.Exit(0);
} else if (args[0] == "asm") { LfMergeBridge.LfMergeBridge.ReassembleFwdataFile(new SIL.Progress.NullProgress(), false, args[1]); Log("assembled");
} else if (args[0] == "chain") {
  using var sp = Services(work); await using var scope = sp.CreateAsyncScope(); var s = scope.ServiceProvider; var fw = Path.Combine(work, "fw");
  var f = s.GetRequiredService<FwDataFactory>(); var revs = args[2..]; var sync = s.GetRequiredService<CrdtFwdataProjectSyncService>();
  FwDataMiniLcmApi Open(string r) => f.GetFwDataMiniLcmApi(new FwDataProject(r, fw), false);
  var prev = Open(revs[0]); var crdt = await s.OpenCrdtProject(await s.GetRequiredService<CrdtProjectsService>().CreateProject(new("rp", "rp", FwProjectId: prev.ProjectId)));
  await s.GetRequiredService<MiniLcmImport>().ImportProject(crdt, prev, prev.EntryCount); var prevSnap = await prev.TakeProjectSnapshot(); var crdtSnap = await crdt.TakeProjectSnapshot(); Log($"imported {revs[0]}, {prev.EntryCount} entries");
  foreach (var r in revs[1..]) { var t0 = sw.Elapsed; try {
    var next = Open(r); var nextSnap = await next.TakeProjectSnapshot();
    File.WriteAllText(SnapPath(next.Project), "{}"); File.WriteAllText(SnapPath(prev.Project), "{}");
    var fwd = await sync.Sync(crdt, next, crdtSnap); crdtSnap = await crdt.TakeProjectSnapshot();
    var back = await sync.Sync(crdt, prev, prevSnap);
    Log($"{r} step={(sw.Elapsed - t0).TotalSeconds:F1}s forward crdt={fwd.CrdtChanges} ECHO={fwd.FwdataChanges} | backward fwdata={back.FwdataChanges} ECHO={back.CrdtChanges} | {Cmp(crdtSnap, nextSnap)} | {Cmp(await prev.TakeProjectSnapshot(), nextSnap)}");
    await f.CloseProjectAsync(prev.Project); prev = next; prevSnap = nextSnap;
  } catch (Exception e) { Log($"{r} FAILED: {e.GetType().Name}: {e}"); break; } }
  string Cmp(ProjectSnapshot x, ProjectSnapshot y) { string J(Entry e) => System.Text.RegularExpressions.Regex.Replace(System.Text.Json.JsonSerializer.Serialize(e), "\"Order\":[-0-9.E]+", "");
    var dx = x.Entries.ToDictionary(e => e.Id, J); var dy = y.Entries.ToDictionary(e => e.Id, J); var bad = dx.Keys.Intersect(dy.Keys).Where(k => dx[k] != dy[k]).ToList();
    File.AppendAllLines(Path.Combine(work, "diffs.jsonl"), bad.Take(30).SelectMany(k => new[]{dx[k], dy[k]})); return $"missing={dy.Keys.Except(dx.Keys).Count()} extra={dx.Keys.Except(dy.Keys).Count()} differ={bad.Count}/{dy.Count}"; }
} else if (args[0] == "rp") {
  var root = work; using var sp = Services(root); using var scope = sp.CreateScope(); var s = scope.ServiceProvider;
  var f = s.GetRequiredService<FwDataFactory>(); var fw = Path.Combine(root, "fw");
  var a = f.GetFwDataMiniLcmApi(new FwDataProject("r1", fw), false); var b = f.GetFwDataMiniLcmApi(new FwDataProject("r2", fw), false); Log($"opened both, {a.EntryCount} / {b.EntryCount} entries");
  var snapA = await a.TakeProjectSnapshot(); var snapB = await b.TakeProjectSnapshot(); Log("snapshots taken");
  var crdt = await s.OpenCrdtProject(await s.GetRequiredService<CrdtProjectsService>().CreateProject(new("rp", "rp", FwProjectId: a.ProjectId)));
  await s.GetRequiredService<MiniLcmImport>().ImportProject(crdt, a, a.EntryCount); Log("import(commit 1) done");
  var snap1 = await crdt.TakeProjectSnapshot(); var sync = s.GetRequiredService<CrdtFwdataProjectSyncService>();
  await File.WriteAllTextAsync(SnapPath(b.Project), "{}");
  var r = await sync.Sync(crdt, b, snap1); Log($"FORWARD sync to commit 2: crdt={r.CrdtChanges} fwdata={r.FwdataChanges} (fwdata should be 0)");
  var snap2 = await crdt.TakeProjectSnapshot(); Diff("forward: replayed CRDT vs commit 2", snap2, snapB);
  await File.WriteAllTextAsync(SnapPath(a.Project), "{}");
  var r2 = await sync.Sync(crdt, a, snapA); Log($"BACKWARD sync onto commit 1: crdt={r2.CrdtChanges} (should be 0) fwdata={r2.FwdataChanges}"); a.Save();
  Diff("backward: patched FwData vs commit 2", await a.TakeProjectSnapshot(), snapB);
} else {
  var root = Path.Combine(work, "rt"); using var sp = Services(root); using var scope = sp.CreateScope(); var s = scope.ServiceProvider;
  var fwRoot = Path.Combine(root, "fw");
  var a = s.GetRequiredService<FwDataFactory>().GetFwDataMiniLcmApi(new FwDataProject("sena-3", fwRoot), false); Log($"opened original, {a.EntryCount} entries");
  var crdtP = await s.GetRequiredService<CrdtProjectsService>().CreateProject(new("sena-3", "sena-3", FwProjectId: a.ProjectId));
  var crdt = await s.OpenCrdtProject(crdtP); var import = s.GetRequiredService<MiniLcmImport>();
  await import.ImportProject(crdt, a, a.EntryCount); Log("FwData -> CRDT done");
  var ws = await crdt.GetWritingSystems();
  var bProj = new FwDataProject("rebuilt", fwRoot);
  s.GetRequiredService<IProjectLoader>().NewProject(bProj, ws.Analysis.Select(w => w.WsId.Code).ToArray(), ws.Vernacular.Select(w => w.WsId.Code).ToArray()).Dispose(); Log("blank FwData created");
  var b = s.GetRequiredService<FwDataFactory>().GetFwDataMiniLcmApi(bProj, false);
  try { await import.ImportProject(b, crdt, a.EntryCount); Log("CRDT -> FwData done"); } catch (Exception e) { Log("CRDT -> FwData FAILED: " + e); }
  b.Save(); Log($"rebuilt has {b.EntryCount} entries");
}

void Diff(string name, ProjectSnapshot x, ProjectSnapshot y) {
  var o = new System.Text.Json.JsonSerializerOptions(); string J(Entry e) => System.Text.Json.JsonSerializer.Serialize(e, o);
  var dx = x.Entries.ToDictionary(e => e.Id, J); var dy = y.Entries.ToDictionary(e => e.Id, J);
  var diff = dx.Keys.Intersect(dy.Keys).Where(k => dx[k] != dy[k]).ToList();
  Log($"{name}: missing={dy.Keys.Except(dx.Keys).Count()} extra={dx.Keys.Except(dy.Keys).Count()} textually different={diff.Count} of {dy.Count}");
  File.WriteAllLines(Path.Combine(work, name.Split(':')[0] + ".diff.jsonl"), diff.Take(400).SelectMany(k => new[]{dx[k], dy[k]}));
}
class Offline : MiniLcm.Project.IServerHttpClientProvider {
  public ValueTask<HttpClient> GetHttpClient() => throw new InvalidOperationException("offline");
  public ValueTask<MiniLcm.Project.ConnectionStatus> ConnectionStatus(bool f = false) => new(MiniLcm.Project.ConnectionStatus.NoServer);
}
partial class Program { static string SnapPath(FwDataProject p) => (string)typeof(ProjectSnapshotService).GetMethod("SnapshotPath", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public)!.Invoke(null, [p])!; }
