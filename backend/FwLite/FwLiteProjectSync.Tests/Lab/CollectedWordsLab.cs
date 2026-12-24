using FwLiteProjectSync.Tests.Fixtures;
using LcmCrdt;
using MiniLcm;
using MiniLcm.Models;
using SIL.LCModel;
using Xunit.Abstractions;

namespace FwLiteProjectSync.Tests.Lab;

/// <summary>Experiment: what words collected by semantic domain look like in FieldWorks after a sync.</summary>
[Trait("Category", "Integration")]
public class CollectedWordsLab(ITestOutputHelper output)
{
    [Fact]
    public async Task CollectedWords_AfterAFieldWorksSync()
    {
        var fixture = SyncFixture.Create("collected-words", "CollectedWordsLab");
        await fixture.InitializeAsync();
        try
        {
            var (crdt, fw) = (fixture.CrdtApi, fixture.FwDataApi);
            var moon = new SemanticDomain
            {
                Id = new Guid("1bd42665-0610-4442-8d8d-7c666fee3a6d"), Code = "1.1.1.1",
                Name = { { "en", "Moon" } }, Abbreviation = { { "en", "1.1.1.1" } }, Predefined = true
            };
            await fw.CreateSemanticDomain(moon);
            var old = await fw.CreateEntry(new Entry
            {
                LexemeForm = { { "en", "usiku" } }, Senses = [new Sense { Gloss = { { "en", "night" } } }]
            });
            await fixture.SyncService.Import(crdt, fw);
            var snapshot = await fixture.RegenerateAndGetSnapshot();

            var options = CreateEntryOptions.WithMainPublication;
            await crdt.CreateEntry(Word("mwezi", "moon", moon), options);
            await crdt.CreateEntry(Word("mwezi", "moon", moon), options); // the other phone's
            await crdt.CreateEntry(Word("nyota", null, moon), options); // no gloss
            await crdt.CreateEntry(Word("-angaza", "shine", moon), options); // a hyphen, typed as part of the word
            await crdt.AddSemanticDomainToSense(old.Senses[0].Id, moon);
            await fixture.SyncService.Sync(crdt, fw, snapshot);
            snapshot = await fixture.RegenerateAndGetSnapshot();
            var second = await fixture.SyncService.Sync(crdt, fw, snapshot);
            output.WriteLine($"second sync: {second.CrdtChanges} CRDT and {second.FwdataChanges} FieldWorks changes");

            foreach (var entry in fw.Cache.ServiceLocator.GetInstance<ILexEntryRepository>().AllInstances().OrderBy(e => e.HeadWord.Text))
            {
                var sense = entry.SensesOS[0];
                output.WriteLine($"headword '{entry.HeadWord.Text}', homograph {entry.HomographNumber}, morph type {entry.PrimaryMorphType?.Name.BestAnalysisAlternative.Text}, "
                    + $"gloss '{sense.Gloss.BestAnalysisAlternative.Text}', grammatical info '{sense.MorphoSyntaxAnalysisRA?.InterlinearName ?? "none"}', "
                    + $"domains {string.Join(", ", sense.SemanticDomainsRC.Select(d => d.ShortName))}, created {entry.DateCreated:yyyy-MM-dd}, "
                    + $"left out of {entry.DoNotPublishInRC.Count} publications");
            }
            foreach (var entry in await crdt.GetAllEntries().ToArrayAsync())
                output.WriteLine($"FW Lite: {entry.Headword()} ({entry.HomographNumber}), {entry.Senses[0].SemanticDomains.Count} domains");
        }
        finally
        {
            await fixture.DisposeAsync();
        }
    }

    private static Entry Word(string word, string? gloss, SemanticDomain domain)
    {
        var sense = new Sense { SemanticDomains = [domain] };
        if (gloss is not null) sense.Gloss["en"] = gloss;
        return new Entry { LexemeForm = { ["en"] = word }, Senses = [sense] };
    }
}
