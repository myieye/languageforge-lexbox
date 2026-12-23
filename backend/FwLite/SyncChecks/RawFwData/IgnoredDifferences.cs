namespace SyncChecks.RawFwData;

/// <summary>Differences that are harmless, each with the reason why. DateModified has a rule of its own in <see cref="RawComparison"/>.</summary>
public static class IgnoredDifferences
{
    private static readonly Dictionary<(string Subject, Difference Difference), string> Reasons = new()
    {
    };

    private static readonly Dictionary<string, string> FileExtensions = new()
    {
        [".lock"] = "liblcm keeps it while the project is open",
        [".bak"] = "liblcm's copy of the previous .fwdata file",
    };

    public static bool IsIgnored(string subject, Difference difference) => Reasons.ContainsKey((subject, difference));

    public static bool IsIgnoredFile(string name) => FileExtensions.ContainsKey(Path.GetExtension(name));
}
