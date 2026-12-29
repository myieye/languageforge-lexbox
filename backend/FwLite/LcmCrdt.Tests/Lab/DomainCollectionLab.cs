using System.Diagnostics;
using Microsoft.Data.Sqlite;
using MiniLcm.Validators;
using Xunit.Abstractions;

namespace LcmCrdt.Tests.Lab;

/// <summary>Experiment: speed and duplicates when words are collected by semantic domain. Not a regression test.</summary>
[Trait("Category", "Slow")]
public class DomainCollectionLab(ITestOutputHelper output)
{
    private static SemanticDomain[] Domains() =>
    [
        .. CanonicalGuidsSemanticDomain.CanonicalSemDomGuids.Select((id, i) => new SemanticDomain
        {
            Id = id, Code = Code(i), Name = { ["en"] = $"Domain {i}" }, Predefined = true
        })
    ];

    // 9 numbers per level, like the standard list
    private static string Code(int i) => i < 9 ? $"{i + 1}" : $"{Code(i / 9 - 1)}.{i % 9 + 1}";

    private async Task<double> Time(string what, Func<Task<object?>> action)
    {
        object? result = null;
        var times = new List<double>();
        for (var i = 0; i < 4; i++)
        {
            var sw = Stopwatch.StartNew();
            result = await action();
            times.Add(sw.Elapsed.TotalMilliseconds);
        }
        output.WriteLine($"{what}: first {times[0]:F0} ms, then {times.Skip(1).Min():F0} ms, result {result}");
        return times.Skip(1).Min();
    }

    [Fact]
    public async Task Coverage_20000Words()
    {
        await using var fixture = MiniLcmApiFixture.Create(fileBacked: true);
        await fixture.InitializeAsync();
        var domains = Domains();
        await fixture.Api.BulkImportSemanticDomains(domains.ToAsyncEnumerable());
        var random = new Random(1);
        await fixture.Api.BulkCreateEntries(Enumerable.Range(0, 20_000).Select(i => new Entry
        {
            Id = Guid.NewGuid(),
            LexemeForm = { ["en"] = $"word{i}" },
            Senses =
            [
                .. Enumerable.Range(0, random.Next(1, 3)).Select(n => new Sense
                {
                    Id = Guid.NewGuid(),
                    Gloss = { ["en"] = $"gloss {i} {n}" },
                    // cubed, so that some domains are full and many stay nearly empty, as in real projects
                    SemanticDomains = [domains[(int)(Math.Pow(random.NextDouble(), 3) * domains.Length)]]
                })
            ]
        }).ToAsyncEnumerable());
        // a fresh connection, so that the caches of the import don't help
        SqliteConnection.ClearAllPools();

        await Time("one query for all domains", async () =>
        {
            await using var connection = new SqliteConnection($"Data Source={fixture.DbPath}");
            await connection.OpenAsync();
            await using var command = connection.CreateCommand();
            command.CommandText = """
                SELECT json_extract(d.value, '$.Id'), COUNT(DISTINCT s.EntryId)
                FROM Sense s, json_each(s.SemanticDomains) d
                GROUP BY 1
                """;
            await using var reader = await command.ExecuteReaderAsync();
            var (covered, words) = (0, 0);
            while (await reader.ReadAsync())
            {
                covered++;
                words += reader.GetInt32(1);
            }
            return $"{covered} domains with words, {words} words";
        });
        var sample = domains.Where((_, i) => i % 90 == 0).ToArray();
        var perSample = await Time($"CountEntries for {sample.Length} domains", async () =>
        {
            var sum = 0;
            foreach (var domain in sample)
                sum += await fixture.Api.CountEntries(null, new(Filter: new() { GridifyFilter = $"Senses.SemanticDomains.Code={domain.Code}" }));
            return sum;
        });
        output.WriteLine($"  so about {perSample / sample.Length * domains.Length / 1000:F0} s for all {domains.Length}");
        await Time("the words of one domain (100 rows)", async () => (await fixture.Api
            .GetEntries(new(Filter: new() { GridifyFilter = $"Senses.SemanticDomains.Code={domains[0].Code}" }, Count: 100)).ToArrayAsync()).Length);
        await Time("all entries in pages of 1000, as the prototype does", async () =>
        {
            var count = 0;
            for (var offset = 0; ; offset += 1000)
            {
                var page = await fixture.Api.GetEntries(new(Offset: offset, Count: 1000)).ToArrayAsync();
                count += page.Length;
                if (page.Length < 1000) return count;
            }
        });
        await Time("searching for one typed word", async () => (await fixture.Api.SearchEntries("word12345", new(Count: 20)).ToArrayAsync()).Length);
        await Time("adding a word", async () => (await fixture.Api.CreateEntry(new Entry
        {
            LexemeForm = { ["en"] = $"new {Guid.NewGuid()}" },
            Senses = [new Sense { Gloss = { ["en"] = "new" }, SemanticDomains = [domains[5]] }]
        })).Senses.Count);
    }

    [Fact]
    public async Task TwoDevices_CollectTheSameDomainOffline()
    {
        var projectId = Guid.NewGuid();
        await using var a = MiniLcmApiFixture.Create(true, projectId);
        await using var b = MiniLcmApiFixture.Create(false, projectId);
        await a.InitializeAsync();
        await b.InitializeAsync();
        var (moon, night) = (Domains()[0], Domains()[1]);
        await a.Api.BulkImportSemanticDomains(new[] { moon, night }.ToAsyncEnumerable());
        var shared = await a.Api.CreateEntry(Word("usiku", "night"));
        await b.DataModel.SyncWith(a.DataModel);

        // Both offline: the same new word, one with a gloss on one side only, and the same old word put in the domain
        await a.Api.CreateEntry(Word("mwezi", "moon", moon));
        await b.Api.CreateEntry(Word("mwezi", "moon", moon));
        await a.Api.CreateEntry(Word("nyota", "star", moon));
        await b.Api.CreateEntry(Word("nyota", "", moon));
        await a.Api.AddSemanticDomainToSense(shared.Senses[0].Id, moon);
        await b.Api.AddSemanticDomainToSense(shared.Senses[0].Id, moon);
        await b.DataModel.SyncWith(a.DataModel);
        await a.DataModel.SyncWith(b.DataModel);

        foreach (var device in new[] { a, b })
        {
            var entries = await device.Api.GetEntries().ToArrayAsync();
            foreach (var e in entries.OrderBy(e => e.Headword()))
                output.WriteLine($"{e.Headword()} ({e.HomographNumber}) '{string.Join("; ", e.Senses.Select(s => $"{s.Gloss["en"]} [{string.Join(",", s.SemanticDomains.Select(d => d.Code))}]"))}'");
            output.WriteLine("--");
            entries.Count(e => e.Headword() == "mwezi").Should().Be(2, "nothing merges two new entries");
            entries.Single(e => e.Id == shared.Id).Senses[0].SemanticDomains.Should().ContainSingle("adding a domain twice counts once");
        }
    }

    private static Entry Word(string word, string gloss, params SemanticDomain[] domains)
    {
        var sense = new Sense { SemanticDomains = domains };
        if (gloss.Length > 0) sense.Gloss["en"] = gloss;
        return new Entry { LexemeForm = { ["en"] = word }, Senses = [sense] };
    }
}
