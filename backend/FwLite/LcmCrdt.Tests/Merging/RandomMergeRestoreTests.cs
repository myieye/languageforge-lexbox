using LcmCrdt.Changes;
using Microsoft.EntityFrameworkCore;
using MiniLcm.Exceptions;
using MiniLcm.Validators;
using SIL.Harmony;
using Xunit.Abstractions;

namespace LcmCrdt.Tests.Merging;

/// <summary>
/// Merges, undos, deletes and restores on two devices as the app makes them, with words that link to each other and have custom texts.
/// In the end everything that somebody deleted is restored. Then nothing may be missing, and each copy of a headword is current.
/// </summary>
public class RandomMergeRestoreTests(MergeDevices devices, ITestOutputHelper output) : IClassFixture<MergeDevices>
{
    private static readonly int Histories = int.TryParse(Environment.GetEnvironmentVariable("MERGE_RESTORE_HISTORIES"), out var count) ? count : 8;
    private static readonly Guid FieldId = CustomFieldDefinition.MakeId(CustomFieldClass.Entry, CustomFieldType.SingleText, "text");

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public async Task EverythingComesBack(int seed)
    {
        if (!await devices.Ann.Fixture.Api.GetCustomFieldDefinitions().AnyAsync())
            await devices.Ann.Commit(DateTimeOffset.UtcNow, new CreateCustomFieldDefinitionChange(FieldId, CustomFieldClass.Entry, CustomFieldType.SingleText, "text", "text", null, -1, null, null, true));
        await devices.SyncAll();
        List<string> problems = [];
        for (var i = 0; i < Histories; i++)
        {
            List<string> log = [];
            try
            {
                if (await RunHistory(new Random(seed * 10_000 + i), log) is { Length: > 0 } problem) problems.Add($"seed {seed}, history {i}: {problem}\n  {string.Join("\n  ", log)}");
            }
            catch (Exception e)
            {
                problems.Add($"seed {seed}, history {i}: {e}\n  {string.Join("\n  ", log)}");
            }
        }
        problems.ForEach(output.WriteLine);
        problems.Should().BeEmpty();
        await devices.ShouldAgree(async device => System.Text.Json.JsonSerializer.Serialize(await device.Fixture.Api.GetAllEntries().OrderBy(e => e.Id).ToArrayAsync()));
    }

    private async Task<string> RunHistory(Random random, List<string> log)
    {
        var names = Enumerable.Range(0, 4).ToDictionary(_ => Guid.NewGuid(), i => $"W{i}");
        var senses = new Dictionary<Guid, string>();
        HashSet<Guid> gone = [];
        foreach (var (id, name) in names)
        {
            var sense = new Sense { Id = Guid.NewGuid(), Gloss = { ["en"] = "s" + name }, ExampleSentences = [new() { Id = Guid.NewGuid(), Sentence = { ["en"] = new RichString("e" + name, "en") } }] };
            senses[sense.Id] = "s" + name;
            await devices.Ann.Fixture.Api.CreateEntry(new Entry { Id = id, LexemeForm = { ["en"] = name }, Senses = [sense] });
            await devices.Ann.Fixture.Api.SetCustomFieldTexts<Entry>(id, id, [new(FieldId, "en", new RichString($"t{name}.", "en"))]);
        }
        await devices.SyncAll();

        var edits = 0;
        for (var step = 0; step < 12; step++)
        {
            var (device, who) = random.Next(2) == 0 ? (devices.Ann, "Ann") : (devices.Ben, "Ben");
            var api = device.Fixture.Api;
            var live = await Live(device);
            var absent = names.Keys.Where(id => live.All(e => e.Id != id)).ToArray();
            switch (random.Next(9))
            {
                case 0 or 1 when live.Length > 1:
                    var (source, into) = (Pick(live), Pick(live));
                    if (source.Id == into.Id) break;
                    Dictionary<Guid, Guid> combine = source.Senses.Count > 0 && into.Senses.Count > 0 && random.Next(2) == 0 ? new() { [source.Senses[0].Id] = into.Senses[0].Id } : [];
                    log.Add($"{who} merges {names[source.Id]} into {names[into.Id]}{(combine.Count > 0 ? " and combines" : "")}");
                    await api.MergeEntries(source, into, into.Copy(), combine);
                    break;
                case 2 or 3 when live.Length > 0:
                    var deleted = Pick(live);
                    log.Add($"{who} deletes {names[deleted.Id]}");
                    await api.DeleteEntry(deleted.Id);
                    break;
                case 4 when absent.Length > 0:
                    await Restore(device, who, Pick(absent));
                    break;
                case 5 when live.Length > 1:
                    var (whole, part) = (Pick(live), Pick(live));
                    if (whole.Id == part.Id) break;
                    try
                    {
                        if (random.Next(2) == 0) await api.CreateVariant(Variant.FromEntries(whole, part));
                        else await api.CreateComplexFormComponent(ComplexFormComponent.FromEntries(whole, part));
                        log.Add($"{who} links {names[whole.Id]} to {names[part.Id]}");
                    }
                    catch (Exception e) when (e is InvalidOperationException or DuplicateObjectException or NotFoundException or FluentValidation.ValidationException) { }
                    break;
                case 6 when live.Length > 0:
                    var edited = Pick(live);
                    log.Add($"{who} edits {names[edited.Id]}");
                    var after = edited.Copy();
                    after.LexemeForm["en"] = $"{names[edited.Id]}-{++edits}";
                    await api.UpdateEntry(edited, after);
                    break;
                default:
                    log.Add("sync");
                    await devices.SyncAll(random.Next(2) == 0);
                    break;
            }
        }
        await devices.SyncAll();
        log.Add("in the end:");
        for (var round = 0; round < 3; round++)
        {
            foreach (var id in names.Keys)
            {
                if (await devices.Ann.Fixture.Api.GetEntry(id) is null) await Restore(devices.Ann, "Ann", id);
            }
        }
        await devices.SyncAll();

        List<string> problems = [];
        foreach (var device in devices.All)
        {
            var live = await Live(device);
            problems.AddRange(names.Where(n => live.All(e => e.Id != n.Key)).Select(n => n.Value + " is missing"));
            problems.AddRange(senses.Where(s => live.SelectMany(e => e.Senses).Count(o => o.Id == s.Key) != 1).Select(s => s.Value + " is missing"));
            // One that was with a merged word can stay with the other, when that is restored first
            if (live.SelectMany(e => e.Senses).SelectMany(s => s.ExampleSentences).Count() != names.Count) problems.Add("an example is missing");
            problems.AddRange(live.Where(e => e.CustomFields?.Texts.GetValueOrDefault(FieldId)?.Values.SingleOrDefault()?.GetPlainText().Contains($"t{names[e.Id]}.") is not true).Select(e => names[e.Id] + " lost its text"));
            var headwords = live.ToDictionary(e => e.Id, e => e.LexemeForm["en"]);
            foreach (var c in live.SelectMany(e => e.Components.Concat(e.ComplexForms)))
                if (c.ComplexFormHeadword != headwords[c.ComplexFormEntryId] || c.ComponentHeadword != headwords[c.ComponentEntryId]) problems.Add($"a link says {c.ComplexFormHeadword}, {c.ComponentHeadword}");
            foreach (var v in live.SelectMany(e => e.VariantOf.Concat(e.Variants)))
                if (v.VariantHeadword != headwords[v.VariantEntryId] || v.MainHeadword != headwords[v.MainEntryId]) problems.Add($"a link says {v.VariantHeadword}, {v.MainHeadword}");
        }
        return string.Join(", ", problems.Distinct());

        T Pick<T>(IReadOnlyList<T> items) => items[random.Next(items.Count)];
        async Task<Entry[]> Live(MergeDevices.Device device) => await device.Fixture.Api.GetEntriesByIds(names.Keys) is var found ? [.. found.OrderBy(e => names[e.Id])] : [];
        async Task Restore(MergeDevices.Device device, string who, Guid id)
        {
            log.Add($"{who} restores {names[id]}");
            await device.Fixture.GetService<EntryRestoreService>().RestoreEntry(id, []);
        }
    }
}
