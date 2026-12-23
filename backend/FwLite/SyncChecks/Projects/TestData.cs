namespace SyncChecks.Projects;

/// <summary>Where downloaded projects are kept between runs, and where scenarios work.</summary>
public static class TestData
{
    public const string CacheVariable = "SYNC_CHECKS_CACHE";

    public static string CacheFolder { get; } =
        Environment.GetEnvironmentVariable(CacheVariable) is { Length: > 0 } folder
            ? Path.GetFullPath(folder)
            : Path.Combine(Path.GetTempPath(), "SyncChecks", "cache");

    public static string WorkspacesFolder { get; } = Path.Combine(Path.GetTempPath(), "SyncChecks", "workspaces");
}
