using SIL.LCModel;
using SIL.LCModel.Core.Cellar;
using SIL.LCModel.Infrastructure;
using SyncChecks.GeneratedProjects;
using SyncChecks.RawFwData;

namespace SyncChecks.RandomFlex;

public enum Mark
{
    /// <summary>Nobody has said yet what sync does with it.</summary>
    Missing,
    /// <summary>A change has to reach FwLite.</summary>
    Synced,
    /// <summary>FwLite shows a part of it, or something made of it, so a change can get lost on the way.</summary>
    KnownGap,
    /// <summary>FwLite knows nothing of it, so every value has to stay as it is.</summary>
    KeptUntouched,
}

/// <param name="Class">The class of the object, not the one that declares the field</param>
public record FlexField(int ClassId, string Class, int Id, string Name, CellarPropertyType Type, bool IsCustom)
{
    public override string ToString() => $"{Class}.{(IsCustom ? "(custom field)" : Name)}";
}

/// <summary>Every field of a lexicon, from LibLCM's own model: an entry and all that it owns, the items of the lists, lexical relations and the reversal index.</summary>
public class FlexFields
{
    private static readonly string[] Roots = ["LexEntry", "CmPossibility", "LexReference", "ReversalIndex", "CmFile", "CmMedia"];

    private static readonly Dictionary<string, string> KnownGaps = new()
    {
        ["LexEntry.EntryRefs"] = "Their order",
        ["LexEntry.MorphoSyntaxAnalyses"] = "Only the part of speech of a sense",
        ["LexSense.MorphoSyntaxAnalysis"] = "Only its part of speech",
        ["LexSense.Senses"] = "Subsenses are shown as senses of the entry",
        ["LexSense.DoNotPublishIn"] = "Only those of the entry",
        ["LexEntry.AlternateForms"] = "FwLite doesn't have them, but FieldWorks searches them",
        ["LexEntryRef.RefType"] = "Changing it makes another object of it",
        ["CmTranslation.Type"] = "Every new translation is a free translation",
        ["PartOfSpeech.SubPossibilities"] = "All are in one list",
        ["CmPossibility(publication).SubPossibilities"] = "All are in one list",
        ["CmPossibility(publication).IsProtected"] = "Read as the main publication, never changed",
        ["ReversalIndexEntry.ReversalForm"] = "Only read",
        ["ReversalIndexEntry.Senses"] = "Only read",
        ["ReversalIndexEntry.Subentries"] = "Only read",
        ["ReversalIndex.Entries"] = "Only read",
        ["CmFile.InternalPath"] = "The file of a picture",
        ["CmSemanticDomain.Name"] = "Synced, but the comparison of the files doesn't demand it",
        ["CmSemanticDomain.Abbreviation"] = "As its name: it is the code",
        ["CmSemanticDomain.Description"] = "As its name",
        ["CmSemanticDomain.SubPossibilities"] = "All are in one list",
        ["LexEntryType.Name"] = "As the name of a semantic domain",
        ["LexEntryType.SubPossibilities"] = "All are in one list",
        ["LexEntryInflType.Name"] = "As the name of a semantic domain",
        ["LexEntryInflType.SubPossibilities"] = "All are in one list",
        ["MoStemMsa.PartOfSpeech"] = "The part of speech of a sense",
        ["MoInflAffMsa.PartOfSpeech"] = "The part of speech of a sense",
        ["MoUnclassifiedAffixMsa.PartOfSpeech"] = "The part of speech of a sense",
        ["MoDerivAffMsa.FromPartOfSpeech"] = "The part of speech of a sense",
        ["MoDerivStepMsa.PartOfSpeech"] = "The part of speech of a sense",
    };

    /// <summary>The checks have a rule of their own for the date of a change.</summary>
    private const string DateModified = "DateModified";

    public IReadOnlyList<FlexField> All { get; }
    private readonly Dictionary<int, FlexField[]> _byClass;
    public IReadOnlyList<FlexField> Of(int classId) => _byClass.GetValueOrDefault(classId, []);

    public FlexFields(IFwMetaDataCacheManaged model)
    {
        var lexicon = new LexiconModel(model);
        var classes = new HashSet<int>();
        var toVisit = new Queue<int>(Roots.SelectMany(name => lexicon.ConcreteClassesOf(model.GetClassId(name))));
        while (toVisit.TryDequeue(out var classId))
        {
            if (!lexicon.Classes.Contains(classId) || !classes.Add(classId)) continue;
            foreach (var property in lexicon.PropertiesOf(classId))
            {
                var target = model.GetDstClsId(property);
                if (TypeOf(model, property) is CellarPropertyType.OwningAtomic or CellarPropertyType.OwningCollection or CellarPropertyType.OwningSequence && target is not (0 or CmObjectTags.kClassId))
                    foreach (var owned in lexicon.ConcreteClassesOf(target)) toVisit.Enqueue(owned);
            }
        }
        All = [.. classes.Order().SelectMany(classId => lexicon.PropertiesOf(classId)
            .Select(id => new FlexField(classId, model.GetClassName(classId), id, model.GetFieldName(id), TypeOf(model, id), model.IsCustom(id)))
            .Where(field => field.Name != DateModified))];
        _byClass = All.GroupBy(f => f.ClassId).ToDictionary(g => g.Key, g => g.ToArray());
    }

    private static CellarPropertyType TypeOf(IFwMetaDataCacheManaged model, int property) =>
        (CellarPropertyType)(model.GetFieldType(property) & (int)CellarPropertyTypeFilter.VirtualMask);

    /// <summary>The names that the files' own comparison has for a field. It splits some classes by what the object is for.</summary>
    public static IEnumerable<string> RawNames(FlexField field)
    {
        string[] classes = field.Class switch
        {
            "LexEntryRef" => [field.Class, RawObject.VariantClass],
            "MoStemAllomorph" or "MoAffixAllomorph" => [field.Class, RawObject.OtherAllomorphClass],
            "CmTranslation" => [field.Class, RawObject.OtherTranslationClass],
            "CmPossibility" => [field.Class, RawObject.PublicationClass],
            _ => [field.Class],
        };
        return classes.Select(name => $"{name}.{(field.IsCustom ? "(custom field)" : field.Name)}");
    }

    public static Mark MarkOf(string rawName) => FwLiteSupport.Of(rawName) switch
    {
        Support.Supported => Mark.Synced,
        Support.Unlisted => Mark.Missing,
        _ => KnownGaps.ContainsKey(rawName) ? Mark.KnownGap : Mark.KeptUntouched,
    };

    public static IEnumerable<string> ListedGaps => KnownGaps.Keys;

    /// <summary>The marks as they were last agreed on, so that a new field or another mark is seen.</summary>
    public static IReadOnlyDictionary<string, Mark> Agreed { get; } = File.ReadLines(Path.Combine(AppContext.BaseDirectory, "RandomFlex", "flex-fields.tsv"))
        .Select(line => line.Split('\t')).ToDictionary(line => line[0], line => Enum.Parse<Mark>(line[1]));
}
