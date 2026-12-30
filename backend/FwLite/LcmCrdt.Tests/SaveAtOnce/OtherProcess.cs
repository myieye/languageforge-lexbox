using System.Collections.Concurrent;
using System.Diagnostics;

namespace LcmCrdt.Tests.SaveAtOnce;

/// <summary>The test project as a program that edits or syncs a project file until it is done or killed.</summary>
public static class OtherProcess
{
    public const string Edit = "edit";
    public const string Sync = "sync";
    private const string Saved = "saved";
    private const string Failed = "failed";
    private const string Fault = "fault";
    private const string Opened = "opened";

    public static async Task<int> Main(string action, string dbPath, string otherPath, string name, int seed)
    {
        if (action == Sync)
        {
            await using var here = await SecondWindow.Open(dbPath);
            await using var there = await SecondWindow.Open(otherPath);
            Say(Opened, name);
            for (var i = 0; i < 12; i++)
            {
                try
                {
                    await here.DataModel.SyncWith(there.DataModel);
                }
                catch (Exception e)
                {
                    Say(Fault, $"sync in {name} failed: {(e.InnerException ?? e).Message}");
                }
                await Task.Delay(50);
            }
            return 0;
        }

        await using var editor = await RandomEditor.Open(name, dbPath, seed);
        Say(Opened, name);
        for (var i = 0; i < 25; i++)
        {
            var outcome = await editor.UpdateSomething(i);
            Say(outcome.Saved ? Saved : Failed, $"{outcome.Update} {outcome.EntryId} {outcome.Error}");
        }
        foreach (var fault in editor.Faults) Say(Fault, fault);
        return 0;
    }

    private static void Say(string kind, string text)
    {
        Console.Out.WriteLine($"{kind} {text.ReplaceLineEndings(" ")}");
        Console.Out.Flush();
    }

    /// <param name="killAfter">Counted from when the file is open. A kill before that can leave EF's migration lock behind, and then nobody can open it.</param>
    public static async Task<List<RandomEditor.Outcome>> Run(string action, string dbPath, string otherPath, string name, int seed, TimeSpan? killAfter, ConcurrentQueue<string> faults)
    {
        using var process = Process.Start(new ProcessStartInfo("dotnet",
            [typeof(OtherProcess).Assembly.Location, action, dbPath, otherPath, name, seed.ToString()])
        {
            RedirectStandardError = true,
            RedirectStandardOutput = true,
        })!;
        // so that a deadlock ends the test
        using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(5));
        using var _ = timeout.Token.Register(process.Kill);
        var error = process.StandardError.ReadToEndAsync();
        var outcomes = new List<RandomEditor.Outcome>();
        var kill = Task.CompletedTask;
        while (await process.StandardOutput.ReadLineAsync() is { } line)
        {
            var parts = line.Split(' ', 4);
            // a kill can cut off the last line
            if (parts[0] == Opened) kill = Kill();
            else if (parts[0] == Fault) faults.Enqueue(line);
            else if (parts.Length == 4) outcomes.Add(new RandomEditor.Outcome(parts[1], Guid.Parse(parts[2]), parts[0] == Saved, parts[3]));
        }
        await process.WaitForExitAsync();
        await kill;
        if (killAfter is null && process.ExitCode != 0) faults.Enqueue($"{name} ended with {process.ExitCode}: {await error}");
        return outcomes;

        async Task Kill()
        {
            if (killAfter is not { } time) return;
            await Task.Delay(time);
            if (!process.HasExited) process.Kill();
        }
    }
}
