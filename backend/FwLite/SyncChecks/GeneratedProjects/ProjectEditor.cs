using System.Reflection;
using SIL.LCModel;
using SIL.LCModel.Application;
using SIL.LCModel.Core.Cellar;
using SIL.LCModel.Core.KernelInterfaces;
using SIL.LCModel.Core.Text;
using SIL.LCModel.DomainServices;
using SIL.LCModel.Infrastructure;

namespace SyncChecks.GeneratedProjects;

/// <summary>Creates objects and sets properties by name, for any class liblcm knows.</summary>
/// <param name="idSeed">Keeps the ids of different projects apart</param>
public class ProjectEditor(LcmCache cache, string idSeed)
{
    private readonly Dictionary<string, int> _created = [];

    public LcmCache Cache => cache;
    public ISilDataAccessManaged Data { get; } = (ISilDataAccessManaged)cache.DomainDataByFlid;
    public IFwMetaDataCacheManaged Model { get; } = (IFwMetaDataCacheManaged)cache.MetaDataCacheAccessor;

    public T Get<T>(string id) where T : ICmObject => (T)cache.ServiceLocator.GetObject(Guid.Parse(id));

    public int Ws(string tag) => cache.WritingSystemFactory.GetWsFromStr(tag) is var handle and not 0
        ? handle
        : throw new ArgumentException($"The project has no writing system '{tag}'");

    public int Property(ICmObject obj, string name) => Model.GetFieldId2(obj.ClassID, name, true);

    public Guid NextId(string className)
    {
        var number = _created[className] = _created.GetValueOrDefault(className) + 1;
        return StableGuids.For($"{idSeed}/{className}/{number}");
    }

    /// <summary>
    /// Adds an object to the end of an owning property. Its id is fixed if the class's factory accepts one;
    /// otherwise liblcm gives it a random one.
    /// </summary>
    public ICmObject Create(ICmObject owner, int property, int classId) =>
        CreateWithId(owner, property, classId) ?? cache.ServiceLocator.GetObject(
            Data.MakeNewObject(classId, owner.Hvo, property, PositionAtEnd(owner, property)));

    public T Create<T>(ICmObject owner, string property) where T : ICmObject =>
        (T)Create(owner, Property(owner, property), Model.GetClassId(typeof(T).Name[1..]));

    public ILexEntry CreateEntry() =>
        cache.ServiceLocator.GetInstance<ILexEntryFactory>().Create(NextId("LexEntry"), cache.LangProject.LexDbOA);

    /// <summary>A list that belongs to no property, which is how FLEx stores the lists that users add.</summary>
    public ICmPossibilityList CreateCustomList(string name)
    {
        var list = cache.ServiceLocator.GetInstance<ICmPossibilityListFactory>().CreateUnowned(NextId("CmPossibilityList"), name, Ws("en"));
        list.ItemClsid = CmCustomItemTags.kClassId;
        list.WsSelector = WritingSystemServices.kwsAnals;
        return list;
    }

    private int PositionAtEnd(ICmObject owner, int property) => TypeOf(property) switch
    {
        CellarPropertyType.OwningAtomic => -2,
        CellarPropertyType.OwningCollection => -1,
        _ => Data.get_VecSize(owner.Hvo, property),
    };

    private ICmObject? CreateWithId(ICmObject owner, int property, int classId)
    {
        var className = Model.GetClassName(classId);
        var factoryType = typeof(ILexEntryFactory).Assembly.GetType($"SIL.LCModel.I{className}Factory");
        var create = factoryType?.GetMethods().FirstOrDefault(method => AcceptsIdAndOwner(method, owner));
        if (create is null || !IsWhereFactoriesPutObjects(owner, property)) return null;
        var factory = cache.ServiceLocator.GetInstance(factoryType!);
        return (ICmObject)create.Invoke(factory, [NextId(className), owner])!;
    }

    private static bool AcceptsIdAndOwner(MethodInfo method, ICmObject owner) =>
        method.Name == "Create"
        && method.GetParameters() is [var id, var ownerParameter]
        && id.ParameterType == typeof(Guid)
        && ownerParameter.ParameterType.IsInstanceOfType(owner);

    // LexSense is the only class that owns the same kind of object in several properties, e.g. in Senses and in ExtendedNote
    private bool IsWhereFactoriesPutObjects(ICmObject owner, int property) =>
        Model.GetFieldName(property) is "Possibilities" or "SubPossibilities" or "Senses" or "Examples" or "Members"
            or "Types" or "Features" or "Values" or "BoundaryMarkers"
        && owner is not ILexExtendedNote;

    public CellarPropertyType TypeOf(int property) =>
        (CellarPropertyType)(Model.GetFieldType(property) & (int)CellarPropertyTypeFilter.VirtualMask);

    public ITsString Text(string text, string ws) => TsStringUtils.MakeString(text, Ws(ws));

    public void Set(ICmObject obj, string property, params (string ws, string text)[] alternatives)
    {
        foreach (var (ws, text) in alternatives)
            Data.SetMultiStringAlt(obj.Hvo, Property(obj, property), Ws(ws), Text(text, ws));
    }

    public void SetReferences(ICmObject obj, int property, params ICmObject[] targets) =>
        Data.Replace(obj.Hvo, property, 0, Data.get_VecSize(obj.Hvo, property), [.. targets.Select(t => t.Hvo)], targets.Length);
}
