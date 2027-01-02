using LcmCrdt.FullTextSearch;
using Microsoft.EntityFrameworkCore;
using MiniLcm.SyncHelpers;

namespace LcmCrdt.Tests.FullTextSearch;

/// <summary>Random edits on two devices: after each one and each sync, the index has exactly the custom texts and the note of every entry</summary>
public class CustomFieldIndexUpkeepTests
{
    private static readonly CustomFieldDefinition[] Fields =
    [
        Field(CustomFieldClass.Entry, CustomFieldType.PlainMultiText),
        Field(CustomFieldClass.Sense, CustomFieldType.SingleText),
        Field(CustomFieldClass.ExampleSentence, CustomFieldType.RichMultiText)
    ];

    private static CustomFieldDefinition Field(string @class, string type) => new()
    {
        Id = CustomFieldDefinition.MakeId(@class, type, "Field"), Class = @class, Type = type, Name = "Field", Label = "Field", WsSelector = -3, ValuesAreSynced = true
    };

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public async Task TheIndexFollowsEveryChange(int seed)
    {
        var random = new Random(seed);
        await using var devices = await TwoDevices.Create();
        foreach (var field in Fields) await devices.First.Api.CreateCustomFieldDefinition(field);
        for (var i = 0; i < 4; i++) await devices.First.Api.CreateEntry(NewEntry(random));
        await devices.Sync();

        for (var step = 0; step < 60; step++)
        {
            var device = random.Next(2) == 0 ? devices.First : devices.Second;
            var done = step % 6 == 5 ? "sync" : random.Next(5) == 0 ? await GoBack(device, random) : await Edit(device.Api, random);
            if (done == "sync")
            {
                await devices.Sync(random.Next(2) == 0);
                await IndexShouldBeRight(devices.First, step, done);
                device = devices.Second;
            }
            await IndexShouldBeRight(device, step, done);
        }
    }

    private static CustomFieldValues? Texts(int field, Random random) => random.Next(3) == 0
        ? null
        : new() { Texts = { [Fields[field].Id] = new() { ["en"] = new RichString("text" + random.Next(1000), "en") } } };

    private static RichMultiString Note(Random random) => random.Next(3) == 0 ? new() : new() { ["en"] = new RichString("note" + random.Next(1000), "en") };

    private static Entry NewEntry(Random random) => new()
    {
        LexemeForm = { ["en"] = "word" }, CustomFields = Texts(0, random), Note = Note(random),
        Senses = [NewSense(random), NewSense(random)]
    };

    private static Sense NewSense(Random random) => new()
    {
        CustomFields = Texts(1, random), ExampleSentences = [new ExampleSentence { CustomFields = Texts(2, random) }]
    };

    private static async Task<string> Edit(CrdtMiniLcmApi api, Random random)
    {
        T Pick<T>(IReadOnlyList<T> items) => items[random.Next(items.Count)];
        var entries = await api.GetEntries().OrderBy(e => e.Id).ToArrayAsync();
        if (entries.Length < 3)
        {
            await api.CreateEntry(NewEntry(random));
            return "create entry";
        }
        var entry = Pick(entries);
        var target = Pick(entries);
        var before = entry.Copy();
        var sense = entry.Senses.Count > 0 ? Pick(entry.Senses) : null;
        switch (random.Next(12))
        {
            case 0:
                await api.DeleteEntry(entry.Id);
                return "delete entry";
            case 1:
                await api.DeleteEntry(entry.Id);
                await api.CreateEntry(entry, CreateEntryOptions.AsIs with { AllowExistingIds = true });
                return "restore entry";
            case 2:
                if (random.Next(2) == 0) entry.CustomFields = Texts(0, random);
                else entry.Note = Note(random);
                await api.UpdateEntry(before, entry);
                return "edit entry";
            case 3 when sense is not null:
                sense.CustomFields = Texts(1, random);
                foreach (var example in sense.ExampleSentences) example.CustomFields = Texts(2, random);
                await api.UpdateEntry(before, entry);
                return "edit sense and examples";
            case 4 when sense is not null:
                await api.DeleteSense(entry.Id, sense.Id);
                if (random.Next(2) == 0) return "delete sense";
                await api.SubmitCreateSense(entry.Id, sense);
                return "restore sense";
            case 5 when sense is not null:
                await api.SubmitMoveSense(target.Id, sense.Id, new BetweenPosition(null, null), MoveKind.Reparent);
                return "move sense";
            case 6 when sense?.ExampleSentences.Count > 0 && target.Senses.Count > 0:
                await api.SubmitMoveExampleSentence(target.Id, target.Senses[0].Id, sense.ExampleSentences[0].Id, new BetweenPosition(null, null), MoveKind.Reparent);
                return "move example";
            case 7 when sense?.ExampleSentences.Count > 0:
                await api.DeleteExampleSentence(entry.Id, sense.Id, sense.ExampleSentences[0].Id);
                return "delete example";
            case 8:
                var field = Pick(Fields);
                await api.DeleteCustomFieldDefinition(field.Id);
                if (random.Next(3) > 0) await api.CreateCustomFieldDefinition(field);
                return "delete or remake field";
            case 9 or 10 when target.Id != entry.Id:
                Dictionary<Guid, Guid> combine = sense is not null && target.Senses.Count > 0 && random.Next(2) == 0 ? new() { [sense.Id] = target.Senses[0].Id } : [];
                await api.MergeEntries(entry, target, target.Copy(), combine);
                if (random.Next(2) == 0) return "merge entries";
                await api.UndoMergeEntries(entry.Id);
                return "merge entries and undo it";
            default:
                await api.CreateEntry(NewEntry(random));
                return "create entry";
        }
    }

    private static async Task<string> GoBack(MiniLcmApiFixture device, Random random)
    {
        var entries = await device.Api.GetEntries().ToArrayAsync();
        var ids = entries.SelectMany(e => (Guid[])[e.Id, .. e.Senses.Select(s => s.Id), .. e.Senses.SelectMany(s => s.ExampleSentences).Select(x => x.Id)]).Order().ToArray();
        var id = ids[random.Next(ids.Length)];
        var history = await device.GetService<HistoryService>().GetHistory(id);
        var commitId = history[random.Next(history.Length)].CommitId;
        var service = device.GetService<VersionRestoreService>();
        var restores = await service.GetVersionRestores(commitId, id);
        var restore = random.Next(2) == 0 ? restores.Undo : restores.Restore;
        if (restore is null) return "nothing to go back to";
        (await service.RestoreVersion(commitId, id, restore.Undo, restore.CurrentSnapshotId)).Should().BeTrue();
        return "go back to a version";
    }

    private static async Task IndexShouldBeRight(MiniLcmApiFixture device, int step, string done)
    {
        await using var service = device.GetService<EntrySearchServiceFactory>().CreateSearchService();
        // Sorted, because the order of the texts means nothing
        static string Sorted(string texts) => string.Join(EntrySearchService.ValueSeparator, texts.Split(EntrySearchService.ValueSeparator).Order());
        var index = await service.EntrySearchRecords.Select(r => new { r.Id, r.Note, r.CustomFields }).ToDictionaryAsync(r => r.Id, r => (r.Note, Sorted(r.CustomFields)));
        var expected = await device.Api.GetEntries().ToDictionaryAsync(e => e.Id, e => (EntrySearchService.Note(e), Sorted(EntrySearchService.CustomFields(e))));
        index.Should().BeEquivalentTo(expected, $"of step {step}, {done}");
    }
}
