using System.Text.Json;
using LcmCrdt.Changes;
using LcmCrdt.Changes.Entries;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using SIL.Harmony;
using SIL.Harmony.Changes;
using SIL.Harmony.Core;
using SIL.Harmony.Db;
using SystemTextJsonPatch;
using Xunit.Abstractions;
using ComplexFormType = MiniLcm.Models.ComplexFormType;

namespace LcmCrdt.Tests;

// throwaway harness: run the same file in two builds, exchange commits as JSON files
public class TwoVersionsHarness(ITestOutputHelper output)
{
    static Guid G(int n) => new($"00000000-0000-0000-0000-{n:D12}");
    static readonly Guid ProjectId = G(999), D = G(1), P = G(2), Pub = G(3), T = G(4), E1 = G(11), E2 = G(12), CF = G(13), E3 = G(14),
        S = G(21), S2 = G(22), L = G(31), L2 = G(32), L3 = G(33), L4 = G(34);
    static MultiString N(string s) => new() { ["en"] = s };

    [Fact]
    public async Task Step()
    {
        var dir = Environment.GetEnvironmentVariable("TV_DIR");
        if (dir is null) return;
        var step = Environment.GetEnvironmentVariable("TV_STEP")!;
        var db = Path.Combine(dir, Environment.GetEnvironmentVariable("TV_DB")!);
        var services = new ServiceCollection().AddTestLcmCrdtClient();
        services.Configure<LcmCrdtConfig>(config => config.ProjectPath = dir);
        await using var app = services.BuildServiceProvider();
        if (!File.Exists(db))
        {
            var project = await app.GetRequiredService<CrdtProjectsService>().CreateProject(new("TV", Path.GetFileNameWithoutExtension(db), ProjectId, DbPath: db));
            await app.GetRequiredService<CurrentProjectService>().SetupProjectContext(project);
        }
        else
        {
            await app.OpenCrdtProject(new CrdtProject(Path.GetFileNameWithoutExtension(db), db));
        }
        var model = app.GetRequiredService<DataModel>();
        var config = app.GetRequiredService<Microsoft.Extensions.Options.IOptions<SIL.Harmony.Config.HarmonyConfig>>().Value;
        var client = Guid.NewGuid();
        foreach (var import in (Environment.GetEnvironmentVariable("TV_IMPORT") ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries))
        {
            var commits = JsonSerializer.Deserialize<Commit[]>(await File.ReadAllTextAsync(Path.Combine(dir, import)), config.JsonSerializerOptions)!;
            await ((ISyncable)model).AddRangeFromSync(commits);
            output.WriteLine($"imported {commits.Length} commits from {import}");
        }

        IChange[] changes = step switch
        {
            "old1" =>
            [
                new CreateSemanticDomainChange(new SemanticDomain { Id = D, Name = N("dom"), Code = "1" }),
                new CreatePartOfSpeechChange(P, N("pos")), new CreatePublicationChange(Pub, N("pub")), new CreateComplexFormType(T, N("type")),
                new CreateEntryChange(new Entry { Id = E1, LexemeForm = { ["en"] = "one" } }),
                new CreateEntryChange(new Entry { Id = E2, LexemeForm = { ["en"] = "two" } }),
                new CreateEntryChange(new Entry { Id = E3, LexemeForm = { ["en"] = "three" } }),
                new CreateEntryChange(new Entry { Id = CF, LexemeForm = { ["en"] = "cf" } }),
                new CreateSenseChange(new Sense { Id = S, PartOfSpeechId = P, SemanticDomains = [new SemanticDomain { Id = D, Name = N("dom"), Code = "1" }] }, E1),
                new CreateSenseChange(new Sense { Id = S2, PartOfSpeechId = P }, E3),
                new AddPublicationChange(CF, new Publication { Id = Pub, Name = N("pub") }),
                new AddComplexFormTypeChange(CF, new ComplexFormType { Id = T, Name = N("type") }),
                new AddEntryComponentChange(L, 1, CF, E1, S),
                new AddEntryComponentChange(L4, 2, CF, E3, S2),
            ],
            "new1" =>
            [
                new JsonPatchChange<SemanticDomain>(D, new JsonPatchDocument<SemanticDomain>().Replace(e => e.Name["en"], "dom2")),
                new JsonPatchChange<PartOfSpeech>(P, new JsonPatchDocument<PartOfSpeech>().Replace(e => e.Name["en"], "pos2")),
                new JsonPatchChange<Publication>(Pub, new JsonPatchDocument<Publication>().Replace(e => e.Name["en"], "pub2")),
                new JsonPatchChange<ComplexFormType>(T, new JsonPatchDocument<ComplexFormType>().Replace(e => e.Name["en"], "type2")),
                new JsonPatchChange<Entry>(E2, new JsonPatchDocument<Entry>().Replace(e => e.LexemeForm["en"], "zwei")),
                new MoveSenseToEntryChange(S, E2, 1),
                new MoveSenseToEntryChange(S2, E2, 2),
                new AddEntryComponentChange(L2, 3, CF, E1, null),
            ],
            // what an old app and an old sync write after seeing the move: a new link, the old one deleted; a stale copy; a delete of the other moved link
            "old2" =>
            [
                new AddEntryComponentChange(L3, 1, CF, E2, S),
                new DeleteChange<ComplexFormComponent>(L),
                new DeleteChange<ComplexFormComponent>(L4),
                new AddSemanticDomainChange(new SemanticDomain { Id = D, Name = N("dom"), Code = "1" }, S2),
                new AddPublicationChange(E1, new Publication { Id = Pub, Name = N("pub") }),
                new JsonPatchChange<Entry>(CF, new JsonPatchDocument<Entry>().Replace(e => e.LexemeForm["en"], "cf2")),
            ],
            "new2" => [new JsonPatchChange<SemanticDomain>(D, new JsonPatchDocument<SemanticDomain>().Replace(e => e.Name["en"], "dom3"))],
            _ => [],
        };
        foreach (var change in changes) await model.AddChange(client, change);

        if (Environment.GetEnvironmentVariable("TV_EXPORT") is { } export)
        {
            var all = (await model.GetChanges(new SyncState(new Dictionary<Guid, long>()))).MissingFromClient;
            await File.WriteAllTextAsync(Path.Combine(dir, export), JsonSerializer.Serialize(all, config.JsonSerializerOptions));
            output.WriteLine($"exported {all.Length} commits");
        }

        await using var dbContext = await app.GetRequiredService<IDbContextFactory<LcmCrdtDbContext>>().CreateDbContextAsync();
        var ids = await ((ICrdtDbContext)dbContext).Snapshots.Select(s => s.EntityId).Distinct().ToArrayAsync();
        var lines = new List<string> { $"model version {config.CurrentModelVersion}; skipped: {await model.FindSkippedChange()}" };
        foreach (var id in ids.Order())
        {
            var entity = (await model.GetLatestSnapshotByObjectId(id)).Entity.DbObject;
            if (entity is Entry or Sense or ComplexFormComponent) lines.Add(entity.GetType().Name + " " + JsonSerializer.Serialize(entity, entity.GetType()));
        }
        foreach (var row in (await dbContext.Set<ComplexFormComponent>().AsNoTracking().ToArrayAsync()).OrderBy(r => r.Id))
            lines.Add("ROW " + JsonSerializer.Serialize(row));
        await File.WriteAllLinesAsync(Path.Combine(dir, step + "." + Path.GetFileNameWithoutExtension(db) + ".dump"), lines);
    }
}
