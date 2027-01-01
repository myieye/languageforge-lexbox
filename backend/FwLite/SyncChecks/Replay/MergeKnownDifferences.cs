using System.Xml.Linq;
using MiniLcm;
using MiniLcm.Models;
using SyncChecks.Checks;
using SyncChecks.RawFwData;

namespace SyncChecks.Replay;

/// <summary>
/// What a sync may leave in FLEx beside what <see cref="RawMerge"/> wants. Each one looks at the object in question, so that it excuses nothing else.
/// The reasons are those of <see cref="ReplayKnownFailures"/>, which lists them by commit. Here any commits can meet.
/// </summary>
public class MergeKnownDifferences
{
    private static readonly string[] WritingSystemLists = ["VernWss", "CurVernWss", "AnalysisWss", "CurAnalysisWss"];
    private readonly RawProject _flex;
    private readonly RawProject _wanted;
    private readonly IReadOnlyDictionary<string, RawObject> _result;
    // A writing system that one of the two hid or removed
    private readonly HashSet<string> _hidden;

    private const string TextsUseIt = "liblcm takes or adds a form in the new entry when a meaning that texts use moves";

    private readonly Lazy<HashSet<string>> _gotUsedMeaning;

    /// <param name="ancestor">What both started from</param>
    /// <param name="flex">What the user of FieldWorks had before the sync</param>
    /// <param name="wanted">What should come out</param>
    /// <param name="result">What came out</param>
    public MergeKnownDifferences(RawProject ancestor, RawProject flex, RawProject wanted, RawProject result)
    {
        (_flex, _wanted) = (flex, wanted);
        _result = NewObjectMatcher.UseTargetIds(flex, wanted, result).Objects;
        _hidden = [.. new[] { "CurVernWss", "CurAnalysisWss" }.SelectMany(list => Codes(ancestor, list).Except(Codes(wanted, list)))];
        _gotUsedMeaning = new(() => flex.Objects.Values.Where(o => o.Class == "WfiMorphBundle").SelectMany(o => Items(o, "Sense")).Distinct()
            .Where(sense => EntryOf(flex.Objects, sense) != EntryOf(_result, sense)).Select(sense => EntryOf(_result, sense)).OfType<string>().ToHashSet());
    }

    /// <returns>The reason, or null if nothing excuses it</returns>
    public string? Explain(FindingKind kind, string subject, string id)
    {
        var (before, target, now) = (_flex.Objects.GetValueOrDefault(id), _wanted.Objects.GetValueOrDefault(id), _result.GetValueOrDefault(id));
        return (kind, subject) switch
        {
            (_, RawComparison.RightHomographNumber or RawComparison.CorrectedHomographNumber) => "FLEx had left a wrong homograph number",
            (_, "LexEntry.Pronunciations (EmptyVsMissing)") => "liblcm leaves out an empty list",
            (_, "LexExampleSentence.Example (EmptyVsMissing)") => "FwLite has no empty texts",
            (_, "LexEntry.(custom field) (EmptyVsMissing)") => "liblcm writes an empty custom text",
            (FindingKind.WrongValue, "LexEntry.Pronunciations") when Part(target, "Pronunciations") is not null && Items(before, "Pronunciations").Length == 0 && Items(now, "Pronunciations").Length == 0 => "liblcm leaves out an empty list",
            (FindingKind.WrongValue, "PartOfSpeech.Abbreviation") when before is null => "FwLite doesn't sync the abbreviation of a new part of speech",
            (FindingKind.WrongValue, "CmTranslation.Type") when before is null => "FwLite doesn't sync the type of a new translation",
            (FindingKind.WrongValue, "CmPossibilityList.Possibilities") when Items(target, "Possibilities").Order().SequenceEqual(Items(now, "Possibilities").Order()) => "A new part of speech is at another place",
            (FindingKind.NotApplied, $"LexEntryRef.{RawComparison.Emptied}") => "A complex form reference is emptied, not deleted",
            (FindingKind.NotApplied, $"{RawObject.VariantClass}.{RawComparison.Deleted}") when Items(before, "ComponentLexemes").All(main => !_result.ContainsKey(main)) => "A variant reference stays without its main entry",
            (FindingKind.NotApplied, $"{RawObject.VariantClass}.VariantEntryTypes") when Items(target, "ComponentLexemes").Length == 0 => "FwLite doesn't know a variant reference without a main entry",
            (_, "WfiMorphBundle.Form") when Items(before, "Morph") is [var morph] && !_result.ContainsKey(morph) => "liblcm keeps the text of a deleted form in the texts that use it",
            (_, "WfiMorphBundle.Form" or "WfiMorphBundle.Morph") when Items(before, "Sense") is [var sense] && EntryOf(_flex.Objects, sense) is { } old && EntryOf(_result, sense) is { } entry && old != entry
                => TextsUseIt,
            (FindingKind.WrongValue, $"{RawProject.WritingSystemClass}.special/external-resources" or $"{RawProject.SharedSettingsClass}.SpellCheckingId") when before is null && id.Contains("-Zxxx-") && id.Contains("audio")
                => "New audio gets the fonts and the spelling dictionary of its text",
            (FindingKind.Damaged, $"{RawObject.OtherAllomorphClass}.{RawComparison.Created}") when _gotUsedMeaning.Value.Contains(id.Split(' ')[^1]) => TextsUseIt,
            (FindingKind.WrongValue, "LexEntry.AlternateForms") when _gotUsedMeaning.Value.Contains(id) => TextsUseIt,
            (_, _) when subject.StartsWith($"{RawProject.SharedSettingsClass}.") && _hidden.Contains(id.Split(' ')[^1]) => "#3204: a hidden writing system comes back",
            (_, _) when subject.Split('.') is ["LangProject", var list] && WritingSystemLists.Contains(list) && CodesOf(now, list).Where(code => !_hidden.Contains(code)).SequenceEqual(CodesOf(target, list).Where(code => !_hidden.Contains(code)))
                => "#3204: a hidden writing system comes back",
            _ => null,
        };
    }

    private static string? EntryOf(IReadOnlyDictionary<string, RawObject> objects, string id)
    {
        var obj = objects.GetValueOrDefault(id);
        while (obj is { Class: not "LexEntry", OwnerId: not null }) obj = objects.GetValueOrDefault(obj.OwnerId);
        return obj?.Id;
    }

    /// <summary>FwLite without the writing systems that only it has because one of the two hid or removed them in FLEx</summary>
    public ProjectSnapshot WithoutHidden(ProjectSnapshot fwLite, ProjectSnapshot flex) => fwLite with
    {
        WritingSystems = new WritingSystems
        {
            Vernacular = Shown(fwLite.WritingSystems.Vernacular, flex.WritingSystems.Vernacular),
            Analysis = Shown(fwLite.WritingSystems.Analysis, flex.WritingSystems.Analysis),
        },
    };

    private WritingSystem[] Shown(WritingSystem[] fwLite, WritingSystem[] flex) =>
        [.. fwLite.Where(ws => !_hidden.Contains(ws.WsId.Code) || flex.Any(other => other.WsId == ws.WsId))];

    private static XElement? Part(RawObject? obj, string name) => obj?.Parts.GetValueOrDefault(new(name));
    private static string[] Items(RawObject? obj, string name) => [.. Part(obj, name)?.Elements("objsur").Select(o => o.Attribute("guid")!.Value) ?? []];
    private static string[] CodesOf(RawObject? obj, string list) => Part(obj, list)?.Value.Split(' ', StringSplitOptions.RemoveEmptyEntries) ?? [];
    private static string[] Codes(RawProject project, string list) => CodesOf(project.Objects.Values.Single(o => o.Class == "LangProject"), list);
}
