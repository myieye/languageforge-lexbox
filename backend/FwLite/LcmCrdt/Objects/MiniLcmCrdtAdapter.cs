using System.Text.Json.Serialization;
using LcmCrdt.Changes.Dynamic;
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
        set
        {
            Obj.DeletedAt = value;
            // Somebody deleted the link on purpose, also if a merge had dropped it before. Then an undo of the merge doesn't bring it back
            if (value is null) return;
            if (Obj is ComplexFormComponent component) component.DroppedByMerge = false;
            if (Obj is Variant variant) variant.DroppedByMerge = false;
            // The same for an entry or sense: the delete that undoes its merge, see MergeReactions, doesn't bring it back
            if (Obj is IMergeable { Merged: { } merged } mergeable) mergeable.Merged = merged with { IsDeletedToo = true };
        }
    }

    public Guid[] GetReferences()
    {
        return Obj.GetReferences();
    }

    public IEnumerable<string> GetLookupKeys() => Obj is Entry entry ? HomographGroup.LookupKeys(entry) : [];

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
