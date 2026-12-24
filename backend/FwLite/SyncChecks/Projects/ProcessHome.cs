using System.Runtime.CompilerServices;

namespace SyncChecks.Projects;

/// <summary>
/// liblcm shares writing system files between all projects of a user, and changes them when it saves a project.
/// Each test process gets a folder of its own for them, so that results don't depend on the machine or on another test run.
/// <see cref="WorkspaceProjectLoader"/> does the same for each scenario.
/// </summary>
public static class ProcessHome
{
    // Runs before anything else in this assembly, because liblcm looks up the folder only once.
    // Only Linux and macOS let a process choose this folder.
#pragma warning disable CA2255 // Meant for libraries that other code uses, and this is a test project
    [ModuleInitializer]
#pragma warning restore CA2255
    internal static void Initialize()
    {
        var folder = Directory.CreateDirectory(Path.Combine(TestData.WorkspacesFolder, $"home-{Guid.NewGuid():N}")).FullName;
        Environment.SetEnvironmentVariable("XDG_DATA_HOME", folder);
        AppDomain.CurrentDomain.ProcessExit += (_, _) => Directory.Delete(folder, true);
    }
}
