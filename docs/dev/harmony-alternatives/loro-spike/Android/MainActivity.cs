using System.Text;
using Android.App;
using Android.OS;
using Android.Util;
using Android.Widget;

namespace LoroSpikeAndroid;

/// adb shell am start -n org.sil.lorospike/lorospike.MainActivity --es args "open /path/full.loro"
/// Paths may be relative to the app's external files dir. Output goes to logcat (tag LOROSPIKE) and files/out.txt.
[Activity(Name = "lorospike.MainActivity", Label = "LoroSpike", MainLauncher = true, Exported = true)]
public class MainActivity : Activity
{
    const string Tag = "LOROSPIKE";

    sealed class Tee(StreamWriter file) : TextWriter
    {
        readonly StringBuilder _line = new();
        public override Encoding Encoding => Encoding.UTF8;
        public override void Write(char c)
        {
            if (c == '\n') { var s = _line.ToString(); _line.Clear(); Log.Info(Tag, s); file.WriteLine(s); file.Flush(); }
            else _line.Append(c);
        }
    }

    protected override void OnCreate(Bundle? state)
    {
        base.OnCreate(state);
        var text = new TextView(this) { Text = "running" };
        SetContentView(text);
        var dir = GetExternalFilesDir(null)!.AbsolutePath;
        var args = (Intent?.GetStringExtra("args") ?? "hard 2").Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Select(a => a.EndsWith(".loro") || a.EndsWith(".bin") ? Path.Combine(dir, a) : a).ToArray();
        System.Environment.SetEnvironmentVariable("TMPDIR", CacheDir!.AbsolutePath);
        var file = new StreamWriter(Path.Combine(dir, "out.txt"), append: true);
        Console.SetOut(new Tee(file));
        new Thread(() =>
        {
            Console.WriteLine($"START {string.Join(' ', args)} runtime={System.Runtime.InteropServices.RuntimeInformation.FrameworkDescription}");
            Console.WriteLine($"  start: {Mem.Report()}");
            try { Run(args); Console.WriteLine($"  final: {Mem.Report()}"); Console.WriteLine("DONE"); }
            catch (Exception e) { Console.WriteLine($"FAILED {e}"); }
            RunOnUiThread(() => text.Text = "done");
        }, 16 * 1024 * 1024).Start();
    }

    static void Run(string[] args)
    {
        switch (args[0])
        {
            case "open": Measure.Open(args[1]); break;
            case "rebuild": Measure.Rebuild(args[1], args.Length > 2 ? args[2] : "deep"); break;
            case "import-day": Measure.ImportDay(args[1], args[2]); break;
            case "import-fresh": Measure.ImportFresh(args[1], int.Parse(args[2]), int.Parse(args[3])); break;
            case "hard": Hard.Run(int.Parse(args[1])); break;
            case "relay": Relay.Run(int.Parse(args[1])); break;
            default: throw new ArgumentException(args[0]);
        }
    }
}
