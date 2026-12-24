namespace SyncChecks.Projects;

/// <summary>Where downloaded projects are kept between runs, and where scenarios work.</summary>
public static class TestData
{
    public const string CacheVariable = "SYNC_CHECKS_CACHE";

    /// <summary>Set it to 1 to keep the files of each scenario in <see cref="WorkspacesFolder"/>, to look into a finding.</summary>
    public const string KeepWorkspacesVariable = "SYNC_CHECKS_KEEP_WORKSPACES";

    public static string CacheFolder { get; } =
        Environment.GetEnvironmentVariable(CacheVariable) is { Length: > 0 } folder
            ? Path.GetFullPath(folder)
            : Path.Combine(Path.GetTempPath(), "SyncChecks", "cache");

    public static string WorkspacesFolder { get; } = Path.Combine(Path.GetTempPath(), "SyncChecks", "workspaces");
}
