using System.Diagnostics;
using System.Reflection;
using System.Text.Json;
using LcmCrdt;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MiniLcm.Project;
using SIL.Harmony;
using SIL.Harmony.Changes;
using SIL.Harmony.Config;
using SIL.Harmony.Core;

sealed class Words(Random r)
{
    static readonly string[] On = ["", "b", "k", "d", "t", "m", "n", "p", "s", "l", "r", "nd", "mb", "ch", "ng", "w", "y", "z", "f", "g"];
    static readonly string[] Vo = ["a", "e", "i", "o", "u", "a", "i", "aa", "ie"];
    public string Word() { var n = r.Next(1, 5); var sb = new System.Text.StringBuilder(); for (var i = 0; i < n; i++) sb.Append(On[r.Next(On.Length)]).Append(Vo[r.Next(Vo.Length)]); return sb.ToString(); }
    public string Phrase(int min, int max) => string.Join(' ', Enumerable.Range(0, r.Next(min, max + 1)).Select(_ => Word()));
}

static class Mem
{
    public static string Report()
    {
        var p = Process.GetCurrentProcess();
        return $"workingSet={p.WorkingSet64 / 1048576} MB peakWorkingSet={p.PeakWorkingSet64 / 1048576} MB managedHeap={GC.GetTotalMemory(false) / 1048576} MB";
    }
    public static async Task<T> Time<T>(string label, Func<Task<T>> f) { var sw = Stopwatch.StartNew(); var r = await f(); Console.WriteLine($"{label}: {sw.ElapsedMilliseconds} ms"); return r; }
    public static async Task Time(string label, Func<Task> f) { var sw = Stopwatch.StartNew(); await f(); Console.WriteLine($"{label}: {sw.ElapsedMilliseconds} ms"); }
}

/// Harmony stamps authored commits with TimeProvider time; this lets the harness choose it.
sealed class FakeClock : TimeProvider
{
    public DateTimeOffset Now = DateTimeOffset.UnixEpoch;
    public override DateTimeOffset GetUtcNow() => Now;
}

sealed class NoServer : IServerHttpClientProvider
{
    public ValueTask<HttpClient> GetHttpClient() => throw new NotSupportedException();
    public ValueTask<ConnectionStatus> ConnectionStatus(bool forceRefresh = false) => ValueTask.FromResult(MiniLcm.Project.ConnectionStatus.Offline);
}

static class Svc
{
    public const string Code = "bench";
    public static readonly FakeClock Clock = new();

    public static ServiceProvider Build(string projectDir)
    {
        var sc = new ServiceCollection();
        sc.AddSingleton<IConfiguration>(new ConfigurationRoot([]));
        sc.AddLogging(b => b.AddSimpleConsole(o => o.SingleLine = true).SetMinimumLevel(LogLevel.Warning).AddFilter("Microsoft.EntityFrameworkCore", LogLevel.Error));
        sc.AddSingleton<IServerHttpClientProvider, NoServer>();
        sc.AddLcmCrdtClient();
        sc.Configure<LcmCrdtConfig>(c => { c.ProjectPath = Path.GetFullPath(projectDir); c.EnableProjectDataFileCache = false; });
        sc.AddSingleton<TimeProvider>(Clock);
        return sc.BuildServiceProvider();
    }

    public static JsonSerializerOptions SyncJson(IServiceProvider sp) => sp.GetRequiredService<IOptions<HarmonyConfig>>().Value.MakeLcmCrdtSyncJsonOptions();

    public static long Scalar(string db, string sql)
    {
        using var c = new SqliteConnection($"Data Source={db}");
        c.Open();
        using var cmd = c.CreateCommand(); cmd.CommandText = sql;
        return Convert.ToInt64(cmd.ExecuteScalar());
    }
}

/// Commits as a sync download delivers them. Commit's constructors aren't public, so reflection (the JSON deserializer uses the same one).
static class Commits
{
    static readonly ConstructorInfo Ctor = typeof(Commit).GetConstructor(BindingFlags.NonPublic | BindingFlags.Instance, [typeof(Guid), typeof(string), typeof(string), typeof(HybridDateTime)])!;
    static readonly PropertyInfo ClientIdProp = typeof(CommitBase).GetProperty(nameof(CommitBase.ClientId))!;
    static readonly PropertyInfo MetadataProp = typeof(CommitBase).GetProperty(nameof(CommitBase.Metadata))!;

    public static Commit New(Guid id, Guid clientId, long unixSeconds, IChange change, int modelVersion, CommitMetadata metadata)
    {
        var commit = (Commit)Ctor.Invoke([id, "", CommitBase.NullParentHash, new HybridDateTime(DateTimeOffset.FromUnixTimeSeconds(unixSeconds), 0)]);
        ClientIdProp.SetValue(commit, clientId);
        MetadataProp.SetValue(commit, metadata);
        commit.ChangeEntities.Add(new ChangeEntity<IChange> { Change = change, CommitId = id, EntityId = change.EntityId, Index = 0, AuthoredModelVersion = modelVersion });
        return commit;
    }
}
