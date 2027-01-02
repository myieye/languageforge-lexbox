using System.Text.Json;
using FwLiteProjectSync.Tests.Fixtures;
using LcmCrdt.Changes;
using LcmCrdt.Harmony;
using LcmCrdt.Objects;
using LcmCrdt.Utils;
using LexCore.Sync;
using MiniLcm;
using MiniLcm.Models;
using MiniLcm.SyncHelpers;
using SIL.Harmony;
using SIL.Harmony.Changes;
using SIL.Harmony.Core;
using SIL.LCModel;
using SystemTextJsonPatch.Operations;
using Xunit.Abstractions;

namespace FwLiteProjectSync.Tests;

/// <summary>
/// Every small history of a word with two forms, all in one project, so that the real sync runs over them in a few merges:
/// texts from "x", "y" and none in two languages, a swap before the first merge, the second or both, and up to two edits on two devices,
/// one of which uploads nothing until the second merge is over. The test follows each text on a screen back to the form it came from.
/// </summary>
public class ExhaustiveSwapSyncTests(ITestOutputHelper output)
{
    private static readonly string[] Languages = ["en", "fr"];
    private static readonly string[] Typed = ["x", "y", "z", ""];
    private const int Server = 0;

    // The lexeme form and the allomorph, each in both languages
    private static readonly string[][] Forms =
    [
        ["x", "", "y", ""], ["x", "", "x", ""], ["x", "x", "y", ""], ["x", "", "y", "y"],
        ["x", "y", "y", "x"], ["x", "y", "x", "x"], ["x", "y", "y", "y"]
    ];

    /// <param name="Position">0: before the first merge, 1: after it, 2: once the first device has it, 3: when both have the second merge</param>
    internal record Edit(int Position, int Device, int Ws, string Text);

    /// <param name="TypedInFieldWorks">Whether FieldWorks changes the first form before the first merge</param>
    internal record History(string[] Forms, bool Swap1, bool Swap2, bool TypedInFieldWorks, Edit[] Edits)
    {
        public override string ToString() => $"[{string.Join(",", Forms)}] swaps {(Swap1 ? 1 : 0)}{(Swap2 ? 1 : 0)}{(TypedInFieldWorks ? " FieldWorks types f" : "")} "
            + string.Join(" ", Edits.Select(e => $"(at {e.Position} device {e.Device} {Languages[e.Ws]}='{e.Text}')"));
    }

    internal static IEnumerable<History> Histories(int maxEdits)
    {
        Edit[] edits = [.. from position in Enumerable.Range(0, 4) from device in (int[])[0, 1] from ws in (int[])[0, 1] from text in Typed
            select new Edit(position, device, ws, text)];
        IEnumerable<Edit[]> sequences = [[]];
        var longest = sequences;
        for (var i = 0; i < maxEdits; i++)
        {
            longest = [.. longest.SelectMany(s => edits.Where(e => s is [] || e.Position >= s[^1].Position).Select(e => (Edit[])[.. s, e]))];
            sequences = sequences.Concat(longest);
        }
        return from forms in Forms
            from swaps in ((bool, bool)[])[(true, false), (true, true), (false, true)]
            from typedInFieldWorks in (bool[])[false, true]
            from sequence in sequences
            where !typedInFieldWorks || sequence.Length <= 1
            select new History(forms, swaps.Item1, swaps.Item2, typedInFieldWorks, sequence);
    }

    /// <summary>A text that a change gave to the lexeme form in FW Lite</summary>
    private sealed record Write(Commit Commit, int Index, string Value, HashSet<int> Owners, int? Position)
    {
        public HashSet<int> Replicas { get; } = [];
    }

    private sealed class Word(History history, int number)
    {
        public Guid Id { get; } = Guid.NewGuid();
        /// <summary>Words with the same text would be homographs</summary>
        public string Text(string text) => text == "" ? "" : $"{text}{number}";
        /// <summary>All that FieldWorks had in a form at a merge: the form, then its texts</summary>
        public HashSet<(int, string, string)> HadTogether { get; } = [];
        public History History => history;
        public IMoForm[] Forms { get; } = new IMoForm[2];
        public List<Write>[] Writes { get; } = [[], []];
        /// <summary>By form and language: all texts that FieldWorks had there</summary>
        public HashSet<string>[][] Had { get; } = [[[], []], [[], []]];
        public List<string> Faults { get; } = [];
        public List<string> TakenBack { get; } = [];

        public Write? Shown(int replica, int ws) => Writes[ws].Where(w => w.Replicas.Contains(replica))
            .OrderBy(w => w.Commit.CompareKey).ThenBy(w => w.Index).LastOrDefault();
    }

    [Theory]
    [InlineData(1, 1, 0)]
    [InlineData(2, 37, 5)]
    public async Task NoFormGetsATextOfAnotherForm(int maxEdits, int oneIn, int offset)
    {
        var all = Histories(maxEdits).ToArray();
        var words = all.Where((_, i) => i % oneIn == offset).Select((h, i) => new Word(h, i)).ToArray();
        output.WriteLine($"{words.Length} of {all.Length} histories");
        var (faults, takenBack) = await Run(words);
        foreach (var line in takenBack.Take(40)) output.WriteLine("taken back: " + line);
        output.WriteLine($"{faults.Length} faults, {takenBack.Length} corrections taken back");
        foreach (var line in faults.Take(200)) output.WriteLine(line);
        faults.Should().BeEmpty();
    }

    private static async Task<(string[] Faults, string[] TakenBack)> Run(Word[] words)
    {
        var project = new SwapSyncFixture();
        await project.InitializeAsync();
        try
        {
            foreach (var word in words)
            {
                var forms = word.History.Forms.Select(word.Text).ToArray();
                word.Forms[0] = await project.CreateWord(word.Id, forms[0], forms[1] == "" ? null : forms[1]);
                word.Forms[1] = project.AddAllomorph(word.Id, forms[2], forms[3] == "" ? null : forms[3]);
            }
            await project.FirstSync();
            var devices = new[] { await project.AddDevice(), await project.AddDevice() };
            var known = new HashSet<Guid>();
            await ReadServerWrites();
            foreach (var write in words.SelectMany(w => w.Writes).SelectMany(w => w)) write.Replicas.UnionWith([1, 2]);

            await Type(0);
            await Sync(0);
            project.InFieldWorks(() =>
            {
                foreach (var word in words.Where(w => w.History.TypedInFieldWorks)) project.SetText(word.Forms[0], word.Text("f"));
                foreach (var word in words.Where(w => w.History.Swap1)) project.Swap(word.Id, word.Forms[1]);
            });
            await Merge(1);
            await Type(1);
            await Sync(0);
            await Type(2);
            await Sync(0);
            project.InFieldWorks(() =>
            {
                foreach (var word in words.Where(w => w.History.Swap2)) project.Swap(word.Id, word.Forms[1 - LexemeForm(word)]);
            });
            await Merge(2);
            await Sync(1);
            await Sync(0);
            await Type(3);
            await Sync(0);
            await Sync(1);
            await Merge(3);
            await Merge(4);

            return ([.. words.SelectMany(w => w.Faults.Select(f => $"{w.History}: {f}"))], [.. words.SelectMany(w => w.TakenBack.Select(f => $"{w.History}: {f}"))]);

            int LexemeForm(Word word) => Array.IndexOf(word.Forms, project.LexEntry(word.Id).LexemeFormOA);
            string[] Texts() => [.. words.SelectMany(w => w.Forms).SelectMany(f => Languages.Select(ws => project.Text(f, ws)))];

            async Task Sync(int device)
            {
                await devices[device].Sync();
                foreach (var write in words.SelectMany(w => w.Writes).SelectMany(w => w))
                {
                    if (write.Replicas.Contains(Server) || write.Replicas.Contains(device + 1)) write.Replicas.UnionWith([Server, device + 1]);
                }
            }

            async Task Type(int position)
            {
                for (var turn = 0; turn < 3; turn++)
                for (var device = 0; device < 2; device++)
                {
                    var typing = words.Select(w => (Word: w, Edits: w.History.Edits.Where(e => e.Position == position).ToArray()))
                        .Where(w => w.Edits.Length > turn && w.Edits[turn].Device == device)
                        .Select(w => (w.Word, Edit: w.Edits[turn]))
                        .ToArray();
                    if (typing is []) continue;
                    await Task.Delay(5);
                    var api = devices[device].Api;
                    var shownEntries = await api.GetAllEntries().ToDictionaryAsync(e => e.Id);
                    Guid? seen = null;
                    var isFirst = true;
                    var pending = new List<(Word Word, Edit Edit, Entry Shown, IChange[] Changes)>();
                    foreach (var (word, edit) in typing)
                    {
                        var shown = shownEntries[word.Id];
                        foreach (var ws in (int[])[0, 1])
                            shown.LexemeForm[Languages[ws]].Should().Be(word.Shown(device + 1, ws)?.Value ?? "", $"the test knows what is on the screen ({word.History})");
                        var after = shown.Copy();
                        var text = word.Text(edit.Text);
                        if (edit.Text == "") after.LexemeForm.Values.Remove(Languages[edit.Ws]);
                        else after.LexemeForm[Languages[edit.Ws]] = text;
                        if (EntrySync.EntryDiffToUpdate(shown, after) is not { } update) continue;
                        // The first one as the app does it, which also tells what the device has seen
                        if (isFirst)
                        {
                            isFirst = false;
                            await devices[device].Save(shown, e => e.LexemeForm = after.LexemeForm);
                            var commit = (await api.GetCommits([(await api.GetNewestCommitId())!.Value])).Values.Single();
                            seen = JsonSerializer.Deserialize<LexemeFormEdit>(commit.Metadata[LexemeFormEdit.MetadataKey]!)!.Seen;
                            Record(word, edit, shown, commit, device);
                            continue;
                        }
                        pending.Add((word, edit, shown, update.Patch.ToChanges(word.Id).ToArray()));
                    }
                    foreach (var chunk in pending.Chunk(40))
                    {
                        var metadata = new CommitMetadata();
                        new LexemeFormEdit(seen, chunk.ToDictionary(c => c.Word.Id, c => new LexemeFormEdit.Form(c.Shown.LexemeForm, c.Shown.MorphType))).AddTo(metadata);
                        var commit = await devices[device].Model.AddChanges(api.ProjectData.ClientId, chunk.SelectMany(c => c.Changes), metadata);
                        foreach (var (word, edit, shown, _) in chunk) Record(word, edit, shown, commit, device);
                    }
                }
            }

            void Record(Word word, Edit edit, Entry shown, Commit commit, int device)
            {
                // An empty text can be of any form
                var owners = shown.LexemeForm[Languages[edit.Ws]] == "" ? [0, 1] : word.Shown(device + 1, edit.Ws)!.Owners.ToHashSet();
                // A form that had all that was on the screen can't be told from the one that was meant
                owners.UnionWith(((int[])[0, 1]).Where(form => word.HadTogether.Contains((form, shown.LexemeForm["en"], shown.LexemeForm["fr"]))));
                word.Writes[edit.Ws].Add(new(commit, 0, word.Text(edit.Text), owners, edit.Position) { Replicas = { device + 1 } });
            }

            async Task ReadServerWrites()
            {
                var changes = await project.Server.GetEntryChanges([.. words.Select(w => w.Id)]);
                foreach (var word in words)
                {
                    var lexemeForm = LexemeForm(word);
                    var index = 0;
                    foreach (var (commit, change) in changes[word.Id])
                    {
                        index++;
                        if (commit.ClientId != CommitHelpers.FieldWorksClientId || known.Contains(commit.Id)) continue;
                        foreach (var ws in (int[])[0, 1])
                        {
                            var text = change switch
                            {
                                CreateEntryChange create => create.LexemeForm?[Languages[ws]] ?? "",
                                JsonPatchChange<Entry> patch => patch.PatchDocument.Operations.LastOrDefault(o => o.Path == $"/LexemeForm/{Languages[ws]}") switch
                                {
                                    null => null,
                                    { OperationType: OperationType.Remove } => "",
                                    var operation => operation.Value is JsonElement json ? json.GetString() : operation.Value?.ToString()
                                },
                                _ => null
                            };
                            if (text is not null) word.Writes[ws].Add(new(commit, index, text, [lexemeForm], null) { Replicas = { Server } });
                        }
                    }
                }
                known.UnionWith(changes.SelectMany(c => c).Select(c => c.Commit.Id));
            }

            void NoteTexts()
            {
                foreach (var word in words)
                foreach (var form in (int[])[0, 1])
                    word.HadTogether.Add((form, project.Text(word.Forms[form]), project.Text(word.Forms[form], "fr")));
            }

            async Task Merge(int number)
            {
                var before = Texts();
                NoteTexts();
                foreach (var word in words)
                foreach (var form in (int[])[0, 1])
                foreach (var ws in (int[])[0, 1])
                    word.Had[form][ws].Add(project.Text(word.Forms[form], Languages[ws]));

                var result = await project.SyncWithFieldWorks();
                var after = Texts();
                var lite = await project.Server.GetAllEntries().ToDictionaryAsync(e => e.Id);
                for (var i = 0; i < words.Length; i++)
                {
                    var word = words[i];
                    foreach (var form in (int[])[0, 1])
                    foreach (var ws in (int[])[0, 1])
                    {
                        var (was, now) = (before[i * 4 + form * 2 + ws], after[i * 4 + form * 2 + ws]);
                        if (was == now) continue;
                        var change = $"merge {number} changed {Languages[ws]} of form {form} from '{was}' to '{now}'";
                        var meant = word.Writes[ws].Where(w => w.Position is not null && w.Replicas.Contains(Server) && w.Value == now && w.Owners.Contains(form)).ToArray();
                        if (was == word.Text("f") && !meant.Any(w => w.Position > 0)) word.Faults.Add($"{change}, over a newer text of FieldWorks");
                        else if (meant is [] && word.Had[form][ws].Contains(now)) word.TakenBack.Add(change);
                        else if (meant is []) word.Faults.Add($"{change}, which nobody typed with that form on the screen");
                    }
                    foreach (var ws in Languages)
                    {
                        var text = project.Text(word.Forms[LexemeForm(word)], ws);
                        if (lite[word.Id].LexemeForm[ws] != text) word.Faults.Add($"after merge {number} Lite has '{lite[word.Id].LexemeForm[ws]}' in {ws}, FieldWorks '{text}'");
                    }
                }
                NoteTexts();
                var writes = words.Select(w => w.Writes.Sum(l => l.Count)).ToArray();
                await ReadServerWrites();
                if (number < 4) return;
                // A second sync has nothing to do
                for (var i = 0; i < words.Length; i++)
                {
                    if (words[i].Writes.Sum(l => l.Count) != writes[i]) words[i].Faults.Add("the second sync changed the word in Lite again");
                    if (!before.Skip(i * 4).Take(4).SequenceEqual(after.Skip(i * 4).Take(4))) words[i].Faults.Add("the second sync changed FieldWorks again");
                }
                if (result != new SyncResult(0, 0) && !words.Any(w => w.Faults.Count > 0)) throw new InvalidOperationException($"The second sync did {result}");
            }
        }
        finally
        {
            await project.DisposeAsync();
        }
    }
}
