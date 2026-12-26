namespace SyncChecks.RawFwData;

/// <summary>Differences that are harmless, each with the reason why. DateModified has a rule of its own in <see cref="RawComparison"/>.</summary>
public static class IgnoredDifferences
{
    private const string EmptyText = "FLEx sometimes writes an empty text where there is none, and reads both as none";

    private const string EmptyCustomText =
        "FLEx keeps an empty custom text in the file until the entry is saved again. liblcm then leaves it out, whatever was edited. FwLite's edits of custom texts save such entries.";

    private static readonly Dictionary<(string Subject, Difference Difference), string> Reasons = new()
    {
        [("LexSense.Definition", Difference.RunSplitOnly)] = "liblcm joins neighbouring runs with the same formatting and drops empty ones when it builds a text",
        [("LexEntry.Comment", Difference.EmptyVsMissing)] = EmptyText,
        [("MoStemAllomorph.Form", Difference.EmptyVsMissing)] = EmptyText,
        [("LexEntry.(custom field)", Difference.EmptyVsMissing)] = EmptyCustomText,
    };

    private static readonly Dictionary<string, string> Properties = new()
    {
        ["(writing system file).identity/generation"] =
            "The time the file was written. liblcm writes it again when another project on the machine has a newer copy of the writing system.",
    };

    private static readonly Dictionary<string, string> Files = new()
    {
        [".ulsx"] = "The current user's own keyboards and fonts, which FLEx doesn't share",
        ["idchangelog.xml"] = "liblcm's log of writing systems it added or renamed",
        [".lock"] = "liblcm keeps it while the project is open",
        [".bak"] = "liblcm's copy of the previous .fwdata file",
    };

    public static bool IsIgnored(string subject, Difference difference) => Reasons.ContainsKey((subject, difference)) || Properties.ContainsKey(subject);

    public static bool IsIgnoredFile(string name) => Files.ContainsKey(Path.GetExtension(name)) || Files.ContainsKey(Path.GetFileName(name));
}
