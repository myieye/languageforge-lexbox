using SIL.LCModel;
using SIL.LCModel.Core.Cellar;
using SIL.LCModel.Core.KernelInterfaces;
using SIL.LCModel.Core.Text;

namespace SyncChecks.GeneratedProjects;

/// <summary>
/// Gives every property of every class in <see cref="LexiconModel"/> a value on at least one object.
/// It goes by the property's type, so a property that is new in liblcm gets a value too.
/// </summary>
public class PropertyFiller(ProjectEditor editor)
{
    /// <summary>Text in these properties is in the language of the dictionary; all other text is in an analysis language.</summary>
    private static readonly HashSet<string> VernacularProperties =
    [
        "MoForm.Form", "LexEntry.CitationForm", "LexExampleSentence.Example", "LexPronunciation.Form", "LexSense.Exemplar",
        "PhPhoneme.Name", "PhCode.Representation", "LexReference.Name", "CmPicture.Caption", "PhEnvironment.StringRepresentation",
    ];

    /// <summary>Values that liblcm or FLEx interpret, so filler text would make no sense.</summary>
    private static readonly Dictionary<string, string> MeaningfulText = new()
    {
        ["CmFile.InternalPath"] = FilledInProject.PicturePath,
        ["CmFile.OriginalPath"] = FilledInProject.PicturePath,
        ["CmPossibilityList.WritingSystem"] = "en",
        ["FsOpenFeature.WritingSystem"] = "en",
        ["ReversalIndex.WritingSystem"] = "en",
        ["PhEnvironment.StringRepresentation"] = "/ _ a",
        ["PhEnvironment.AMPLEStringSegment"] = "/ _ a",
    };

    private readonly LexiconModel _lexicon = new(editor.Model);
    private readonly ProjectContents _contents = new(editor.Cache);
    private readonly HashSet<(int Class, int Property)> _filled = [];
    private readonly HashSet<int> _existingClasses = [];

    /// <summary>What kept a property from being filled, by property name.</summary>
    public SortedDictionary<string, string> Problems { get; } = [];

    /// <param name="roots">Where to look for objects to fill. The first object of a class that accepts a value gets it.</param>
    public void Fill(IReadOnlyList<ICmObject> roots)
    {
        // Filling one property can create the object that another one has to refer to
        int before;
        do
        {
            before = _filled.Count;
            foreach (var obj in roots.SelectMany(OwnershipTree).Where(_lexicon.Covers).ToArray()) FindFilled(obj);
            foreach (var obj in roots.SelectMany(OwnershipTree).Where(_lexicon.Covers).ToArray()) FillMissing(obj);
        } while (_filled.Count > before);
    }

    private IEnumerable<ICmObject> OwnershipTree(ICmObject root)
    {
        yield return root;
        foreach (var property in _lexicon.PropertiesOf(root.ClassID))
        {
            var owned = editor.TypeOf(property) switch
            {
                CellarPropertyType.OwningAtomic => [editor.Data.get_ObjectProp(root.Hvo, property)],
                CellarPropertyType.OwningCollection or CellarPropertyType.OwningSequence => editor.Data.VecProp(root.Hvo, property),
                _ => [],
            };
            foreach (var hvo in owned.Where(hvo => hvo != 0))
                foreach (var obj in OwnershipTree(editor.Cache.ServiceLocator.GetObject(hvo)))
                    yield return obj;
        }
    }

    private void FindFilled(ICmObject obj)
    {
        _existingClasses.Add(obj.ClassID);
        foreach (var property in _lexicon.CoveredPropertiesOf(obj.ClassID))
            if (_contents.Read(obj, property) is not null) _filled.Add((obj.ClassID, property));
    }

    private void FillMissing(ICmObject obj)
    {
        foreach (var property in _lexicon.CoveredPropertiesOf(obj.ClassID))
        {
            if (_filled.Contains((obj.ClassID, property)) && !OwnsMissingClass(property)) continue;
            var name = _lexicon.NameOf(obj.ClassID, property);
            if (FilledInProject.CannotBeFilled.ContainsKey(name)) continue;
            try
            {
                Fill(obj, property);
            }
            catch (Exception e)
            {
                Problems[name] = $"{e.GetType().Name}: {e.Message}";
                continue;
            }
            if (_contents.Read(obj, property) is null)
            {
                Problems.TryAdd(name, "nothing to fill it with");
                continue;
            }
            _filled.Add((obj.ClassID, property));
            Problems.Remove(name);
        }
    }

    private bool OwnsMissingClass(int property) =>
        editor.TypeOf(property) is CellarPropertyType.OwningCollection or CellarPropertyType.OwningSequence
        && MissingClasses(property).Any();

    // The items of a list have the class that the list says, so they don't count here
    private IEnumerable<int> MissingClasses(int property) =>
        _lexicon.CanBeAnything(property) || IsPossibility(editor.Model.GetDstClsId(property))
            ? []
            : _lexicon.ConcreteClassesOf(editor.Model.GetDstClsId(property))
                .Where(c => _lexicon.Classes.Contains(c) && !_existingClasses.Contains(c));

    private bool IsPossibility(int classId) => InheritsFrom(classId, CmPossibilityTags.kClassId);

    private bool InheritsFrom(int classId, int baseClassId)
    {
        for (; classId != 0; classId = editor.Model.GetBaseClsId(classId))
            if (classId == baseClassId) return true;
        return false;
    }

    private void Fill(ICmObject obj, int property)
    {
        var (data, hvo) = (editor.Data, obj.Hvo);
        var declaredName = $"{editor.Model.GetOwnClsName(property)}.{editor.Model.GetFieldName(property)}";
        switch (editor.TypeOf(property))
        {
            case CellarPropertyType.Boolean:
                data.SetBoolean(hvo, property, true);
                break;
            case CellarPropertyType.Integer:
                data.SetInt(hvo, property, 1);
                break;
            case CellarPropertyType.Time:
                data.SetDateTime(hvo, property, new DateTime(2001, 2, 3, 4, 5, 6));
                break;
            case CellarPropertyType.GenDate:
                data.SetGenDate(hvo, property, new GenDate(GenDate.PrecisionType.Approximate, 2, 3, 1950, true));
                break;
            case CellarPropertyType.Guid:
                data.SetGuid(hvo, property, StableGuids.For(declaredName));
                break;
            case CellarPropertyType.Binary:
                data.SetUnknown(hvo, property, TsStringUtils.MakeProps("Normal", editor.Ws("en")));
                break;
            case CellarPropertyType.Unicode:
                var plainText = MeaningfulText.GetValueOrDefault(declaredName, $"filled {declaredName}");
                data.SetUnicode(hvo, property, plainText, plainText.Length);
                break;
            case CellarPropertyType.String:
                data.SetString(hvo, property, TextFor(declaredName, WritingSystemsOf(declaredName)[0]));
                break;
            case CellarPropertyType.MultiString or CellarPropertyType.MultiUnicode:
                foreach (var ws in WritingSystemsOf(declaredName))
                    data.SetMultiStringAlt(hvo, property, editor.Ws(ws), TextFor(declaredName, ws));
                break;
            case CellarPropertyType.OwningAtomic:
                if (ClassesToCreate(obj, property).FirstOrDefault() is var ownedClass and not 0) editor.Create(obj, property, ownedClass);
                break;
            case CellarPropertyType.OwningCollection or CellarPropertyType.OwningSequence:
                foreach (var classId in ClassesToCreate(obj, property).ToArray())
                {
                    editor.Create(obj, property, classId);
                    _existingClasses.Add(classId);
                }
                break;
            case CellarPropertyType.ReferenceAtomic:
                if (Targets(obj, property).FirstOrDefault() is { } target) data.SetObjProp(hvo, property, target.Hvo);
                break;
            case CellarPropertyType.ReferenceCollection or CellarPropertyType.ReferenceSequence:
                editor.SetReferences(obj, property, [.. Targets(obj, property).Take(2)]);
                break;
        }
    }

    private static string[] WritingSystemsOf(string declaredName) =>
        VernacularProperties.Contains(declaredName) ? FilledInProject.VernacularWritingSystems : FilledInProject.AnalysisWritingSystems;

    private ITsString TextFor(string declaredName, string ws) =>
        editor.Text(MeaningfulText.GetValueOrDefault(declaredName, $"filled {declaredName} ({ws})"), ws);

    /// <summary>One of each class that doesn't exist yet, or else one of the first class that fits.</summary>
    private IEnumerable<int> ClassesToCreate(ICmObject owner, int property)
    {
        var classId = editor.Model.GetDstClsId(property);
        if (_lexicon.CanBeAnything(property)) return [];
        if (IsPossibility(classId))
            return [owner is ICmPossibilityList { ItemClsid: not 0 } list ? list.ItemClsid : owner is ICmPossibility ? owner.ClassID : classId];
        var missing = MissingClasses(property).ToArray();
        return missing.Length > 0 ? missing : _lexicon.ConcreteClassesOf(classId).Where(_lexicon.Classes.Contains).Take(1);
    }

    private IEnumerable<ICmObject> Targets(ICmObject obj, int property)
    {
        var classId = editor.Model.GetDstClsId(property);
        var list = editor.Model.IsCustom(property)
            ? editor.Cache.ServiceLocator.GetObject(editor.Model.GetFieldListRoot(property))
            : IsPossibility(classId) ? obj.ReferenceTargetOwner(property) : null;
        if (list is ICmPossibilityList possibilities && possibilities.PossibilitiesOS.Count > 0)
            // From the end, because that is where the generated items are, and nested ones first
            return possibilities.ReallyReallyAllPossibilities.Where(item => InheritsFrom(item.ClassID, classId)).Reverse();
        return editor.Cache.ServiceLocator.ObjectRepository.AllInstances(classId)
            .Where(target => target != obj && classId != CmObjectTags.kClassId)
            .OrderBy(target => target.Hvo);
    }
}
