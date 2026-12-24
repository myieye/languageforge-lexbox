using System.Reflection;
using System.Runtime.CompilerServices;
using FwDataMiniLcmBridge.LcmUtils;
using SIL.WritingSystems;

namespace SyncChecks.Projects;

/// <summary>
/// liblcm shares writing system files between all projects of a user, and changes them when it saves a project.
/// Each test process gets a folder of its own for them, so that results don't depend on the machine or on another test run.
/// </summary>
public static class ProcessHome
{
    /// <summary>liblcm fails when two projects add the same writing system to the shared folder at the same moment.</summary>
    public static readonly Lock WritingSystemsLock = new();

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
        WorkOffline();
    }

    /// <summary>
    /// Without this, liblcm downloads data about each writing system it creates from a server, one at a time.
    /// Results would depend on that server, and creating a project could take a minute.
    /// </summary>
    private static void WorkOffline()
    {
        ProjectLoader.Init();
        // It is a parameter of Sldr.Initialize, but the product already calls that, and only one call is allowed
        var offline = typeof(Sldr).GetField("_offlineTestMode", BindingFlags.NonPublic | BindingFlags.Static)
            ?? throw new MissingFieldException(nameof(Sldr), "_offlineTestMode");
        offline.SetValue(null, true);
    }
}
