using System.Diagnostics;
using System.Text;
using FwDataMiniLcmBridge.Api;
using FwDataMiniLcmBridge.Tests.Fixtures;
using FwHeadless;
using FwHeadless.Media;
using FwHeadless.Routes;
using FwHeadless.Services;
using LcmCrdt;
using LcmCrdt.MediaServer;
using LexData;
using LexData.Configuration;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using MiniLcm;
using MiniLcm.Media;
using MiniLcm.Models;
using MiniLcm.Project;
using Moq;
using SIL.Harmony;
using SIL.LCModel;
using Xunit.Abstractions;

namespace Testing.Rv265;

public class Rv265Fuzz(ITestOutputHelper output)
{
    static readonly string[] Names = ["photo.jpg", "Photo.JPG", "\u00fcber.jpg", "u\u0308ber.jpg", "photo-1.jpg", "IMG 1.png", "rec.wav"];
    static readonly int Rounds = int.Parse(Environment.GetEnvironmentVariable("RV_ROUNDS") ?? "150");
    static readonly int Seed = int.Parse(Environment.GetEnvironmentVariable("RV_SEED") ?? "1");

    class Http(string url) : IServerHttpClientProvider
    {
        public ConnectionStatus Status = ConnectionStatus.Online;
        readonly HttpClient _c = new() { BaseAddress = new Uri(url) };
        public ValueTask<HttpClient> GetHttpClient() => Status == ConnectionStatus.Online ? ValueTask.FromResult(_c) : throw new HttpRequestException("offline");
        ValueTask<ConnectionStatus> IServerHttpClientProvider.ConnectionStatus(bool f) => ValueTask.FromResult(Status);
    }

    class Client(ServiceProvider root, AsyncServiceScope scope, Http http)
    {
        public Http Http => http;
        public LcmMediaService Media => scope.ServiceProvider.GetRequiredService<LcmMediaService>();
        public ResourceService<LcmFileMetadata> Resources => scope.ServiceProvider.GetRequiredService<ResourceService<LcmFileMetadata>>();
        public DataModel Data => scope.ServiceProvider.GetRequiredService<DataModel>();
        public async Task Stop() { await scope.DisposeAsync(); await root.DisposeAsync(); }
    }

    static async Task<Client> NewClient(string url, string folder, Guid projectId)
    {
        var http = new Http(url);
        var sc = new ServiceCollection();
        sc.AddLcmCrdtClient();
        sc.AddSingleton<IConfiguration>(new ConfigurationBuilder().Build());
        sc.AddLogging(b => b.SetMinimumLevel(LogLevel.None));
        sc.Configure<LcmCrdtConfig>(c => c.ProjectPath = folder);
        sc.RemoveAll<IServerHttpClientProvider>();
        sc.AddSingleton<IServerHttpClientProvider>(http);
        var root = sc.BuildServiceProvider();
        var scope = root.CreateAsyncScope();
        Directory.CreateDirectory(folder);
        var project = await scope.ServiceProvider.GetRequiredService<CrdtProjectsService>()
            .CreateProject(new("p", "p", projectId, DbPath: Path.Combine(folder, "p.sqlite")));
        await scope.ServiceProvider.GetRequiredService<CurrentProjectService>().SetupProjectContext(project);
        return new Client(root, scope, http);
    }

    static async Task<string> Text(Stream s) { using var r = new StreamReader(s); return await r.ReadToEndAsync(); }

    [Fact]
    public async Task Crdt()
    {
        var root = Path.Combine("/var/tmp", "rv265-" + Guid.NewGuid().ToString("N"));
        var projectId = Guid.NewGuid();
        var b = WebApplication.CreateBuilder();
        b.WebHost.UseUrls("http://127.0.0.1:0");
        b.Logging.ClearProviders();
        b.Services.AddOptions<DbConfig>().PostConfigure(c => c.LexBoxConnectionString =
            "Database=rv265;Host=localhost;Port=5433;Username=postgres;Password=972b722e63f549938d07bd8c4ee5086c");
        b.Services.AddLexData(false, useSeeding: false);
        b.Services.PostConfigure<FwHeadlessConfig>(c =>
        {
            c.LexboxUrl = "http://localhost/"; c.LexboxUsername = "a"; c.LexboxPassword = "b";
            c.ProjectStorageRoot = Path.Combine(root, "server"); c.MediaFileAuthority = "localhost";
        });
        b.Services.AddSingleton(Mock.Of<ISendReceiveService>());
        b.Services.AddScoped<MediaFileService>();
        await using var app = b.Build();
        app.MapMediaFileRoutes();
        Directory.CreateDirectory(Path.Combine(root, "server", $"p-{projectId:D}", "fw"));
        await using (var s = app.Services.CreateAsyncScope())
        {
            var db = s.ServiceProvider.GetRequiredService<LexBoxDbContext>();
            await db.Database.EnsureDeletedAsync();
            await db.Database.MigrateAsync();
            db.Projects.Add(new global::LexCore.Entities.Project { Id = projectId, Code = "p", Name = "p", Description = null, LastCommit = null, Organizations = [], Users = [], RetentionPolicy = global::LexCore.Entities.RetentionPolicy.Dev, Type = global::LexCore.Entities.ProjectType.FLEx, IsConfidential = null });
            await db.SaveChangesAsync();
        }
        await app.StartAsync();
        var url = app.Urls.First();

        var rnd = new Random(Seed);
        var stats = new SortedDictionary<string, int>();
        void Hit(string k) => stats[k] = stats.GetValueOrDefault(k) + 1;
        var problems = new List<string>();
        for (var round = 0; round < Rounds; round++)
        {
            var clients = new Client[3];
            for (var i = 0; i < 3; i++) clients[i] = await NewClient(url, Path.Combine(root, $"r{round}-{i}"), projectId);
            foreach (var c in clients) if (rnd.Next(3) > 0) c.Http.Status = ConnectionStatus.Offline;
            var saved = new List<(string, string)>();
            var truth = new Dictionary<Guid, string>();
            var log = new List<string>();
            for (var step = 0; step < 40; step++)
            {
                var ci = rnd.Next(3);
                var c = clients[ci];
                var ids = truth.Keys.ToArray();
                var op = rnd.Next(100);
                if (op < 30)
                {
                    var name = Names[rnd.Next(Names.Length)];
                    var content = rnd.Next(6) == 0 && truth.Count > 0 ? truth.Values.ElementAt(rnd.Next(truth.Count)) : $"content {round}/{step}";
                    if (rnd.Next(5) == 0 && saved.Count > 0) (name, content) = saved[rnd.Next(saved.Count)];
                    saved.Add((name, content));
                    var (r, isNew) = await c.Media.SaveFile(new MemoryStream(Encoding.UTF8.GetBytes(content)), new LcmFileMetadata(name, "image/jpeg"));
                    log.Add($"{ci} save {name}='{content}' -> {r.Id} new={isNew} {Path.GetFileName(r.LocalPath)}");
                    Hit(isNew ? "save new" : "save reuse");
                    if (await c.Data.GetLatest<SIL.Harmony.Resource.RemoteResource<LcmFileMetadata>>(r.Id) is null or { DeletedAt: not null }) problems.Add("deleted id: " + log[^1]);
                    if (isNew) truth[r.Id] = content;
                    else if (truth[r.Id] != content) problems.Add("reused wrong: " + log[^1]);
                }
                else if (op < 45)
                {
                    var local = (await c.Media.AllResources()).Where(r => r.Local && File.Exists(r.LocalPath)).ToArray();
                    if (local.Length == 0) continue;
                    var r = local[rnd.Next(local.Length)];
                    File.Delete(r.LocalPath!); Hit("lose");
                    log.Add($"{ci} lose {r.Id}");
                }
                else if (op < 47)
                {
                    if (Directory.Exists(c.Media.ProjectResourceCachePath)) Directory.Delete(c.Media.ProjectResourceCachePath, true);
                    log.Add($"{ci} lose all"); Hit("lose all");
                }
                else if (op < 57) { c.Http.Status = c.Http.Status == ConnectionStatus.Online ? ConnectionStatus.Offline : ConnectionStatus.Online; }
                else if (op < 65)
                {
                    try { if (await c.Media.UploadPendingResources()) Hit("upload pending"); }
                    catch (IOException) { Hit("upload pending, file gone"); }
                    log.Add($"{ci} upload");
                }
                else if (op < 77)
                {
                    await c.Data.SyncWith(clients[(ci + 1) % 3].Data); log.Add($"{ci} sync"); Hit("sync");
                }
                else if (op < 90)
                {
                    if (ids.Length == 0) continue;
                    var id = ids[rnd.Next(ids.Length)];
                    try
                    {
                        var before = await c.Resources.GetLocalResource(id);
                        var f = await c.Media.GetFileStream(id);
                        Hit(f.Result == ReadFileResult.Success ? before is null ? "download" : "read" : "read: " + f.Result);
                        if (f.Stream is not null && await Text(f.Stream) is var t && t != truth[id]) problems.Add($"round {round} client {ci} {id} read '{t}' not '{truth[id]}'\n" + string.Join("\n", log));
                    }
                    catch (IOException) { Hit("read: gone"); }
                    log.Add($"{ci} get {id}");
                }
                else if (op < 97)
                {
                    var from = clients[(ci + 1) % 3];
                    var (cached, _) = await from.Media.MediaForLocalSync();
                    foreach (var r in cached)
                    {
                        await using var f = File.OpenRead(r.LocalPath!);
                        if (await c.Media.AddLocalCopy(r.Id, f, Path.GetFileName(r.LocalPath!))) Hit("from folder");
                    }
                    log.Add($"{ci} folder");
                }
                else
                {
                    if (ids.Length == 0) continue;
                    var id = ids[rnd.Next(ids.Length)];
                    if (await c.Resources.GetResource(id) is null or { Metadata: null }) continue;
                    await c.Media.DeleteResource(id); log.Add($"{ci} delete {id}"); Hit("delete");
                }
            }
            foreach (var c in clients)
            {
                foreach (var r in await c.Media.AllResources())
                {
                    if (r.LocalPath is null || !File.Exists(r.LocalPath)) { Hit("end: missing"); continue; }
                    Hit("end: good or bad");
                    var t = await File.ReadAllTextAsync(r.LocalPath);
                    if (t != truth[r.Id]) problems.Add($"round {round} {r.Id} has '{t}' not '{truth[r.Id]}'\n" + string.Join("\n", log));
                }
                await c.Stop();
            }
            var http = new HttpClient();
            foreach (var (id, content) in truth)
            {
                var resp = await http.GetAsync($"{url}/api/media/{id}");
                if (!resp.IsSuccessStatusCode) continue;
                Hit("server file");
                if (await resp.Content.ReadAsStringAsync() is var t && t != content) problems.Add($"round {round} SERVER {id} has '{t}' not '{content}'");
            }
            for (var i = 0; i < 3; i++) Directory.Delete(Path.Combine(root, $"r{round}-{i}"), true);
        }
        await app.StopAsync();
        Directory.Delete(root, true);
        output.WriteLine(string.Join("\n", stats.Select(s => $"{s.Key}: {s.Value}")));
        output.WriteLine($"PROBLEMS {problems.Count}");
        if (problems.Count > 0) Assert.Fail(problems.Count + " problems\n" + problems[0]);
    }

    static readonly WritingSystemId Audio = "en-Zxxx-x-audio";

    [Fact]
    public async Task FwData()
    {
        using var fixture = new ProjectLoaderFixture();
        var rnd = new Random(Seed);
        var stats = new SortedDictionary<string, int>();
        void Hit(string k) => stats[k] = stats.GetValueOrDefault(k) + 1;
        var problems = new List<string>();
        for (var round = 0; round < Rounds * 2 / 3; round++)
        {
            var api = fixture.NewProjectApi("rv265", "en", "en");
            foreach (var type in new[] { WritingSystemType.Vernacular, WritingSystemType.Analysis })
                await api.CreateWritingSystem(new WritingSystem { Id = Guid.NewGuid(), WsId = Audio, Name = "A", Abbreviation = "A", Font = "Arial", Type = type });
            var rootDir = api.Cache.LangProject.LinkedFilesRootDir;
            // entry -> its content; and what file was lost, to bring it back at the same path as Send/Receive would
            var truth = new List<(Guid Entry, Func<Entry, string> Uri, string Content, string Path)>();
            var lost = new List<(string Path, string Content)>();
            var log = new List<string>();
            async Task Check(int i)
            {
                var (id, uri, content, path) = truth[i];
                var u = new MediaUri(uri((await api.GetEntry(id))!));
                var f = await api.GetFileStream(u);
                if (f.Stream is null) { Hit("missing"); return; }
                Hit("read");
                if (await Text(f.Stream) is var t && t != content) problems.Add($"round {round} {path} has '{t}' not '{content}'\n" + string.Join("\n", log));
            }
            for (var step = 0; step < 40; step++)
            {
                var op = rnd.Next(100);
                if (op < 45)
                {
                    var audio = rnd.Next(2) == 0;
                    var name = Path.ChangeExtension(Names[rnd.Next(Names.Length)], audio ? ".wav" : ".jpg");
                    var content = rnd.Next(6) == 0 && truth.Count > 0 ? truth[rnd.Next(truth.Count)].Content : $"content {round}/{step}";
                    var up = await api.SaveFile(new MemoryStream(Encoding.UTF8.GetBytes(content)), new LcmFileMetadata(name, audio ? "audio/wav" : "image/jpeg"));
                    if (up.MediaUri is null) { problems.Add("save failed " + up.ErrorMessage); continue; }
                    var uri = up.MediaUri.Value;
                    var stored = ((FileStream)(await api.GetFileStream(uri)).Stream!); var path = stored.Name; stored.Dispose();
                    log.Add($"save {name}='{content}' -> {path[rootDir.Length..]}");
                    Hit("save");
                    var entry = new Entry { LexemeForm = { ["en"] = "x" }, Senses = [new Sense { Gloss = { ["en"] = "g" } }] };
                    Func<Entry, string> get;
                    if (!audio) { entry.Senses[0].Pictures = [new Picture { MediaUri = uri }]; get = e => e.Senses[0].Pictures[0].MediaUri.ToString(); }
                    else switch (rnd.Next(4))
                    {
                        case 0: entry.LexemeForm[Audio] = uri.ToString(); get = e => e.LexemeForm[Audio]; break;
                        case 1: entry.CitationForm[Audio] = uri.ToString(); get = e => e.CitationForm[Audio]; break;
                        case 2: entry.Senses[0].Gloss[Audio] = uri.ToString(); get = e => e.Senses[0].Gloss[Audio]; break;
                        default: entry.Senses[0].Definition[Audio] = new RichString(uri.ToString(), Audio); get = e => e.Senses[0].Definition[Audio].GetPlainText(); break;
                    }
                    var id = (await api.CreateEntry(entry)).Id;
                    truth.Add((id, get, content, path));
                    await Check(truth.Count - 1);
                }
                else if (op < 65)
                {
                    var there = truth.Where(t => File.Exists(t.Path)).ToArray();
                    if (there.Length == 0) continue;
                    var t = there[rnd.Next(there.Length)];
                    lost.Add((t.Path, t.Content)); File.Delete(t.Path); log.Add("lose " + t.Path[rootDir.Length..]); Hit("lose");
                }
                else if (op < 80 && lost.Count > 0)
                {
                    var i = rnd.Next(lost.Count);
                    var (path, content) = lost[i]; lost.RemoveAt(i);
                    if (File.Exists(path) || LocalMediaFiles.ExistingSpelling(path) is not null)
                    {
                        if (await File.ReadAllTextAsync(path) != content) problems.Add($"round {round} {path} taken when it arrives\n" + string.Join("\n", log));
                    }
                    else { await File.WriteAllTextAsync(path, content); Hit("arrive"); log.Add("arrive " + path[rootDir.Length..]); }
                }
                else if (truth.Count > 0) await Check(rnd.Next(truth.Count));
            }
            for (var i = 0; i < truth.Count; i++) await Check(i);
            var folder = api.Cache.ProjectId.ProjectFolder;
            api.Dispose();
            Directory.Delete(folder, true);
        }
        output.WriteLine(string.Join("\n", stats.Select(s => $"{s.Key}: {s.Value}")));
        output.WriteLine($"PROBLEMS {problems.Count}");
        if (problems.Count > 0) Assert.Fail(problems.Count + " problems\n" + problems[0]);
    }

    [Fact]
    public async Task Perf()
    {
        Directory.CreateDirectory("/var/tmp/rvperf");
        await using var sp = new ServiceCollection().AddTestFwDataBridge(false).Configure<FwDataMiniLcmBridge.FwDataBridgeConfig>(c => c.ProjectsFolder = "/var/tmp/rvperf").BuildServiceProvider();
        var factory = sp.GetRequiredService<FwDataMiniLcmBridge.FwDataFactory>();
        var project = new FwDataMiniLcmBridge.FwDataProject("perf" + Guid.NewGuid().ToString("N"), "/var/tmp/rvperf");
        sp.GetRequiredService<FwDataMiniLcmBridge.LcmUtils.IProjectLoader>().NewProject(project, "en", "en").Dispose();
        var sw = Stopwatch.StartNew();
        async Task<FwDataMiniLcmApi> Open() { var a = factory.GetFwDataMiniLcmApi(project, false); await Task.CompletedTask; return a; }
        var api = await Open();
        foreach (var type in new[] { WritingSystemType.Vernacular, WritingSystemType.Analysis })
            await api.CreateWritingSystem(new WritingSystem { Id = Guid.NewGuid(), WsId = Audio, Name = "A", Abbreviation = "A", Font = "Arial", Type = type });
        var vern = api.Cache.WritingSystemFactory.GetWsFromStr(Audio.Code);
        var picDir = Path.Combine(api.Cache.LangProject.LinkedFilesRootDir, "Pictures"); Directory.CreateDirectory(picDir);
        SIL.LCModel.Infrastructure.NonUndoableUnitOfWorkHelper.Do(api.Cache.ActionHandlerAccessor, () =>
        {
            var sl = api.Cache.ServiceLocator;
            for (var i = 0; i < 25000; i++)
            {
                var e = sl.GetInstance<ILexEntryFactory>().Create();
                e.LexemeFormOA = sl.GetInstance<IMoStemAllomorphFactory>().Create();
                e.LexemeFormOA.Form.set_String(vern, $"rec{i}.wav");
                e.CitationForm.set_String(vern, $"cit{i}.wav");
                var s1 = sl.GetInstance<ILexSenseFactory>().Create(); e.SensesOS.Add(s1);
                s1.Gloss.set_String(vern, $"gloss{i}.wav");
                var x = sl.GetInstance<ILexExampleSentenceFactory>().Create(); s1.ExamplesOS.Add(x);
                x.Example.set_String(vern, $"ex{i}.wav");
            }
        });
        api.Save(); 
        output.WriteLine($"made in {sw.Elapsed}");
        await factory.CloseProjectAsync(project);
        GC.Collect();
        api = await Open();
        for (var i = 0; i < 12; i++)
        {
            sw.Restart();
            var r = await api.SaveFile(new MemoryStream(Encoding.UTF8.GetBytes("n" + i)), new LcmFileMetadata("rec1.wav", "audio/wav"));
            if (i < 4 || i == 11) output.WriteLine($"save {i}: {sw.ElapsedMilliseconds} ms {r.Result} {r.ErrorMessage}");
        }
        // somebody types while files are saved
        var stop = false; var errors = new List<string>(); var edits = 0;
        var typing = Task.Run(async () =>
        {
            while (!Volatile.Read(ref stop))
            {
                var e = await api.CreateEntry(new Entry { LexemeForm = { ["en"] = "w" + edits }, Senses = [new Sense { Gloss = { ["en"] = "g" } }] });
                if (edits++ % 3 == 0) await api.DeleteEntry(e.Id);
            }
        });
        for (var i = 0; i < 60; i++)
        {
            var r = await Task.Run(() => api.SaveFile(new MemoryStream(Encoding.UTF8.GetBytes("m" + i)), new LcmFileMetadata("rec2.wav", "audio/wav")));
            if (r.MediaUri is null) errors.Add(r.ErrorMessage ?? "?");
        }
        Volatile.Write(ref stop, true);
        try { await typing; } catch (Exception e) { errors.Add("typing: " + e); }
        output.WriteLine($"edits {edits}, errors {errors.Count}: {string.Join(" | ", errors.Distinct().Take(4))}");
        await factory.CloseProjectAsync(project);
        Directory.Delete("/var/tmp/rvperf", true);
        Assert.Empty(errors);
    }
}
