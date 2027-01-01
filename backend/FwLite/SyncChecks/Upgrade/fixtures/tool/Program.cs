using FwDataMiniLcmBridge;
using FwDataMiniLcmBridge.Api;
using FwDataMiniLcmBridge.Media;
using FwLiteProjectSync;
using LcmCrdt;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using MiniLcm;
using MiniLcm.Media;
using MiniLcm.Models;
using MiniLcm.Project;

// <command> <root> <name>
// root/fw/<name>/<name>.fwdata, root/fw/<name>_snapshot.json and root/crdt/<name>.sqlite, as FwHeadless lays them out.
var (command, root, name) = (args[0], Path.GetFullPath(args[1]), args[2]);
Directory.CreateDirectory(Path.Combine(root, "crdt"));

var services = new ServiceCollection();
services.AddSingleton<IConfiguration>(new ConfigurationBuilder().Build());
services.AddLogging(b => b.AddSimpleConsole(o => o.SingleLine = true).SetMinimumLevel(LogLevel.Warning).AddFilter("Microsoft.EntityFrameworkCore", LogLevel.Error));
services.AddLcmCrdtClientCore().AddFwDataBridge(ServiceLifetime.Scoped).AddFwLiteProjectSync();
services.AddSingleton<IServerHttpClientProvider, Offline>();
services.AddScoped<IMediaAdapter, MovableMediaAdapter>();
services.Configure<FwDataBridgeConfig>(c => c.ProjectsFolder = Path.Combine(root, "fw"));
services.Configure<LcmCrdtConfig>(c => c.ProjectPath = Path.Combine(root, "crdt"));
await using var provider = services.BuildServiceProvider();
await using var scope = provider.CreateAsyncScope();
var s = scope.ServiceProvider;

var project = new FwDataProject(name, Path.Combine(root, "fw"));
var fwdata = s.GetRequiredService<FwDataFactory>().GetFwDataMiniLcmApi(project, false);
var projects = s.GetRequiredService<CrdtProjectsService>();
var sync = s.GetRequiredService<CrdtFwdataProjectSyncService>();

switch (command)
{
    case "make":
    {
        var crdt = await s.OpenCrdtProject(await projects.CreateProject(new(name, name, FwProjectId: fwdata.ProjectId)));
        await Sync("import", crdt);
        await Sync("sync", crdt);
        break;
    }
    case "edit":
        await EditInFwLite(await s.OpenCrdtProject(projects.GetProject(name)!));
        break;
    case "sync":
    {
        var crdt = await s.OpenCrdtProject(projects.GetProject(name)!);
        await Sync(args.ElementAtOrDefault(3) ?? "sync", crdt);
        break;
    }
    case "save": // control: what opening and saving alone changes in the .fwdata
        fwdata.Save();
        break;
#if TODAY
    case "trim":
        Trim.Run(fwdata);
        break;
    case "sync-1912": // proves a fixture can fail: brings #1912 back by diffing against FLEx instead of the stored snapshot
    {
        var crdt = await s.OpenCrdtProject(projects.GetProject(name)!);
        var result = await sync.Sync(crdt, fwdata, await fwdata.TakeProjectSnapshot());
        Console.WriteLine($"sync with #1912: changes to FW Lite {result.CrdtChanges}, to FLEx {result.FwdataChanges}");
        break;
    }
    case "dryrun":
    {
        var crdt = await s.OpenCrdtProject(projects.GetProject(name)!);
        var snapshot = await s.GetRequiredService<ProjectSnapshotService>().GetProjectSnapshot(project);
        var result = await sync.SyncDryRun(crdt, fwdata, snapshot!);
        void Report(string side, IEnumerable<string> methods) => Console.WriteLine($"dry run {side}: " +
            string.Join(", ", methods.GroupBy(m => m).Select(g => $"{g.Key} x{g.Count()}")));
        Report("to FW Lite", result.CrdtDryRunRecords.Select(r => r.Method));
        Report("to FLEx", result.FwDataDryRunRecords.Select(r => r.Method));
        if (args.Length > 3)
            File.WriteAllLines(args[3], [
                ..result.CrdtDryRunRecords.Select(r => $"FW Lite\t{r.Method}\t{r.Description}"),
                ..result.FwDataDryRunRecords.Select(r => $"FLEx\t{r.Method}\t{r.Description}")]);
        break;
    }
#endif
    default: throw new ArgumentException(command);
}

async Task Sync(string label, IMiniLcmApi crdt)
{
#if SNAPSHOT_SERVICE
    var snapshots = s.GetRequiredService<ProjectSnapshotService>();
    var snapshot = await snapshots.GetProjectSnapshot(project);
    var result = snapshot is null ? await sync.Import(crdt, fwdata) : await sync.Sync(crdt, fwdata, snapshot);
    await snapshots.RegenerateProjectSnapshot(crdt, project, false);
#else
    var result = await sync.Sync(crdt, fwdata);
#endif
    Console.WriteLine($"{label}: changes to FW Lite {result.CrdtChanges}, to FLEx {result.FwdataChanges}");
}

// The edits a user made in the old FW Lite after its last sync: one note, one translation, one new entry.
async Task EditInFwLite(IMiniLcmApi crdt)
{
    var entries = await crdt.GetAllEntries().ToArrayAsync();
    var target = entries.Where(e => e.Senses.SelectMany(x => x.ExampleSentences).Any(HasTranslation)).MinBy(e => e.Id)!;

    var noted = target.Copy();
    noted.Note["en"] = new RichString("pending note from old FW Lite", "en");
    await crdt.UpdateEntry(target, noted);

    var sense = target.Senses.First(x => x.ExampleSentences.Any(HasTranslation));
    var example = sense.ExampleSentences.First(HasTranslation);
#if TRANSLATION_LIST
    var translation = example.Translations.First();
    var newText = translation.Text.Copy();
    newText["en"] = new RichString("pending translation from old FW Lite", "en");
    var edited = example.Copy();
    edited.Translations[0].Text = newText;
    await crdt.UpdateExampleSentence(target.Id, sense.Id, example, edited);
#else
    var edited = example.Copy();
    edited.Translation["en"] = new RichString("pending translation from old FW Lite", "en");
    await crdt.UpdateExampleSentence(target.Id, sense.Id, example, edited);
#endif

    var vernacular = (await crdt.GetWritingSystems()).Vernacular[0].WsId;
    var created = await crdt.CreateEntry(new Entry
    {
        Id = new Guid("5a5a5a5a-0000-4000-8000-000000000001"),
        LexemeForm = { [vernacular] = "pendingentry" },
        Senses =
        [
            new Sense
            {
                Id = new Guid("5a5a5a5a-0000-4000-8000-000000000002"),
                Gloss = { ["en"] = "pending gloss" },
                ExampleSentences =
                [
                    new ExampleSentence
                    {
                        Id = new Guid("5a5a5a5a-0000-4000-8000-000000000003"),
                        Sentence = { [vernacular] = new RichString("pending example", vernacular) },
                    }
                ]
            }
        ]
    });
    Console.WriteLine($"edited entry {target.Id} example {example.Id}, created {created.Id}");
}

static bool HasTranslation(ExampleSentence example) =>
#if TRANSLATION_LIST
    example.Translations.Count > 0;
#else
    example.Translation.Count > 0;
#endif

// The product's local adapter hashes the absolute path, so a fixture opened in another folder would look as if every
// picture had changed. FwHeadless gets stable ids from the lexbox database; hashing the relative path stands in for that.
class MovableMediaAdapter : IMediaAdapter
{
    static Guid Id(string relativePath) => new(System.Security.Cryptography.MD5.HashData(System.Text.Encoding.UTF8.GetBytes(relativePath)));
    static string Root(SIL.LCModel.LcmCache cache) => cache.LangProject.LinkedFilesRootDir;

    public MediaUri MediaUriFromPath(string path, SIL.LCModel.LcmCache cache) =>
        File.Exists(path) ? new MediaUri(Id(Path.GetRelativePath(Root(cache), path)), "localhost") : MediaUri.NotFound;

    public string? PathFromMediaUri(MediaUri mediaUri, SIL.LCModel.LcmCache cache) =>
        Directory.EnumerateFiles(Root(cache), "*", SearchOption.AllDirectories)
            .FirstOrDefault(f => Id(Path.GetRelativePath(Root(cache), f)) == mediaUri.FileId);
}

class Offline : IServerHttpClientProvider
{
    public ValueTask<HttpClient> GetHttpClient() => throw new InvalidOperationException("offline");
    public ValueTask<ConnectionStatus> ConnectionStatus(bool forceRefresh = false) => new(MiniLcm.Project.ConnectionStatus.NoServer);
}
