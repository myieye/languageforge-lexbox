namespace SyncChecks.Projects;

/// <summary>
/// Whether a merge made in FieldWorks is repeated in FwLite. The checks run with it off, as FwHeadless does until somebody turns it on.
/// Tests of merges have a case with it on too.
/// </summary>
public static class RepeatedMerges
{
    /// <summary>With 1, the checks that don't choose for themselves run with it on.</summary>
    public const string Variable = "SYNC_CHECKS_REPEAT_MERGES";

    public static bool ByDefault { get; } = Environment.GetEnvironmentVariable(Variable) == "1";
}
