using System.Globalization;
using System.Text.RegularExpressions;
using SIL.LCModel;
using SIL.LCModel.Core.Cellar;
using SIL.LCModel.Core.KernelInterfaces;
using SIL.LCModel.Core.Text;

namespace SyncChecks.GeneratedProjects;

/// <summary>Reads every stored property of every object through liblcm, whatever its class.</summary>
public partial class ProjectContents(LcmCache cache)
{
    private readonly ProjectEditor _editor = new(cache, "read-only");
    private readonly LexiconModel _lexicon = new(new ProjectEditor(cache, "read-only").Model);

    /// <summary>The values that are set, by object and property. Two equal results mean that nothing was lost.</summary>
    public SortedDictionary<string, string> Read()
    {
        var values = new SortedDictionary<string, string>(StringComparer.Ordinal);
        foreach (var obj in cache.ServiceLocator.ObjectRepository.AllInstances())
        {
            values[$"{obj.ClassName} {obj.Guid}"] = $"owned by {obj.Owner?.Guid}";
            foreach (var property in _lexicon.PropertiesOf(obj.ClassID))
                if (Read(obj, property) is { } value)
                    values[$"{obj.ClassName} {obj.Guid} {_editor.Model.GetFieldName(property)}"] = value;
        }
        return values;
    }

    /// <summary>
    /// The same values without what differs each time a project is generated:
    /// the ids that liblcm doesn't let us choose, the times when objects were made and changed, and the folder it is in.
    /// </summary>
    public string[] ReadWithoutIds() =>
        [.. Read().Select(value => ChangingPart().Replace($"{value.Key}: {value.Value}", "*").Replace(cache.ProjectId.ProjectFolder, "*"))
            .Order(StringComparer.Ordinal)];

    [GeneratedRegex("[0-9a-f]{8}(-[0-9a-f]{4}){3}-[0-9a-f]{12}|(?<=Date(Created|Modified): ).*")]
    private static partial Regex ChangingPart();

    /// <summary>Null if the property has its default value: empty, 0 or false.</summary>
    public string? Read(ICmObject obj, int property)
    {
        var (data, hvo) = (_editor.Data, obj.Hvo);
        switch (_editor.TypeOf(property))
        {
            case CellarPropertyType.Boolean:
                return data.get_BooleanProp(hvo, property) ? "true" : null;
            case CellarPropertyType.Integer:
                return data.get_IntProp(hvo, property) is var number and not 0 ? number.ToString(CultureInfo.InvariantCulture) : null;
            case CellarPropertyType.Time:
                // The file stores milliseconds
                return data.get_DateTime(hvo, property) is var time && time != default ? time.ToString("yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture) : null;
            case CellarPropertyType.GenDate:
                return data.get_GenDateProp(hvo, property) is { IsEmpty: false } date ? date.ToSortString() : null;
            case CellarPropertyType.Guid:
                return data.get_GuidProp(hvo, property) is var guid && guid != Guid.Empty ? guid.ToString() : null;
            case CellarPropertyType.Binary:
                return data.get_UnknownProp(hvo, property) is ITsTextProps props ? TsStringUtils.GetXmlRep(props, cache.WritingSystemFactory) : null;
            case CellarPropertyType.Unicode:
                return data.get_UnicodeProp(hvo, property) is { Length: > 0 } text ? text : null;
            case CellarPropertyType.String:
                return data.get_StringProp(hvo, property) is { Length: > 0 } styled ? Describe(styled) : null;
            case CellarPropertyType.MultiString or CellarPropertyType.MultiUnicode:
                return Read(data.get_MultiStringProp(hvo, property));
            case CellarPropertyType.OwningAtomic or CellarPropertyType.ReferenceAtomic:
                return data.get_ObjectProp(hvo, property) is var target and not 0 ? GuidOf(target) : null;
            case CellarPropertyType.OwningSequence or CellarPropertyType.ReferenceSequence:
                return data.VecProp(hvo, property) is { Length: > 0 } sequence ? string.Join(" ", sequence.Select(GuidOf)) : null;
            case CellarPropertyType.OwningCollection or CellarPropertyType.ReferenceCollection:
                return data.VecProp(hvo, property) is { Length: > 0 } collection ? string.Join(" ", collection.Select(GuidOf).Order()) : null;
            case var unknown:
                throw new NotSupportedException($"{_lexicon.NameOf(obj.ClassID, property)} has type {unknown}, which no property had when this was written");
        }
    }

    private string? Read(ITsMultiString text)
    {
        var alternatives = Enumerable.Range(0, text.StringCount)
            .Select(i => (Text: text.GetStringFromIndex(i, out var ws), Ws: ws))
            .Where(alternative => alternative.Text.Length > 0)
            .Select(alternative => $"{cache.WritingSystemFactory.GetStrFromWs(alternative.Ws)}: {Describe(alternative.Text)}")
            .Order(StringComparer.Ordinal)
            .ToArray();
        return alternatives.Length > 0 ? string.Join("\n", alternatives) : null;
    }

    private string Describe(ITsString text) => TsStringUtils.GetXmlRep(text, cache.WritingSystemFactory, 0, true);

    private string GuidOf(int hvo) => cache.ServiceLocator.GetObject(hvo).Guid.ToString();
}
