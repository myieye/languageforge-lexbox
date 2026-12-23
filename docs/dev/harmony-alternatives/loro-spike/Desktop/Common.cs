using System.Diagnostics;
using LoroCs;
using LoroCs.Extensions;

sealed class S(string v) : LoroValueLike { public LoroValue AsLoroValue() => new LoroValue.String(v); }
sealed class D(double v) : LoroValueLike { public LoroValue AsLoroValue() => new LoroValue.Double(v); }
sealed class N : LoroValueLike { public LoroValue AsLoroValue() => new LoroValue.Null(); }

/// One project = one doc. Root map per type, keyed by GUID, each object a mergeable map of fields.
sealed class Project : IDisposable
{
    public readonly LoroDoc Doc;
    readonly Dictionary<string, LoroMap> _roots = new();
    public Project(LoroDoc doc) { Doc = doc; doc.SetRecordTimestamp(true); doc.SetChangeMergeInterval(0); }
    public LoroMap Root(string type)
    {
        if (!_roots.TryGetValue(type, out var m)) _roots[type] = m = Doc.GetMap(type.ToLoroContainerIdLike());
        return m;
    }
    /// LORO_SHAPE=flat: no per-object container, keys are "id|field" in the root map.
    public static readonly bool Flat = Environment.GetEnvironmentVariable("LORO_SHAPE") == "flat";
    public void Set(string type, string id, params (string key, object? val)[] fields)
    {
        if (Flat)
        {
            foreach (var (k, v) in fields)
                Root(type).Insert($"{id}|{k}", v switch { string s => new S(s), double d => new D(d), null => new N(), _ => throw new ArgumentException(k) });
            return;
        }
        using var obj = Root(type).EnsureMergeableMap(id);
        foreach (var (k, v) in fields)
            obj.Insert(k, v switch { string s => new S(s), double d => new D(d), null => new N(), _ => throw new ArgumentException(k) });
    }
    public void Commit(long unixSeconds) { Doc.SetNextCommitTimestamp(unixSeconds); Doc.Commit(); }
    public Dictionary<string, Dictionary<string, LoroValue>> ReadAll(string type)
    {
        var res = new Dictionary<string, Dictionary<string, LoroValue>>();
        if (Flat)
        {
            if (Root(type).GetValue() is LoroValue.Map(var all))
                foreach (var (k, v) in all)
                {
                    var i = k.IndexOf('|'); var id = k[..i];
                    if (!res.TryGetValue(id, out var f)) res[id] = f = new();
                    f[k[(i + 1)..]] = v;
                }
            return res;
        }
        if (Root(type).GetDeepValue() is LoroValue.Map(var objs))
            foreach (var (id, v) in objs) if (v is LoroValue.Map(var f)) res[id] = f;
        return res;
    }
    public void Dispose() { foreach (var m in _roots.Values) m.Dispose(); Doc.Dispose(); }
}

static class V
{
    public static string? Str(this Dictionary<string, LoroValue> f, string k) => f.TryGetValue(k, out var v) && v is LoroValue.String(var s) ? s : null;
    public static double Num(this Dictionary<string, LoroValue> f, string k) => f.TryGetValue(k, out var v) && v is LoroValue.Double(var d) ? d : 0;
}

sealed class Words(Random r)
{
    static readonly string[] On = ["", "b", "k", "d", "t", "m", "n", "p", "s", "l", "r", "nd", "mb", "ch", "ng", "w", "y", "z", "f", "g"];
    static readonly string[] Vo = ["a", "e", "i", "o", "u", "a", "i", "aa", "ie"];
    public string Word() { var n = r.Next(1, 5); var sb = new System.Text.StringBuilder(); for (var i = 0; i < n; i++) sb.Append(On[r.Next(On.Length)]).Append(Vo[r.Next(Vo.Length)]); return sb.ToString(); }
    public string Phrase(int min, int max) => string.Join(' ', Enumerable.Range(0, r.Next(min, max + 1)).Select(_ => Word()));
}

static class Mem
{
#if ANDROID
    static int _samples;
#endif
    public static string Report()
    {
#if ANDROID
        var status = File.ReadAllLines("/proc/self/status").Where(l => l.StartsWith("VmRSS") || l.StartsWith("VmHWM")).Select(l => string.Join(' ', l.Split((char[])[' ', '\t'], StringSplitOptions.RemoveEmptyEntries)));
        var report = $"{string.Join(' ', status)} managedHeap={GC.GetTotalMemory(false) / 1048576} MB";
        // Pause so the host can sample `dumpsys meminfo` at this point.
        Console.WriteLine($"SAMPLE {++_samples}"); Thread.Sleep(8000);
        return report;
#else
        var p = Process.GetCurrentProcess();
        return $"workingSet={p.WorkingSet64 / 1048576} MB peakWorkingSet={p.PeakWorkingSet64 / 1048576} MB managedHeap={GC.GetTotalMemory(false) / 1048576} MB";
#endif
    }
    public static T Time<T>(string label, Func<T> f) { var sw = Stopwatch.StartNew(); var r = f(); Console.WriteLine($"{label}: {sw.ElapsedMilliseconds} ms"); return r; }
    public static void Time(string label, Action f) => Time(label, () => { f(); return 0; });
}
