using SIL.LCModel;
using SIL.LCModel.Core.Cellar;
using SIL.LCModel.Infrastructure;

namespace SyncChecks.GeneratedProjects;

/// <summary>Which classes and properties of liblcm's model the filled-in project has to cover.</summary>
public class LexiconModel(IFwMetaDataCacheManaged model)
{
    /// <summary>
    /// Everything a project owns is covered, apart from these classes and what only they own.
    /// A class that a new liblcm adds is therefore covered until someone lists it here.
    /// </summary>
    public static readonly IReadOnlyDictionary<string, string> NotLexicon = new Dictionary<string, string>
    {
        ["LangProject"] = "project settings; what it owns is covered",
        ["RnResearchNbk"] = "the Notebook area",
        ["Scripture"] = "Scripture data, which FLEx only imports",
        ["DsDiscourseData"] = "discourse charts, in the Texts & Words area",
        ["Segment"] = "the analysis of a text",
        ["TextTag"] = "the analysis of a text",
        ["StFootnote"] = "footnotes, which only Scripture uses",
        ["ScrTxtPara"] = "paragraphs of Scripture",
        ["StJournalText"] = "nothing in FLEx creates one",
        ["CmAgent"] = "who analysed a text: a person or a parser",
        ["CmAnnotation"] = "the old way to store the analysis of a text",
        ["CmAnnotationDefn"] = "the old way to store the analysis of a text",
        ["ChkTerm"] = "Scripture key terms",
        ["CmFilter"] = "saved filters of a list view",
        ["CmOverlay"] = "settings for tagging texts",
        ["UserConfigAcct"] = "settings of a user",
        ["UserAppFeatAct"] = "settings of a user",
        ["WfiWordSet"] = "lists of words to test the parser with",
        ["Publication"] = "page layout for printing, not the publications of a dictionary",
        ["PubHFSet"] = "page layout for printing",
        ["CmResource"] = "records which versions of built-in data were loaded",
    };

    private int[]? _classes;

    public int[] Classes => _classes ??= [.. FindClasses().Order()];

    public bool Covers(ICmObject obj) => Classes.Contains(obj.ClassID);

    /// <summary>The properties that are stored in the file, custom fields included.</summary>
    public IEnumerable<int> PropertiesOf(int classId) =>
        model.GetFields(classId, true, (int)CellarPropertyTypeFilter.All)
            .Where(property => !model.get_IsVirtual(property) && !IsAboutEveryObject(property))
            .Order();

    /// <summary>The properties that need a value: not the ones that can only hold objects of a class that is left out.</summary>
    public IEnumerable<int> CoveredPropertiesOf(int classId) =>
        PropertiesOf(classId).Where(property => model.GetDstClsId(property) is 0 or CmObjectTags.kClassId || !IsLeftOut(model.GetDstClsId(property)));

    public string NameOf(int classId, int property) => $"{model.GetClassName(classId)}.{model.GetFieldName(property)}";

    // The class, id and owner of an object, which liblcm lists as properties of CmObject
    private bool IsAboutEveryObject(int property) => property < 1000;

    private HashSet<int> FindClasses()
    {
        var found = new HashSet<int>();
        // Entries and the lists that users add have no owner
        var toVisit = new Queue<int>([LangProjectTags.kClassId, LexEntryTags.kClassId, CmCustomItemTags.kClassId]);
        while (toVisit.TryDequeue(out var classId))
        {
            if (IsLeftOut(classId) && classId != LangProjectTags.kClassId) continue;
            if (!model.GetAbstract(classId) && classId != LangProjectTags.kClassId && !found.Add(classId)) continue;
            foreach (var property in PropertiesOf(classId).Where(p => IsOwning(p) && !CanBeAnything(p)))
                foreach (var ownedClass in ConcreteClassesOf(model.GetDstClsId(property)))
                    if (!found.Contains(ownedClass)) toVisit.Enqueue(ownedClass);
        }
        return found;
    }

    /// <summary>True if the model doesn't say what class the target has, for example a component, which is an entry or a sense.</summary>
    public bool CanBeAnything(int property) => model.GetDstClsId(property) == CmObjectTags.kClassId;

    public IEnumerable<int> ConcreteClassesOf(int classId) =>
        model.GetAllSubclasses(classId).Append(classId).Distinct().Where(c => c != 0 && !model.GetAbstract(c)).Order();

    private bool IsLeftOut(int classId)
    {
        for (; classId != 0; classId = model.GetBaseClsId(classId))
            if (NotLexicon.ContainsKey(model.GetClassName(classId))) return true;
        return false;
    }

    private bool IsOwning(int property) =>
        ((CellarPropertyType)model.GetFieldType(property) & (CellarPropertyType)CellarPropertyTypeFilter.VirtualMask)
        is CellarPropertyType.OwningAtomic or CellarPropertyType.OwningCollection or CellarPropertyType.OwningSequence;
}
