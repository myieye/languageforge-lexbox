using System.Text.Json;
using LcmCrdt.Changes;
using LcmCrdt.Changes.Entries;
using LcmCrdt.Changes.Merging;
using SIL.Harmony.Changes;
using SystemTextJsonPatch;
using Xunit.Abstractions;

namespace LcmCrdt.Tests.Merging;

/// <summary>LAB: the same histories with the chosen texts beside the merge and inside it</summary>
public class MergeTextsLab(MergeDevices devices, ITestOutputHelper output) : IClassFixture<MergeDevices>
{
    private readonly Dictionary<Guid, string> _names = [];
    private Guid Id(string name)
    {
        var known = _names.FirstOrDefault(n => n.Value == name).Key;
        if (known != default) return known;
        var id = Guid.NewGuid();
        _names[id] = name;
        return id;
    }
    private IChange Entry(string name) => new CreateEntryChange(new Entry { Id = Id(name), LexemeForm = { { "en", name } }, CitationForm = { { "en", "cf" + name }, { "fr", "fr" + name } } });
    private IChange Sense(string name, string entry) => new CreateSenseChange(new Sense { Id = Id(name), Gloss = { { "en", name }, { "fr", "fr" + name } }, Order = 1 }, Id(entry));
    private IChange Gloss(string sense, string? text, string ws = "en") => new JsonPatchChange<Sense>(Id(sense), text is null ? new JsonPatchDocument<Sense>().Remove(s => s.Gloss[ws]) : new JsonPatchDocument<Sense>().Replace(s => s.Gloss[ws], text));
    private IChange Form(string entry, string text) => new JsonPatchChange<Entry>(Id(entry), new JsonPatchDocument<Entry>().Replace(s => s.LexemeForm["en"], text));
    private IChange Cf(string entry, string? text, string ws = "en") => new JsonPatchChange<Entry>(Id(entry), text is null ? new JsonPatchDocument<Entry>().Remove(s => s.CitationForm[ws]) : new JsonPatchDocument<Entry>().Replace(s => s.CitationForm[ws], text));

    private async Task<string> Show()
    {
        await devices.SyncAll();
        return await devices.ShouldAgree(async d =>
        {
            var w = await d.Words();
            return string.Join("  ", w.Entries.Where(e => _names.ContainsKey(e.Id)).OrderBy(e => _names[e.Id]).Select(e =>
                $"{_names[e.Id]}[{Texts(e.LexemeForm)}|{Texts(e.CitationForm)}]({string.Join(" ", w.Senses.Where(s => s.EntryId == e.Id).OrderBy(s => _names[s.Id]).Select(s => $"{_names[s.Id]}'{Texts(s.Gloss)}'"))})"));
        });
        static string Texts(MultiString t) => string.Join(",", t.Values.OrderBy(v => v.Key.Code).Select(v => v.Value));
    }

    private record Case(string Name, bool AnnFirst, Func<MergeTextsLab, Words, bool, IChange[]> Ann, Func<MergeTextsLab, Words, bool, IChange[]> Ben, bool Undo = false);

    private static IChange[] M(MergeTextsLab l, Words w, bool inside, string from, string into, (string, string)[] combine, params IChange[] chosen)
    {
        var c = combine.ToDictionary(x => l.Id(x.Item1), x => l.Id(x.Item2));
        return inside ? MergeWriter.Merge(w, l.Id(from), l.Id(into), c, chosen) : [.. MergeWriter.Merge(w, l.Id(from), l.Id(into), c), .. chosen];
    }
    /// joins glosses, takes the headword of A, drops the citation form of B
    private static IChange[] Ann(MergeTextsLab l, Words w, bool inside) => M(l, w, inside, "A", "B", [("a1", "b1")], l.Form("B", "A"), l.Cf("B", "cfA"), l.Gloss("b1", "b1; a1"));
    private static IChange[] AnnRemoves(MergeTextsLab l, Words w, bool inside) => M(l, w, inside, "A", "B", [("a1", "b1"), ("a2", "b1")], l.Cf("B", null), l.Gloss("b1", null, "fr"), l.Gloss("b1", "b1; a1; a2"));

    private static readonly Case[] Cases =
    [
        new("no other change", true, Ann, (_, _, _) => []),
        new("two combined, a text removed", true, AnnRemoves, (_, _, _) => []),
        new("B edited before (late), same field", false, Ann, (l, _, _) => [l.Gloss("b1", "ben"), l.Gloss("b1", "ben fr", "fr")]),
        new("B edited after, same field", true, Ann, (l, _, _) => [l.Gloss("b1", "ben"), l.Gloss("b1", "ben fr", "fr")]),
        new("A edited before (late)", false, Ann, (l, _, _) => [l.Gloss("a1", "ben")]),
        new("A deleted before", false, Ann, (l, _, _) => [new DeleteChange<Entry>(l.Id("A"))]),
        new("a1 deleted before", false, Ann, (l, _, _) => [new DeleteChange<Sense>(l.Id("a1"))]),
        new("b1 deleted before", false, Ann, (l, _, _) => [new DeleteChange<Sense>(l.Id("b1"))]),
        new("B deleted before", false, Ann, (l, _, _) => [new DeleteChange<Entry>(l.Id("B"))]),
        new("A merged into C before", false, Ann, (l, w, i) => M(l, w, i, "A", "C", [("a1", "c1")], l.Gloss("c1", "c1; a1"))),
        new("B merged into C before", false, Ann, (l, w, i) => M(l, w, i, "B", "C", [("b1", "c1")], l.Gloss("c1", "c1; b1"))),
        new("C merged into A before", false, Ann, (l, w, i) => M(l, w, i, "C", "A", [("c1", "a1")], l.Gloss("a1", "a1; c1"))),
        new("a link closes a loop", false, Ann, (l, _, _) => [new AddEntryComponentChange(l.Id("x"), 1, l.Id("A"), l.Id("C")), new AddEntryComponentChange(l.Id("y"), 1, l.Id("C"), l.Id("B"))]),
        new("same merge, other texts, Ben later", true, Ann, (l, w, i) => M(l, w, i, "A", "B", [("a1", "b1")], l.Gloss("b1", "ben's"))),
        new("same merge, not combined, Ben first", false, Ann, (l, w, i) => M(l, w, i, "A", "B", [])),
        new("opposite merge, Ben first", false, Ann, (l, w, i) => M(l, w, i, "B", "A", [("b1", "a1")], l.Gloss("a1", "a1; b1"))),
        new("opposite merge, Ben first, then undone", false, Ann, (l, w, i) => M(l, w, i, "B", "A", [("b1", "a1")], l.Gloss("a1", "a1; b1")), true),
        new("opposite, only Ann combines, Ben first", false, Ann, (l, w, i) => M(l, w, i, "B", "A", [])),
    ];

    [Fact]
    public async Task Table()
    {
        List<string> lines = [];
        foreach (var c in Cases)
        {
            foreach (var inside in new[] { false, true })
            {
                _names.Clear();
                await devices.Server.Commit(devices.Now(), Entry("A"), Entry("B"), Entry("C"), Sense("a1", "A"), Sense("a2", "A"), Sense("b1", "B"), Sense("c1", "C"));
                await devices.SyncAll();
                var words = await devices.Server.Words();
                var (first, second) = (devices.Now(), devices.Now());
                var (ann, ben) = (c.Ann(this, words, inside), c.Ben(this, words, inside));
                await devices.Ann.Commit(c.AnnFirst ? first : second, ann);
                if (ben.Length > 0) await devices.Ben.Commit(c.AnnFirst ? second : first, ben);
                await devices.SyncAll();
                string result;
                try
                {
                    if (c.Undo) await devices.Ann.Commit(devices.Now(), await MergeWriter.Undo(devices.Ann, Id("B")));
                    result = await Show();
                }
                catch (Exception e) { result = "THROWS " + e.Message.ReplaceLineEndings(" ")[..Math.Min(200, e.Message.Length)]; }
                var size = JsonSerializer.Serialize(ann, devices.Ann.Fixture.HarmonyConfig.JsonSerializerOptions).Length;
                lines.Add($"{(inside ? "inside " : c.Name + "\n   beside ")} {result}  size {size} rows {ann.Length}");
            }
        }
        File.WriteAllLines(Path.Combine(Path.GetTempPath(), "merge-table.txt"), lines);
        output.WriteLine(string.Join("\n", lines));
    }
}
