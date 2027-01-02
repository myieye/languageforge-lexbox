using System.Diagnostics;

namespace SyncChecks.Simulator;

public static class ProjectFiles
{
    public static string SmallProject { get; } = Path.Combine(AppContext.BaseDirectory, "Small");

    public static void Copy(string from, string to)
    {
        // Keeps file times, which Mercurial uses to see whether a file has changed
        using var copy = Process.Start("cp", ["-a", from, to]);
        copy.WaitForExit();
        if (copy.ExitCode != 0) throw new IOException($"Couldn't copy {from} to {to}");
    }
}
