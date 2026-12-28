using System.Runtime.CompilerServices;
using SyncChecks.Projects;

namespace SyncChecks.Simulator;

/// <summary>
/// The .NET that Mercurial and FLEx Bridge start their merge tools with. It holds only the version the tests run on, like the FwHeadless image.
/// chorusmerge asks for .NET 8 or anything newer, and takes the lowest that is installed. On 9 and 10 every merge fails.
/// </summary>
public static class PrivateRuntime
{
    private static readonly string Folder = Path.Combine(TestData.WorkspacesFolder, $"dotnet-{Guid.NewGuid():N}");
    private static readonly string Log = Path.Combine(Folder, "started.log");

    // Mercurial inherits these variables from this process, and Chorus reads some of them only once
#pragma warning disable CA2255 // Meant for libraries that other code uses, and this is a test project
    [ModuleInitializer]
#pragma warning restore CA2255
    internal static void Initialize()
    {
        if (OperatingSystem.IsWindows()) throw new PlatformNotSupportedException("The simulator starts merge tools the way the Linux image of FwHeadless does");
        // Gives liblcm its own home, which has to happen before anything here uses liblcm
        RuntimeHelpers.RunModuleConstructor(typeof(ProcessHome).Module.ModuleHandle);

        var runtime = new DirectoryInfo(FrameworkFolder());
        var installation = runtime.Parent!.Parent!.Parent!.FullName;
        var framework = Directory.CreateDirectory(Path.Combine(Folder, "shared", runtime.Parent.Name)).FullName;
        Directory.CreateSymbolicLink(Path.Combine(framework, runtime.Name), runtime.FullName);
        Directory.CreateSymbolicLink(Path.Combine(Folder, "host"), Path.Combine(installation, "host"));
        // Not a link, because dotnet looks for its frameworks where the real file is
        File.Copy(Path.Combine(installation, "dotnet"), Path.Combine(Folder, "dotnet"));

        // Notes what is started, to prove that a merge really ran
        var bin = Directory.CreateDirectory(Path.Combine(Folder, "bin")).FullName;
        WriteScript(Path.Combine(bin, "dotnet"), $"""
            echo "$@" >> "{Log}"
            exec "{Folder}/dotnet" "$@"
            """);

        Environment.SetEnvironmentVariable("DOTNET_ROOT", Folder);
        Environment.SetEnvironmentVariable("PATH", $"{bin}:{Environment.GetEnvironmentVariable("PATH")}");
        // Both as in the Dockerfile of FwHeadless
        Environment.SetEnvironmentVariable("ChorusRequirePlugins", "1");
        Environment.SetEnvironmentVariable("HGDEMANDIMPORT", "disable");
        KeepMercurialRunning();
        AppDomain.CurrentDomain.ProcessExit += (_, _) => Directory.Delete(Folder, true);
    }

    // One Send/Receive runs hg about 25 times, and each spends 0.4 seconds on starting Python. chg is Mercurial's own answer to that:
    // it hands the command to an hg that has already started. That one stops when the folder with its socket is gone.
    private static void KeepMercurialRunning()
    {
        Environment.SetEnvironmentVariable("CHGHG", Mercurial("hg"));
        Environment.SetEnvironmentVariable("CHGSOCKNAME", Path.Combine(Directory.CreateDirectory(Path.Combine(Folder, "chg")).FullName, "server"));
        Environment.SetEnvironmentVariable("CHORUS_PATH_TO_HG_EXECUTABLE", Mercurial("chg"));
    }

    /// <summary>A program of the bundled Mercurial.</summary>
    public static string Mercurial(string program) => Path.Combine(AppContext.BaseDirectory, "Mercurial", program);

    /// <summary>How many files Mercurial has had chorusmerge merge so far, on the .NET these tests run on.</summary>
    public static int CountMergedFiles() => File.Exists(Log) ? File.ReadLines(Log).Count(line => line.Contains("ChorusMerge.dll")) : 0;

    public static void WriteScript(string path, string commands)
    {
        File.WriteAllText(path, $"#!/bin/sh\n{commands}\n");
        File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
    }

    private static string FrameworkFolder() => Path.GetDirectoryName(typeof(object).Assembly.Location)!;
}
