using SIL.LCModel;
using SIL.LCModel.Core.Cellar;
using SyncChecks.GeneratedProjects;

namespace SyncChecks.RandomFlex;

/// <summary>The objects of one open project by the names that steps use: a class and a number, or the name from the step that created it.</summary>
public class FlexObjects
{
    private readonly Dictionary<string, Guid> _ids = [];
    private readonly Dictionary<Guid, string> _names = [];
    private LcmCache _cache = null!;
    private int _opened;

    public ProjectEditor Editor { get; private set; } = null!;
    public FlexFields Fields { get; private set; } = null!;
    public IReadOnlyCollection<string> Names => _ids.Keys;

    public void Use(LcmCache cache)
    {
        _cache = cache;
        Editor = new ProjectEditor(cache, $"step/{++_opened}");
        Fields = new FlexFields(Editor.Model);
        if (_ids.Count > 0) return;
        // Some get a random id from LibLCM, so that a name only stays the same if it doesn't depend on the id
        foreach (var byClass in Everything().GroupBy(o => o.ClassName))
            foreach (var (number, obj) in byClass.OrderBy(Path, StringComparer.Ordinal).ThenBy(o => o.Guid).Index()) Name(obj, $"{byClass.Key}{number + 1}");

        static string Path(ICmObject obj) => obj.Owner is null or ILexDb ? $"{obj.ShortName}/{obj.Guid}" : $"{Path(obj.Owner)}/{obj.OwningFlid}/{obj.IndexInOwner + 1000}/{obj.ShortName}";
    }

    /// <summary>Everything of the classes that the lexicon's fields are about</summary>
    private IEnumerable<ICmObject> Everything() => Fields.All.Select(f => f.ClassId).Distinct()
        .SelectMany(classId => _cache.ServiceLocator.ObjectRepository.AllInstances(classId).Where(o => o.ClassID == classId))
        .Where(o => o.OwnerOfClass<ILangProject>() is null || o.OwnerOfClass<IText>() is null);

    public void Name(ICmObject obj, string name) => (_ids[name], _names[obj.Guid]) = (obj.Guid, name);

    public Guid Id(string name) => _ids.TryGetValue(name, out var id) ? id : throw new StepNotPossible($"no {name}");

    /// <summary>For something that FwLite creates. It has the name in FieldWorks too, once it is synced.</summary>
    public Guid NewId(string name)
    {
        var id = Guid.NewGuid();
        (_ids[name], _names[id]) = (id, name);
        return id;
    }

    public string? NameOf(ICmObject obj) => _names.GetValueOrDefault(obj.Guid);

    public string? NameOf(Guid id) => _names.GetValueOrDefault(id);

    public ICmObject? Find(string name) => _ids.TryGetValue(name, out var id) && _cache.ServiceLocator.ObjectRepository.TryGetObject(id, out var obj) && obj.IsValidObject ? obj : null;

    public T Get<T>(string name) where T : class, ICmObject => Find(name) as T ?? throw new StepNotPossible($"no {name}");

    public IEnumerable<(string Name, ICmObject Object)> Living() => _ids.Keys.Select(name => (name, Find(name))).Where(o => o.Item2 is not null)!;

    public (ICmObject Object, FlexField Field) Field(string path)
    {
        var at = path.IndexOf('.');
        var obj = Get<ICmObject>(path[..at]);
        var name = path[(at + 1)..].Replace('_', ' ');
        return (obj, Fields.Of(obj.ClassID).FirstOrDefault(f => f.Name == name) ?? throw new StepNotPossible($"no field {path}"));
    }

    /// <summary>What the field can refer to, as far as FieldWorks' screens offer it</summary>
    public IReadOnlyList<ICmObject> Targets(ICmObject obj, FlexField field)
    {
        IEnumerable<ICmObject> found = (obj, field.Name) switch
        {
            (ILexEntryRef, "ComponentLexemes") => Living().Select(o => o.Object).Where(o => o is ILexEntry or ILexSense && o != obj.Owner && o.Owner != obj.Owner),
            (ILexEntryRef reference, "PrimaryLexemes" or "ShowComplexFormsIn") => reference.ComponentLexemesRS,
            (ILexEntryRef { RefType: LexEntryRefTags.krtVariant }, "VariantEntryTypes") => _cache.LangProject.LexDbOA.VariantEntryTypesOA.ReallyReallyAllPossibilities,
            (ILexEntryRef { RefType: LexEntryRefTags.krtComplexForm }, "ComplexEntryTypes") => _cache.LangProject.LexDbOA.ComplexEntryTypesOA.ReallyReallyAllPossibilities,
            (ILexEntryRef, "VariantEntryTypes" or "ComplexEntryTypes") => [],
            (ILexReference relation, "Targets") => ((LexRefTypeTags.MappingTypes)((ILexRefType)relation.Owner).MappingType).ToString() is var type
                ? Living().Select(o => o.Object).Where(o => (o is ILexEntry && !type.StartsWith("kmtSense")) || (o is ILexSense && !type.StartsWith("kmtEntry") || o is ILexSense && type.Contains("OrSense"))) : [],
            (ILexSense sense, "MorphoSyntaxAnalysis") => sense.Entry.MorphoSyntaxAnalysesOC,
            (_, "MainEntriesOrSenses") => [],
            _ when field.IsCustom && Editor.Model.GetFieldListRoot(field.Id) is var list && list != Guid.Empty => ((ICmPossibilityList)_cache.ServiceLocator.GetObject(list)).ReallyReallyAllPossibilities,
            _ when obj.ReferenceTargetOwner(field.Id) is ICmPossibilityList list => list.ReallyReallyAllPossibilities,
            _ => Editor.Model.GetDstClsId(field.Id) is var target and not (0 or CmObjectTags.kClassId) ? _cache.ServiceLocator.ObjectRepository.AllInstances(target) : [],
        };
        return [.. found.Where(o => o != obj && IsA(o.ClassID, Editor.Model.GetDstClsId(field.Id)))];
    }

    private bool IsA(int classId, int baseClass)
    {
        if (baseClass is 0 or CmObjectTags.kClassId) return true;
        for (; classId != 0; classId = Editor.Model.GetBaseClsId(classId)) if (classId == baseClass) return true;
        return false;
    }

    /// <summary>The entry or the list item that an object is part of</summary>
    public static ICmObject Root(ICmObject obj) => obj.Owner is null or ILexDb or ICmPossibilityList or ICmPossibility or ICmFolder ? obj : Root(obj.Owner);

    public static bool IsList(CellarPropertyType type) => type is CellarPropertyType.ReferenceCollection or CellarPropertyType.ReferenceSequence;
    public static bool IsOwning(CellarPropertyType type) => type is CellarPropertyType.OwningAtomic or CellarPropertyType.OwningCollection or CellarPropertyType.OwningSequence;
    public static bool IsText(CellarPropertyType type) => type is CellarPropertyType.String or CellarPropertyType.MultiString or CellarPropertyType.MultiUnicode;
}

/// <summary>Somebody at a screen couldn't do this, so the plan goes on without the step.</summary>
public class StepNotPossible(string reason) : Exception(reason);
