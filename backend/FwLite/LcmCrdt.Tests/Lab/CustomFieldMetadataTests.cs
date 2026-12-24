using LcmCrdt.Changes;
using Microsoft.EntityFrameworkCore;
using SIL.Harmony.Changes;
using Xunit.Abstractions;

namespace LcmCrdt.Tests.Lab;

/// <summary>
/// Experiment, never to be merged. Metadata in the custom field storage of claude/custom-fields-1-storage: a
/// definition record, and a map of field id to text per writing system on the object. Two people editing one field
/// offline is tested on that branch already (CustomFieldChangeTests), so only what is missing there is here.
/// The storage has text only: the review state is a single text, and there is no way to hold an attachment.
/// </summary>
public class CustomFieldMetadataTests(ITestOutputHelper output)
{
    private static CustomFieldDefinition Field(string name, string type) => new()
    {
        Id = CustomFieldDefinition.MakeId(CustomFieldClass.Entry, type, name), Class = CustomFieldClass.Entry, Type = type, Name = name, Label = name,
        WsSelector = -3, ValuesAreSynced = true
    };

    private static readonly CustomFieldDefinition Review = Field("ReviewState", CustomFieldType.SingleText);
    private static readonly CustomFieldDefinition Source = Field("Source", CustomFieldType.PlainMultiText);

    private static IChange Set(Guid entryId, CustomFieldDefinition field, string ws, string? text) =>
        new SetCustomFieldTextChange<Entry>(entryId, field.Id, ws, text is null ? null : new RichString(text, ws));

    /// <summary>Reads the stored object, so a deleted entry shows too</summary>
    private static async Task<string> Read(MiniLcmApiFixture device, Guid entryId)
    {
        var entry = await device.DataModel.GetLatest<Entry>(entryId);
        if (entry is null) return "none";
        string Text(CustomFieldDefinition field) => entry.CustomFields?.Texts.GetValueOrDefault(field.Id) is { } text
            ? string.Join(",", text.OrderBy(t => t.Key.Code).Select(t => $"{t.Key.Code}={t.Value.GetPlainText()}"))
            : "";
        var content = $"{Text(Review)} / {Text(Source)}";
        return entry.DeletedAt is null ? content : $"deleted({content})";
    }

    [Theory, InlineData(true), InlineData(false)]
    public async Task DeleteAndRestoreTheEntry(bool order)
    {
        await using var devices = await LabDevices.Create();
        await devices.First.Api.CreateCustomFieldDefinition(Review);
        await devices.First.Api.CreateCustomFieldDefinition(Source);
        var entry = await devices.First.SeedEntry();
        await devices.First.Add(Set(entry.Id, Review, "en", "Reviewed"), Set(entry.Id, Source, "en", "old"));
        await devices.Sync();

        await devices.Second.Add(Set(entry.Id, Source, "fr", "before the delete"));
        await devices.First.Api.DeleteEntry(entry.Id);
        await devices.Second.Add(Set(entry.Id, Source, "pt", "after the delete"), Set(entry.Id, Review, "en", "NeedsWork"));
        await devices.Sync(order);
        const string content = "en=NeedsWork / en=old,fr=before the delete,pt=after the delete";
        await devices.ShouldBothHave(d => Read(d, entry.Id), $"deleted({content})");

        await devices.First.RestoreEntry(entry);
        await devices.Sync(order);
        await devices.ShouldBothHave(d => Read(d, entry.Id), content);
    }

    /// <summary>
    /// A review state is the app's own field, and no FieldWorks project has it. The sync makes Lite's definitions equal
    /// to those of FieldWorks, so it deletes the definition. That takes the values on every device, for good.
    /// </summary>
    [Theory, InlineData(true), InlineData(false)]
    public async Task ADefinitionThatFieldWorksLacks_TakesItsValuesWithIt(bool order)
    {
        await using var devices = await LabDevices.Create();
        await devices.First.Api.CreateCustomFieldDefinition(Review);
        var entry = await devices.First.SeedEntry();
        await devices.First.Add(Set(entry.Id, Review, "en", "Reviewed"));
        await devices.Sync();

        await devices.First.Api.DeleteCustomFieldDefinition(Review.Id);
        await devices.Second.Add(Set(entry.Id, Review, "en", "NeedsWork"));
        await devices.Sync(order);
        await devices.ShouldBothHave(d => Read(d, entry.Id), " / ");

        await devices.First.Api.CreateCustomFieldDefinition(Review);
        await devices.Sync(order);
        await devices.ShouldBothHave(d => Read(d, entry.Id), " / ");
    }

    /// <summary>Set LAB_ENTRIES for a large project (20000 was used for the write-up), and LAB_OUT for a file to append the numbers to</summary>
    [Fact]
    [Trait("Category", "Lab")]
    public async Task Speed()
    {
        var count = int.TryParse(Environment.GetEnvironmentVariable("LAB_ENTRIES"), out var n) ? n : 300;
        await using var device = MiniLcmApiFixture.Create(fileBacked: true);
        await device.InitializeAsync();
        await device.Api.CreateCustomFieldDefinition(Review);
        await device.Api.CreateCustomFieldDefinition(Source);
        var ids = Enumerable.Range(0, count).Select(_ => Guid.NewGuid()).ToArray();
        var lab = new LabTimer(output, "custom fields", count);
        await lab.Time("create entries", () => device.Api.BulkCreateEntries(LabTimer.Entries(ids)));
        await lab.Time("count all entries (baseline)", async () => await device.DbContext.Set<Entry>().CountAsync());

        const int single = 20;
        await lab.Time("set one review state, as a user does", async () =>
        {
            foreach (var id in ids.Take(single)) await device.Add(Set(id, Review, "en", "Reviewed"));
        }, single);
        // half of the entries are reviewed, every entry gets a note. There is no attachment in this storage
        await lab.Time("add a review state to half and a note to all, in commits of 100 changes (no attachment)", () =>
            device.DataModel.AddManyChanges(device.ClientId(), ids.Skip(single).SelectMany((id, i) => new[]
            {
                Set(id, Review, "en", i % 2 == 0 ? "Reviewed" : "NeedsWork"), Set(id, Source, "en", $"notebook {i}, page {i % 90}")
            }), () => null));

        // The map is one JSON column, so the filter runs in memory here. A real filter needs a JSON expression in SQL
        var found = 0;
        await lab.Time("count entries that are not reviewed (all entries loaded, filtered in memory)", async () =>
        {
            var entries = await device.DbContext.Set<Entry>().AsNoTracking().ToListAsync();
            found = entries.Count(e => e.CustomFields?.Texts.GetValueOrDefault(Review.Id)?.Values.FirstOrDefault()?.GetPlainText() != "Reviewed");
        });
        found.Should().Be((count - single) / 2);
        await lab.Time("read one entry through the API (metadata in it)", async () =>
        {
            foreach (var id in ids.TakeLast(100)) (await device.Api.GetEntry(id))!.CustomFields!.Texts.Should().HaveCount(2);
        }, 100);
        await lab.Time("delete one entry", async () =>
        {
            foreach (var id in ids.TakeLast(10)) await device.Api.DeleteEntry(id);
        }, 10);
        await lab.Time("replay the whole history", () => device.DataModel.RegenerateSnapshots());
        lab.Size(device.DbPath!);
    }
}
