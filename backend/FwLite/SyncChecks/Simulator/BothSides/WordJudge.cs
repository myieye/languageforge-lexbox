namespace SyncChecks.Simulator.BothSides;

/// <summary>Who has the last word when two people change the same thing</summary>
/// <param name="FlexWinsTexts">The documented winner of a true clash on one value</param>
/// <param name="DeleteWins">Whether what one deletes and the other edits is gone</param>
/// <param name="BothMove">Whether what one moves and what the other moves in the same list both end up where they were put</param>
public record Rules(bool FlexWinsTexts, bool DeleteWins, bool BothMove = false);

/// <summary>What one person had before and after their edit</summary>
public record Author(string Name, bool InFlex, WordState After);

/// <summary>
/// Compares what became of a word with what each person did to it, value by value. It doesn't know what the edits were, only what they changed:
/// what one person changed has to be there, unless somebody else changed the same.
/// </summary>
public class WordJudge(WordState before, Author[] authors, WordState result, Rules rules)
{
    private readonly List<string> _findings = [];
    private readonly Dictionary<string, string> _deletedAndEdited = [];

    public List<string> Judge()
    {
        FindDeletedAndEdited();
        var keys = authors.SelectMany(author => author.After.Values.Keys).Concat(before.Values.Keys).Concat(result.Values.Keys).Distinct().Order(StringComparer.Ordinal);
        foreach (var key in keys) JudgeValue(key);
        foreach (var text in LostTexts()) _findings.Add(text);
        foreach (var list in before.Lists.Keys.Where(result.Lists.ContainsKey)) JudgeOrder(list);
        return _findings;
    }

    private bool Deleted(Author author, string name) => before[name] is not null && author.After[name] is null;

    private IEnumerable<string> ChangedKeys(Author author) => author.After.Values.Keys.Concat(before.Values.Keys).Distinct().Where(key => author.After[key] != before[key]);

    /// <summary>Whether somebody changed an object that they still have, or something in it</summary>
    private bool Touched(Author author, string name) => ChangedKeys(author).Any(key => WordState.ObjectOf(key) is var obj
        && (obj == name || author.After.OwnersOf(obj).Contains(name) || before.OwnersOf(obj).Contains(name)));

    private void FindDeletedAndEdited()
    {
        foreach (var name in before.Values.Keys.Where(WordState.IsObject))
        {
            if (!authors.Any(author => Deleted(author, name))) continue;
            var editors = authors.Where(author => !Deleted(author, name) && Touched(author, name)).ToArray();
            var isBack = result[name] is not null;
            // Whatever is in something that somebody else edited comes back with it
            var ownerWasEdited = before.OwnersOf(name).Any(owner => authors.Any(author => Deleted(author, owner)) && authors.Any(author => !Deleted(author, owner) && Touched(author, owner)));
            if (editors.Length == 0 && !ownerWasEdited) continue;
            _deletedAndEdited[name] = isBack ? "back" : "gone";
            if (editors.Length > 0 && isBack == rules.DeleteWins) _findings.Add($"RULE {name} was deleted by {Names(authors.Where(a => Deleted(a, name)))} and edited by {Names(editors)}, and it is {_deletedAndEdited[name]}");
        }
    }

    private static string Names(IEnumerable<Author> authors) => string.Join("+", authors.Select(author => author.Name));

    private void JudgeValue(string key)
    {
        var (old, now, obj) = (before[key], result[key], WordState.ObjectOf(key));
        var fate = _deletedAndEdited.GetValueOrDefault(obj);
        // It goes with whatever it was in or added to
        if (fate == "gone" || result[obj] is null && authors.Any(author => author.After.OwnersOf(obj).Any(owner => _deletedAndEdited.GetValueOrDefault(owner) == "gone")))
        {
            if (fate is not null || key != obj || now is not null || authors.All(a => a.After[obj] is null)) return;
            _findings.Add($"WENT {obj}, which was in or added to something deleted");
            // FieldWorks still had it in its old place. The other way round, a move in FieldWorks doesn't save it from a delete in FwLite.
            if (old is not null && !authors.Any(a => Deleted(a, obj)) && authors.Any(a => !a.InFlex && a.After[$"{obj}@"] != before[$"{obj}@"])) _findings.Add($"NOBODY DELETED {obj}, it was only moved");
            return;
        }
        // If it is back, only those who didn't delete it count
        var changes = authors.Where(author => author.After[key] != old && !(fate == "back" && Deleted(author, obj))).ToArray();
        var wanted = changes.Select(author => author.After[key]).Distinct().ToArray();
        if (wanted.Length == 0)
        {
            // FwLite's flat list keeps the subsenses of a meaning that it deletes, at the top level
            if (now is null && key.EndsWith('^') && result[old!] is null) return;
            if (now != old) _findings.Add($"UNASKED {key}: {Show(old)} became {Show(now)}");
        }
        else if (wanted.Length == 1)
        {
            if (now != wanted[0]) _findings.Add($"LOST {key} by {Names(changes)}: {Show(wanted[0])} is {(now == old ? "as before" : Show(now))}");
        }
        else if (!wanted.Contains(now)) _findings.Add($"NEITHER {key}: {string.Join(" or ", changes.Select(author => $"{Show(author.After[key])} by {author.Name}"))} became {Show(now)}");
        else if (changes.Any(a => a.InFlex) && changes.Any(a => !a.InFlex) && changes.Where(author => author.After[key] == now).All(author => author.InFlex != rules.FlexWinsTexts))
            _findings.Add($"RULE {key}: {Show(now)} of {Names(changes.Where(author => author.After[key] == now))} won");
    }

    /// <summary>Whatever happens to the object it was in, a text that somebody entered has to be somewhere, unless another one has taken its place.</summary>
    private IEnumerable<string> LostTexts()
    {
        var everything = string.Join("\n", result.Values.Values);
        return from author in authors
            from key in ChangedKeys(author)
            let text = author.After[key]
            where text is not null && text.EndsWith($" by {author.Name}") && !everything.Contains(text)
                && !authors.Any(other => other != author && other.After[key] != before[key])
            select $"NOWHERE {key}: {text}";
    }

    /// <summary>
    /// FwLite shows subsenses in one list with the other meanings, but FieldWorks orders them inside their parent, and moves them along with it. So only the order of siblings says
    /// what somebody did: whoever moves the first meaning to the end hasn't said anything about the subsenses of another one.
    /// </summary>
    private void JudgeOrder(string list)
    {
        var states = authors.Select(author => author.After).Append(before).Append(result);
        var parents = states.SelectMany(state => Items(state).Select(item => ParentOf(state, item))).Distinct().ToArray();
        var findings = parents.SelectMany(parent => JudgeItems(parent is null ? list : $"the subsenses of {parent}", list, state => [.. Items(state).Where(item => ParentOf(state, item) == parent)])).ToArray();
        // Siblings can be right while a subsense isn't behind its parent. FieldWorks can't have that order, so then somebody has to have made it in FwLite.
        if (findings.Length == 0 && !HasSubsensesBehindTheirParents(Items(result))) findings = [.. JudgeItems($"{list} with its subsenses", list, Items)];
        _findings.AddRange(findings);

        string[] Items(WordState state) => state.Lists.GetValueOrDefault(list, []);
    }

    private static string? ParentOf(WordState state, string item) => state[item + "^"];

    private bool HasSubsensesBehindTheirParents(string[] items)
    {
        return items.Where(item => !items.Contains(ParentOf(result, item))).SelectMany(WithSubsenses).SequenceEqual(items);

        IEnumerable<string> WithSubsenses(string item) => items.Where(other => ParentOf(result, other) == item).SelectMany(WithSubsenses).Prepend(item);
    }

    private IEnumerable<string> JudgeItems(string name, string list, Func<WordState, string[]> itemsOf)
    {
        var withList = authors.Where(author => author.After.Lists.ContainsKey(list)).ToArray();
        var common = withList.Select(author => itemsOf(author.After)).Append(itemsOf(before)).Append(itemsOf(result)).Aggregate((a, b) => [.. a.Intersect(b)]);
        string[] Common(WordState state) => [.. itemsOf(state).Where(common.Contains)];
        var (old, now) = (Common(before), Common(result));
        var changed = withList.Select(author => Common(author.After)).Where(order => !order.SequenceEqual(old)).ToArray();
        var allowed = changed.Length == 0 ? [old]
            : rules.BothMove && WithAllMoves(old, changed) is { } both ? [both]
            : changed;
        if (!allowed.Any(order => order.SequenceEqual(now)))
            yield return $"ORDER of {name} is {Show(now)}, not {string.Join(" or ", allowed.Select(Show))}";
        if (changed.Length > 0) yield break;
        // Nobody reordered it, so what was added or moved here is still behind the same item
        foreach (var author in withList)
        {
            var items = itemsOf(author.After);
            foreach (var (index, item) in items.Index())
            {
                if (itemsOf(before).Contains(item) || !itemsOf(result).Contains(item)) continue;
                var (wanted, found) = (items[..index].LastOrDefault(common.Contains), itemsOf(result).TakeWhile(other => other != item).LastOrDefault(common.Contains));
                if (wanted != found) yield return $"PLACE of {item} by {author.Name} in {name} is behind {Show(found)}, not {Show(wanted)}: {Show(itemsOf(result))}";
            }
        }
    }

    /// <summary>Any two items are the other way round exactly when somebody turned them round.</summary>
    /// <returns>null when no order does that, or when an item has another parent now, which moves it too</returns>
    private string[]? WithAllMoves(string[] old, string[][] orders)
    {
        if (old.Any(item => authors.Any(author => author.After[$"{item}^"] != before[$"{item}^"]))) return null;
        var wanted = old.OrderBy(item => old.Count(other => other != item && IsBefore(other, item))).ToArray();
        return wanted.Index().All(a => wanted.Skip(a.Index + 1).All(b => IsBefore(a.Item, b))) ? wanted : null;

        bool IsBefore(string a, string b)
        {
            var wasBefore = IsIn(old);
            return orders.Any(order => IsIn(order) != wasBefore) ? !wasBefore : wasBefore;

            bool IsIn(string[] order) => Array.IndexOf(order, a) < Array.IndexOf(order, b);
        }
    }

    private static string Show(string? value) => value is null ? "nothing" : $"'{value}'";
    private static string Show(string[] items) => $"[{string.Join(" ", items)}]";
}
