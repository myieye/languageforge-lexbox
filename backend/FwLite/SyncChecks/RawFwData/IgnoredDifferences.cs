namespace SyncChecks.RawFwData;

/// <summary>Differences that are harmless, each with the reason why. DateModified has a rule of its own in <see cref="RawComparison"/>.</summary>
public static class IgnoredDifferences
{
    private static readonly Dictionary<(string Subject, Difference Difference), string> Reasons = new()
    {
        [("LexSense.Definition", Difference.RunSplitOnly)] = "liblcm joins neighbouring runs with the same formatting and drops empty ones when it builds a text",
    };

    private static readonly Dictionary<string, string> Properties = new()
    {
        ["(writing system file).identity/generation"] =
            "The time the file was written. liblcm writes it again when another project on the machine has a newer copy of the writing system.",
    };

    private static readonly Dictionary<string, string> Files = new()
    {
        [".plsx"] = "Settings that liblcm writes again together with any writing system",
        [".ulsx"] = "The current user's settings, which liblcm writes together with those",
        ["idchangelog.xml"] = "liblcm's log of writing systems it added or renamed",
        [".lock"] = "liblcm keeps it while the project is open",
        [".bak"] = "liblcm's copy of the previous .fwdata file",
    };

    public static bool IsIgnored(string subject, Difference difference) => Reasons.ContainsKey((subject, difference)) || Properties.ContainsKey(subject);

    public static bool IsIgnoredFile(string name) => Files.ContainsKey(Path.GetExtension(name)) || Files.ContainsKey(Path.GetFileName(name));
}
