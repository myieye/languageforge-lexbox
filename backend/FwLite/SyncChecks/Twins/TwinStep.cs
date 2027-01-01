using System.Collections;
using System.Text.RegularExpressions;

namespace SyncChecks.Twins;

/// <summary>A step as words, and what follows the commas</summary>
public partial class TwinStep : IReadOnlyList<string>
{
    private readonly string[] _words;
    private readonly string _line;

    private TwinStep(string line)
    {
        _line = line;
        var parts = line.Split(", ");
        Extras = parts[1..];
        var main = parts[0].Split(" before ");
        Before = main.ElementAtOrDefault(1);
        _words = main[0].Split(' ');
    }

    public static TwinStep Parse(string line) => new(line);

    /// <summary>The sibling that it goes in front of, otherwise it goes to the end</summary>
    public string? Before { get; }
    public IReadOnlyList<string> Extras { get; }
    public bool Has(string extra) => Extras.Contains(extra);

    /// <summary>All objects that have to be there for the step, and the ones it makes</summary>
    public (string[] Used, string[] New) Objects()
    {
        string[] made = [.. _words is ["add" or "reversal", var name, ..] ? [name] : Array.Empty<string>(), .. Extras.Select(e => e.Split(' ')).Where(e => e is ["sense" or "example", _]).Select(e => e[1])];
        var used = ObjectName().Matches(_line).Select(m => m.Value).Except(made).Distinct();
        return ([.. used], made);
    }

    /// <summary>The kind of step, for findings and for counting</summary>
    public string Kind => _words switch
    {
        ["ws", var what, ..] => $"ws {what}",
        ["set", var what, ..] => $"set {what}",
        [var verb, [var letter, .. var number], ..] when int.TryParse(number, out _) => $"{verb} {letter}",
        _ => _words[0],
    } + (Has("alone") ? " alone" : Has("as patch") ? " patch" : Extras.Any(e => e.StartsWith("combine ")) ? " combined" : "");

    /// <summary>What decides which part of the code reads, and the order of the result</summary>
    public string ReadKind => string.Concat(Extras.Where(e => e is "count" or "by relevance" or "everywhere" || e.StartsWith("index") || e.StartsWith("where")).Select(e => $", {e.Split(" of ")[0]}"));

    [GeneratedRegex(@"(?<= )[esxpdtvblcr]\d+\b")]
    private static partial Regex ObjectName();

    public int Count => _words.Length;
    public string this[int index] => _words[index];
    public IEnumerator<string> GetEnumerator() => _words.AsEnumerable().GetEnumerator();
    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    public override string ToString() => _line;

    /// <summary>What <see cref="Checks.PlanShrinker"/> tries instead of a step</summary>
    public static IEnumerable<string> Simpler(string line)
    {
        var parts = line.Split(" & ");
        if (parts.Length > 1)
        {
            for (var i = 0; i < parts.Length; i++) yield return string.Join(" & ", parts.Where((_, j) => j != i));
            yield break;
        }
        var extras = line.Split(", ");
        for (var i = extras.Length - 1; i > 0; i--) yield return string.Join(", ", extras.Where((_, j) => j != i));
        if (line.Contains(" before ")) yield return BeforeSomething().Replace(line, "");
        foreach (var name in TwinTexts.Nasty.Concat(TwinTexts.NastyRich))
        {
            if (line.Split(", ").Any(part => part.EndsWith($" {name}"))) yield return string.Join(", ", line.Split(", ").Select(part => part.EndsWith($" {name}") ? part[..^name.Length] + "a" : part));
        }
    }

    [GeneratedRegex(@" before \w+")]
    private static partial Regex BeforeSomething();
}
