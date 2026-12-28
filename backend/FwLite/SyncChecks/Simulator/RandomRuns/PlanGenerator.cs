using static SyncChecks.Simulator.RandomRuns.PlanObjects;

namespace SyncChecks.Simulator.RandomRuns;

/// <summary>
/// Makes up what two to four devices do. Only the seed decides, and what the devices show, so that every step is one that somebody could really do.
/// There are few objects, and what was just touched is likely to be touched again, because bugs need edits that collide.
/// </summary>
/// <param name="withOpenBugs">Also do what is known to go wrong. The steps that this adds are in <see cref="RandomFwLiteTests"/>.</param>
public class PlanGenerator(int seed, bool withOpenBugs = false)
{
    private static readonly string[] Names = ["a", "b", "a2", "c"];

    private readonly Random _random = new(seed);
    private readonly Dictionary<char, int> _newest = new() { ['e'] = 3, ['s'] = 6, ['x'] = 6, ['p'] = 2 };
    private readonly Dictionary<string, int> _offlineUntil = [];
    private readonly List<string> _recent = [];
    private int _devices;
    private int _length;
    private int _step;
    /// <summary>Otherwise nearly all steps create, move, delete, restore or link something.</summary>
    private bool _withTexts;
    private bool _timeStandsStill;

    public string? Next(PlanRun run)
    {
        if (_devices == 0) (_devices, _length, _withTexts) = (_random.Next(2, 5), _random.Next(12, 45), Chance(0.5));
        if (run.Devices.Count < Math.Min(_devices, 2) || (run.Devices.Count < _devices && Chance(0.3))) return Join(Names[run.Devices.Count]);
        if (++_step > _length) return null;
        if (Chance(_timeStandsStill ? 0.4 : 0.03)) return (_timeStandsStill = !_timeStandsStill) ? "time stands still" : "time goes on";

        var device = Pick(run.Devices.Values.ToArray());
        if (Chance(0.02)) return $"{device.Name} restarts";
        if (Chance(0.02)) return $"{device.Name} sets the clock {Pick("right", "3600 s ahead", "3600 s behind")}";
        if (Chance(0.05)) _offlineUntil[device.Name] = _step + _random.Next(5, 20);
        if (Chance(0.3) && _offlineUntil.GetValueOrDefault(device.Name) <= _step) return Sync(device.Name);
        for (var attempt = 0; attempt < 20; attempt++)
        {
            if (Edit(device) is { } edit) return $"{device.Name} {edit}";
        }
        return Sync(device.Name);
    }

    private string Join(string name)
    {
        var clock = Pick("", "", "", ", 3600 s ahead", ", 3600 s behind", ", 5 s ahead", ", 5 s behind");
        return $"{name} joins{clock}{(withOpenBugs && Chance(0.5) ? ", with an exact clock" : "")}";
    }

    private string Sync(string device)
    {
        if (Chance(0.06)) return $"{device} syncs, but the answer is lost";
        if (Chance(0.06)) return $"{device} syncs, but sending fails";
        return withOpenBugs && Chance(0.5) ? $"{device} syncs in the background" : $"{device} syncs";
    }

    private string? Edit(PlanDevice device)
    {
        var state = device.State;
        return (_random.NextDouble() * (_withTexts ? 1 : 0.65)) switch
        {
            < 0.03 => $"adds {New('e')}",
            < 0.09 => PickOf('e') is { } entry ? $"adds {New('s')} to {entry}{Place(entry, 's')}" : null,
            < 0.14 => PickOf('s') is { } sense ? $"adds {New('x')} to {sense}{Place(sense, 'x')}" : null,
            < 0.16 => $"adds {New('p')}",
            < 0.28 => PickOf('s') is { } sense && PickOf('e') is { } entry ? $"moves {sense} to {entry}{Place(entry, 's', sense)}" : null,
            < 0.35 => PickOf('x') is { } example && PickOf('s') is { } sense ? $"moves {example} to {sense}{Place(sense, 'x', example)}" : null,
            < 0.44 => PickOf('e', 'e', 's', 's', 'x', 'p') is { } target ? Delete(target) : null,
            < 0.50 => PickDeleted() is { } target ? $"restores {target}" : null,
            < 0.58 => PickOf('e') is { } part && PickOf('e') is { } whole && part != whole ? ToggleLink(part, whole) : null,
            < 0.65 => PickOf('s') is { } sense ? $"sets {FinalState.PartOfSpeech} of {sense} to {(Chance(0.15) ? "none" : PickOf('p') ?? "none")}" : null,
            < 0.71 => PickOf('s') is { } sense ? ToggleDomain(sense, Pick("d1", "d2")) : null,
            < 0.75 => PickFilledText(),
            _ => PickOf('e', 's', 's', 's', 'x') is { } target ? $"edits {TextOf(target)} of {target}{(Chance(0.3) ? ", opened before a sync" : "")}" : null,
        };

        string? PickOf(params char[] letters)
        {
            var letter = letters[_random.Next(letters.Length)];
            string[] names = [.. state.Objects.Select(PlanName).Where(name => name[0] == letter && !Guid.TryParse(name, out _)).Order(StringComparer.Ordinal)];
            if (names.Length == 0) return null;
            string[] recent = [.. names.Intersect(_recent)];
            var picked = Pick(recent.Length > 0 && Chance(0.5) ? recent : names);
            _recent.Remove(picked);
            _recent.Add(picked);
            if (_recent.Count > 5) _recent.RemoveAt(0);
            return picked;
        }

        string? PickDeleted()
        {
            string[] deleted = [.. device.Seen.Keys.Where(name => !state.Objects.Contains(name)).Select(PlanName).Order(StringComparer.Ordinal)];
            return deleted.Length == 0 ? null : Pick(deleted);
        }

        string? PickFilledText()
        {
            string[] texts = [.. state.Values.Keys.Where(field => field.WritingSystem is not null && (withOpenBugs || field.Name != FinalState.LexemeForm))
                .Select(field => $"clears {field.Name}{(field.WritingSystem == "pt" ? "-pt" : "")} of {PlanName(field.Object)}").Order(StringComparer.Ordinal)];
            return texts.Length == 0 ? null : Pick(texts);
        }

        string PositionOf(string name) => state.Values[new(LogName(name), ExpectedProject.Order)]!;

        string ToggleDomain(string sense, string domain) =>
            state.Values.ContainsKey(new(LogName(sense), DeviceState.DomainField(domain))) ? $"removes domain {domain} from {sense}" : $"adds domain {domain} to {sense}";

        string ToggleLink(string part, string whole) =>
            device.Shown.Entries.Single(entry => entry.Id == Id(whole)).Components.Any(link => link.ComponentEntryId == Id(part)) ? $"unlinks {part} from {whole}" : $"links {part} to {whole}";

        // Not the last entry, or there would be nothing left to do
        string? Delete(string target) => target[0] == 'e' && state.Objects.Count(name => Field.ClassOf(name) == EntryClass) == 1 ? null : $"deletes {target}";

        string Place(string owner, char letter, string? moved = null)
        {
            var siblings = state.Lists.GetValueOrDefault($"{Field.ClassOf(LogName($"{letter}0"))} of {LogName(owner)}", []).Select(PlanName).Where(name => name != moved).ToArray();
            // Between two that have the same position, FwLite puts it behind both
            string[] places = [.. siblings.Where((name, i) => withOpenBugs || i == 0 || PositionOf(name) != PositionOf(siblings[i - 1]))];
            return places.Length == 0 || Chance(0.3) ? "" : $" before {Pick(places)}";
        }
    }

    private string TextOf(string target) => target[0] switch
    {
        'e' => Pick(FinalState.LexemeForm, FinalState.CitationForm),
        's' => Pick(FinalState.Gloss, FinalState.Gloss, $"{FinalState.Gloss}-pt", FinalState.Definition),
        _ => DeviceState.SentenceField,
    };

    private string New(char letter) => $"{letter}{++_newest[letter]}";

    private bool Chance(double chance) => _random.NextDouble() < chance;

    private T Pick<T>(params T[] choices) => choices[_random.Next(choices.Length)];
}
