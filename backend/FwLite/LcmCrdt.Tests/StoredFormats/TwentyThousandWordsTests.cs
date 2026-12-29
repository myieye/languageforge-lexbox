using System.Diagnostics;
using LcmCrdt.Changes;
using Microsoft.EntityFrameworkCore;
using SIL.Harmony.Changes;
using Xunit.Abstractions;

namespace LcmCrdt.Tests.StoredFormats;

/// <summary>
/// Lab measurement for the choice of stored formats (lab-notes/stored-formats): what the three formats cost on generated data.
/// It asserts nothing about time, it prints. Run it alone.
/// </summary>
[Collection("Performance")]
[Trait("Category", "Performance")]
public class TwentyThousandWordsTests(ITestOutputHelper output)
{
    private const int Words = 20_000;
    private const int Links = 2_000;

    [Fact]
    public async Task SizeAndTime()
    {
        await using var fixture = MiniLcmApiFixture.Create();
        await fixture.InitializeAsync();
        var api = fixture.Api;
        var field = new CustomFieldDefinition
        {
            Id = CustomFieldDefinition.MakeId(CustomFieldClass.Sense, CustomFieldType.PlainMultiText, "Parsing Note"),
            Class = CustomFieldClass.Sense, Type = CustomFieldType.PlainMultiText, Name = "Parsing Note", Label = "Parsing Note", WsSelector = -3, ValuesAreSynced = true
        };
        await api.CreateCustomFieldDefinition(field);
        var entries = Enumerable.Range(0, Words).Select(i => new Entry
        {
            Id = Guid.NewGuid(), LexemeForm = { ["en"] = $"word{i}" },
            Senses = [new Sense { Id = Guid.NewGuid(), Gloss = { ["en"] = $"gloss{i}" } }]
        }).ToArray();
        foreach (var entry in entries) entry.Senses[0].EntryId = entry.Id;

        await Measure("create 20,000 words with one sense", () => api.BulkCreateEntries(entries.ToAsyncEnumerable()));
        var before = await Sizes(fixture);

        await Measure("set one custom text on each of 20,000 senses, 500 changes a commit", async () =>
        {
            foreach (var chunk in entries.Chunk(500))
                await fixture.DataModel.AddChanges(Guid.NewGuid(), chunk.Select(e =>
                    (IChange)new SetCustomFieldTextChange<Sense>(e.Senses[0].Id, field.Id, "en", new RichString($"note about {e.LexemeForm["en"]}", "en"))));
        });
        var withValues = await Sizes(fixture);
        await Measure("set one custom text as a user does", () => api.SetCustomFieldTexts<Sense>(entries[0].Id, entries[0].Senses[0].Id, [new(field.Id, "en", new RichString("edited", "en"))]));

        await Measure("create 20,000 reversal entries with one sense each, 500 a call", async () =>
        {
            foreach (var chunk in entries.Chunk(500))
                await api.CreateReversalEntries([.. chunk.Select(e => new ReversalEntry { Id = Guid.NewGuid(), WritingSystem = "en", Form = { ["en"] = e.Senses[0].Gloss["en"] }, SenseIds = [e.Senses[0].Id] })]);
        });
        var withReversals = await Sizes(fixture);

        await Measure($"create {Links} variant links, one a call", async () =>
        {
            for (var i = 0; i < Links; i++) await api.CreateVariant(Variant.FromEntries(entries[i], entries[i + Links]));
        });
        await Measure($"create {Links} complex form components, one a call", async () =>
        {
            for (var i = 0; i < Links; i++) await api.CreateComplexFormComponent(ComplexFormComponent.FromEntries(entries[i + 2 * Links], entries[i + 3 * Links]));
        });
        var withLinks = await Sizes(fixture);
        await Measure("read one word with its links", () => api.GetEntry(entries[0].Id));
        await Measure("replay the whole history", () => fixture.DataModel.RegenerateSnapshots());

        output.WriteLine($"database: {before.Database:N0} bytes with words, +{withValues.Database - before.Database:N0} custom texts, " +
                         $"+{withReversals.Database - withValues.Database:N0} reversal entries, +{withLinks.Database - withReversals.Database:N0} links");
        foreach (var (type, count, bytes) in withLinks.Snapshots) output.WriteLine($"snapshots of {type}: {count:N0}, {bytes:N0} bytes, {bytes / count:N0} each");
        output.WriteLine($"changes: {withLinks.Changes:N0} bytes");
        // The reconstruction's readable key (name, id, type in place of the id) on the same data: see Reconstruction_A4
        var readableKey = "Parsing Note||MultiUnicode".Length;
        output.WriteLine($"a readable key would add {readableKey} bytes to each sense snapshot written after the value: {(long)readableKey * (Words + 1):N0} bytes here");
    }

    private async Task Measure(string what, Func<Task> action)
    {
        var start = Stopwatch.GetTimestamp();
        await action();
        output.WriteLine($"{Stopwatch.GetElapsedTime(start).TotalSeconds,8:N2} s  {what}");
    }

    private record SnapshotSize(string Type, long Count, long Bytes);

    private static async Task<(long Database, SnapshotSize[] Snapshots, long Changes)> Sizes(MiniLcmApiFixture fixture)
    {
        var db = fixture.DbContext.Database;
        var size = (await db.SqlQuery<long>($"""SELECT page_count * page_size AS "Value" FROM pragma_page_count(), pragma_page_size()""").ToArrayAsync()).Single();
        var snapshots = await db.SqlQuery<SnapshotSize>($"""SELECT "TypeName" AS "Type", count(*) AS "Count", sum(length("Entity")) AS "Bytes" FROM "Snapshots" GROUP BY "TypeName" """).ToArrayAsync();
        var changes = (await db.SqlQuery<long>($"""SELECT sum(length("Change")) AS "Value" FROM "ChangeEntities" """).ToArrayAsync()).Single();
        return (size, snapshots, changes);
    }
}
