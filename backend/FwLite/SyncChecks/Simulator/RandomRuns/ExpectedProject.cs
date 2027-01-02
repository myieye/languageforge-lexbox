using System.Globalization;
using SyncChecks.Checks;
using static SyncChecks.Simulator.RandomRuns.PlanObjects;

namespace SyncChecks.Simulator.RandomRuns;

/// <summary>Where an edit comes in the history that everybody shares. Later edits win.</summary>
public record HistoryPosition(DateTimeOffset Time, long Counter, Guid CommitId) : IComparable<HistoryPosition>
{
    public int CompareTo(HistoryPosition? other) => other is null ? 1 : (Time, Counter, CommitId).CompareTo((other.Time, other.Counter, other.CommitId));
}

/// <summary>
/// Works out from the log alone what a project has to look like, when only FwLite users have edited it. The oracle for FLEx users has to accept
/// several results. Here the order of the commits decides everything:
/// - A later value replaces an earlier one.
/// - A delete also deletes what is in the object, and links to it. Edits of a deleted object do nothing.
/// - What is created in, or moved to, a deleted object is deleted.
/// - Creating a deleted object brings it back with new contents. Creating one that is there does nothing.
/// </summary>
public class ExpectedProject
{
    public const string Order = "(position)";
    public const string ComponentEntry = "(component)";

    private readonly HashSet<string> _objects;
    private readonly Dictionary<Field, string?> _values;

    private ExpectedProject(PlaceState start)
    {
        _objects = [.. start.Objects];
        _values = new(start.Values);
    }

    /// <param name="positions">The place of each edit in the history, by its number</param>
    public static PlaceState After(PlaceState start, EditLog log, IReadOnlyDictionary<int, HistoryPosition> positions)
    {
        var project = new ExpectedProject(start);
        foreach (var commit in log.Edits.GroupBy(edit => positions[edit.Number]).OrderBy(commit => commit.Key)) project.Apply([.. commit]);
        return project.Read();
    }

    private void Apply(IReadOnlyList<Edit> commit)
    {
        // The values that a new object starts with are logged as edits of the same commit
        var ignored = new HashSet<string>();
        foreach (var edit in commit)
        {
            switch (edit)
            {
                case Creation creation when _objects.Contains(creation.Object):
                    ignored.Add(creation.Object);
                    break;
                case Creation creation:
                    foreach (var old in FieldsOf(creation.Object)) _values.Remove(old);
                    var values = commit.OfType<ValueEdit>().Where(value => value.Field.Object == creation.Object).ToArray();
                    foreach (var value in values) _values[value.Field] = value.Value;
                    ignored.Add(creation.Object);
                    ClearDeletedReferences(creation.Object);
                    if (MayExist(creation.Object)) _objects.Add(creation.Object);
                    break;
                case ValueEdit value when _objects.Contains(value.Field.Object) && !ignored.Contains(value.Field.Object):
                    _values[value.Field] = value.Value;
                    ClearDeletedReferences(value.Field.Object);
                    if (value.Field.Name == Field.Owner && !_objects.Contains(value.Value!)) Delete(value.Field.Object);
                    break;
                case Deletion deletion when _objects.Contains(deletion.Object):
                    Delete(deletion.Object);
                    break;
            }
        }
    }

    private void Delete(string name)
    {
        _objects.Remove(name);
        foreach (var (field, _) in _values.Where(value => value.Value == name && _objects.Contains(value.Key.Object)).ToArray())
        {
            if (field.Name is Field.Owner or ComponentEntry) Delete(field.Object);
            else _values[field] = null;
        }
    }

    private void ClearDeletedReferences(string name)
    {
        var field = new Field(name, FinalState.PartOfSpeech);
        if (_values.GetValueOrDefault(field) is { } partOfSpeech && !_objects.Contains(partOfSpeech)) _values[field] = null;
    }

    private bool MayExist(string name)
    {
        if (OwnerOf(name) is not { } owner) return true;
        if (!_objects.Contains(owner)) return false;
        if (Field.ClassOf(name) != ComponentClass) return true;
        var component = ComponentOf(name);
        // An entry can't have the same component twice, or be a part of itself
        return _objects.Contains(component) && !Links().Any(link => OwnerOf(link) == owner && ComponentOf(link) == component) && !IsPartOf(owner, component);
    }

    private bool IsPartOf(string part, string whole) => part == whole || Links().Where(link => ComponentOf(link) == part).Any(link => IsPartOf(OwnerOf(link)!, whole));

    private IEnumerable<string> Links() => _objects.Where(name => Field.ClassOf(name) == ComponentClass);

    private string? OwnerOf(string name) => _values.GetValueOrDefault(new(name, Field.Owner));

    private string ComponentOf(string link) => _values[new(link, ComponentEntry)]!;

    private IEnumerable<Field> FieldsOf(string name) => _values.Keys.Where(field => field.Object == name).ToArray();

    private PlaceState Read() => State(_objects, _values);

    /// <summary>Leaves out what can't be seen: contents of deleted objects, and empty values.</summary>
    public static PlaceState State(IReadOnlySet<string> objects, IReadOnlyDictionary<Field, string?> values)
    {
        var visible = values.Where(value => objects.Contains(value.Key.Object) && !string.IsNullOrEmpty(value.Value)).ToDictionary();
        var lists = visible.Where(value => value.Key.Name == Field.Owner)
            .GroupBy(value => (Owner: value.Value!, Class: Field.ClassOf(value.Key.Object)), value => value.Key.Object)
            .ToDictionary(list => $"{list.Key.Class} of {list.Key.Owner}", list => list.OrderBy(PositionOf).ThenBy(IdOf).ToArray());
        return new PlaceState(objects, visible, lists);

        double PositionOf(string name) => double.Parse(visible[new(name, Order)]!, CultureInfo.InvariantCulture);
    }

    // SQLite compares ids as text
    private static string IdOf(string name) => Guid.TryParse(PlanName(name), out var id) ? id.ToString() : Id(PlanName(name)).ToString();

    /// <summary>Says what is wrong in one place.</summary>
    public static IReadOnlyList<Finding> Compare(PlaceState expected, PlaceState found, EditLog log)
    {
        var replaced = log.Edits.OfType<ValueEdit>().Select(edit => (edit.Field, edit.Value)).ToHashSet();
        IEnumerable<Finding> findings =
        [
            .. expected.Objects.Except(found.Objects).Select(name => new Finding(FindingKind.LostEdit, Field.ClassOf(name))),
            .. found.Objects.Except(expected.Objects).Select(name => new Finding(FindingKind.CameBack, Field.ClassOf(name))),
            .. expected.Values.Keys.Union(found.Values.Keys)
                .Where(field => expected.Objects.Contains(field.Object) && found.Objects.Contains(field.Object) && expected.Values.GetValueOrDefault(field) != found.Values.GetValueOrDefault(field))
                .Select(field => new Finding(replaced.Contains((field, found.Values.GetValueOrDefault(field))) ? FindingKind.Reverted : FindingKind.LostEdit, field.Subject)),
        ];
        var all = Finding.Sum(findings);
        if (all.Count > 0) return all;
        return Finding.Sum(expected.Lists.Where(list => !list.Value.SequenceEqual(found.Lists.GetValueOrDefault(list.Key, [])))
            .Select(list => new Finding(FindingKind.WrongOrder, $"{Field.ClassOf(list.Key)}.(order)")));
    }
}
