using FwLiteProjectSync.Tests.Fixtures;
using LexCore.Sync;
using MiniLcm.Models;
using SIL.LCModel;

namespace FwLiteProjectSync.Tests;

/// <summary>
/// Merges on two devices that choose a new headword, and undos of them, while FieldWorks swaps the lexeme forms of the words that stay.
/// Each text belongs to the form that was on the screen, and once every merge is undone, each form has its own text again.
/// </summary>
public class RandomSwapAndMergeTests
{
    private const int WordCount = 8;
    private static readonly int Steps = int.TryParse(Environment.GetEnvironmentVariable("SWAP_AND_MERGE_STEPS"), out var count) ? count : 120;

    private sealed class Word
    {
        public Guid Id { get; } = Guid.NewGuid();
        public Guid Other { get; } = Guid.NewGuid();
        public required IMoForm[] Forms { get; set; }
        /// <summary>By text, also those from the start</summary>
        public Dictionary<string, IMoForm> Owners { get; } = [];
        public bool IsMerged { get; set; }
        public List<string> Log { get; } = [];
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public async Task EachFormGetsItsOwnTextBack(int seed)
    {
        var random = new Random(seed);
        var project = new SwapSyncFixture();
        await project.InitializeAsync();
        try
        {
            var count = 0;
            var words = Enumerable.Range(0, WordCount).Select(_ => new Word { Forms = [] }).ToArray();
            foreach (var word in words)
            {
                word.Forms = [await project.CreateWord(word.Id, $"first{++count}"), project.AddAllomorph(word.Id, $"second{count}")];
                foreach (var form in word.Forms) word.Owners[project.Text(form)] = form;
                await project.CreateWord(word.Other, $"other{count}");
            }
            await project.FirstSync();
            var devices = new[] { await project.AddDevice(), await project.AddDevice() };

            for (var i = 0; i < Steps; i++)
            {
                var word = words[random.Next(WordCount)];
                var index = random.Next(devices.Length);
                var device = devices[index];
                switch (random.Next(8))
                {
                    case 0 or 1 when !word.IsMerged && await device.Api.GetEntry(word.Other) is { } other:
                        var target = await device.Open(word.Id);
                        var result = target.Copy();
                        var owner = word.Owners[target.LexemeForm["en"]];
                        var chosen = $"merged{++count}";
                        word.Owners[chosen] = owner;
                        result.LexemeForm["en"] = chosen;
                        word.Log.Add($"device {index} merges, {target.LexemeForm["en"]} becomes {chosen}");
                        await device.Api.MergeEntries(other, target, result);
                        word.IsMerged = true;
                        break;
                    case 2 or 3 when word.IsMerged && await device.Api.GetEntry(word.Other) is null:
                        word.Log.Add($"device {index} undoes it");
                        await device.Api.UndoMergeEntries(word.Other);
                        word.IsMerged = false;
                        break;
                    case 4 or 5:
                        await device.Sync();
                        foreach (var w in words) w.Log.Add($"device {index} syncs");
                        break;
                    case 6:
                        await SyncWithFieldWorks();
                        break;
                    case 7:
                        var swapped = project.LexEntry(word.Id).LexemeFormOA == word.Forms[0] ? word.Forms[1] : word.Forms[0];
                        word.Log.Add($"FieldWorks swaps in {project.Text(swapped)}");
                        project.Swap(word.Id, swapped);
                        break;
                }
            }

            foreach (var device in devices.Append(devices[0])) await device.Sync();
            foreach (var word in words.Where(w => w.IsMerged)) await devices[0].Api.UndoMergeEntries(word.Other);
            await devices[0].Sync();
            await SyncWithFieldWorks();
            await SyncWithFieldWorks();
            (await project.SyncWithFieldWorks()).Should().Be(new SyncResult(0, 0));
            foreach (var (i, word) in words.Index())
            {
                word.Forms.Select(f => project.Text(f)).Should().Equal([$"first{i + 1}", $"second{i + 1}"], string.Join("; ", word.Log));
                (await project.InLite(word.Id))!.LexemeForm["en"].Should().Be(project.Text(project.LexEntry(word.Id).LexemeFormOA));
                (await project.InLite(word.Other)).Should().NotBeNull();
            }

            async Task SyncWithFieldWorks()
            {
                await project.SyncWithFieldWorks();
                foreach (var word in words)
                {
                    word.Log.Add("sync with FieldWorks");
                    foreach (var form in word.Forms) word.Owners[project.Text(form)].Should().Be(form, $"{project.Text(form)} was typed for the other form: {string.Join("; ", word.Log)}");
                }
            }
        }
        finally
        {
            await project.DisposeAsync();
        }
    }
}
