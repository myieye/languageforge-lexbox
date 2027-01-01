using LcmCrdt.Changes.Merging;
using LcmCrdt.Merging;
using Xunit.Abstractions;

namespace LcmCrdt.Tests.Merging;

/// <summary>
/// Every small history of merges and undone merges between three words, by one person or by two who don't know each other's first step.
/// Afterwards each word has to have its own texts and those of what is merged into it, and every device the same.
/// Known limits, which are only printed: a text that the undo leaves although nothing in the word has it any more, a citation form that wasn't
/// chosen because there was another one, and what is missing when one of the two merged all three, see "Merged entries and senses" in fwheadless-merge.md.
/// Each pattern of texts is in a writing system of its own, and each pattern of parts of speech in a meaning of its own, so one history tries them all.
/// </summary>
/// <remarks>UNDO_HISTORIES=2/10 runs the second of ten parts. Otherwise the first of 40 does. More at once take long, because each sync looks at all</remarks>
public class UndoInEveryOrderTests(ITestOutputHelper output) : IAsyncLifetime
{
    private const string Words = "ABC";
    private readonly MergeDevices _devices = new();
    private readonly PartOfSpeech _noun = new() { Id = Guid.NewGuid(), Name = { ["en"] = "noun" } };

    public Task InitializeAsync() => _devices.InitializeAsync();
    public Task DisposeAsync() => _devices.DisposeAsync();

    /// <summary>"A>B" merges, "A" undoes that</summary>
    /// <param name="Apart">how many steps after the first another person writes, before either hears of the other</param>
    private record History(string[] Steps, int Apart)
    {
        public Guid[] Ids { get; } = [Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid()];
        public override string ToString() => Steps[0] + string.Concat(Steps.Skip(1).Select((s, i) => (i == 0 && Apart > 0 ? " | " : i == Apart && i > 0 ? "; " : ", ") + s));
    }

    private static IEnumerable<History> All()
    {
        foreach (var steps in Next([], [])) yield return new(steps, 0);
        var merges = Steps([]).ToArray();
        foreach (var ann in merges)
        foreach (var ben in merges.Where(ben => ben != ann))
        // What isn't merged after the two is left as it is
        foreach (var undone in new[] { "", "A", "B", "C", "AB", "BA", "AC", "CA", "BC", "CB" })
            yield return new([ann, ben, .. undone.Select(u => u.ToString())], 1);
        // And the other one merges all three
        foreach (var ann in merges)
        foreach (var ben in merges)
        foreach (var then in Steps(new() { [ben[0]] = ben[2] }).Where(step => step.Length > 1))
        foreach (var undone in new[] { "", "A", "B", "C" })
            yield return new([ann, ben, then, .. undone.Select(u => u.ToString())], 2);

        static IEnumerable<string[]> Next(string[] steps, Dictionary<char, char> merged)
        {
            if (steps.Length > 0) yield return steps;
            if (steps.Length == 4) yield break;
            foreach (var step in Steps(merged))
            {
                var after = new Dictionary<char, char>(merged);
                if (step.Length > 1) after[step[0]] = step[2];
                else after.Remove(step[0]);
                foreach (var next in Next([.. steps, step], after)) yield return next;
            }
        }

        static IEnumerable<string> Steps(Dictionary<char, char> merged) =>
        [
            .. from source in Words from target in Words where source != target && !merged.ContainsKey(source) && !merged.ContainsKey(target) select $"{source}>{target}",
            .. Words.Where(merged.ContainsKey).Select(w => w.ToString())
        ];
    }

    /// <summary>What A, B and C have: nothing, the same as others, or a text of their own</summary>
    private static readonly string[] Patterns = [.. from a in "-so" from b in "-so" from c in "-so" select $"{a}{b}{c}"];
    private static WritingSystemId Ws(string pattern) => $"qaa-x-{pattern.Replace('-', 'n')}";
    private static string Text(string pattern, int word) => pattern[word] switch { '-' => "", 's' => "same", _ => "only" + Words[word] };
    private static bool IsNoun(int meaning, int word) => (meaning >> word & 1) == 1;

    [Fact]
    public async Task EachWordHasWhatIsInIt()
    {
        var all = All().ToArray();
        var part = (Environment.GetEnvironmentVariable("UNDO_HISTORIES") ?? "1/40").Split('/').Select(int.Parse).ToArray();
        History[] histories = [.. all.Where((_, i) => i % part[1] == part[0] - 1)];
        await _devices.Ann.Fixture.Api.CreatePartOfSpeech(_noun);
        foreach (var pattern in Patterns)
        foreach (var type in new[] { WritingSystemType.Analysis, WritingSystemType.Vernacular })
            await _devices.Ann.Fixture.Api.CreateWritingSystem(new() { Id = Guid.NewGuid(), WsId = Ws(pattern), Type = type, Name = pattern, Abbreviation = pattern, Font = "Arial" });
        foreach (var history in histories)
            for (var i = 0; i < Words.Length; i++) await _devices.Ann.Fixture.Api.CreateEntry(New(history.Ids[i], i));
        await _devices.SyncAll();

        foreach (var apart in new[] { 0, 1, 2 })
        {
            for (var step = 0; step < 4; step++)
            {
                foreach (var history in histories.Where(h => h.Apart == apart && h.Steps.Length > step))
                    await Do(step == 1 || (step == 2 && apart == 2) ? _devices.Ben : _devices.Ann, history, history.Steps[step]);
                if (step >= apart) await _devices.SyncAll();
            }
        }

        List<(string Kind, string Where)> found = [];
        foreach (var history in histories) found.AddRange((await Check(history)).Select(f => (f.Kind, $"{history} [{f.Where}]")));
        foreach (var kind in found.GroupBy(f => f.Kind)) output.WriteLine($"{kind.Key}: {kind.Count()} in {kind.Select(k => k.Where.Split('[')[0]).Distinct().Count()} histories, e.g. {string.Join("; ", kind.Take(12).Select(k => k.Where))}");
        output.WriteLine($"{histories.Length} of {all.Length} histories");
        var onePersonMergedAll = histories.Where(h => h.Apart == 2).Select(h => $"{h} [").ToArray();
        found.Where(f => !f.Kind.EndsWith("too much") && f.Kind != "citation form" && !(f.Kind.EndsWith("lost") && f.Kind != "meaning lost" && onePersonMergedAll.Any(h => f.Where.StartsWith(h))))
            .Should().BeEmpty();
    }

    private async Task<IEnumerable<(string Kind, string Where)>> Check(History history)
    {
        List<(string, string)> found = [];
        var states = new Entry[Words.Length];
        for (var i = 0; i < Words.Length; i++)
        {
            states[i] = (Entry)(await _devices.Ann.Latest(history.Ids[i]))!;
            foreach (var other in new[] { _devices.Ben, _devices.Server })
                if (await other.Stored(history.Ids[i]) != await _devices.Ann.Stored(history.Ids[i])) found.Add(("devices differ", $"{Words[i]}"));
        }
        // Where each is now. One that was undone last has to be there
        int Root(int i) => states[i].Merged is { } merged ? Root(Array.IndexOf(history.Ids, merged.IntoId)) : i;
        if (history.Apart < 2 && history.Steps[^1] is [var undone] && states[Words.IndexOf(undone)].DeletedAt is not null) found.Add(("not back", ""));
        for (var root = 0; root < Words.Length; root++)
        {
            if (Root(root) != root) continue;
            if (await _devices.Ann.Fixture.Api.GetEntry(history.Ids[root]) is not { } entry)
            {
                found.Add(("gone", $"{Words[root]}"));
                continue;
            }
            int[] inside = [.. Enumerable.Range(0, Words.Length).Where(i => Root(i) == root)];
            foreach (var pattern in Patterns)
            {
                string[] expected = [.. inside.Select(i => Text(pattern, i)).Where(t => t != "").Distinct()];
                Compare("note", Plain(entry.Note, pattern), expected);
                var gloss = string.Join("; ", entry.Senses.Select(s => s.Gloss[Ws(pattern)]).Where(t => t != ""));
                Compare("gloss", gloss, expected);
                var citation = entry.CitationForm[Ws(pattern)];
                if (Text(pattern, root) is { Length: > 0 } own ? citation != own : expected.Length == 0 ? citation != "" : !expected.Contains(citation)) found.Add(("citation form", $"{Words[root]} {pattern}: {citation}"));

                void Compare(string field, string text, string[] parts)
                {
                    var has = MergedTexts.PartsOf(text);
                    if (parts.Except(has).Any()) found.Add(($"{field} lost", $"{Words[root]} {pattern}: {text}"));
                    if (has.Except(parts).Any()) found.Add(($"{field} too much", $"{Words[root]} {pattern}: {text}"));
                }
            }
            for (var meaning = 0; meaning < 8; meaning++)
            {
                if (entry.Senses.FirstOrDefault(s => s.Gloss["en"] == $"{meaning}") is not { } sense) found.Add(("meaning lost", $"{Words[root]} {meaning}"));
                else if (sense.PartOfSpeechId is not null != inside.Any(i => IsNoun(meaning, i))) found.Add((sense.PartOfSpeechId is null ? "part of speech lost" : "part of speech too much", $"{Words[root]} {meaning}"));
            }
        }
        return found;
    }

    private Entry New(Guid id, int word)
    {
        var entry = new Entry { Id = id, LexemeForm = { ["en"] = "word" } };
        for (var meaning = 0; meaning < 8; meaning++)
        {
            var isNoun = IsNoun(meaning, word);
            entry.Senses.Add(new() { Id = Guid.NewGuid(), Order = meaning + 1, Gloss = { ["en"] = $"{meaning}" }, PartOfSpeechId = isNoun ? _noun.Id : null, PartOfSpeech = isNoun ? _noun : null });
        }
        foreach (var pattern in Patterns)
        {
            if (Text(pattern, word) is not { Length: > 0 } text) continue;
            entry.Note[Ws(pattern)] = new RichString(text, "en");
            entry.CitationForm[Ws(pattern)] = text;
            entry.Senses[0].Gloss[Ws(pattern)] = text;
        }
        return entry;
    }

    private static string Plain(RichMultiString texts, string pattern) => texts.TryGetValue(Ws(pattern), out var text) ? text.GetPlainText() : "";

    /// <summary>As the merge page does it: it fills gaps and joins texts, and combines the meanings with the same gloss</summary>
    private static async Task Do(MergeDevices.Device device, History history, string step)
    {
        var api = device.Fixture.Api;
        var id = history.Ids[Words.IndexOf(step[0])];
        if (step.Length == 1)
        {
            if (await device.Latest(id) is Entry { Merged: not null }) await api.UndoMergeEntries(id);
            return;
        }
        if (await api.GetEntry(id) is not { } source || await api.GetEntry(history.Ids[Words.IndexOf(step[2])]) is not { } target) return;
        var result = target.Copy();
        result.Note = JoinedTexts.Join(target.Note, source.Note);
        foreach (var (ws, text) in source.CitationForm.Values.Where(t => result.CitationForm[t.Key] == "")) result.CitationForm[ws] = text;
        var combined = new Dictionary<Guid, Guid>();
        foreach (var other in source.Senses)
        {
            if (result.Senses.Find(s => s.Gloss["en"] == other.Gloss["en"]) is not { } sense) continue;
            combined[other.Id] = sense.Id;
            foreach (var (ws, text) in other.Gloss.Values)
            {
                if (sense.Gloss[ws] == "") sense.Gloss[ws] = text;
                else if (!MergedTexts.HasPart(sense.Gloss[ws], text)) sense.Gloss[ws] += "; " + text;
            }
            if (sense.PartOfSpeechId is null) (sense.PartOfSpeechId, sense.PartOfSpeech) = (other.PartOfSpeechId, other.PartOfSpeech);
        }
        await api.MergeEntries(source, target, result, combined);
    }
}
