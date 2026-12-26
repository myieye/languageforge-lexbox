using FwLiteProjectSync.Tests.Fixtures;
using MiniLcm;
using MiniLcm.Models;
using SIL.LCModel.Core.Cellar;
using Xunit.Abstractions;

namespace FwLiteProjectSync.Tests;

/// <summary>
/// Random additions to custom texts of four words and their meanings, and merges, on both sides. Each piece of text is unique and nobody takes one out,
/// so all have to be there once. Only when both sides wrote in the same text since the last sync, what Lite wrote may be gone.
/// And when one word was merged with different ones on both sides, a piece can be there twice.
/// </summary>
[Trait("Category", "Integration")]
public class RandomCustomTextMergeTests(SyncFixture fixture, ITestOutputHelper output) : MergeSyncTestsBase(fixture)
{
    private static readonly int Histories = int.TryParse(Environment.GetEnvironmentVariable("MERGE_SYNC_HISTORIES"), out var count) ? count : 6;
    private const int Rounds = 3;
    private static readonly CellarPropertyType[] Types = [CellarPropertyType.String, CellarPropertyType.MultiUnicode];

    private Random _random = null!;
    private int _count;
    private readonly List<string> _log = [];
    private readonly HashSet<string> _mustStay = [];
    private readonly List<(string Piece, string Owner)> _newInLite = [];
    private readonly HashSet<string> _writtenInFieldWorks = [];
    /// <summary>What was merged with what, whoever did it</summary>
    private readonly Dictionary<string, HashSet<string>> _groups = [];
    private readonly List<(string Who, string[] Pair)> _merges = [];

    [Theory, InlineData(1), InlineData(2), InlineData(3)]
    public async Task EachPieceIsThereOnce(int seed)
    {
        CreateCustomFields(Types);
        List<string> problems = [];
        for (var i = 0; i < Histories; i++)
        {
            _random = new Random(seed * 10_000 + i);
            _log.Clear(); _mustStay.Clear(); _newInLite.Clear(); _writtenInFieldWorks.Clear(); _groups.Clear(); _merges.Clear(); Names.Clear();
            try
            {
                if (await RunHistory() is { Length: > 0 } problem) problems.Add($"seed {seed}, history {i}: {problem}\n  {string.Join("\n  ", _log)}");
            }
            catch (Exception)
            {
                output.WriteLine($"seed {seed}, history {i}:\n" + string.Join('\n', _log));
                throw;
            }
            await DisposeAsync();
        }
        problems.ForEach(output.WriteLine);
        problems.Should().BeEmpty();
    }

    private async Task<string> RunHistory()
    {
        for (var i = 1; i <= 4; i++) await CreateEntry(FwData, "W" + i, Sense("s" + i, "e" + i));
        foreach (var name in Names.Values.Where(n => n[0] != 'e').ToArray()) _groups[name] = [name];
        for (var i = 0; i < 4; i++) await Write(FwData, "FieldWorks");
        await Import();
        _writtenInFieldWorks.Clear();
        for (var round = 0; round < Rounds; round++)
        {
            for (var i = _random.Next(2, 7); i > 0; i--)
            {
                var (api, who) = _random.Next(2) == 0 ? ((IMiniLcmApi)Crdt, "Lite") : (FwData, "FieldWorks");
                if (_random.Next(3) == 0) await Merge(api, who);
                else await Write(api, who);
            }
            foreach (var (piece, owner) in _newInLite.Where(n => !_groups[n.Owner].Overlaps(_writtenInFieldWorks))) _mustStay.Add(piece);
            _newInLite.Clear();
            _writtenInFieldWorks.Clear();
            await Sync();
            await Sync();
            _log.Add("sync");
            await ShouldBeInSync();
            var texts = string.Join(" | ", (await Crdt.GetAllEntries().ToArrayAsync()).SelectMany(e => e.Senses.Select(s => (Name: Names[s.Id], s.CustomFields)).Prepend((Name: Names[e.Id], e.CustomFields)))
                .SelectMany(o => o.CustomFields!.Texts.Values.Select(t => $"{o.Name}: {t.Values.Single().GetPlainText()}")).Order());
            _log.Add("  " + texts);
            var lost = _mustStay.Where(p => !texts.Contains(p)).ToArray();
            var doubled = Enumerable.Range(1, _count).Select(i => $"c{i}.").Where(p => texts.Split(p).Length > 2).ToArray();
            var isTangled = _merges.Any(m => _merges.Any(o => o.Who != m.Who && o.Pair.Intersect(m.Pair).Count() == 1));
            if (isTangled && lost.Length == 0) return "";
            _merges.Clear();
            if (lost.Length + doubled.Length > 0) return $"lost [{string.Join(' ', lost)}], doubled [{string.Join(' ', doubled)}]";
        }
        return "";
    }

    protected override Guid NewId()
    {
        var id = new byte[16];
        _random.NextBytes(id);
        return new Guid(id);
    }

    private async Task<Entry[]> Entries(IMiniLcmApi api) => [.. (await api.GetAllEntries().ToArrayAsync()).OrderBy(e => Names[e.Id], StringComparer.Ordinal)];

    private async Task Write(IMiniLcmApi api, string who)
    {
        var entries = await Entries(api);
        var entry = entries[_random.Next(entries.Length)];
        var sense = _random.Next(2) == 0 ? entry.Senses[_random.Next(entry.Senses.Count)] : null;
        var field = Field(Types[_random.Next(2)], sense is not null);
        var piece = $"c{++_count}.";
        var before = (sense is null ? entry.CustomFields : sense.CustomFields)!.Texts.GetValueOrDefault(field)?["en"].GetPlainText();
        CustomFieldText[] texts = [new(field, "en", new RichString(before is null ? piece : $"{before}{(_random.Next(2) == 0 ? "; " : " ")}{piece}", "en"))];
        var owner = Names[sense?.Id ?? entry.Id];
        if (sense is null) await api.SetCustomFieldTexts<Entry>(entry.Id, entry.Id, texts);
        else await api.SetCustomFieldTexts<Sense>(entry.Id, sense.Id, texts);
        if (who == "Lite") _newInLite.Add((piece, owner));
        else
        {
            _mustStay.Add(piece);
            _writtenInFieldWorks.Add(owner);
        }
        _log.Add($"{who} adds {piece} to {owner}, {(field == Field(Types[0], sense is not null) ? Types[0] : Types[1])}");
    }

    private async Task Merge(IMiniLcmApi api, string who)
    {
        var entries = await Entries(api);
        if (entries.Length < 3) return;
        var (source, into) = (entries[_random.Next(entries.Length)], entries[_random.Next(entries.Length)]);
        if (source == into) return;
        (string, string)[] combine = _random.Next(2) == 0 ? [] : [(Names[source.Senses[0].Id], Names[into.Senses[0].Id])];
        if (who == "Lite") await MergeInLite(Names[source.Id], Names[into.Id], combine);
        else MergeInFieldWorks(Names[source.Id], Names[into.Id], combine);
        _log.Add($"{who} merges {Names[source.Id]} into {Names[into.Id]} {string.Join(' ', combine)}");
        foreach (var (a, b) in combine.Append((Names[source.Id], Names[into.Id])))
        {
            _merges.Add((who, [a, b]));
            // FieldWorks writes the joined text
            if (who != "Lite") _writtenInFieldWorks.Add(b);
            var group = _groups[a].Union(_groups[b]).ToHashSet();
            foreach (var name in group) _groups[name] = group;
        }
    }
}
