using SyncChecks.Checks;

namespace SyncChecks.Simulator;

/// <summary>What was found in one place after everybody had synced, or what every place started with.</summary>
/// <param name="Objects">The objects that exist</param>
/// <param name="Values">The value of each field, also of those that nobody edited. A missing one counts as empty.</param>
/// <param name="Lists">The items of each list in order, by the name of its owner</param>
public record PlaceState(IReadOnlySet<string> Objects, IReadOnlyDictionary<Field, string?> Values, IReadOnlyDictionary<string, string[]> Lists);

/// <summary>
/// Decides from the log alone what must be left of everybody's edits.
/// An edit is replaced by a later edit of the same field whose author knew of it. Those that nobody replaced are the candidates:
/// with one candidate the result is certain, and only with several was there a conflict, which all but one had to lose.
/// </summary>
/// <param name="mayWin">Whether one of the candidates may win over the others. Without it any of them may.</param>
public class Oracle(EditLog log, PlaceState start, Func<ValueEdit, IReadOnlyList<ValueEdit>, bool>? mayWin = null)
{
    /// <summary>Counts how many fields, objects and lists each finding is about, however many of the places have it.</summary>
    public IReadOnlyList<Finding> Judge(params PlaceState[] places)
    {
        var asFound = places;
        var doubled = new DoubledSenses(log, start);
        places = [.. places.Select(place => doubled.Join(place).State)];
        PlaceState[] all = [start, .. places];
        var fields = all.SelectMany(place => place.Values.Keys).Union(log.Edits.OfType<ValueEdit>().Select(edit => edit.Field));
        var objects = all.SelectMany(place => place.Objects).Union(log.Edits.OfType<Creation>().Select(creation => creation.Object));
        var lists = all.SelectMany(place => place.Lists.Keys).Distinct();
        IEnumerable<Finding> findings =
        [
            .. fields.SelectMany(field => places.SelectMany(place => JudgeField(field, place)).Distinct()),
            .. objects.SelectMany(name => places.SelectMany(place => JudgeObject(name, place)).Distinct()),
            .. lists.SelectMany(list => places.SelectMany(place => JudgeOrder(list, place)).Distinct()),
            .. asFound.SelectMany(place => place.Values.Keys).Union(fields).Where(field => Differ(asFound.Where(place => place.Objects.Contains(field.Object)), place => ValueIn(place, field)))
                .Select(field => new Finding(FindingKind.Diverged, field.Subject)),
            .. asFound.SelectMany(place => place.Objects).Union(objects).Where(name => Differ(asFound, place => place.Objects.Contains(name))).Select(name => new Finding(FindingKind.Diverged, Field.ClassOf(name))),
            .. asFound.SelectMany(place => place.Lists.Keys).Union(lists).Where(list => Differ(asFound.Where(place => place.Objects.Contains(list)), place => string.Join('\n', ListIn(place, list))))
                .Select(list => new Finding(FindingKind.Diverged, OrderOf(list))),
        ];
        return [.. findings.GroupBy(f => (f.Kind, f.Subject)).Select(same => new Finding(same.Key.Kind, same.Key.Subject, same.Sum(f => f.Count)))];
    }

    private static bool Differ<T>(IEnumerable<PlaceState> places, Func<PlaceState, T> read) => places.Select(read).Distinct().Count() > 1;

    private IEnumerable<Finding> JudgeField(Field field, PlaceState place)
    {
        // What became of the object says it all
        if (!place.Objects.Contains(field.Object)) yield break;
        var edits = log.Edits.OfType<ValueEdit>().Where(edit => edit.Field == field).ToArray();
        var candidates = edits.Where(edit => !edits.Any(later => later.Known.Contains(edit.Number))).ToArray();
        var original = ValueIn(start, field);
        var found = ValueIn(place, field);

        if (candidates.Length == 0)
        {
            if (found != original) yield return new Finding(FindingKind.UnexplainedValue, field.Subject);
        }
        else if (candidates.FirstOrDefault(edit => edit.Value == found) is not { } winner)
        {
            var kind = edits.Any(edit => edit.Value == found) ? FindingKind.Reverted : found == original ? FindingKind.LostEdit : FindingKind.UnexplainedValue;
            // Only what a conflict takes away may be excused, so a value that nobody entered is never
            if (kind != FindingKind.UnexplainedValue && candidates.All(edit => LostToADeleteThatFlexUndid(edit, found))) kind = FindingKind.OverwrittenByDelete;
            yield return new Finding(kind, field.Subject);
        }
        else
        {
            var losers = candidates.Count(edit => edit.Value != found);
            if (losers == 0) yield break;
            if (mayWin is not null && !mayWin(winner, candidates)) yield return new Finding(FindingKind.WrongWinner, field.Subject);
            yield return new Finding(FindingKind.OverwrittenByConflict, field.Subject, losers);
        }
    }

    /// <summary>
    /// An FwLite edit is gone when a delete wins over it, and so is a FLEx edit when it is a delete in FwLite. If a FLEx user who knew of neither then
    /// sends an edit of the same object, FLEx brings it back the way they have it, so without the edit that the delete took away. Whoever deleted it may have known of that edit.
    /// </summary>
    private bool LostToADeleteThatFlexUndid(ValueEdit edit, string? found) => log.Edits.OfType<Deletion>().Any(deletion =>
        (edit.App == App.FwLite || deletion.App == App.FwLite || deletion.Known.Contains(edit.Number))
        && !edit.Known.Contains(deletion.Number) && DeletedWith(deletion) is var deleted && deleted.Contains(edit.Field.Object)
        && log.Edits.OfType<ValueEdit>().Any(other => other.App == App.Flex && other.Author != edit.Author && deleted.Contains(other.Field.Object)
            && !other.Known.Contains(deletion.Number) && !deletion.Known.Contains(other.Number) && !other.Known.Contains(edit.Number)
            && found == ValueKnownTo(other, edit.Field)));

    private string? ValueKnownTo(Edit author, Field field) =>
        log.Edits.OfType<ValueEdit>().LastOrDefault(edit => edit.Field == field && author.Known.Contains(edit.Number)) is { } last ? last.Value : ValueIn(start, field);

    private IEnumerable<Finding> JudgeObject(string name, PlaceState place)
    {
        var subject = Field.ClassOf(name);
        var exists = place.Objects.Contains(name);
        var deletions = log.Edits.OfType<Deletion>().Where(deletion => DeletedWith(deletion).Contains(name)).ToArray();
        var deleted = deletions.SelectMany(DeletedWith).ToHashSet();
        // Nobody who deleted it knew of these, so FLEx may bring the object back for them, with everything that was in it
        var unknownEdits = log.Edits.OfType<ValueEdit>()
            .Where(edit => deleted.Contains(edit.Field.Object) && !deletions.Any(deletion => deletion.Known.Contains(edit.Number))).ToArray();
        // Something that was moved out in time is still there, with the edits made in it
        var lostEdits = unknownEdits.Count(edit => !place.Objects.Contains(edit.Field.Object));

        if (!start.Objects.Contains(name) && !log.Edits.OfType<Creation>().Any(creation => creation.Object == name)) yield return new Finding(FindingKind.UnexplainedValue, subject);
        else if (deletions.Length == 0 && !exists) yield return new Finding(FindingKind.LostEdit, subject);
        else if (deletions.Length > 0 && exists && unknownEdits.Length == 0) yield return new Finding(FindingKind.CameBack, subject);
        else if (deletions.Length > 0 && !exists)
        {
            // It is back, but without this part of it
            if (deletions.All(deletion => deletion.Object != name && place.Objects.Contains(deletion.Object))) yield return new Finding(FindingKind.LostEdit, subject);
            // Said once, for the object that was deleted
            else if (deletions.Any(deletion => deletion.Object == name) && lostEdits > 0) yield return new Finding(FindingKind.OverwrittenByDelete, subject, lostEdits);
        }
    }

    /// <summary>What goes with a deleted object: what its author saw in it, and what others put there without knowing that it was deleted.</summary>
    private HashSet<string> DeletedWith(Deletion deletion)
    {
        HashSet<string> deleted = [.. deletion.Contents, deletion.Object];
        // An object is created before anything is put in it, so one pass finds what is nested too
        foreach (var put in log.Edits.OfType<ValueEdit>().Where(edit => edit.Field.Name == Field.Owner && !deletion.Known.Contains(edit.Number) && !edit.Known.Contains(deletion.Number)))
        {
            if (put.Value is not null && deleted.Contains(put.Value)) deleted.Add(put.Field.Object);
        }
        return deleted;
    }

    // Where a moved item belongs depends on the other moves. That the rest keeps its order doesn't.
    private IEnumerable<Finding> JudgeOrder(string list, PlaceState place)
    {
        if (!place.Objects.Contains(list)) yield break;
        var reorders = log.Edits.OfType<Reorder>().Where(reorder => reorder.List == list).ToArray();
        var original = ListIn(start, list);
        var found = ListIn(place, list);
        var expected = reorders is [var only] ? only.Order : original.Except(reorders.Select(reorder => reorder.Item));

        if (found.Distinct().Count() != found.Length) yield return new Finding(FindingKind.UnexplainedValue, OrderOf(list));
        if (!expected.Intersect(found).SequenceEqual(found.Intersect(expected))) yield return new Finding(FindingKind.WrongOrder, OrderOf(list));
    }

    private static string OrderOf(string list) => $"{Field.ClassOf(list)}.(order)";

    private static string? ValueIn(PlaceState place, Field field) => place.Values.GetValueOrDefault(field) is { Length: > 0 } value ? value : null;

    private static string[] ListIn(PlaceState place, string list) => place.Lists.GetValueOrDefault(list, []);
}
