using MiniLcm.Models;
using SIL.LCModel;
using SIL.LCModel.Core.WritingSystems;
using SIL.WritingSystems;

namespace FwDataMiniLcmBridge.Collation;

public static class WritingSystemCollationExtractor
{
    public static (string? IcuCollationRules, string? SystemCollationLocale) Extract(CoreWritingSystemDefinition ws)
    {
        // null when the writing system's file has no collation
        var cd = ws.DefaultCollation;
        cd?.Validate(out _);

        return cd switch
        {
            // liblcm/libpalaso default a writing system without collation to its own language's system collation
            SystemCollationDefinition sys when IsOwnLanguage(sys, ws) => (null, null),
            SystemCollationDefinition sys => (null, sys.LanguageTag),
            // Custom ICU and Custom Simple both compile to CollationRules
            RulesCollationDefinition rules when !string.IsNullOrEmpty(rules.CollationRules)
                => (rules.CollationRules, null),
            // FLEx "Default Ordering" is an IcuRulesCollationDefinition with empty rules, i.e. ICU root.
            // We map it to null (FwLite's .NET culture fallback) rather than storing an empty rule set.
            // https://github.com/sillsdev/libpalaso/blob/32ca8a0a/SIL.Windows.Forms.WritingSystems/WritingSystemSetupModel.cs#L43-L47
            _ => (null, null)
        };
    }

    /// <summary>What <see cref="Extract"/> reads as the sorting of this writing system. Null if it has none of its own.</summary>
    public static CollationDefinition? ToCollation(WritingSystem ws) => ws switch
    {
        { IcuCollationRules: { Length: > 0 } rules } => new IcuRulesCollationDefinition("standard") { IcuRules = rules },
        { SystemCollationLocale: { Length: > 0 } locale } => new SystemCollationDefinition { LanguageTag = locale },
        _ => null,
    };

    /// <summary>
    /// The sorting that a writing system had when it was deleted on this machine, which can be newer than what FwLite has.
    /// Null if it wasn't deleted here, or if a newer version is in the settings that all projects share.
    /// </summary>
    public static CollationDefinition? OfDeleted(CoreWritingSystemDefinition shared, string projectFolder)
    {
        // liblcm moves the file there
        var file = Path.Combine(projectFolder, LcmFileHelper.ksWritingSystemsDir, "trash", shared.LanguageTag + ".ldml");
        if (!File.Exists(file)) return null;
        var deleted = new WritingSystemDefinition();
        var isReadable = true;
        new LdmlDataMapper(new WritingSystemFactory()).Read(file, deleted, _ => isReadable = false);
        // The file has no fractions of a second
        return isReadable && deleted.DateModified.AddSeconds(1) > shared.DateModified ? deleted.DefaultCollation : null;
    }

    private static bool IsOwnLanguage(SystemCollationDefinition sys, CoreWritingSystemDefinition ws) =>
        string.IsNullOrEmpty(sys.LanguageTag) || string.Equals(sys.LanguageTag, ws.LanguageTag, StringComparison.OrdinalIgnoreCase);
}
