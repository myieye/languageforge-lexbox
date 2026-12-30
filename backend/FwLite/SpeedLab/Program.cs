#pragma warning disable
using System.Diagnostics;
using System.Text;
using System.Text.Json;
using FwDataMiniLcmBridge;
using FwDataMiniLcmBridge.Api;
using FwDataMiniLcmBridge.LcmUtils;
using FwLiteProjectSync;
using LcmCrdt;
using LcmCrdt.Changes;
using LcmCrdt.Changes.Comments;
using LcmCrdt.MediaServer;
using LcmCrdt.RemoteSync;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MiniLcm;
using MiniLcm.Filtering;
using MiniLcm.Models;
using MiniLcm.Project;
using Moq;
using SIL.Harmony;
using SIL.Harmony.Changes;
using SIL.Harmony.Config;
using SIL.Harmony.Core;

namespace SpeedLab;

/// <summary>
/// Compares two builds on the same data, see lab-notes/speed. Arguments: a folder with fw/ and crdt.sqlite, then phases.
/// Every measurement is one JSON line on stdout: {op, ms, n, min, max}. SQL=1 prints each statement with its time instead.
/// </summary>
internal static class Program
{
    private static string _dir = "";
    private static Random _r = new(1);
    private static int Env(string name, int other) => int.TryParse(Environment.GetEnvironmentVariable(name), out var v) ? v : other;
    private static readonly int Words = Env("WORDS", 20000), Edits = Env("EDITS", 40000), Repeat = Env("N", 9);
    private static readonly bool Sql = Env("SQL", 0) == 1;
    private static readonly string? Only = Environment.GetEnvironmentVariable("ONLY");
    private static bool _printSql;

    private static async Task<int> Main(string[] args)
    {
        _dir = Path.GetFullPath(args[0]);
        if (Sql) SqlTrace.Start(() => _printSql);
        await using var services = Services();
        foreach (var phase in args.Skip(1))
        {
            GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect();
            try { File.WriteAllText("/proc/self/clear_refs", "5"); } catch { }
            var watch = Stopwatch.StartNew();
            await using var scope = services.CreateAsyncScope();
            var s = scope.ServiceProvider;
            switch (phase)
            {
                case "make": await Make(s); break;
                case "import": await Sync(s, "import"); break;
                case "history": await History(s, Edits, 2, "history"); break;
                case "remote": await WriteRemote(s); break;
                case "upgrade": await Open(s); break;
                case "vacuum": { await using var db = new SqliteConnection($"Data Source={Db}"); db.Open(); var c = db.CreateCommand(); c.CommandText = "PRAGMA wal_checkpoint(TRUNCATE)"; c.ExecuteNonQuery(); break; }
                case "open": await MeasureOpen(services); break;
                case "read": await Read(s); break;
                case "edit": await Edit(s); break;
                case "sync-new": await Remote(s, "remote-new.json"); break;
                case "sync-late": await Remote(s, "remote-late.json"); break;
                case "fwsync": await Sync(s, "fwsync"); break;
                case "fwedits": await FwEdits(s); break;
#if OURS
                case "extra": await Extra(s); break;
                case "reviewall": await ReviewAll(s); break;
#endif
                case "counts": await Counts(); break;
                default: throw new NotSupportedException(phase);
            }
            Print(new { op = "phase:" + phase, ms = Math.Round(watch.Elapsed.TotalMilliseconds, 1), peakMb = Status("VmHWM"), rssMb = Status("VmRSS"), gcMb = GC.GetTotalMemory(true) >> 20, dbMb = File.Exists(Db) ? new FileInfo(Db).Length >> 20 : 0 });
        }
        return 0;
    }

    private static string Db => Path.Join(_dir, "crdt.sqlite");
    private static FwDataProject Fw => new("fw", Path.Join(_dir));
    private static void Print(object o) => Console.WriteLine(JsonSerializer.Serialize(o));
    private static long Status(string key) => long.Parse(File.ReadLines("/proc/self/status").First(l => l.StartsWith(key + ":")).Split(' ', StringSplitOptions.RemoveEmptyEntries)[^2]) / 1024;

    private static ServiceProvider Services()
    {
        var services = new ServiceCollection();
        services.AddSingleton<IConfiguration>(new ConfigurationManager());
        services.AddLogging(b => b.AddSimpleConsole().SetMinimumLevel(LogLevel.Error));
        services.AddFwDataBridge();
        services.AddLcmCrdtClient();
        services.AddFwLiteProjectSync();
        services.AddSingleton(new Mock<IServerHttpClientProvider>().Object);
        services.Configure<FwDataBridgeConfig>(c => { c.ProjectsFolder = _dir; c.TemplatesFolder = Environment.GetEnvironmentVariable("TEMPLATES") ?? c.TemplatesFolder; });
        services.Configure<LcmCrdtConfig>(c => { c.ProjectPath = _dir; c.EnableProjectDataFileCache = false; c.ThrowOnModelVersionReconcileFailure = true; });
        return services.BuildServiceProvider();
    }

    private static async Task<CrdtMiniLcmApi> Open(IServiceProvider s) => (CrdtMiniLcmApi)await s.OpenCrdtProject(new CrdtProject("crdt", Db));

    // ---------------------------------------------------------------- measuring

    private static async Task Measure(string op, Func<int, Task> action, int? repeat = null, bool warm = true)
    {
        if (Only is not null && !op.Contains(Only)) return;
        var times = new List<double>(); var cpu = new List<double>();
        using var process = Process.GetCurrentProcess();
        double Cpu() { process.Refresh(); return process.TotalProcessorTime.TotalMilliseconds; }
        var n = repeat ?? Repeat;
        try
        {
            var first = Stopwatch.StartNew();
            if (warm) await action(-1);
            if (first.Elapsed.TotalSeconds > 8) n = 1;
            var all = Stopwatch.StartNew();
            for (var i = 0; i < (Sql ? 1 : n) && all.Elapsed.TotalSeconds < 8; i++)
            {
                if (Sql) { Console.WriteLine($"##### {op}"); _printSql = true; }
                var before = Cpu(); var start = Stopwatch.GetTimestamp();
                await action(i);
                times.Add(Stopwatch.GetElapsedTime(start).TotalMilliseconds);
                cpu.Add(Cpu() - before);
                _printSql = false;
            }
        }
        catch (Exception e) { _printSql = false; Print(new { op, error = e.GetType().Name + " " + e.Message[..Math.Min(e.Message.Length, 200)] }); return; }
        times.Sort(); cpu.Sort();
        Print(new { op, ms = Math.Round(times[times.Count / 2], 2), n, min = Math.Round(times[0], 2), max = Math.Round(times[^1], 2), cpu = Math.Round(cpu[cpu.Count / 2], 2), cpuMin = Math.Round(cpu[0], 2) });
    }

    private static async Task Consume<T>(Task<T> items) => await items;
    private static async Task Consume<T>(IAsyncEnumerable<T> items) => await Count(items);
    private static async Task<int> Count<T>(IAsyncEnumerable<T> items) { var n = 0; await foreach (var _ in items) n++; return n; }

    private static async Task MeasureOpen(IServiceProvider services)
    {
        await Measure("open: the first in the process", async _ =>
        {
            await using var scope = services.CreateAsyncScope();
            var api = await Open(scope.ServiceProvider); await api.GetWritingSystems(); await Count(api.GetEntries(new QueryOptions(Count: 50)));
        }, 1, warm: false);
        await Measure("open: again", async _ =>
        {
            await using var scope = services.CreateAsyncScope();
            await Open(scope.ServiceProvider);
        });
    }

    private static readonly string Morph = "(" + string.Join('|', "BoundRoot BoundStem Particle Phrase DiscontiguousPhrase Root Stem Unknown".Split(' ').Select(m => "MorphType=" + m)) + ")";

    private static async Task Read(IServiceProvider s)
    {
        var api = await Open(s);
        var total = await api.CountEntries();
        QueryOptions Page(int offset = 0, string? filter = null, SortField sort = SortField.Headword, bool diacritics = false) =>
            new(new SortOptions(sort), null, 50, offset, filter is null ? null : new EntryFilter { GridifyFilter = filter }, diacritics);
        FilterQueryOptions OnlyFilter(string filter) => new(null, new EntryFilter { GridifyFilter = filter });

        await Measure("list: first 50 words", _ => Count(api.GetEntries(Page())));
        await Measure("list: first 50 words, default filter of Lite", _ => Count(api.GetEntries(Page(0, Morph))));
        await Measure("list: count, default filter of Lite", _ => api.CountEntries(null, OnlyFilter(Morph)));
        await Measure("list: count", _ => api.CountEntries());
        await Measure("scroll: 50 words in the middle", i => Count(api.GetEntries(Page(total / 2 + i * 50))));
        await Measure("scroll: the last 50 words", _ => Count(api.GetEntries(Page(total - 50))));
        var some = await api.GetEntries(new QueryOptions(Count: 100, Offset: total / 2)).ToArrayAsync();
        await Measure("list: place of a word", i => api.GetEntryIndex(some[i + 1].Id));

        foreach (var (name, text) in new[] { ("one letter", "b"), ("two letters", "mb"), ("three letters", "mbo"), ("part of a word", "bakem"), ("nothing found", "zzqx") })
        {
            await Measure($"search: {name}, best match", _ => Count(api.SearchEntries(text, Page(sort: SortField.SearchRelevance))));
            await Measure($"search: {name}, count", _ => api.CountEntries(text));
        }
        await Measure("search: three letters, by headword", _ => Count(api.SearchEntries("mbo", Page())));
        await Measure("search: three letters, accents matter", _ => Count(api.SearchEntries("mbo", Page(sort: SortField.SearchRelevance, diacritics: true))));

        var pos = (await api.GetPartsOfSpeech().ToArrayAsync())[0].Id;
        var domain = some.SelectMany(e => e.Senses).SelectMany(x => x.SemanticDomains).First();
        var publication = (await api.GetPublications().ToArrayAsync())[0].Id;
        foreach (var (name, filter) in new[]
                 {
                     ("no domain", "Senses.SemanticDomains=null"), ("no part of speech", "Senses.PartOfSpeechId="), ("no publication", "PublishIn=null"),
                     ("no meaning", "Senses=null"), ("no example", "Senses.ExampleSentences=null"), ("no picture", "Senses.Pictures=null"),
                     ("no translation", "Senses.ExampleSentences.Translations=null"),
                     ("domain", $"Senses.SemanticDomains.Code={domain.Code}"), ("domain and below", $"Senses.SemanticDomains.Code^{domain.Code[..1]}"),
                     ("part of speech", $"Senses.PartOfSpeechId={pos}"), ("publication", $"PublishIn.Id={publication}"),
                     ("comments", "CommentThreads!=null"), ("unread comments", "UnreadComments!=null"), ("open comments", "OpenCommentThreads!=null"),
                     ("lexeme form contains", "(LexemeForm[sw]#di*mbo)"), ("gloss contains", "(senses.gloss[en]#di*ngu)"), ("gloss equals", "(senses.gloss[en]=kemi)"), ("lexeme form starts with", "(LexemeForm[sw]#di^mbo)"),
                     ("task: no gloss", "Senses=null|Senses.Gloss[en]="), ("task: no example sentence", "Senses.ExampleSentences=null|Senses.ExampleSentences.Sentence[sw]="),
                 })
        {
            await Measure($"filter: {name}, 50 words", _ => Count(api.GetEntries(Page(0, filter))));
            await Measure($"filter: {name}, count", _ => api.CountEntries(null, OnlyFilter(filter)));
        }

        var linked = (await api.GetEntries(new QueryOptions(Count: 2000)).ToArrayAsync()).Where(e => e.Components.Count + e.ComplexForms.Count > 0).Take(50).ToArray();
        await Measure("word: open", i => api.GetEntry(some[i + 1].Id));
        await Measure("word: open one with links", i => api.GetEntry(linked[i + 1].Id));
        await Measure("word: its comments", i => Count(api.GetCommentThreads(SubjectType.Entry, some[i + 1].Id, true)));
        await Measure("lists: all domains", _ => Count(api.GetSemanticDomains()));
        await Measure("comments: count of unread", _ => api.CountUnreadComments());
        var history = s.GetRequiredService<HistoryService>();
        await Measure("history: of one word", i => Consume(history.GetHistory(some[i + 1].Id)));
        await Measure("export: all words", _ => Count(api.GetAllEntries()), 1, warm: false);

#if OURS
        await Measure("ours: letters", _ => api.GetEntryLetters());
        await Measure("ours: letters, default filter of Lite", _ => api.GetEntryLetters(null, new IndexQueryOptions(null, null, new EntryFilter { GridifyFilter = Morph })));
        await Measure("ours: by gloss, first 50", _ => Count(api.GetGlossRows(null, new GlossRowOptions("en", 50))));
        await Measure("ours: by gloss, middle 50", _ => Count(api.GetGlossRows(null, new GlossRowOptions("en", 50, total / 2))));
        await Measure("ours: by gloss, count", _ => api.CountGlossRows(null, new GlossRowOptions("en")));
        await Measure("ours: by gloss, letters", _ => api.GetGlossLetters(null, new GlossRowOptions("en")));
        await Measure("ours: morph type counts", _ => CountMorphTypes(api));
        foreach (var fields in new[] { ExtraSearchFields.All, ExtraSearchFields.AllOnly })
        {
            await Measure($"ours: search {fields}, 50 words", _ => Count(api.SearchEntries("mbo", Page(sort: SortField.SearchRelevance) with { SearchFields = fields })));
            await Measure($"ours: search {fields}, count", _ => api.CountEntries("mbo", new FilterQueryOptions { SearchFields = fields, CountLimit = 101 }));
        }
        await Measure("ours: word with its review", i => api.GetEntryWithReview(some[i + 1].Id));
        await Measure("ours: reviews of 50 words", _ => api.GetEntryReviews([.. some.Take(50).Select(e => e.Id)]));
        await Measure("ours: any review marks", _ => api.HasReviewMarks());
        await Measure("ours: needs review, 50 words", _ => Count(api.GetEntries(Page() with { NeedsReview = true })));
        await Measure("ours: reversal entries of a sense", i => Count(api.GetReversalEntriesForSense(some.First(e => e.Senses.Count > 0).Senses[0].Id)));
        await Measure("ours: reversal indexes", _ => api.GetReversalIndexes());
        await Measure("ours: reversal index, ids", _ => api.FindReversalEntries("en"));
        await Measure("ours: reversal index, search", _ => api.FindReversalEntries("en", "mbo"));
        foreach (var field in await api.GetCustomFieldDefinitions().ToArrayAsync())
        {
            var path = field.Class == CustomFieldClass.Entry ? "CustomFields" : "Senses.CustomFields";
            await Measure($"ours: filter custom field {field.Name} empty", _ => Count(api.GetEntries(Page(0, $"{path}[{field.Id}]="))));
            await Measure($"ours: filter custom field {field.Name} contains", _ => Count(api.GetEntries(Page(0, $"({path}[{field.Id}]#di*mbo)"))));
        }
#endif
    }

#if OURS
    private static async Task CountMorphTypes(CrdtMiniLcmApi api)
    {
        var types = await api.GetMorphTypes().ToArrayAsync();
        await api.CountEntriesByMorphType();
    }
#endif

    private static async Task Edit(IServiceProvider s)
    {
        var api = await Open(s);
        var total = await api.CountEntries();
        var words = (await api.GetEntries(new QueryOptions(Count: 600, Offset: total / 3)).ToArrayAsync()).Where(e => e.Senses.Count > 0).ToArray();
        await Measure("edit: a gloss", async i =>
        {
            var e = words[i + 1]; var after = e.Senses[0].Copy(); after.Gloss["en"] = "edited " + i;
            await api.UpdateSense(e.Id, e.Senses[0], after);
        });
        await Measure("edit: a note of the word", async i =>
        {
            var e = words[i + 21]; var after = e.Copy(); after.Note["en"] = new RichString("noted " + i, "en");
            await api.UpdateEntry(e, after);
        });
        await Measure("edit: rename a word", async i =>
        {
            var e = words[i + 41]; var after = e.Copy(); after.LexemeForm["sw"] = "renamed" + i;
            await api.UpdateEntry(e, after);
        });
        var linked = (await api.GetEntries(new QueryOptions(Count: 3000, Offset: 2000)).ToArrayAsync()).Where(e => e.ComplexForms.Count > 0).Take(50).ToArray();
        await Measure("edit: rename a word with links", async i =>
        {
            var e = linked[i + 1]; var after = e.Copy(); after.CitationForm["sw"] = "relinked" + i;
            await api.UpdateEntry(e, after);
        });
        await Measure("edit: new word", async i => await api.CreateEntry(new Entry { Id = Guid.NewGuid(), LexemeForm = { ["sw"] = "brandnew" + i }, Senses = [new Sense { Id = Guid.NewGuid(), Gloss = { ["en"] = "new" } }] }));
        await Measure("edit: new word with a homograph", async i => await api.CreateEntry(new Entry { Id = Guid.NewGuid(), LexemeForm = { ["sw"] = words[i + 61].LexemeForm["sw"] }, Senses = [new Sense { Id = Guid.NewGuid(), Gloss = { ["en"] = "new" } }] }));
        await Measure("edit: new meaning", async i => await api.CreateSense(words[i + 81].Id, new Sense { Id = Guid.NewGuid(), Gloss = { ["en"] = "new" } }));
        await Measure("edit: new example", async i => await api.CreateExampleSentence(words[i + 81].Id, words[i + 81].Senses[0].Id, new ExampleSentence { Id = Guid.NewGuid(), Sentence = { ["sw"] = new RichString("mbo", "sw") } }));
        var domain = (await api.GetSemanticDomains().ToArrayAsync())[500];
        await Measure("edit: a domain", i => api.AddSemanticDomainToSense(words[i + 101].Senses[0].Id, domain));
        await Measure("edit: a component link", async i => await api.CreateComplexFormComponent(ComplexFormComponent.FromEntries(words[i + 121], words[i + 221])));
        await Measure("edit: delete a meaning", i => api.DeleteSense(words[i + 141].Id, words[i + 141].Senses[0].Id));
        await Measure("edit: delete a word", i => api.DeleteEntry(words[i + 161].Id));
        await s.GetRequiredService<CurrentProjectService>().UpdateLastUser("person", "person-1");
        await Measure("edit: a comment", async i => await api.CreateCommentThread(
            new CommentThread { Id = Guid.NewGuid(), SubjectType = SubjectType.Entry, SubjectId = words[i + 181].Id }, new UserComment { Id = Guid.NewGuid(), Text = "hello" }));
        var pos = (await api.GetPartsOfSpeech().ToArrayAsync());
        await Measure("edit: rename a part of speech", async i => { var p = pos[2]; await api.UpdatePartOfSpeech(p.Id, new UpdateObjectInput<PartOfSpeech>().Set(x => x.Name["en"], "renamed")); }, 1, warm: false);
        await Measure("edit: delete a part of speech", i => api.DeletePartOfSpeech(pos[3].Id), 1, warm: false);
#if OURS
        await Measure("ours: a variant link", async i => await api.CreateVariant(Variant.FromEntries(words[i + 321], words[i + 421])));
        await Measure("ours: an edit, then the list of what needs review", async i =>
        {
            var e = words[i + 261]; var after = e.Senses[0].Copy(); after.Gloss["en"] = "again " + i;
            await api.UpdateSense(e.Id, e.Senses[0], after);
            await api.CountEntries(null, new FilterQueryOptions(NeedsReview: true));
        });
        await Measure("ours: mark reviewed", async i => { var r = await api.GetEntryWithReview(words[i + 201].Id); await api.MarkReviewed([new CheckedEntry(words[i + 201].Id, r!.Review.Seen)]); });
#endif
    }

    // ---------------------------------------------------------------- making the project

    private static readonly string[] Syllables = "ba be bi ke ki ko ku mi ma mu to ta ti nu na ni la lu li si sa su wo wa ha he hi ndi nda mbo mba ngu nga sha shi re ra ru pi pa po chi cha fu fa ja ji ya yo zi za do da du ge go".Split(' ');
    private static string Word(int min = 2, int max = 5) => string.Concat(Enumerable.Range(0, _r.Next(min, max)).Select(_ => Syllables[_r.Next(Syllables.Length)]));
    private static string Text(int min, int max) => string.Join(' ', Enumerable.Range(0, _r.Next(min, max)).Select(_ => Word(1, 4)));
    private static RichString Rich(string s, string ws = "en") => new(s, ws);

    private static Sense NewSense(PartOfSpeech[] pos, SemanticDomain[] domains, double order = 1) => new()
    {
        Id = Guid.NewGuid(), Order = order, Gloss = _r.Next(20) == 0 ? new() : new() { ["en"] = Text(1, 3), ["fr"] = Text(1, 3) },
        Definition = _r.Next(3) == 0 ? new() : new() { ["en"] = Rich(Text(5, 15)) },
        PartOfSpeechId = _r.Next(12) == 0 ? null : pos[_r.Next(pos.Length)].Id,
        SemanticDomains = domains.Length == 0 ? [] : [.. Enumerable.Range(0, _r.Next(0, 3)).Select(_ => domains[_r.Next(domains.Length)]).DistinctBy(d => d.Id)],
        ExampleSentences = [.. Enumerable.Range(0, _r.Next(0, 3)).Select(n => new ExampleSentence
        {
            Id = Guid.NewGuid(), Order = n + 1, Sentence = { ["sw"] = Rich(Text(5, 14), "sw") },
            Translations = _r.Next(4) == 0 ? [] : [new Translation { Id = Guid.NewGuid(), Text = { ["en"] = Rich(Text(5, 14)) } }]
        })]
    };

    private static async Task Make(IServiceProvider s)
    {
        s.GetRequiredService<IProjectLoader>().NewProject(Fw, ["en", "fr"], ["sw"]).Dispose();
        var fw = s.GetRequiredService<FwDataFactory>().GetFwDataMiniLcmApi(Fw, false);
        for (var i = 0; i < 12; i++) await fw.CreatePartOfSpeech(new PartOfSpeech { Id = Guid.NewGuid(), Name = { ["en"] = "kind " + i } });
        var pos = await fw.GetPartsOfSpeech().ToArrayAsync();
        var domains = await fw.GetSemanticDomains().ToArrayAsync();
        if (domains.Length < 100)
        {
            for (var i = 1; i <= 9; i++) for (var j = 0; j <= 9; j++) for (var k = 0; k <= 9; k++)
                await fw.CreateSemanticDomain(new SemanticDomain { Id = Guid.NewGuid(), Code = k == 0 ? j == 0 ? $"{i}" : $"{i}.{j}" : $"{i}.{j + 1}.{k}", Name = { ["en"] = Text(1, 4) } });
            domains = await fw.GetSemanticDomains().ToArrayAsync();
        }
        Print(new { pos = pos.Length, domains = domains.Length });
        var publication = await fw.CreatePublication(new Publication { Id = Guid.NewGuid(), Name = { ["en"] = "School" } });
        var earlier = new List<Entry>();
        using (var uow = new SIL.LCModel.Infrastructure.NonUndoableUnitOfWorkHelper(fw.Cache.ActionHandlerAccessor))
        {
            for (var i = 0; i < Words; i++)
            {
                var entry = new Entry
                {
                    Id = Guid.NewGuid(), LexemeForm = { ["sw"] = Word() }, CitationForm = _r.Next(6) == 0 ? new() { ["sw"] = Word() } : new(),
                    Note = _r.Next(4) == 0 ? new() { ["en"] = Rich(Text(3, 12)) } : new(), MorphType = _r.Next(10) == 0 ? MorphTypeKind.Root : MorphTypeKind.Stem,
                    PublishIn = _r.Next(3) == 0 ? [publication] : [],
                    Senses = [.. Enumerable.Range(0, _r.Next(20) switch { 0 => 0, < 13 => 1, < 17 => 2, < 19 => 3, _ => 5 }).Select(n => NewSense(pos, domains, n + 1))]
                };
                if (i > 10 && _r.Next(8) == 0)
                {
                    var c = earlier[_r.Next(earlier.Count)];
                    entry.Components = [ComplexFormComponent.FromEntries(entry, c, _r.Next(2) == 0 ? c.Senses.FirstOrDefault()?.Id : null)];
                }
                await fw.CreateEntry(entry);
                earlier.Add(entry);
            }
            uow.RollBack = false;
        }
        fw.Save();
        fw.Dispose();
    }

    private static async Task Sync(IServiceProvider s, string op)
    {
        await using var close = s.GetRequiredService<FwDataFactory>().DeferCloseAsync(Fw);
        var watch = Stopwatch.StartNew();
        var fw = s.GetRequiredService<FwDataFactory>().GetFwDataMiniLcmApi(Fw, false);
        if (!File.Exists(Db)) await s.GetRequiredService<CrdtProjectsService>().CreateProject(new("crdt", "crdt", FwProjectId: fw.ProjectId, DbPath: Db));
        var crdt = await Open(s);
        await crdt.GetWritingSystems(); await crdt.CountEntries();
        var opened = watch.Elapsed.TotalMilliseconds; watch.Restart();
        var service = s.GetRequiredService<CrdtFwdataProjectSyncService>();
        var snapshots = s.GetRequiredService<ProjectSnapshotService>();
        var snapshot = await snapshots.GetProjectSnapshot(Fw);
        if (Sql) _printSql = true;
        var result = snapshot is null ? await service.Import(crdt, fw) : await service.Sync(crdt, fw, snapshot);
        var synced = watch.Elapsed.TotalMilliseconds;
        await snapshots.RegenerateProjectSnapshot(crdt, Fw, keepBackup: false);
        _printSql = false;
        Print(new { op, ms = Math.Round(watch.Elapsed.TotalMilliseconds), sync = Math.Round(synced), opened = Math.Round(opened), crdt = result.CrdtChanges, fw = result.FwdataChanges });
    }

    /// <summary>50 in FieldWorks and 50 in FW Lite, in different words</summary>
    private static async Task FwEdits(IServiceProvider s)
    {
        await using var close = s.GetRequiredService<FwDataFactory>().DeferCloseAsync(Fw);
        var fw = s.GetRequiredService<FwDataFactory>().GetFwDataMiniLcmApi(Fw, false);
        var crdt = await Open(s);
        var all = (await crdt.GetEntries(new QueryOptions(Count: 400)).ToArrayAsync()).Where(e => e.Senses.Count > 0).ToArray();
        foreach (var e in all.Take(50)) await fw.UpdateSense(e.Id, e.Senses[0].Id, new UpdateObjectInput<Sense>().Set(x => x.Gloss["en"], "from fw"));
        foreach (var e in all.Skip(50).Take(50)) await crdt.UpdateSense(e.Id, e.Senses[0].Id, new UpdateObjectInput<Sense>().Set(x => x.Gloss["en"], "from lite"));
        fw.Save();
    }

    private class Remote_(DataModel local, Commit[] commits) : ISyncable
    {
        public Task<Commit[]> AddRangeFromSync(IEnumerable<Commit> c) => Task.FromResult<Commit[]>([]);
        public Task<SyncState> GetSyncState() => local.GetSyncState();
        public Task<ChangesResult<Commit>> GetChanges(SyncState otherHeads) => Task.FromResult(new ChangesResult<Commit>(commits, otherHeads));
        public Task<SyncResults> SyncWith(ISyncable remoteModel) => throw new NotSupportedException();
        public Task SyncMany(ISyncable[] remotes) => throw new NotSupportedException();
        public ValueTask<bool> ShouldSync() => new(true);
    }

    /// <summary>Commits of one change each by eight people, as an app sends them</summary>
    private static async Task<List<string>> NewCommits(IServiceProvider s, CrdtMiniLcmApi api, int count, DateTimeOffset time, TimeSpan step, HashSet<Guid>? tooNew = null)
    {
        var config = s.GetRequiredService<IOptions<HarmonyConfig>>().Value;
        var entries = await api.GetAllEntries().ToListAsync();
        if (tooNew is not null) entries.RemoveAll(e => tooNew.Contains(e.Id) || e.Senses.Any(x => tooNew.Contains(x.Id)));
        Guid[] people = [.. Enumerable.Range(1, 8).Select(i => new Guid(i, 0, 0, new byte[8]))];
        var pos = await api.GetPartsOfSpeech().ToArrayAsync();
        var domains = await api.GetSemanticDomains().ToArrayAsync();
        var result = new List<string>();
        for (var i = 0; i < count; i++)
        {
            var e = entries[_r.Next(entries.Count)]; var x = e.Senses.Count == 0 ? null : e.Senses[_r.Next(e.Senses.Count)];
            string Patch(string type, Guid entity, string path, string value) => $$"""{"$type":"jsonPatch:{{type}}","PatchDocument":[{"op":"add","path":"{{path}}","value":{{value}} }],"EntityId":"{{entity}}"}""";
            string RichJson() => JsonSerializer.Serialize(Rich(Text(5, 15)), config.JsonSerializerOptions);
            object[] New()
            {
                var entry = new Entry { Id = Guid.NewGuid(), LexemeForm = { ["sw"] = Word() } }; var sense = NewSense(pos, domains); sense.EntryId = entry.Id;
                return [new CreateEntryChange(entry), new CreateSenseChange(sense, entry.Id), .. sense.ExampleSentences.Select(y => new CreateExampleSentenceChange(y, sense.Id))];
            }
            object[] Comment()
            {
                var thread = new CommentThread { Id = Guid.NewGuid(), SubjectType = SubjectType.Entry, SubjectId = e.Id, AuthorName = "person", Status = _r.Next(2) == 0 ? ThreadStatus.Open : ThreadStatus.Closed };
                return [new CreateCommentThreadChange(thread), new CreateUserCommentChange(new UserComment { Id = Guid.NewGuid(), CommentThreadId = thread.Id, Text = Text(4, 12), AuthorName = "person" })];
            }
            object[] changes = _r.Next(40) switch
            {
                < 13 when x is not null => [Patch("Sense", x.Id, "/Gloss/en", $"\"{Text(1, 3)}\"")],
                < 22 when x is not null => [Patch("Sense", x.Id, "/Definition/en", RichJson())],
                < 25 when x is not null => [new SetPartOfSpeechChange(x.Id, pos[_r.Next(pos.Length)].Id)],
                < 30 when x is not null => [new CreateExampleSentenceChange(new ExampleSentence { Id = Guid.NewGuid(), SenseId = x.Id, Order = 9, Sentence = { ["sw"] = Rich(Text(5, 14), "sw") } }, x.Id)],
                < 32 when x is not null => New(),
                < 34 => Comment(),
                34 => [Patch("Entry", e.Id, "/LexemeForm/sw", $"\"{Word()}\"")],
                _ => [Patch("Entry", e.Id, "/Note/en", RichJson())],
            };
            time += step;
            var commit = Guid.NewGuid();
            var json = string.Join(',', changes.Select((c, n) =>
            {
                var change = c as string ?? JsonSerializer.Serialize((IChange)c, config.JsonSerializerOptions);
                var entity = JsonDocument.Parse(change).RootElement.EnumerateObject().First(p => p.Name.Equals("EntityId", StringComparison.OrdinalIgnoreCase)).Value.GetGuid();
                return $$"""{"Index":{{n}},"CommitId":"{{commit}}","EntityId":"{{entity}}","AuthoredModelVersion":{{config.CurrentModelVersion}},"Change":{{change}} }""";
            }));
            result.Add($$"""{"Id":"{{commit}}","ClientId":"{{people[_r.Next(8)]}}","HybridDateTime":{"DateTime":"{{time:O}}","Counter":0},"Metadata":{"AuthorName":"person","ExtraMetadata":{} },"ChangeEntities":[{{json}}]}""");
        }
        return result;
    }

    private static Commit[] Parse(IServiceProvider s, IEnumerable<string> commits) =>
        JsonSerializer.Deserialize<Commit[]>("[" + string.Join(',', commits) + "]", s.GetRequiredService<IOptions<HarmonyConfig>>().Value.JsonSerializerOptions)!;

    private static async Task<DateTimeOffset[]> LastTimes(IServiceProvider s)
    {
        await using var db = await s.GetRequiredService<IDbContextFactory<LcmCrdtDbContext>>().CreateDbContextAsync();
        return [.. (await db.Set<Commit>().OrderByDescending(c => c.HybridDateTime.DateTime).Take(1000).ToArrayAsync()).Select(c => c.HybridDateTime.DateTime)];
    }

    private static async Task History(IServiceProvider s, int count, int seed, string op)
    {
        _r = new Random(seed);
        var api = await Open(s);
        var model = s.GetRequiredService<DataModel>();
        // a day's work of one-change commits, repeatedly synced
        var commits = await NewCommits(s, api, count, (await LastTimes(s))[0], TimeSpan.FromSeconds(1));
        foreach (var chunk in commits.Chunk(2000)) { var w = Stopwatch.StartNew(); await model.SyncWith(new Remote_(model, Parse(s, chunk))); Print(new { op, chunk = w.Elapsed.TotalSeconds }); }
    }

    /// <summary>1,000 commits newer than everything here, and 1,000 that somebody made offline during this device's last 200</summary>
    private static async Task WriteRemote(IServiceProvider s)
    {
        var api = await Open(s);
        var times = await LastTimes(s);
        HashSet<Guid> changed;
        await using (var db = await s.GetRequiredService<IDbContextFactory<LcmCrdtDbContext>>().CreateDbContextAsync())
            changed = [.. await db.Set<Commit>().OrderByDescending(c => c.HybridDateTime.DateTime).Take(250).SelectMany(c => c.ChangeEntities).Select(c => c.EntityId).ToArrayAsync()];
        _r = new Random(77);
        await File.WriteAllLinesAsync(Path.Join(_dir, "remote-new.json"), await NewCommits(s, api, 1000, times[0], TimeSpan.FromSeconds(1)));
        await File.WriteAllLinesAsync(Path.Join(_dir, "remote-late.json"), await NewCommits(s, api, 1000, times[200], TimeSpan.FromMilliseconds(100), changed));
    }

    private static async Task Remote(IServiceProvider s, string file)
    {
        await Open(s);
        var model = s.GetRequiredService<DataModel>();
        var commits = Parse(s, await File.ReadAllLinesAsync(Path.Join(_dir, file)));
        await Measure("sync: 1,000 changes, " + file, _ => model.SyncWith(new Remote_(model, commits)), 1, warm: false);
        await using var db = await s.GetRequiredService<IDbContextFactory<LcmCrdtDbContext>>().CreateDbContextAsync();
        Print(new { commits = await db.Set<Commit>().CountAsync() });
    }

    private static async Task Counts()
    {
        await using var db = new SqliteConnection($"Data Source={Db};Mode=ReadOnly");
        await db.OpenAsync();
        foreach (var table in new[] { "Entry", "Sense", "ExampleSentence", "ComplexFormComponents", "SemanticDomain", "CommentThread", "Commits", "ChangeEntities", "Snapshots" })
        {
            await using var c = db.CreateCommand(); c.CommandText = $"SELECT count(*) FROM \"{table}\"";
            Print(new { table, count = await c.ExecuteScalarAsync() });
        }
    }

#if OURS
    private static async Task ReviewAll(IServiceProvider s)
    {
        var api = await Open(s);
        foreach (var ids in (await api.GetAllEntries().ToListAsync()).Select(e => e.Id).Chunk(500))
        {
            var reviews = await api.GetEntryReviews(ids);
            await api.MarkReviewed([.. reviews.Select(r => new CheckedEntry(r.EntryId, r.Seen))]);
        }
    }

    /// <summary>What only the combined app has: custom fields, variants, reversal entries, review marks</summary>
    private static async Task Extra(IServiceProvider s)
    {
        _r = new Random(9);
        var api = await Open(s);
        var model = s.GetRequiredService<DataModel>();
        CustomFieldDefinition Field(string of, string name) => new()
        {
            Id = CustomFieldDefinition.MakeId(of, CustomFieldType.PlainMultiText, name), Class = of, Type = CustomFieldType.PlainMultiText,
            Name = name, Label = name, WsSelector = -3, ValuesAreSynced = true
        };
        var entryField = Field(CustomFieldClass.Entry, "Source"); var senseField = Field(CustomFieldClass.Sense, "Usage");
        await api.CreateCustomFieldDefinition(entryField); await api.CreateCustomFieldDefinition(senseField);
        var all = await api.GetAllEntries().ToListAsync();
        var changes = new List<IChange>();
        foreach (var e in all)
        {
            if (_r.Next(3) == 0) changes.Add(new SetCustomFieldTextChange<Entry>(e.Id, entryField.Id, "en", Rich(Text(2, 6))));
            if (e.Senses.Count > 0 && _r.Next(3) == 0) changes.Add(new SetCustomFieldTextChange<Sense>(e.Senses[0].Id, senseField.Id, "en", Rich(Text(2, 6))));
        }
        await model.AddManyChanges(Guid.NewGuid(), changes, () => new CommitMetadata());
        foreach (var chunk in all.Where(e => e.Senses.Count > 0).Take(15000).Chunk(500))
            await api.CreateReversalEntries([.. chunk.Select(e => new ReversalEntry { Id = Guid.NewGuid(), WritingSystem = "en", Form = { ["en"] = Text(1, 3) }, SenseIds = [e.Senses[0].Id] })]);
        await api.CreateVariant(Variant.FromEntries(all[0], all[1]));
        await model.AddManyChanges(Guid.NewGuid(), Enumerable.Range(1, 1000).Select(i => (IChange)new LcmCrdt.Changes.Entries.AddVariantChange(Variant.FromEntries(all[i * 2], all[i * 2 + 1]))), () => new CommitMetadata());
        for (var i = 0; i < 6; i++)
        {
            var ids = all.Skip(i * 500).Take(500).Select(e => e.Id).ToArray();
            var reviews = await api.GetEntryReviews(ids);
            await api.MarkReviewed([.. reviews.Select(r => new CheckedEntry(r.EntryId, r.Seen))]);
        }
    }
#endif
}

/// <summary>Every statement that SQLite runs, with SQLite's own time, whoever sends it</summary>
internal static class SqlTrace
{
    private static readonly HashSet<nint> Seen = [];
    public static void Start(Func<bool> print) => DiagnosticListener.AllListeners.Subscribe(new Listeners(print));

    private class Listeners(Func<bool> print) : IObserver<DiagnosticListener>
    {
        public void OnCompleted() { } public void OnError(Exception e) { }
        public void OnNext(DiagnosticListener l) { if (l.Name == "Microsoft.EntityFrameworkCore") l.Subscribe(new Events(print)); }
    }

    private class Events(Func<bool> print) : IObserver<KeyValuePair<string, object?>>
    {
        public void OnCompleted() { } public void OnError(Exception e) { }
        public void OnNext(KeyValuePair<string, object?> e)
        {
            if (e.Value is not Microsoft.EntityFrameworkCore.Diagnostics.ConnectionEndEventData { Connection: SqliteConnection { Handle: { } handle } }) return;
            lock (Seen) if (!Seen.Add(handle.DangerousGetHandle())) return;
            SQLitePCL.raw.sqlite3_profile(handle, (_, sql, ns) =>
            {
                if (print()) Console.WriteLine($"[{ns / 1e6,8:0.00} ms] {sql.utf8_to_string().ReplaceLineEndings(" ")}");
            }, null);
        }
    }
}
