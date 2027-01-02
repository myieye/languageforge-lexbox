using MiniLcm.Models;
using static SyncChecks.Twins.TwinObjects;

namespace SyncChecks.Twins;

/// <summary>
/// Makes up what somebody does in a small project. Only the seed decides, and what the project shows, so nearly every step can be done.
/// Each plan only has some kinds of steps, and some of those very often (swarm testing): with all kinds in every plan, they hide each other's faults.
/// </summary>
public class TwinGenerator
{
    private static readonly string[] MorphTypes = ["Stem", "Root", "BoundStem", "BoundRoot", "Suffix", "Prefix", "Phrase", "Clitic", "Infix", "Particle", "Circumfix", "Unknown"];

    private readonly Random _random;
    private readonly Dictionary<char, int> _newest = [];
    private readonly List<(Func<string?> Make, double Weight)> _kinds = [];
    private readonly string[] _texts;
    private readonly string[] _richTexts;
    private readonly string[] _fields;
    private readonly double _together;
    private readonly int _length;
    private readonly int _words;
    private readonly bool _withExtras;
    private int _step;
    private TwinSide _shown = null!;

    /// <param name="only">Only these kinds of steps, by the names in <see cref="AllKinds"/></param>
    public TwinGenerator(int seed, string[]? only = null)
    {
        _random = new(seed);
        foreach (var (name, make, weight) in AllKinds())
        {
            if (only?.Contains(name) ?? (Chance(0.5) || name == "add e")) _kinds.Add((make, weight * (Chance(0.2) ? 10 : 1)));
        }
        _texts = Chance(0.5) ? TwinTexts.Common : [.. TwinTexts.Common[..3], .. _random.GetItems(TwinTexts.Nasty, 3)];
        _richTexts = Chance(0.5) ? _texts : [.. _texts, .. _random.GetItems(TwinTexts.NastyRich, 3)];
        string[] fields = ["lexeme", "citation", "literal", "note", "gloss", "definition", "sentence", "translation", "reference"];
        _fields = [.. fields.Where(_ => Chance(0.6)).DefaultIfEmpty("lexeme")];
        _together = Pick(0, 0, 0.2, 0.6);
        _length = _random.Next(8, 40);
        _words = _random.Next(1, 5);
        _withExtras = Chance(0.7);
    }

    public static IReadOnlyList<string> KindNames { get; } = [.. new TwinGenerator(0, []).AllKinds().Select(k => k.Name)];

    private IEnumerable<(string Name, Func<string?> Make, double Weight)> AllKinds() =>
    [
        ("add e", AddEntry, 1),
        ("add s", () => PickOf('e') is { } entry ? AddSense(entry) : null, 3),
        ("add x", () => PickOf('s') is { } sense ? AddExample(sense) : null, 3),
        ("set", () => PickOf('e', 's', 's', 'x') is { } target ? SetText(target) : null, 10),
        ("set morph", () => PickOf('e') is { } entry ? $"set morph of {entry} to {Pick(MorphTypes)}" : null, 2),
        ("set pos", () => PickOf('s') is { } sense ? $"set pos of {sense} to {(Chance(0.3) ? TwinTexts.None : PickOf('p') ?? TwinTexts.None)}" : null, 3),
        ("domain", () => PickOf('s') is { } sense && PickOf('d') is { } domain ? Toggle(Sense(sense).SemanticDomains.Any(d => d.Id == Id(domain)), domain, sense) : null, 3),
        ("publication", () => PickOf('e') is { } entry && PickOf('b') is { } publication ? Toggle(Entry(entry).PublishIn.Any(p => p.Id == Id(publication)), publication, entry) : null, 2),
        ("type", () => PickOf('e') is { } entry && PickOf('t') is { } type ? Toggle(Entry(entry).ComplexFormTypes.Any(t => t.Id == Id(type)), type, entry) : null, 3),
        ("delete e", () => PickOf('e') is { } entry ? $"delete {entry}" : null, 1),
        ("delete s", () => PickOf('s') is { } sense ? $"delete {sense}" : null, 1.5),
        ("delete x", () => PickOf('x') is { } example ? $"delete {example}" : null, 1.5),
        ("move s", () => PickOf('s') is { } sense ? Move(sense, Chance(0.5) ? NameOf(_shown.EntryWith(Id(sense)).Id) : PickOf('e')) : null, 4),
        ("move x", () => PickOf('x') is { } example ? Move(example, Chance(0.5) ? NameOf(_shown.SenseWith(Id(example)).Id) : PickOf('s')) : null, 4),
        ("link", () => PickOf('e', 'e', 's') is { } part && PickOf('e') is { } whole ? ToggleLink(part, whole) : null, 5),
        ("variant", () => PickOf('e') is { } variant && PickOf('e', 'e', 's') is { } main ? ToggleVariant(variant, main) : null, 4),
        ("variant change", ChangeVariant, 3),
        ("combine", Combine, 1),
        ("merge", () => PickOf('e') is { } source && PickOf('e') is { } target && source != target ? $"merge {source} into {target}" : null, 1),
        ("lists", ChangeList, 2),
        ("read", Read, 6),
        ("translation", () => PickOf('l', 'x') is not { } target ? null : target[0] == 'x' ? $"add {New('l')} to {target}{(Chance(0.8) ? $", text {Analysis()} {Pick(_richTexts)}" : "")}"
            : Chance(0.3) ? $"delete {target}" : $"set text {Analysis()} of {target} to {(Chance(0.2) ? TwinTexts.None : Pick(_richTexts))}", 4),
        ("picture", () => PickOf('c', 's') is not { } target ? null : target[0] == 's' ? $"add {New('c')} to {target}{Before([.. Sense(target).Pictures.Select(c => c.Id)])}{(Chance(0.8) ? $", caption {Analysis()} {Pick(_richTexts)}" : "")}"
            : Chance(0.3) ? $"delete {target}" : Chance(0.4) ? Move(target, PickOf('s')) : $"set caption {Analysis()} of {target} to {(Chance(0.2) ? TwinTexts.None : Pick(_richTexts))}", 4),
        ("custom", () => PickOf('e', 's', 'x') is { } target ? $"set {Pick("single", "plain")} {Analysis()} of {target} to {(Chance(0.2) ? TwinTexts.None : Pick(_richTexts))}" : null, 4),
        ("allomorph", () => PickOf('e') is { } entry ? $"allomorph {Vernacular()} {Pick(TwinTexts.Common)} on {entry}" : null, 2),
        ("reversal", () => PickOf('s') is { } sense ? $"reversal {New('r')} {Analysis()} {Pick(TwinTexts.Common)} of {sense}" : null, 2),
        ("ws", ChangeWritingSystem, 1),
        ("reopen", () => "reopen", 0.5),
        ("undo", () => TwinRun.Undo, 2),
        ("again", () => TwinRun.Again, 2),
    ];

    public string? Next(TwinRun run)
    {
        _shown = run.Flex;
        if (_step++ < _words) return AddEntry();
        if (_step > _length + _words) return null;
        for (var attempt = 0; attempt < 30; attempt++)
        {
            if (MakeOne() is not { } step) continue;
            if (TwinStep.Parse(step) is var parsed && !CanBeTogether(parsed)) return step;
            if (!Chance(_together)) return step + Pick("", CanBeAlone(parsed) ? parsed is ["link", ..] && Chance(0.5) ? ", alone, with its place" : ", alone" : "", AsPatch(parsed));
            var entry = EntryOf(parsed);
            List<string> steps = [step];
            for (var i = 0; i < 12 && steps.Count < 5; i++)
            {
                if (MakeOne() is { } other && TwinStep.Parse(other) is var next && CanBeTogether(next) && EntryOf(next) == entry && !Conflicts(steps, next)) steps.Add(other);
            }
            return string.Join(" & ", steps);
        }
        return AddEntry();

        Guid EntryOf(TwinStep step) => _shown.EntryWith(Id(TwinSide.EntryPart(step))).Id;
        bool CanBeTogether(TwinStep step) => step switch
        {
            ["add" or "delete", ['e', ..], ..] or ["merge", ..] or ["rename" or "find" or "list" or "letters" or "glosses" or "allomorph" or "reversal" or "ws" or "reopen" or TwinRun.Undo or TwinRun.Again, ..] => false,
            ["add", ['s' or 'x' or 'l' or 'c', ..], ..] => true,
            ["add", ..] => false,
            ["delete", [var letter, ..]] => letter is 's' or 'x' or 'l' or 'c',
            ["move", ['c', ..], ..] => false,
            ["move", ['s', ..] sense, "to", var owner, ..] => _shown.EntryWith(Id(sense)).Id == Id(owner),
            ["move", ['x', ..] example, "to", var owner, ..] => _shown.SenseWith(Id(example)).Id == Id(owner),
            _ => true,
        };
    }

    // One of them would be about something that the other one deletes
    private static bool Conflicts(List<string> steps, TwinStep next)
    {
        var parsed = steps.Select(TwinStep.Parse).Append(next).ToArray();
        var deleted = parsed.Where(s => s is ["delete", ..]).Select(s => s[1]).ToArray();
        return deleted.Length > 1 || (deleted.Length == 1 && parsed.Any(s => s is not ["delete", ..]));
    }

    // Nothing checks a patch for empty texts, but the app only makes one from what it has checked. Translations have a call of their own.
    private static string AsPatch(TwinStep step) => step is ["set", not "translation" and not "pos" and not "text" and not "caption" and not "single" and not "plain", .., not "empty"] ? ", as patch" : "";

    // There is no call for only a text of an entry, or for an order of senses in an entry with something else
    private static bool CanBeAlone(TwinStep step) => step is not (["set", .., "of", ['e', ..], "to", _] or ["set", "text", .., "empty"]);

    private string? MakeOne()
    {
        var at = _random.NextDouble() * _kinds.Sum(k => k.Weight);
        foreach (var (make, weight) in _kinds)
        {
            if ((at -= weight) <= 0) return make();
        }
        return null;
    }

    private string AddEntry()
    {
        var step = $"add {New('e')}, lexeme {Vernacular()} {Pick(_texts)}";
        if (Chance(0.5)) step += $", sense {New('s')}";
        if (!_withExtras) return step;
        if (Chance(0.3)) step += $", sense {New('s')}";
        if (Chance(0.3)) step += $", morph {Pick(MorphTypes)}";
        if (Chance(0.2)) step += $", citation {Vernacular()} {Pick(_texts)}";
        if (Chance(0.1)) step += $", note {Analysis()} {Pick(_richTexts)}";
        if (Chance(0.1) && PickOf('e') is { } part) step += $", component {part}";
        if (Chance(0.1) && PickOf('e') is { } whole) step += $", in {whole}";
        if (Chance(0.1) && PickOf('e') is { } main) step += $", variant of {main}";
        if (Chance(0.1) && PickOf('t') is { } type) step += $", type {type}";
        if (Chance(0.2)) step += ", as given";
        return step;
    }

    private string AddSense(string entry)
    {
        var step = $"add {New('s')} to {entry}{Before([.. Entry(entry).Senses.Select(s => s.Id)])}";
        if (Chance(0.7)) step += $", gloss {Analysis()} {Pick(_texts)}";
        if (!_withExtras) return step;
        if (Chance(0.2)) step += $", definition {Analysis()} {Pick(_richTexts)}";
        if (Chance(0.3) && PickOf('p') is { } pos) step += $", pos {pos}";
        if (Chance(0.2) && PickOf('d') is { } domain) step += $", domain {domain}";
        if (Chance(0.3)) step += $", example {New('x')}";
        return step;
    }

    private string AddExample(string sense)
    {
        var step = $"add {New('x')} to {sense}{Before([.. Sense(sense).ExampleSentences.Select(x => x.Id)])}";
        if (Chance(0.8)) step += $", sentence {Vernacular()} {Pick(_richTexts)}";
        if (_withExtras && Chance(0.3)) step += $", translation {Analysis()} {Pick(_richTexts)}";
        if (_withExtras && Chance(0.2)) step += $", reference en {Pick(_richTexts)}";
        return step;
    }

    private string? SetText(string target)
    {
        string[] own = target[0] switch { 'e' => ["lexeme", "citation", "literal", "note"], 's' => ["gloss", "definition"], _ => ["sentence", "translation", "reference"] };
        own = [.. own.Intersect(_fields)];
        if (own.Length == 0) return null;
        var field = Pick(own);
        var ws = field is "lexeme" or "citation" or "sentence" ? Vernacular() : field == "reference" ? "en" : Analysis();
        var text = Chance(0.2) ? TwinTexts.None : Pick(field is "lexeme" or "citation" or "gloss" ? _texts : _richTexts);
        if (field == "reference" && text == "empty") text = TwinTexts.None;
        return $"set {field} {ws} of {target} to {text}";
    }

    private static string Toggle(bool isThere, string item, string target) => isThere ? $"take {item} off {target}" : $"put {item} on {target}";

    private string? Move(string moved, string? owner)
    {
        if (owner is null) return null;
        var siblings = moved[0] == 'c' ? Sense(owner).Pictures.Select(c => c.Id) : moved[0] == 's' ? Entry(owner).Senses.Select(s => s.Id) : Sense(owner).ExampleSentences.Select(x => x.Id);
        return $"move {moved} to {owner}{Before([.. siblings.Where(id => id != Id(moved))])}";
    }

    // Both refuse a link to itself, so a few are enough
    private bool IsToItself(string a, string b) => _shown.EntryWith(Id(a)).Id == _shown.EntryWith(Id(b)).Id && Chance(0.95);

    private string? ToggleLink(string part, string whole)
    {
        if (IsToItself(part, whole)) return null;
        var components = Entry(whole).Components;
        if (components.Any(c => (c.ComponentSenseId ?? c.ComponentEntryId) == Id(part))) return $"unlink {part} from {whole}";
        return $"link {part} to {whole}{Before([.. components.Select(c => c.ComponentSenseId ?? c.ComponentEntryId)])}";
    }

    private string? ToggleVariant(string variant, string main) => IsToItself(variant, main) ? null :
        Entry(variant).VariantOf.Any(v => (v.MainSenseId ?? v.MainEntryId) == Id(main)) ? $"unvariant {variant} of {main}" : $"variant {variant} of {main}{(Chance(0.3) && PickOf('v') is { } type ? $", type {type}" : "")}";

    private string? ChangeVariant()
    {
        string[] links = [.. from e in _shown.Shown.Entries from v in e.VariantOf where Name(e.Id) is not null && Name(v.Ends().TargetId) is not null select $"{Name(e.Id)} of {Name(v.Ends().TargetId)}"];
        if (links.Length == 0) return PickOf('e') is { } variant && PickOf('e', 'e', 's') is { } main ? ToggleVariant(variant, main) : null;
        var link = Pick([.. links.Order(StringComparer.Ordinal)]);
        var (from, to) = (link.Split(' ')[0], link.Split(' ')[2]);
        var shown = Entry(from).VariantOf.Single(v => v.Ends().TargetId == Id(to));
        if (Chance(0.3)) return $"{(shown.HideMinorEntry ? "show" : "hide")} {link}";
        if (Chance(0.5)) return $"comment {link} {Analysis()} to {(Chance(0.2) ? TwinTexts.None : Pick(_richTexts))}";
        return PickOf('v') is { } type ? $"{(shown.Types.Any(t => t.Id == Id(type)) ? "unmark" : "mark")} {link} as {type}" : null;
    }

    /// <summary>A merge in which senses become part of others, also of the same entry</summary>
    private string? Combine()
    {
        if (PickOf('e') is not { } source || PickOf('e') is not { } target || source == target) return null;
        string[] senses = [.. Entry(source).Senses.Concat(Entry(target).Senses).Select(s => Name(s.Id)).OfType<string>()];
        if (senses.Length < 2) return null;
        _random.Shuffle(senses);
        var staying = senses[.._random.Next(1, senses.Length)];
        return $"merge {source} into {target}{string.Concat(senses[staying.Length..].Where((_, i) => i == 0 || Chance(0.6)).Select(s => $", combine {s} {Pick(staying)}"))}";
    }

    private string? ChangeList()
    {
        var letter = Pick('p', 'd', 't', 'b', 'v');
        if (Chance(0.3)) return $"add {New(letter)}, name {Analysis()} {Pick(_texts)}";
        if (PickOf(letter) is not { } item) return null;
        return Chance(0.4) ? $"delete {item}" : $"rename {item} {Analysis()} to {(Chance(0.15) ? TwinTexts.None : Pick(_texts))}{Pick("", ", as patch")}";
    }

    private string? ChangeWritingSystem()
    {
        var type = Pick("Vernacular", "Analysis");
        string[] codes = [.. _shown.WsOf(type).Select(w => $"{w.WsId}")];
        var before = Chance(0.7) ? $" before {Pick(codes)}" : "";
        if (Chance(0.3) && new[] { "de", "es", "th" }.Except(codes).FirstOrDefault() is { } code) return $"ws add {code} {type}{before}";
        var old = Pick(codes);
        return Chance(0.3) ? $"ws rename {old} {type} to {Pick(TwinTexts.Common)}" : before.EndsWith($" {old}") ? null : $"ws move {old} {type}{before}";
    }

    private string Read()
    {
        if (Chance(0.1)) return $"letters{(Chance(0.3) ? $", sorted in {Vernacular()}" : "")}{(Chance(0.3) ? ", backwards" : "")}";
        if (Chance(0.2)) return $"glosses {Analysis()}{(Chance(0.5) ? $" {Pick(TwinTexts.Common)}" : "")}{(Chance(0.3) ? $", where {TwinReads.RandomFilter(_random)}" : "")}";
        var step = Chance(0.5) ? "list" : $"find {Pick(_richTexts.Except(["empty", "space"]).ToArray())}";
        if (Chance(step == "list" ? 0.7 : 0.2)) step += $", where {(Chance(0.3) ? Pick(TwinReads.Filters.Keys.ToArray()) : TwinReads.RandomFilter(_random))}";
        if (step.StartsWith("find") && Chance(0.3)) step += ", everywhere";
        if (step.StartsWith("find") && Chance(0.3)) step += ", accents";
        if (Chance(0.15)) return step + ", count";
        if (step.StartsWith("find") && Chance(0.4)) step += ", by relevance";
        if (Chance(0.2)) step += $", sorted in {Pick(TwinProjects.VernacularWritingSystems)}";
        // The app always has the best match first
        if (!step.Contains("by relevance") && Chance(0.2)) step += ", backwards";
        if (Chance(0.2) && PickOf('e') is { } entry) return $"{step}, index of {entry}";
        return Chance(0.2) ? $"{step}, from {_random.Next(3)} take {_random.Next(1, 3)}" : step;
    }

    private string Before(Guid[] siblings)
    {
        string[] names = [.. siblings.Select(Name).OfType<string>()];
        return names.Length == 0 || Chance(0.4) ? "" : $" before {Pick(names)}";
    }

    private Entry Entry(string name) => _shown.EntryWith(Id(name));
    private Sense Sense(string name) => _shown.SenseWith(Id(name));
    private static string NameOf(Guid id) => Name(id)!;

    private string Vernacular() => Chance(0.7) ? "seh" : Pick(_shown.WsOf("Vernacular")).WsId.Code;
    private string Analysis() => Chance(0.7) ? "en" : Pick(_shown.WsOf("Analysis")).WsId.Code;

    private string? PickOf(params char[] letters)
    {
        var shown = _shown.Shown;
        var ids = Pick(letters) switch
        {
            'e' => shown.Entries.Select(e => e.Id),
            's' => shown.Entries.SelectMany(e => e.Senses).Select(s => s.Id),
            'x' => shown.Entries.SelectMany(e => e.Senses).SelectMany(s => s.ExampleSentences).Select(x => x.Id),
            'l' => shown.Entries.SelectMany(e => e.Senses).SelectMany(s => s.ExampleSentences).SelectMany(x => x.Translations).Select(t => t.Id),
            'c' => shown.Entries.SelectMany(e => e.Senses).SelectMany(s => s.Pictures).Select(c => c.Id),
            'p' => shown.PartsOfSpeech.Select(p => p.Id),
            'd' => shown.SemanticDomains.Select(d => d.Id),
            't' => shown.ComplexFormTypes.Select(t => t.Id),
            'v' => shown.VariantTypes.Select(t => t.Id),
            'b' => shown.Publications.Select(b => b.Id),
            _ => throw new ArgumentException("No such kind"),
        };
        string[] names = [.. ids.Select(Name).OfType<string>().Order(StringComparer.Ordinal)];
        return names.Length == 0 ? null : Pick(names);
    }

    // Above those of the project at the start
    private string New(char letter) => $"{letter}{_newest[letter] = _newest.GetValueOrDefault(letter, letter == 'l' ? 100 : 3) + 1}";
    private bool Chance(double chance) => _random.NextDouble() < chance;
    private T Pick<T>(params T[] choices) => choices[_random.Next(choices.Length)];
}
