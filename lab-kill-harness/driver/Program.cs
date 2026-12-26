using FwDataMiniLcmBridge;
using FwHeadless.Services;
using SIL.Progress;
// args: sr|recover|clone|upload|pending  <projects path> <hub url>
var project = new FwDataProject("fw", args[1]);
var progress = new P();
switch (args[0])
{
    case "sr": { var r = await SendReceiveHelpers.SendReceive(project, "hub", args[2], progress: progress); Console.WriteLine($"SUCCESS={r.Success}"); Console.WriteLine(r.Output); return r.Success ? 0 : 3; }
    case "recover": Console.WriteLine($"RECOVERED={await SendReceiveHelpers.RecoverInterruptedSendReceive(project, progress: progress)}"); return 0;
    case "clone": { var r = await SendReceiveHelpers.CloneProject(project, "hub", args[2], progress: progress); Console.WriteLine($"SUCCESS={r.Success}"); Console.WriteLine(r.Output); return r.Success ? 0 : 3; }
    case "upload": await SendReceiveHelpers.CommitFile(args[2], "upload"); return 0;
    case "pending": Console.WriteLine($"Pulled={await SendReceiveHelpers.CountPulledButNotUpdatedTo(project.ProjectFolder, progress)}"); foreach (var d in Enum.GetValues<SendReceiveHelpers.PendingCommitDirection>()) Console.WriteLine($"{d}={await SendReceiveHelpers.PendingMercurialCommits(project, d, "hub", args[2], progress: progress)}"); return 0;
}
return 9;
class P : NullProgress, IProgress
{
    readonly System.Diagnostics.Stopwatch _w = System.Diagnostics.Stopwatch.StartNew();
    void W(string m, object[] a) { try { Console.WriteLine($"{_w.ElapsedMilliseconds,6} {(a.Length == 0 ? m : string.Format(m, a)).Split('\n')[0]}"); } catch (FormatException) { Console.WriteLine(m); } }
    void IProgress.WriteMessage(string m, params object[] a) => W(m, a);
    void IProgress.WriteVerbose(string m, params object[] a) => W(m, a);
    void IProgress.WriteError(string m, params object[] a) => W("ERR " + m, a);
    void IProgress.WriteWarning(string m, params object[] a) => W("WARN " + m, a);
}
