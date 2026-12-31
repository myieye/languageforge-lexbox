using System.Text.Json;
using LcmCrdt.Changes;
using LcmCrdt.Changes.Entries;
using Microsoft.EntityFrameworkCore;
using MiniLcm.Models.FieldWorks;
using MiniLcm.Models.Lcm;
using SIL.Harmony.Changes;
using static LcmCrdt.Tests.StoredFormats.RealFormats;

namespace LcmCrdt.Tests.StoredFormats;

/// <summary>LAB ONLY. An app with the model versions of develop (2) stores the changes of A and B without knowing them, and is upgraded. Imitated in the database, no older build was run</summary>
public class RealUpgradeTests
{
    private static Task<List<string>> Stored(MiniLcmApiFixture app) => app.DbContext.Database.SqlQuery<string>($"""
        SELECT "EntityId" || ' ' || "EntityIsDeleted" || ' ' || "Entity" AS "Value" FROM (
            SELECT s.*, row_number() OVER (PARTITION BY s."EntityId" ORDER BY c."DateTime" DESC, c."Counter" DESC, c."Id" DESC) AS "Rank"
            FROM "Snapshots" s JOIN "Commits" c ON c."Id" = s."CommitId" WHERE s."TypeName" IN ('Entry', 'Sense', 'EntryReference', 'ReversalEntry', 'FieldWorksData', 'ComplexFormComponent')
        ) WHERE "Rank" = 1 ORDER BY 1
        """).ToListAsync();

    /// <summary>
    /// The older app keeps a change that it doesn't know as the server sent it, with names in camelCase. This branch's Harmony (0.2.1-rc.498) reads names
    /// with their case, so the upgrade fails for B and gives empty records for A. The other side's Harmony reads them in any case; that is imitated
    /// with <paramref name="readAnyCase"/>, by writing the names as this Harmony wants them. So the failure is Harmony's, not the format's.
    /// </summary>
    [Theory, InlineData("A", false), InlineData("A", true), InlineData("B", false), InlineData("B", true)]
    public async Task ChangesStoredByAnOlderApp_AreAppliedAfterTheUpgrade(string format, bool readAnyCase)
    {
        await using var devices = await TwoDevices.Create();
        var app = devices.First;
        var (x, y) = (await app.Word("x"), await app.Word("y"));
        var field = CustomFieldId.FromName(CustomFieldEntityType.Sense, "Speaker", CustomFieldType.SingleLineMultiString);
        var sense = new Sense { Id = x.Senses[0].Id };
        var values = new CustomFields { [field] = new(Plain(("en", "text"))) };
        IChange[] changes = format == "A"
            ? [new CreateFieldWorksDataChange(DataA(FieldWorksDataType.Sense, sense.Id, sense.Id, new FwSense { CustomFields = values }))]
            :
            [
                EditB(sense, new Sense { Id = sense.Id, Details = new() { CustomFields = values } }),
                new CreateLcmEntityChange<EntryReference>(new() { Id = Guid.NewGuid(), ClassName = "LexEntryRef", OwnerId = x.Id, OwnerField = "EntryRefs", Details = new() { RefType = 1, Components = [new(y.Id, 1)] } }),
                new CreateLcmEntityChange<ReversalEntry>(new() { Id = Guid.NewGuid(), OwnerId = Guid.NewGuid(), OwnerField = "Entries", Details = new() { Form = Plain(("en", "rev")), Senses = [new(sense.Id, 1)] } })
            ];
        await app.Add([.. changes, new AddEntryComponentChange(ComplexFormComponent.FromEntries(x, y))]);
        await app.Api.UpdateSense(x.Id, sense.Id, new UpdateObjectInput<Sense>().Set(s => s.Gloss["en"], "edited"));
        var expected = await Stored(app);

        var db = app.DbContext.Database;
        await db.ExecuteSqlRawAsync("DELETE FROM \"Snapshots\" WHERE \"TypeName\" IN ('EntryReference', 'ReversalEntry', 'FieldWorksData')");
        foreach (var table in new[] { "EntryReference", "ReversalEntry", "FieldWorksData" }) await db.ExecuteSqlRawAsync($"DELETE FROM \"{table}\"");
        await db.ExecuteSqlRawAsync("UPDATE \"Snapshots\" SET \"Entity\" = json_remove(\"Entity\", '$.Obj.Details') WHERE \"TypeName\" = 'Sense'");
        await db.ExecuteSqlRawAsync("UPDATE \"Sense\" SET \"Details\" = NULL");
        (await OlderApp.StoreChanges(app, 2)).Should().HaveCount(changes.Length);
        if (readAnyCase)
        {
            foreach (var name in new[] { "Fields", "EntityId", "Type", "ObjectId", "OwnerId", "Index", "Data" })
            {
                var stored = $"\"{char.ToLowerInvariant(name[0])}{name[1..]}\":";
                await db.ExecuteSqlRawAsync("UPDATE ChangeEntities SET \"Change\" = replace(\"Change\", {0}, {1}) WHERE \"Change\" LIKE '%createLcm:%' OR \"Change\" LIKE '%editFields:%' OR \"Change\" LIKE '%FieldWorksDataChange%'", stored, $"\"{name}\":");
            }
        }
        await app.DataModel.ReconcileModelVersions(); // writes the versions, which the next line then shortens
        await OlderApp.StoreModelVersion(app.DataModel, 2);
        (await Stored(app)).Should().NotBeEquivalentTo(expected);

        var upgrade = () => app.DataModel.ReconcileModelVersions();

        if (format == "B" && !readAnyCase)
        {
            await upgrade.Should().ThrowAsync<NullReferenceException>();
            return;
        }
        await upgrade();
        (await app.Api.GetSense(sense.Id))!.Gloss["en"].Should().Be("edited");
        if (readAnyCase) (await Stored(app)).Should().Equal(expected);
        else (await app.DbContext.FieldWorksData.AsNoTracking().SingleAsync()).Should().Match<FieldWorksData>(d => d.Type == "" && d.Data.Count == 0);
    }

    /// <summary>The other side's stored objects, read here: an unknown member is skipped, and gone when the object is written again</summary>
    [Fact]
    public void ASenseStoredWithTheOtherSidesCustomFields_IsRead()
    {
        var sense = JsonSerializer.Deserialize<Sense>("""{"Id":"11111111-1111-1111-1111-111111111111","Gloss":{"en":"g"},"CustomFields":{"Texts":{"11111111-1111-1111-1111-111111111111":{"en":{"Spans":[{"Text":"a","Ws":"en"}]}}}}}""")!;
        sense.Gloss["en"].Should().Be("g");
        JsonSerializer.Serialize(sense).Should().NotContain("CustomFields");
    }

    /// <summary>Which discriminators this side takes that the other takes too (its list is in lab-notes/stored-formats/04-real-code-facts.md)</summary>
    [Fact]
    public void NamesThatBothSidesUse()
    {
        var changes = LcmCrdtKernel.AllChangeTypes().Select(type => JsonNamingName(type)).ToArray();
        changes.Should().Contain("delete:ReversalEntry");
        LcmCrdtKernel.AllObjectTypes().Select(type => type.Name).Should().Contain(nameof(ReversalEntry));
    }

    private static string JsonNamingName(Type type) => (string)(type.GetProperty("TypeName", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.FlattenHierarchy)?.GetValue(null) ?? type.Name);
}
