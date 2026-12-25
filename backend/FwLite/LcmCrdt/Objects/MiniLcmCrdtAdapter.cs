using System.Text.Json.Serialization;
using SIL.Harmony;
using SIL.Harmony.Adapters;
using SIL.Harmony.Core;

namespace LcmCrdt.Objects;

public class MiniLcmCrdtAdapter : ICustomAdapter<MiniLcmCrdtAdapter, IObjectWithId>
{
    public static string AdapterTypeName => "MiniLcmCrdtAdapter";

    public MiniLcmCrdtAdapter(IObjectWithId obj)
    {
        Obj = obj;
        // Snapshots from before custom fields have none. Null means "not known", but here it is known that there are no values
        if (obj is IHasCustomFields { CustomFields: null } withCustomFields) withCustomFields.CustomFields = new();
    }

    public IObjectWithId Obj { get; set; }

    [JsonIgnore]
    public Guid Id => Obj.Id;

    [JsonIgnore]
    public DateTimeOffset? DeletedAt
    {
        get => Obj.DeletedAt;
        set => Obj.DeletedAt = value;
    }

    public Guid[] GetReferences()
    {
        return Obj.GetReferences();
    }

    public void RemoveReference(Guid id, CommitBase commit)
    {
        Obj.RemoveReference(id, commit.DateTime);
    }

    public IObjectBase Copy()
    {
        return Create(Obj.Copy());
    }

    public string GetObjectTypeName()
    {
        return GetObjectTypeName(Obj.GetType());
    }

    public static string GetObjectTypeName(Type type)
    {
        //todo we might not want to do this as a refactor rename of any of our objects will cause problems
        //however for now we will just special case that if it happens
        return type.Name;
    }

    [JsonIgnore]
    public object DbObject => Obj;

    public static MiniLcmCrdtAdapter Create(IObjectWithId obj)
    {
        return new MiniLcmCrdtAdapter(obj);
    }
}
