using Microsoft.EntityFrameworkCore;
using MiniLcm.SyncHelpers;
using SIL.Harmony.Core;
using Xunit.Abstractions;

namespace LcmCrdt.Tests.Reviews;

/// <summary>
/// Random histories on three devices that sync now and then. The expected answers don't use the rule for what touches a word:
/// a reviewed word must look as it did when the reviewer loaded it, and a mark by somebody who had every commit must count.
/// </summary>
public class RandomHistoryTests(ITestOutputHelper output)
{
    private record Look(string Word, HashSet<Guid> Commits, EntryReview Review);

    private readonly List<string> _log = [];
    private readonly Dictionary<Guid, Look> _marks = [];
    private readonly Dictionary<Guid, Guid> _unmarks = [];
    private int _reviewed, _stale;

    //158, 1036 and 5119 found faults
    [Theory, InlineData(1), InlineData(3), InlineData(158), InlineData(1036), InlineData(5119)]
    public Task AReviewedWordLooksAsItWasSeen(int seed) => Run(seed);

    private async Task Run(int seed)
    {
        var random = new Random(seed);
        await using var a = MiniLcmApiFixture.Create();
        await a.InitializeAsync();
        await using var b = MiniLcmApiFixture.Create(seedWs: false, projectId: a.Api.ProjectData.Id);
        await b.InitializeAsync();
        await using var c = MiniLcmApiFixture.Create(seedWs: false, projectId: a.Api.ProjectData.Id);
        await c.InitializeAsync();
        MiniLcmApiFixture[] devices = [a, b, c];
        var words = new List<Guid>();
        foreach (var word in new[] { "one", "two", "three", "four" }) words.Add((await a.SeedEntry(word)).Id);
        await a.SyncWith(b);
        await a.SyncWith(c);
        var looks = new Dictionary<(int Device, Guid Word), Look>();
        try
        {
            for (var step = 0; step < 50; step++)
            {
                var d = random.Next(devices.Length);
                await Step(random, devices[d], d, words, looks);
                await ListAgrees(devices[d], words);
                if (random.Next(4) != 0) continue;
                var other = (d + random.Next(1, devices.Length)) % devices.Length;
                _log.Add($"sync {d} {other}");
                await devices[d].SyncWith(devices[other]);
                await Check(devices[d], words);
                await Check(devices[other], words);
            }
            foreach (var device in devices.Concat(devices)) await a.SyncWith(device);
            var answers = new List<ReviewState[]>();
            foreach (var device in devices)
            {
                answers.Add(await Check(device, words));
                await device.DataModel.RegenerateSnapshots();
                answers.Add(await Check(device, words));
            }
            answers.Should().AllBeEquivalentTo(answers[0], o => o.WithStrictOrdering(), "all have the same commits");

            _log.Add("mark all");
            await b.Mark([.. words]);
            await b.SyncWith(a);
            (await a.Api.GetEntryReviews(words)).Should().OnlyContain(r => r.State == ReviewState.Reviewed, "every word can be cleared");
        }
        finally
        {
            output.WriteLine($"{_reviewed} reviewed, {_stale} stale");
            output.WriteLine(string.Join('\n', _log));
        }
    }

    private async Task Step(Random random, MiniLcmApiFixture device, int d, List<Guid> words, Dictionary<(int, Guid), Look> looks)
    {
        T Pick<T>(IReadOnlyList<T> from) => from[random.Next(from.Count)];
        var api = device.Api;
        var id = Pick(words);
        if (await api.GetEntry(id) is not { } entry) return;
        var other = await api.GetEntry(Pick(words.Where(w => w != id).ToArray()));
        var sense = entry.Senses.Count == 0 ? null : Pick(entry.Senses);
        var example = sense is not { ExampleSentences.Count: > 0 } ? null : Pick(sense.ExampleSentences);
        var text = $"{_log.Count}";
        var action = random.Next(38);
        _log.Add($"{d} word {words.IndexOf(id)} action {action} other {(other is null ? -1 : words.IndexOf(other.Id))}");
        switch (action)
        {
            case < 7:
                looks[(d, id)] = await LookAt(device, id);
                break;
            case < 14 or > 29 when looks.Remove((d, id), out var look):
                if (await api.MarkReviewed([new(id, look.Review.Seen)]) == 1) _marks.Add(await NewestCommit(device), look);
                break;
            case 14:
                var before = await NewestCommit(device);
                await api.RemoveReviewMark(id);
                if (await NewestCommit(device) is var commit && commit != before) _unmarks.Add(commit, id);
                break;
            case 15 or 16:
                await api.UpdateEntry(id, new UpdateObjectInput<Entry>().Set(e => e.LexemeForm["en"], text));
                break;
            case 17 or 18 when sense is not null:
                await api.UpdateSense(id, sense.Id, new UpdateObjectInput<Sense>().Set(s => s.Gloss["en"], text));
                break;
            case 19:
                await api.CreateSense(id, new Sense { Id = Guid.NewGuid(), Gloss = { ["en"] = text } });
                break;
            case 20 when sense is not null:
                await api.DeleteSense(id, sense.Id);
                break;
            case 21 or 22 when sense is not null && other is not null:
                await api.MoveSense(other.Id, sense.Id, new(null, null), MoveKind.Reparent);
                break;
            case 23 when sense is not null:
                await api.CreateExampleSentence(id, sense.Id, new ExampleSentence { Id = Guid.NewGuid(), Sentence = { ["en"] = new RichString(text, "en") } });
                break;
            case 24 when example is not null:
                await api.DeleteExampleSentence(id, sense!.Id, example.Id);
                break;
            case 25 when example is not null && other is { Senses.Count: > 0 }:
                await api.MoveExampleSentence(other.Id, Pick(other.Senses).Id, example.Id, new(null, null), MoveKind.Reparent);
                break;
            case 26 or 27 when other is not null && words.IndexOf(id) < words.IndexOf(other.Id): //one direction only, so no circles
                await api.CreateComplexFormComponent(ComplexFormComponent.FromEntries(entry, other, random.Next(2) == 0 ? other.Senses.FirstOrDefault()?.Id : null));
                break;
            case 28 when entry.Components.Count > 0:
                await api.DeleteComplexFormComponent(Pick(entry.Components));
                break;
            case 29 when random.Next(3) == 0:
                await api.DeleteEntry(id);
                break;
        }
    }

    /// <summary>The list is brought up to date from what it was a step ago, the words by themselves are looked at from scratch</summary>
    private static async Task ListAgrees(MiniLcmApiFixture device, List<Guid> words)
    {
        var there = await device.Api.GetEntries().Select(e => e.Id).ToArrayAsync();
        var reviews = await device.Api.GetEntryReviews([.. words.Intersect(there)]);
        (await device.ToReview()).Should().BeEquivalentTo(reviews.Where(r => r.State != ReviewState.Reviewed).Select(r => r.EntryId));
    }

    private async Task<ReviewState[]> Check(MiniLcmApiFixture device, List<Guid> words)
    {
        var reviews = await device.Api.GetEntryReviews(words);
        var commits = await Commits(device);
        foreach (var id in words)
        {
            var state = reviews.Single(r => r.EntryId == id).State;
            var entry = await device.Api.GetEntry(id);
            var last = commits.LastOrDefault(c => _unmarks.TryGetValue(c, out var u) ? u == id : _marks.TryGetValue(c, out var m) && m.Review.EntryId == id);
            (state == ReviewState.NotReviewed).Should().Be(last == default || _unmarks.ContainsKey(last), $"word {words.IndexOf(id)}");
            if (state == ReviewState.NotReviewed) continue;

            var mark = _marks[(await device.DbContext.ReviewMarks.SingleAsync(m => m.EntryId == id)).CommitId];
            if (state == ReviewState.Reviewed)
            {
                _reviewed++;
                if (entry is not null) Text(entry).Should().Be(mark.Word, $"word {words.IndexOf(id)} is reviewed\n{string.Join('\n', _log)}");
                commits.Where(c => _unmarks.TryGetValue(c, out var u) && u == id).Should().BeSubsetOf(mark.Commits);
            }
            else
            {
                _stale++;
                commits.Except(mark.Commits).Except(_marks.Keys).Should().NotBeEmpty("a mark that saw everything counts");
            }
        }
        return [.. words.Select(id => reviews.Single(r => r.EntryId == id).State)];
    }

    private static async Task<Look> LookAt(MiniLcmApiFixture device, Guid id)
    {
        var loaded = await device.Api.GetEntryWithReview(id);
        return new(Text(loaded!.Entry), [.. await Commits(device)], loaded.Review);
    }

    private static async Task<Guid[]> Commits(MiniLcmApiFixture device) =>
        await device.DbContext.Set<Commit>().AsNoTracking().DefaultOrder().Select(c => c.Id).ToArrayAsync();

    private static async Task<Guid> NewestCommit(MiniLcmApiFixture device) => (await Commits(device))[^1];

    /// <summary>What a reviewer checks: everything but what comes from other words</summary>
    private static string Text(Entry entry) => string.Join("\n",
    [
        entry.LexemeForm["en"],
        .. entry.Senses.OrderBy(s => s.Id).Select(s => $"sense {s.Id} {s.Gloss["en"]}"),
        .. entry.Senses.SelectMany(s => s.ExampleSentences).OrderBy(e => e.Id).Select(e => $"example {e.Id} {e.SenseId} {e.Sentence["en"].GetPlainText()}"),
        .. entry.Components.OrderBy(c => c.Id).Select(c => $"component {c.ComponentEntryId} {c.ComponentSenseId}")
    ]);
}
