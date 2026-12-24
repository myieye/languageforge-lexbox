using System.Diagnostics;
using System.Text;
using LcmCrdt.Changes;
using LcmCrdt.Changes.Reversals;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using SIL.Harmony.Changes;
using Xunit.Abstractions;

namespace LcmCrdt.Tests.Changes;

/// <summary>Lab prototype: what 2,000 senses with two reversal indexes cost in each model.</summary>
public class ReversalLabSizeTests(ITestOutputHelper output)
{
    [Theory, MemberData(nameof(ReversalLabTests.Models), MemberType = typeof(ReversalLabTests))]
    public async Task SizeAndSpeed(string name)
    {
        const int entryCount = 1000, reversalsPerIndex = 1800, linksPerIndex = 2400;
        var m = ReversalModel.Get(name);
        await using var device = MiniLcmApiFixture.Create(fileBacked: true);
        await device.InitializeAsync();
        var random = new Random(1);
        var report = new StringBuilder($"== {name}\n");
        Task Write(IEnumerable<IChange[]> commits) => WriteTo(device, commits);

        var senses = new List<(Guid Id, Guid EntryId)>();
        await Write(Enumerable.Range(0, entryCount).Select(i =>
        {
            var entryId = Guid.NewGuid();
            Guid[] ids = [Guid.NewGuid(), Guid.NewGuid()];
            senses.AddRange(ids.Select(s => (s, entryId)));
            return (IChange[])[
                new CreateEntryChange(new Entry { Id = entryId, LexemeForm = { { "en", "word" + i } } }),
                ..ids.Select(s => new CreateSenseChange(new Sense { Id = s, EntryId = entryId, Gloss = { { "en", "gloss" + i } } }, entryId))];
        }).ToArray());
        await Save(device, name, "1 before");

        // 1.33 senses per reversal entry, an entry and its links in one commit, as the sync of a FieldWorks project would
        var links = new List<(Guid Link, Guid Entry, Guid Sense)>();
        var reversals = new List<IChange[]>();
        foreach (var _ in new[] { "en", "pt" })
        {
            var ids = Enumerable.Range(0, reversalsPerIndex).Select(_ => Guid.NewGuid()).ToArray();
            var ofIndex = Enumerable.Range(0, linksPerIndex)
                .Select(i => (Guid.NewGuid(), ids[i % reversalsPerIndex], senses[(i + i / senses.Count * 7) % senses.Count].Id)).ToArray();
            links.AddRange(ofIndex);
            var byEntry = ofIndex.ToLookup(l => l.Item2);
            reversals.AddRange(ids.Select((id, i) => m.CreateWithLinks(id, "reversal form " + i, [.. byEntry[id].Select(l => (l.Item1, l.Id))])));
        }
        var watch = Stopwatch.StartNew();
        await Write(reversals);
        report.AppendLine($"import: {watch.ElapsedMilliseconds} ms");
        await Save(device, name, "2 import");

        // the read a sense's screen needs: the reversal forms of one lexical entry
        async Task<int> ReadForms(Guid[] senseIds)
        {
            await using var command = device.DbContext.Database.GetDbConnection().CreateCommand();
            command.CommandText = m.FormsSql(string.Join(',', senseIds.Select(s => $"'{s.ToString().ToUpperInvariant()}'")));
            await using var reader = await command.ExecuteReaderAsync();
            var rows = 0;
            while (await reader.ReadAsync()) rows++;
            return rows;
        }
        await device.DbContext.Database.OpenConnectionAsync();
        var bySense = links.ToLookup(l => l.Sense);
        var sample = senses.GroupBy(s => s.EntryId, s => s.Id).OrderBy(_ => random.Next()).Take(200).Select(g => g.ToArray()).ToArray();
        (await ReadForms(sample[0])).Should().Be(sample[0].Sum(s => bySense[s].Count()));
        watch.Restart();
        foreach (var ids in sample) await ReadForms(ids);
        report.AppendLine($"forms of one lexical entry: {watch.Elapsed.TotalMilliseconds / sample.Length:F2} ms");

        watch.Restart();
        await Write(links.Take(200).Select(l => (IChange[])[m.Unlink(l.Link, l.Entry, l.Sense)]).ToArray());
        report.AppendLine($"200 unlinks: {watch.ElapsedMilliseconds} ms");
        await Save(device, name, "3 200 unlinks");
        watch.Restart();
        await Write(senses.TakeLast(200).Select(s => (IChange[])[new DeleteChange<Sense>(s.Id)]).ToArray());
        report.AppendLine($"200 sense deletes: {watch.ElapsedMilliseconds} ms");
        await Save(device, name, "4 200 sense deletes");

        output.WriteLine(report.ToString());
        if (OutDir is { } dir) await File.AppendAllTextAsync(Path.Combine(dir, "speed.txt"), report.ToString());
    }

    private static async Task WriteTo(MiniLcmApiFixture device, IEnumerable<IChange[]> commits)
    {
        var client = Guid.NewGuid();
        await device.DataModel.AddManyChanges(client, commits.SelectMany(c => c), () => new(), 3);
    }

    private static string? OutDir => Environment.GetEnvironmentVariable("REVERSAL_LAB_OUT");

    /// <summary>A compacted copy, to measure with a SQLite that has dbstat; the app's doesn't.</summary>
    private static async Task Save(MiniLcmApiFixture device, string model, string step)
    {
        if (OutDir is not { } dir) return;
        await using var connection = new SqliteConnection($"Data Source={device.DbPath}");
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = $"VACUUM INTO '{Path.Combine(dir, $"{model} {step}.sqlite")}'";
        await command.ExecuteNonQueryAsync();
    }
}
