using System.Diagnostics;
using FwDataMiniLcmBridge.Tests.Fixtures;
using MiniLcm.Validators;
using SIL.LCModel;
using SIL.LCModel.Infrastructure;
using Xunit.Abstractions;

namespace FwDataMiniLcmBridge.Tests.Lab;

/// <summary>Experiment: speed of coverage counts in a FieldWorks project. Not a regression test.</summary>
[Trait("Category", "Slow")]
[Collection(ProjectLoaderFixture.Name)]
public class DomainCoverageLab(ProjectLoaderFixture fixture, ITestOutputHelper output)
{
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

    private static string Code(int i) => i < 9 ? $"{i + 1}" : $"{Code(i / 9 - 1)}.{i % 9 + 1}";

    [Fact]
    public async Task Coverage_20000Words()
    {
        var api = fixture.NewProjectApi("domain-coverage", "en", "en");
        var services = api.Cache.ServiceLocator;
        var ws = api.Cache.DefaultAnalWs;
        var random = new Random(1);
        NonUndoableUnitOfWorkHelper.Do(api.Cache.ActionHandlerAccessor, () =>
        {
            var domains = CanonicalGuidsSemanticDomain.CanonicalSemDomGuids.Select((id, i) =>
            {
                var domain = services.GetInstance<ICmSemanticDomainRepository>().TryGetObject(id, out var existing)
                    ? existing
                    : services.GetInstance<ICmSemanticDomainFactory>().Create(id, api.Cache.LangProject.SemanticDomainListOA);
                domain.Abbreviation.set_String(ws, Code(i));
                return domain;
            }).ToArray();
            for (var i = 0; i < 20_000; i++)
            {
                var entry = services.GetInstance<ILexEntryFactory>().Create();
                entry.LexemeFormOA = services.GetInstance<IMoStemAllomorphFactory>().Create();
                entry.LexemeFormOA.Form.set_String(api.Cache.DefaultVernWs, $"word{i}");
                for (var n = random.Next(1, 3); n > 0; n--)
                {
                    var sense = services.GetInstance<ILexSenseFactory>().Create();
                    entry.SensesOS.Add(sense);
                    sense.Gloss.set_String(ws, $"gloss {i} {n}");
                    sense.SemanticDomainsRC.Add(domains[(int)(Math.Pow(random.NextDouble(), 3) * domains.Length)]);
                }
            }
        });

        await Time("one pass over all meanings", () =>
        {
            var words = new Dictionary<Guid, HashSet<Guid>>();
            foreach (var sense in services.GetInstance<ILexSenseRepository>().AllInstances())
            foreach (var domain in sense.SemanticDomainsRC)
            {
                if (!words.TryGetValue(domain.Guid, out var entries)) words[domain.Guid] = entries = [];
                entries.Add(sense.Entry.Guid);
            }
            return Task.FromResult<object?>($"{words.Count} domains with words, {words.Values.Sum(w => w.Count)} words");
        });
        var sample = Enumerable.Range(0, 20).Select(i => Code(i * 90)).ToArray();
        var perSample = await Time($"CountEntries for {sample.Length} domains", async () =>
        {
            var sum = 0;
            foreach (var code in sample)
                sum += await api.CountEntries(null, new(Filter: new() { GridifyFilter = $"Senses.SemanticDomains.Code={code}" }));
            return sum;
        });
        output.WriteLine($"  so about {perSample / sample.Length * 1792 / 1000:F0} s for all 1792");
        await Time("the words of one domain (100 rows)", async () => (await api
            .GetEntries(new(Filter: new() { GridifyFilter = "Senses.SemanticDomains.Code=1" }, Count: 100)).ToArrayAsync()).Length);
        await Time("all entries in pages of 1000, as the prototype does", async () =>
        {
            var count = 0;
            for (var offset = 0; ; offset += 1000)
            {
                var page = await api.GetEntries(new(Offset: offset, Count: 1000)).ToArrayAsync();
                count += page.Length;
                if (page.Length < 1000) return count;
            }
        });
        await Time("searching for one typed word", async () => (await api.SearchEntries("word12345", new(Count: 20)).ToArrayAsync()).Length);
    }
}
