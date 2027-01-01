using SyncChecks.Checks;

namespace SyncChecks.Simulator;

/// <summary>
/// Somebody moves a sense to another entry, and a FLEx user edits it meanwhile. Chorus then leaves it in both entries, one of them under a new id:
/// in the new entry as it was when it was moved, and in the old one with the edit. <see cref="SameAsFlexUsersTests"/> shows that two FLEx users get the same.
/// Here the two become one again, so that the oracle can judge that nothing in either of them is lost.
/// </summary>
public class DoubledSenses(EditLog log, PlaceState start)
{
    /// <returns>The state with the sense only where it was moved to, and what the other one has and nobody made</returns>
    public (PlaceState State, IReadOnlySet<string> Copies) Join(PlaceState place)
    {
        var made = start.Objects.Concat(log.Edits.OfType<Creation>().Select(creation => creation.Object)).ToHashSet();
        HashSet<string> copies = [];
        foreach (var copy in place.Objects.Where(name => Field.ClassOf(name) == "LexSense" && !made.Contains(name)).ToArray())
        {
            var originals = log.Edits.OfType<ValueEdit>().Where(edit => edit.Field.Name == Field.Owner && IsDoubled(edit, copy, place)).ToArray();
            // More than one would be a guess
            if (originals.Select(move => move.Field.Object).Distinct().Count() != 1) continue;
            place = Join(originals[^1], copy, place, made, copies);
        }
        return (place, copies);
    }

    private bool IsDoubled(ValueEdit move, string copy, PlaceState place)
    {
        var sense = move.Field.Object;
        if (!place.Objects.Contains(sense) || copy == sense) return false;
        var from = KnownBefore(move);
        if (from is null || from == move.Value) return false;
        var owners = new[] { OwnerOf(sense, place), OwnerOf(copy, place) };
        return owners.Order().SequenceEqual(new[] { from, move.Value }.Order())
            && log.Edits.OfType<ValueEdit>().Any(edit => edit.App == App.Flex && IsIn(sense, edit) && !edit.Known.Contains(move.Number) && !move.Known.Contains(edit.Number))
            && place.Values.Where(value => (value.Key.Object == copy || value.Key.Object == sense) && value.Key.Name != Field.Owner).All(value => IsFromLog(value.Key with { Object = sense }, value.Value));
    }

    // Also a new example in it, which has the sense as its owner
    private static bool IsIn(string sense, ValueEdit edit) => edit.Field.Name == Field.Owner ? edit.Value == sense : edit.Field.Object == sense;

    private string? KnownBefore(ValueEdit move) =>
        log.Edits.OfType<ValueEdit>().LastOrDefault(edit => edit.Field == move.Field && move.Known.Contains(edit.Number))?.Value ?? start.Values.GetValueOrDefault(move.Field);

    private bool IsFromLog(Field field, string? value) => string.IsNullOrEmpty(value) || start.Values.GetValueOrDefault(field) == value
        || log.Edits.OfType<ValueEdit>().Any(edit => edit.Field == field && edit.Value == value);

    private PlaceState Join(ValueEdit move, string copy, PlaceState place, HashSet<string> made, HashSet<string> copies)
    {
        var sense = move.Field.Object;
        copies.Add(copy);
        var values = new Dictionary<Field, string?>(place.Values) { [move.Field] = move.Value };
        foreach (var field in place.Values.Keys.Where(field => field.Object == copy && field.Name != Field.Owner))
        {
            values.Remove(field);
            var ofSense = field with { Object = sense };
            // What nobody replaced has to be in one of them
            if (IsLatest(ofSense, place.Values[field])) values[ofSense] = place.Values[field];
        }
        values.Remove(new(copy, Field.Owner));

        // An example that is in both has a new id in one of them too
        var examples = ExamplesOf(sense).Concat(ExamplesOf(copy)).ToArray();
        var known = examples.Where(made.Contains).ToArray();
        var copiedExamples = examples.Except(known).Where(example => known.Any(other => ContentsOf(other).SetEquals(ContentsOf(example)))).ToArray();
        copies.UnionWith(copiedExamples);
        foreach (var field in place.Values.Keys.Where(field => copiedExamples.Contains(field.Object))) values.Remove(field);
        foreach (var example in known.Where(example => OwnerOf(example, place) == copy)) values[new(example, Field.Owner)] = sense;

        var lists = place.Lists.Where(list => list.Key != copy).ToDictionary(list => list.Key, list => list.Value);
        lists[sense] = [.. examples.Except(copiedExamples)];
        var oldEntry = new[] { OwnerOf(sense, place)!, OwnerOf(copy, place)! }.Single(owner => owner != move.Value);
        lists[oldEntry] = [.. lists[oldEntry].Where(item => item != sense && item != copy)];
        lists[move.Value!] = [.. lists[move.Value!].Select(item => item == copy ? sense : item)];
        return new(place.Objects.Where(name => name != copy && !copiedExamples.Contains(name)).ToHashSet(), values, lists);

        string[] ExamplesOf(string name) => place.Lists.GetValueOrDefault(name, []);
        HashSet<(string, string?, string?)> ContentsOf(string example) =>
            [.. place.Values.Where(value => value.Key.Object == example && value.Key.Name != Field.Owner).Select(value => (value.Key.Name, value.Key.WritingSystem, value.Value))];
    }

    private bool IsLatest(Field field, string? value)
    {
        var edits = log.Edits.OfType<ValueEdit>().Where(edit => edit.Field == field).ToArray();
        return edits.Any(edit => edit.Value == value && !edits.Any(later => later.Known.Contains(edit.Number)));
    }

    private static string? OwnerOf(string name, PlaceState place) => place.Values.GetValueOrDefault(new(name, Field.Owner));
}
