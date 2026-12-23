using Microsoft.AspNetCore.Builder; using Microsoft.AspNetCore.Http; using Microsoft.AspNetCore.Hosting; using Microsoft.Extensions.Configuration; using Microsoft.Extensions.Logging; using QueryHelpers = SIL.Harmony.Core.QueryHelpers;
using Microsoft.Extensions.DependencyInjection;
using System.Diagnostics; using FwHeadless; using FwHeadless.Media; using FwHeadless.Services; using FwDataMiniLcmBridge; using FwDataMiniLcmBridge.Api; using FwDataMiniLcmBridge.LcmUtils; using FwLiteProjectSync; using LcmCrdt; using LcmCrdt.Data; using LcmCrdt.RemoteSync; using LexCore.Entities; using LexData;
using Microsoft.Data.Sqlite; using Microsoft.EntityFrameworkCore; using Microsoft.Extensions.Caching.Memory; using MiniLcm; using MiniLcm.Models; using SIL.Harmony; using SIL.Harmony.Core; using SIL.LCModel; using SIL.LCModel.Infrastructure; using System.Text.Json;
using Project = LexCore.Entities.Project;
var work = args[0]; var hg = args[1]; var sw = Stopwatch.StartNew(); void Log(string m) => Console.WriteLine($"[{sw.Elapsed.TotalSeconds:F1}] {m}");
var projectId = Guid.Parse("11111111-2222-3333-4444-555555555555"); var code = args.Length > 2 ? args[2] : "sena-3";
// hub
var b = WebApplication.CreateSlimBuilder(); b.Logging.ClearProviders(); b.WebHost.UseUrls("http://127.0.0.1:8770"); var hub = b.Build(); var commits = new Dictionary<Guid, ServerCommit>(); var gate = new object();
async Task<SyncState> State() { ServerCommit[] c; lock (gate) c = [.. commits.Values]; return new SyncState(await QueryHelpers.BuildSyncState(c.Select(x => new SimpleCommit(x.ClientId, x.Id, x.HybridDateTime.DateTime)).ToAsyncEnumerable())); }
hub.MapPost("/api/login", (HttpContext c) => { c.Response.Headers.SetCookie = ".LexBoxAuth=x; expires=" + DateTime.UtcNow.AddDays(1).ToString("R") + "; path=/"; return Results.Ok(); });
hub.MapGet("/api/crdt/checkConnection", () => Results.Ok());
hub.MapGet("/api/crdt/{id}/get", async (Guid id) => Results.Json(await State()));
hub.MapPost("/api/crdt/{id}/add", (Guid id, List<ServerCommit> cs) => { lock (gate) foreach (var c in cs) commits.TryAdd(c.Id, c); return Results.Ok(); });
hub.MapPost("/api/crdt/{id}/changes", async (Guid id, SyncState other) => { var st = await State(); ServerCommit[] c; lock (gate) c = [.. commits.Values.DefaultOrder()]; return Results.Json(new { MissingFromClient = c.GetCommitsMissingFromRemote<ServerCommit, ServerJsonChange>(st, other).ToArray(), ServerSyncState = st }); });
await hub.StartAsync(); Log("hub up");
// headless
if (code == "small") { var seed = new FwDataProject("small", work + "/seed"); var t = sw.Elapsed; await SendReceiveHelpers.InitRepo(seed.ProjectFolder);
  foreach (var f in Directory.GetFiles(args[3], "*", SearchOption.AllDirectories)) { var to = Path.Combine(seed.ProjectFolder, Path.GetRelativePath(args[3], f)); Directory.CreateDirectory(Path.GetDirectoryName(to)!); File.Copy(f, to); }
  var cp = Path.Combine(seed.ProjectFolder, "FLExProject.CustomProperties"); File.WriteAllText(cp, "<?xml version=\"1.0\" encoding=\"utf-8\"?>\n<AdditionalFields/>"); await SendReceiveHelpers.CommitFile(cp, "init"); await SendReceiveHelpers.SwitchBranch(seed.ProjectFolder, "7500002.7000072");
  var r = await SendReceiveHelpers.SendReceive(seed, code, hg, new("u", "p")); Log($"seeded hub {(sw.Elapsed - t).TotalSeconds:F1}s ok={r.Success} {(r.Success ? "" : r.Output)}"); }
var cb = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["FwHeadlessConfig:LexboxUrl"] = "http://127.0.0.1:8770/", ["FwHeadlessConfig:LexboxUsername"] = "u", ["FwHeadlessConfig:LexboxPassword"] = "p", ["FwHeadlessConfig:ProjectStorageRoot"] = work + "/headless", ["FwHeadlessConfig:MediaFileAuthority"] = "media.test" }).Build();
Directory.CreateDirectory(work + "/headless"); var dbc = new SqliteConnection("Data Source=" + work + "/lexbox.sqlite"); dbc.Open(); dbc.CreateCollation("case_insensitive", (x, y) => string.Compare(x, y, StringComparison.OrdinalIgnoreCase));
var hs = new ServiceCollection(); hs.AddSingleton<IConfiguration>(cb); hs.AddFwHeadless(); hs.AddLogging(x => x.SetMinimumLevel(LogLevel.Warning)); hs.AddSingleton<Microsoft.Extensions.Hosting.IHostApplicationLifetime, Life>();
hs.AddDbContext<LexBoxDbContext, Db>(o => o.UseSqlite(dbc)); hs.AddScoped<ISendReceiveService>(s => new HubSr(hg)); 
var sp = hs.BuildServiceProvider();
using (var sc = sp.CreateScope()) { var db = sc.ServiceProvider.GetRequiredService<LexBoxDbContext>(); db.Database.EnsureCreated(); Log("LexBoxDbContext created on SQLite");
  db.Database.ExecuteSqlRaw("PRAGMA foreign_keys=OFF"); db.Projects.Add(new Project { Id = projectId, Code = code, Name = code, Description = null, Type = ProjectType.FLEx, RetentionPolicy = RetentionPolicy.Dev, IsConfidential = null, LastCommit = null, Organizations = [], Users = [] }); await db.SaveChangesAsync(); }
var hosted = sp.GetRequiredService<SyncHostedService>(); await hosted.StartAsync(default);
async Task Merge() { var t = sw.Elapsed; hosted.QueueJob(projectId); var r = await hosted.AwaitSyncFinished(projectId, default); Log($"MERGE {(sw.Elapsed - t).TotalSeconds:F1}s status={r?.Status} crdt={r?.SyncResult?.CrdtChanges} fw={r?.SyncResult?.FwdataChanges} err={r?.Error?[..Math.Min(1500, r.Error.Length)]}"); }
await Merge(); Log($"hub commits: {commits.Count}");
// clients
if (code == "small") { using var cp = Process.Start("cp", ["-r", work + "/hg/small", work + "/hg/small-frozen"])!; cp.WaitForExit(); }
Client Lite(string n) => new(work, n, projectId);
var a = Lite("a"); await a.Download(); Log("client a downloaded"); await Merge();
// flex
FwDataProject FP(string who) => new(code, Path.Combine(work, who)); var fs = Client.Bare(work + "/flexsvc");
void Lcm(string who, Action<LcmCache> act) { using var sc = fs.CreateScope(); using var cache = sc.ServiceProvider.GetRequiredService<IProjectLoader>().LoadCache(FP(who)); UndoableUnitOfWorkHelper.Do("u", "r", cache.ActionHandlerAccessor, () => act(cache)); cache.ActionHandlerAccessor.Commit(); }
T Read<T>(string who, Func<LcmCache, T> f) { using var sc = fs.CreateScope(); using var cache = sc.ServiceProvider.GetRequiredService<IProjectLoader>().LoadCache(FP(who)); return f(cache); }
async Task Sr(string who) { var t = sw.Elapsed; var r = await SendReceiveHelpers.SendReceive(FP(who), code, hg, new("u", "p")); Log($"{who} S/R {(sw.Elapsed - t).TotalSeconds:F1}s ok={r.Success} rollback={r.RollbackDetected}: {(r.Success ? "" : r.Output[..Math.Min(1200, r.Output.Length)])}"); }
foreach (var who in new[] { "x", "y" }) { var t = sw.Elapsed; Directory.CreateDirectory(FP(who).ProjectsPath); var r = await SendReceiveHelpers.CloneProject(FP(who), code, hg, new("u", "p")); Log($"clone {who} {(sw.Elapsed - t).TotalSeconds:F1}s ok={r.Success}"); }
Guid[] ids = Read("x", c => c.LangProject.LexDbOA.Entries.Where(e => e.SensesOS.Count >= 1 && e.SensesOS.All(s => s.Gloss.AnalysisDefaultWritingSystem.Text?.Length > 0)).OrderBy(e => e.Guid).Take(12).Select(e => e.Guid).ToArray());
ILexEntry E(LcmCache c, int i) => c.ServiceLocator.GetInstance<ILexEntryRepository>().GetObject(ids[i]); 
// 0 same gloss; 1 x deletes, y edits; 2 x edits, y deletes; 3 different fields; 4 both add a sense
void Edit(string who) => Lcm(who, c => { void G(int i, string v) => E(c, i).SensesOS[0].Gloss.SetAnalysisDefaultWritingSystem(v);
  G(0, who + "-gloss"); if (who == "x") { E(c, 1).Delete(); G(2, "x-gloss"); G(3, "x-gloss"); } else { G(1, "y-gloss"); E(c, 2).Delete(); E(c, 3).Comment.SetAnalysisDefaultWritingSystem("y-comment"); }
  var s = c.ServiceLocator.GetInstance<ILexSenseFactory>().Create(); E(c, 4).SensesOS.Add(s); s.Gloss.SetAnalysisDefaultWritingSystem(who + "-new"); });
Edit("x"); Edit("y");
// FwLite edits same glosses offline
await a.Gloss(ids[5], "a-gloss"); await a.Gloss(ids[6], "a-gloss6"); Lcm("x", c => E(c, 6).SensesOS[0].Gloss.SetAnalysisDefaultWritingSystem("x-gloss6"));
await a.Sync();
if (code == "small") { var t = sw.Elapsed; var r = await SendReceiveHelpers.SendReceive(FP("y"), code + "-frozen", hg, new("u", "p")); Log($"y commit-first {(sw.Elapsed - t).TotalSeconds:F1}s ok={r.Success}"); }
await Sr("x"); await Sr("y"); await Sr("x");
string Show(LcmCache c) => string.Join(" | ", Enumerable.Range(0, 7).Select(i => c.ServiceLocator.GetInstance<ILexEntryRepository>().TryGetObject(ids[i], out var e) ? $"{i}:{string.Join("+", e.SensesOS.Select(s => s.Gloss.AnalysisDefaultWritingSystem.Text is { } t && t.Contains('-') ? t : "orig"))}/{(e.Comment.AnalysisDefaultWritingSystem.Text == "y-comment" ? "c" : "")}" : $"{i}:gone"));
Log("x: " + Read("x", Show)); Log("y: " + Read("y", Show));
await Merge(); await a.Sync(); await Sr("x");
Log("x: " + Read("x", Show)); foreach (var i in new[] { 0, 1, 2, 3, 4, 5, 6 }) Log($"a {i}: " + await a.Show(ids[i]));
// FwLite deletes 7, FLEx x edits 7;  FwLite edits 8, FLEx deletes 8
await a.Delete(ids[7]); await a.Gloss(ids[8], "a-gloss8"); await a.Sync(); Lcm("x", c => { E(c, 7).SensesOS[0].Gloss.SetAnalysisDefaultWritingSystem("x-gloss7"); E(c, 8).Delete(); }); await Sr("x");
await Merge(); await a.Sync(); await Sr("x"); Log($"7 in FLEx={Read("x", c => c.ServiceLocator.GetInstance<ILexEntryRepository>().TryGetObject(ids[7], out _))} FwLite={await a.Show(ids[7])}; 8 in FLEx={Read("x", c => c.ServiceLocator.GetInstance<ILexEntryRepository>().TryGetObject(ids[8], out _))} FwLite={await a.Show(ids[8])}");
await Merge(); await Merge(); Environment.Exit(0);

class HubSr(string url) : ISendReceiveService {
  static readonly SendReceiveHelpers.SendReceiveAuth Auth = new("u", "p");
  public Task<SendReceiveHelpers.LfMergeBridgeResult> SendReceive(FwDataProject p, string? c, string? m = null) => SendReceiveHelpers.SendReceive(p, c, url, Auth, commitMessage: m);
  public Task<SendReceiveHelpers.LfMergeBridgeResult> Clone(FwDataProject p, string? c) => SendReceiveHelpers.CloneProject(p, c, url, Auth);
  public Task<int> PendingCommitCountIncoming(FwDataProject p, string? c) => SendReceiveHelpers.PendingMercurialCommits(p, SendReceiveHelpers.PendingCommitDirection.Incoming, c, url, Auth);
  public Task<int> PendingCommitCountOutgoing(FwDataProject p, string? c) => SendReceiveHelpers.PendingMercurialCommits(p, SendReceiveHelpers.PendingCommitDirection.Outgoing, c, url, Auth);
  public async Task<int> PendingCommitCountBothWays(FwDataProject p, string? c) { var i = await PendingCommitCountIncoming(p, c); var o = await PendingCommitCountOutgoing(p, c); return i < 0 ? i : o < 0 ? o : i + o; }
  public Task CommitFile(string f, string m) => SendReceiveHelpers.CommitFile(f, m); public Task InitRepo(string f) => throw new NotSupportedException(); public Task SwitchBranch(string f, string b, bool c = true, string m = "") => throw new NotSupportedException();
}
class Db(DbContextOptions<Db> o) : LexBoxDbContext(new DbContextOptionsBuilder<LexBoxDbContext>().UseSqlite(o.FindExtension<Microsoft.EntityFrameworkCore.Sqlite.Infrastructure.Internal.SqliteOptionsExtension>()!.Connection!).Options, []) {
  protected override void OnModelCreating(ModelBuilder m) { foreach (var t in typeof(LexBoxDbContext).GetProperties().Where(p => p.PropertyType.IsGenericType && p.Name is not ("Files" or "Projects"))) m.Ignore(t.PropertyType.GetGenericArguments()[0]); m.Entity<Project>(e => { foreach (var p in typeof(Project).GetProperties().Where(p => p.Name is not ("Id" or "Code" or "Name"))) e.Ignore(p.Name); }); new LexData.Entities.MediaFileEntityConfiguration().Configure(m.Entity<MediaFile>()); m.Entity<ServerCommit>(e => { e.Ignore(x => x.ChangeEntities); e.Ignore(x => x.Metadata); e.ComplexProperty(x => x.HybridDateTime); }); } }
class Life : Microsoft.Extensions.Hosting.IHostApplicationLifetime { public CancellationToken ApplicationStarted => default; public CancellationToken ApplicationStopping => default; public CancellationToken ApplicationStopped => default; public void StopApplication() { } }
class Off : MiniLcm.Project.IServerHttpClientProvider { public ValueTask<HttpClient> GetHttpClient() => throw new InvalidOperationException(); public ValueTask<MiniLcm.Project.ConnectionStatus> ConnectionStatus(bool f = false) => new(MiniLcm.Project.ConnectionStatus.NoServer); }
class Client(string work, string name, Guid projectId) {
  readonly HttpClient http = new() { BaseAddress = new("http://127.0.0.1:8770/") }; IServiceProvider s = null!; CrdtMiniLcmApi api = null!;
  public static ServiceProvider Bare(string dir) { Directory.CreateDirectory(dir); var sc = new ServiceCollection(); sc.AddSingleton<IConfiguration>(new ConfigurationBuilder().Build()); sc.AddLogging(b => b.AddConsole().SetMinimumLevel(LogLevel.Error)); sc.AddLcmCrdtClient().AddFwDataBridge(ServiceLifetime.Scoped).AddFwLiteProjectSync(); sc.AddSingleton<MiniLcm.Project.IServerHttpClientProvider, Off>(); sc.Configure<LcmCrdtConfig>(c => c.ProjectPath = dir); sc.Configure<FwDataBridgeConfig>(c => c.ProjectsFolder = dir); return sc.BuildServiceProvider(); }
  public async Task Download() { s = Bare(Path.Combine(work, "lite-" + name)).CreateScope().ServiceProvider; var p = await s.GetRequiredService<CrdtProjectsService>().CreateProject(new("lite", "lite", projectId, new Uri("http://127.0.0.1:8770"), AfterCreate: async (x, _) => await SyncIn(x))); api = (CrdtMiniLcmApi)await s.OpenCrdtProject(p); }
  async Task SyncIn(IServiceProvider x) { var d = await x.GetRequiredService<CurrentProjectService>().GetProjectData(); var r = await x.GetRequiredService<DataModel>().SyncWith(await x.GetRequiredService<CrdtHttpSyncService>().CreateProjectSyncable(d, http)); if (!r.IsSynced) throw new("not synced"); await x.GetRequiredService<SyncRepository>().UpdateSyncDate(DateTimeOffset.UtcNow); }
  public Task Sync() => SyncIn(s);
  public async Task Gloss(Guid id, string v) { var e = (await api.GetEntry(id))!; var after = e.Copy(); var g = after.Senses[0].Gloss; g[g.Values.Keys.First()] = v; foreach (var k in g.Values.Keys.ToArray()) g[k] = v; await api.UpdateEntry(e, after); }
  public Task Delete(Guid id) => api.DeleteEntry(id);
  public async Task<string> Show(Guid id) { var e = await api.GetEntry(id); return e is null ? "gone" : string.Join("+", e.Senses.Select(x => string.Join(",", x.Gloss.Values.Values.Select(v => v.Contains('-') ? v : "orig")))); }
}
