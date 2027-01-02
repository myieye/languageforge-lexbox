using FwLiteProjectSync.Tests.Fixtures;
using LexCore.Sync;
using MiniLcm.Models;
using SIL.LCModel;
using Xunit.Abstractions;

namespace FwLiteProjectSync.Tests;

/// <summary>
/// Random edits on three devices and in FieldWorks, which also swaps, converts, adds and deletes forms. Every text that is typed is
/// new and belongs to the form that was on the screen, so a text on another form shows a fault.
/// </summary>
public class RandomSwapSyncTests(ITestOutputHelper output)
{
    private const int WordCount = 10;
    private const int Steps = 150;

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public async Task NoFormGetsATextOfAnotherForm_AndOtherWordsEndAsWithoutTheRecord(int seed)
    {
        var result = await Run(seed, withRecord: true);
        output.WriteLine(result.ToString());
        var without = await Run(seed, withRecord: false);
        output.WriteLine($"Without the record of lexeme forms: {without}");

        result.WrongForm.Should().BeEmpty();
        result.Lost.Should().BeEmpty();
        without.WrongForm.Should().NotBeEmpty("otherwise this test finds nothing");
        // Only words with an even number are swapped
        for (var word = 1; word < WordCount; word += 2)
            result.Texts[word].Should().Equal(without.Texts[word]);
    }

    internal record Result(string[] WrongForm, string[] Lost, string[][] Texts, int Swaps)
    {
        public override string ToString() => $"{Swaps} swaps, words with a text on the wrong form: {WrongForm.Length}, with a lost edit: {Lost.Length}";
    }

    /// <summary>A form, which gets another object in FieldWorks when it's converted</summary>
    private sealed class Form(IMoForm lcmForm)
    {
        public IMoForm LcmForm { get; set; } = lcmForm;
        /// <summary>The last text typed in FW Lite by writing system</summary>
        public Dictionary<string, string> NewestFromLite { get; } = [];
        /// <summary>The writing systems where FieldWorks can win</summary>
        public HashSet<string> ChangedInFieldWorks { get; } = [];
        public bool WasConverted { get; set; }
        /// <summary>Since the last merge</summary>
        public bool ConvertedNow { get; set; }
        public bool TypedInFieldWorksNow { get; set; }
    }

    private sealed class Word
    {
        public Guid Id { get; } = Guid.NewGuid();
        public List<Form> Forms { get; } = [];
        public Dictionary<string, Form[]> OwnersOfText { get; } = [];
        public bool HasTextOnWrongForm { get; set; }
    }

    internal static async Task<Result> Run(int seed, bool withRecord)
    {
        var random = new Random(seed);
        var project = new SwapSyncFixture();
        await project.InitializeAsync();
        try
        {
            var counter = 0;
            var swaps = 0;
            var words = Enumerable.Range(0, WordCount).Select(_ => new Word()).ToArray();
            foreach (var word in words)
            {
                word.Forms.Add(new(await project.CreateWord(word.Id, "")));
                SetText(word, word.Forms[0], "en", isNew: true);
                AddForm(word);
            }
            await project.FirstSync();
            if (!withRecord) await project.SaveSnapshot(null);
            var devices = new[] { await project.AddDevice(), await project.AddDevice(), await project.AddDevice() };
            var openEditors = new Dictionary<(int, int), Entry>();

            for (var i = 0; i < Steps; i++)
            {
                var index = random.Next(WordCount);
                var word = words[index];
                var canSwap = index % 2 == 0;
                var deviceIndex = random.Next(devices.Length);
                var device = devices[deviceIndex];
                switch (random.Next(12))
                {
                    case < 5:
                        var shown = openEditors.Remove((deviceIndex, index), out var opened) ? opened : await device.Open(word.Id);
                        if (random.Next(10) == 0) openEditors[(deviceIndex, index)] = shown;
                        else await TypeInLite(word, device, shown, random.Next(4) == 0 ? "fr" : "en");
                        break;
                    case 5:
                        await device.Sync();
                        break;
                    case 6 or 7:
                        await Merge();
                        break;
                    case 8:
                        var formToEdit = word.Forms[random.Next(word.Forms.Count)];
                        // Both at once looks like a swap, so FieldWorks' text wins, unlike without the record
                        if (canSwap || !formToEdit.ConvertedNow) SetText(word, formToEdit, random.Next(4) == 0 ? "fr" : "en");
                        break;
                    case 9 when canSwap:
                        Swap(word, Allomorphs(word) is { Length: > 0 } others ? others[random.Next(others.Length)] : AddForm(word));
                        break;
                    case 10 when canSwap:
                        Swap(word, AddForm(word));
                        break;
                    case 11 when random.Next(2) == 0:
                        var lexemeForm = LexemeForm(word);
                        if (!canSwap && lexemeForm.TypedInFieldWorksNow) break;
                        lexemeForm.LcmForm = project.Convert(word.Id);
                        lexemeForm.WasConverted = lexemeForm.ConvertedNow = true;
                        break;
                    case 11 when Allomorphs(word) is { Length: > 1 } unused:
                        var deleted = unused[random.Next(unused.Length)];
                        project.InFieldWorks(() => project.LexEntry(word.Id).AlternateFormsOS.Remove(deleted.LcmForm));
                        word.Forms.Remove(deleted);
                        break;
                }
            }

            foreach (var device in devices) await device.Sync();
            await Merge();
            (await project.SyncWithFieldWorks()).Should().Be(new SyncResult(0, 0), "a second sync has nothing to do");
            foreach (var word in words)
            {
                var lite = await project.InLite(word.Id);
                foreach (var ws in (string[])["en", "fr"])
                    lite!.LexemeForm[ws].Should().Be(project.Text(LexemeForm(word).LcmForm, ws));
            }

            return new(
                [.. words.Where(w => w.HasTextOnWrongForm).Select(w => w.Id.ToString())],
                // A form that is converted and swapped between two syncs can't be recognized
                [.. words.SelectMany(w => w.Forms).Where(f => !f.WasConverted)
                    .SelectMany(f => f.NewestFromLite.Where(t => !f.ChangedInFieldWorks.Contains(t.Key) && project.Text(f.LcmForm, t.Key) != t.Value))
                    .Select(t => t.Value)],
                [.. words.Select(w => w.Forms.SelectMany(f => new[] { project.Text(f.LcmForm), project.Text(f.LcmForm, "fr") }).ToArray())],
                swaps);

            Form LexemeForm(Word word) => word.Forms.Single(f => f.LcmForm == project.LexEntry(word.Id).LexemeFormOA);
            Form[] Allomorphs(Word word) => [.. word.Forms.Where(f => f.LcmForm != project.LexEntry(word.Id).LexemeFormOA)];

            Form AddForm(Word word)
            {
                var form = new Form(project.AddAllomorph(word.Id, ""));
                word.Forms.Add(form);
                SetText(word, form, "en", isNew: true);
                return form;
            }

            void SetText(Word word, Form form, string ws, bool isNew = false)
            {
                var text = $"flex{++counter}";
                word.OwnersOfText[text] = [form];
                form.TypedInFieldWorksNow = true;
                if (!isNew) form.ChangedInFieldWorks.Add(ws);
                project.SetText(form.LcmForm, text, ws);
            }

            void Swap(Word word, Form form)
            {
                swaps++;
                project.Swap(word.Id, form.LcmForm);
            }

            async Task TypeInLite(Word word, SwapSyncFixture.Device device, Entry shown, string ws)
            {
                var text = $"lite{++counter}";
                // An empty text can belong to the form of the text beside it, or to the lexeme form of the last merge
                Form[] owners = shown.LexemeForm[ws] is { Length: > 0 } before ? word.OwnersOfText[before]
                    : [.. word.OwnersOfText[shown.LexemeForm["en"]], .. word.Forms];
                word.OwnersOfText[text] = owners;
                foreach (var owner in owners) owner.NewestFromLite.Remove(ws);
                if (owners is [var form]) form.NewestFromLite[ws] = text;
                await device.Save(shown, e => e.LexemeForm[ws] = text);
            }

            async Task Merge()
            {
                await project.SyncWithFieldWorks();
                if (!withRecord) await project.SaveSnapshot(null);
                foreach (var word in words)
                foreach (var form in word.Forms)
                foreach (var ws in (string[])["en", "fr"])
                {
                    form.ConvertedNow = form.TypedInFieldWorksNow = false;
                    if (project.Text(form.LcmForm, ws) is { Length: > 0 } text && !word.OwnersOfText[text].Contains(form))
                        word.HasTextOnWrongForm = true;
                }
            }
        }
        finally
        {
            await project.DisposeAsync();
        }
    }
}
