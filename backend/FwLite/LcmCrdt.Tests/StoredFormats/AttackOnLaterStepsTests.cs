using LcmCrdt.Changes;
using LcmCrdt.Changes.Entries;
using Microsoft.EntityFrameworkCore;
using UUIDNext;

namespace LcmCrdt.Tests.StoredFormats;

/// <summary>
/// Lab tests that attack the recommendation in lab-notes/stored-formats/01-results.md (see 03-attack.md): the steps it leaves
/// for later are built here as prototypes and run on two devices. They assert what was measured.
/// RefId, ShowUnder and LabSetEntryReferenceChange exist only on this lab branch.
/// </summary>
public class AttackOnLaterStepsTests
{
    private static readonly Guid LabNamespace = new("5b1f0c56-6f0e-4f0b-9a55-0f6d1f1f7a11");

    private static async Task<Guid> Word(MiniLcmApiFixture device, string headword) =>
        (await device.Api.CreateEntry(new() { LexemeForm = { { "en", headword } } })).Id;

    private static async Task<Guid> Link(MiniLcmApiFixture device, Guid complexForm, Guid component, double order)
    {
        var id = Guid.NewGuid();
        await device.DataModel.AddChange(Guid.NewGuid(), new AddEntryComponentChange(id, order, complexForm, component));
        return id;
    }

    private static Task Fill(MiniLcmApiFixture device, Guid? refId, params Guid[] links) =>
        device.DataModel.AddChanges(Guid.NewGuid(), [.. links.Select(l => new LabSetEntryReferenceChange(l, refId, null))]);

    /// <summary>How many links each reference has. A link that names none is counted with the reference every device works out: one per complex form</summary>
    private static async Task<int[]> References(MiniLcmApiFixture device, params Guid[] links)
    {
        List<ComplexFormComponent> read = [];
        foreach (var link in links) read.Add(await device.DataModel.GetLatest<ComplexFormComponent>(link) ?? throw new InvalidOperationException("no link"));
        return [.. read.GroupBy(l => l.RefId ?? l.ComplexFormEntryId).Select(g => g.Count()).OrderDescending()];
    }

    private static async Task<(Guid ComplexForm, Guid First, Guid Second, Guid Third)> ThreeComponents(TwoDevices devices)
    {
        var (complexForm, a, b, c) = (await Word(devices.First, "abc"), await Word(devices.First, "a"), await Word(devices.First, "b"), await Word(devices.First, "c"));
        var (first, second) = (await Link(devices.First, complexForm, a, 1), await Link(devices.First, complexForm, b, 2));
        await devices.Sync();
        // the second device adds a third component that the first hasn't seen when it fills
        var third = await Link(devices.Second, complexForm, c, 3);
        return (complexForm, first, second, third);
    }

    /// <summary>
    /// Each device gives the links it knows a new id for "their" reference. Both end the same, and wrong:
    /// one FieldWorks reference with three components has become two.
    /// </summary>
    [Theory, InlineData(true), InlineData(false)]
    public async Task LinksFilledOnTwoDevices_WithAnIdEachDeviceMakesUp_SplitOneReferenceInTwo(bool firstDeviceSyncsFirst)
    {
        await using var devices = await TwoDevices.Create();
        var (_, first, second, third) = await ThreeComponents(devices);

        await Fill(devices.Second, Guid.NewGuid(), first, second, third);
        await Fill(devices.First, Guid.NewGuid(), first, second);
        await devices.Sync(firstDeviceSyncsFirst);

        await devices.ShouldBothHave(async d => await References(d, first, second, third), 2, 1);
    }

    /// <summary>The same with an id that every device computes from the complex form: one reference</summary>
    [Theory, InlineData(true), InlineData(false)]
    public async Task LinksFilledOnTwoDevices_WithAnIdMadeFromTheComplexForm_StayOneReference(bool firstDeviceSyncsFirst)
    {
        await using var devices = await TwoDevices.Create();
        var (complexForm, first, second, third) = await ThreeComponents(devices);
        var derived = Uuid.NewNameBased(LabNamespace, complexForm.ToString());

        await Fill(devices.Second, derived, first, second, third);
        await Fill(devices.First, derived, first, second);
        await devices.Sync(firstDeviceSyncsFirst);

        await devices.ShouldBothHave(async d => await References(d, first, second, third), 3);
    }

    /// <summary>
    /// But a computed id that a device stores overwrites what only the sync with FieldWorks knows. There the complex form has two
    /// references. A device that stores the computed one afterwards makes them one, on every device.
    /// </summary>
    [Theory, InlineData(true), InlineData(false)]
    public async Task AComputedIdThatADeviceStores_OverwritesTheTwoReferencesFieldWorksHas(bool firstDeviceSyncsFirst)
    {
        await using var devices = await TwoDevices.Create();
        var (complexForm, first, second, third) = await ThreeComponents(devices);
        var derived = Uuid.NewNameBased(LabNamespace, complexForm.ToString());

        // the sync with FieldWorks, which knows that these are two references
        await Fill(devices.First, Guid.NewGuid(), first);
        await Fill(devices.First, Guid.NewGuid(), second);
        await Fill(devices.Second, derived, first, second, third);
        await devices.Sync(firstDeviceSyncsFirst);

        await devices.ShouldBothHave(async d => await References(d, first, second, third), 3);
    }

    /// <summary>
    /// The rule that holds: a device never stores a reference for a link. Only the one that knows FieldWorks' references does,
    /// and a link without one is worked out when it is read. Then nothing is overwritten, and a link added offline joins.
    /// </summary>
    [Theory, InlineData(true), InlineData(false)]
    public async Task WhenOnlyTheSyncWithFieldWorksStoresReferences_TheyStay_AndALinkAddedOfflineNamesNone(bool firstDeviceSyncsFirst)
    {
        await using var devices = await TwoDevices.Create();
        var (_, first, second, third) = await ThreeComponents(devices);
        var (refOfFirst, refOfSecond) = (Guid.NewGuid(), Guid.NewGuid());

        await Fill(devices.First, refOfFirst, first);
        await Fill(devices.First, refOfSecond, second);
        await devices.Sync(firstDeviceSyncsFirst);

        await devices.ShouldBothHave(async d => new[]
        {
            (await d.DataModel.GetLatest<ComplexFormComponent>(first))!.RefId, (await d.DataModel.GetLatest<ComplexFormComponent>(second))!.RefId,
            (await d.DataModel.GetLatest<ComplexFormComponent>(third))!.RefId
        }, refOfFirst, refOfSecond, null);
        // Which of the two references the third link joins is not in the project: FieldWorks orders an entry's references, the links don't
        typeof(ComplexFormComponent).GetProperty("RefOrder").Should().BeNull();
    }

    /// <summary>
    /// The rule "a later member gets its own change type and model version" on real links: a device with an older app stores the
    /// fill without applying it, edits the same link, is upgraded, downgraded, edits again, and is upgraded again.
    /// </summary>
    [Fact]
    public async Task AnOlderAppThatEditsAFilledLink_IsUpgraded_Downgraded_AndUpgradedAgain_AndEndsLikeTheOtherDevice()
    {
        const int oldVersion = LcmCrdtKernel.ReversalEntriesModelVersion;
        await using var devices = await TwoDevices.Create();
        var (_, first, second, third) = await ThreeComponents(devices);
        var reference = Guid.NewGuid();
        await devices.Sync();
        await devices.First.DataModel.AddChange(Guid.NewGuid(), new LabSetEntryReferenceChange(first, reference, true));
        await devices.First.DataModel.AddChange(Guid.NewGuid(), new LabSetEntryReferenceChange(second, reference, false));
        await devices.Sync();
        var old = devices.Second;

        await MakeOld();
        (await old.DataModel.GetLatest<ComplexFormComponent>(first))!.RefId.Should().BeNull("the older app doesn't know it");
        await old.DataModel.AddChange(Guid.NewGuid(), new LcmCrdt.Changes.SetOrderChange<ComplexFormComponent>(first, 2.5));
        await devices.Sync(false);
        (await Stored(old, first)).Should().NotContain("RefId");
        (await old.DataModel.ReconcileModelVersions()).StoredVersion.Should().Be(oldVersion);
        (await Stored(old, first, second, third)).Should().Be(await Stored(devices.First, first, second, third), "upgraded");

        await MakeOld();
        await old.DataModel.AddChange(Guid.NewGuid(), new LcmCrdt.Changes.SetOrderChange<ComplexFormComponent>(second, 0.5));
        await devices.First.DataModel.AddChange(Guid.NewGuid(), new LabSetEntryReferenceChange(third, reference, true));
        await devices.Sync();
        // what the older app keeps of a change it doesn't know: the test database wrote it with today's code
        await OlderApp.StoreChanges(old, oldVersion);
        await Strip();
        (await old.DataModel.ReconcileModelVersions()).StoredVersion.Should().Be(oldVersion);
        var end = await Stored(old, first, second, third);
        end.Should().Be(await Stored(devices.First, first, second, third), "downgraded, edited and upgraded again");
        end.Should().Contain(reference.ToString()).And.Contain("\"Order\":0.5").And.Contain("\"Order\":2.5");
        await old.DataModel.RegenerateSnapshots();
        (await Stored(old, first, second, third)).Should().Be(end);

        async Task MakeOld()
        {
            (await OlderApp.StoreChanges(old, oldVersion)).Should().BeEquivalentTo(nameof(LabSetEntryReferenceChange));
            await Strip();
            await OlderApp.StoreModelVersion(old.DataModel, oldVersion);
        }

        Task Strip() => old.DbContext.Database.ExecuteSqlAsync(
            $"""UPDATE "Snapshots" SET "Entity" = json_remove("Entity", '$.Obj.RefId', '$.Obj.ShowUnder') WHERE "TypeName" = 'ComplexFormComponent'""");
    }

    private static async Task<string> Stored(MiniLcmApiFixture device, params Guid[] links)
    {
        List<string> rows = [];
        foreach (var link in links)
        {
            rows.AddRange(await device.DbContext.Database.SqlQuery<string>($"""
                SELECT s."Entity" AS "Value" FROM "Snapshots" s JOIN "Commits" c ON c."Id" = s."CommitId" WHERE s."EntityId" = {link}
                ORDER BY c."DateTime" DESC, c."Counter" DESC, c."Id" DESC LIMIT 1
                """).ToArrayAsync());
        }
        return string.Join("\n", rows);
    }

    /// <summary>
    /// A record with an id that every device computes, as proposed for a reversal index made from its writing system. The pattern
    /// exists for custom fields, so it is tested on those: made on two devices at once, and edited on one before the other's arrives.
    /// </summary>
    [Theory, InlineData(true), InlineData(false)]
    public async Task ARecordWithAComputedId_MadeOnTwoDevicesAtOnce_IsOne_AndKeepsAnEditMadeBetween(bool firstDeviceSyncsFirst)
    {
        await using var devices = await TwoDevices.Create();
        var id = CustomFieldDefinition.MakeId(CustomFieldClass.Sense, CustomFieldType.PlainMultiText, "fr");
        CreateCustomFieldDefinitionChange Create(string label) => new(id, CustomFieldClass.Sense, CustomFieldType.PlainMultiText, "fr", label, null, -3, true);

        await devices.First.DataModel.AddChange(Guid.NewGuid(), Create("first"));
        await devices.First.DataModel.AddChange(Guid.NewGuid(), new EditCustomFieldDefinitionChange(id, "renamed on the first", null, -3, true));
        await devices.Second.DataModel.AddChange(Guid.NewGuid(), Create("second, made later"));
        await devices.Sync(firstDeviceSyncsFirst);

        await devices.ShouldBothHave(async d => (await d.Api.GetCustomFieldDefinitions().ToArrayAsync()).Select(f => f.Label).ToArray(), "renamed on the first");
    }

    /// <summary>
    /// Deleted on one device while the other makes it again and writes under it: what the second create says is what the record has,
    /// so for an index with a name, a description and a list of its own, whoever makes it again decides all of them.
    /// </summary>
    [Theory, InlineData(true), InlineData(false)]
    public async Task ARecordWithAComputedId_DeletedOnOneDeviceAndMadeAgainOnTheOther_ComesBackAsTheSecondWroteIt(bool firstDeviceSyncsFirst)
    {
        await using var devices = await TwoDevices.Create();
        var id = CustomFieldDefinition.MakeId(CustomFieldClass.Sense, CustomFieldType.PlainMultiText, "fr");
        CreateCustomFieldDefinitionChange Create(string label, int ws) => new(id, CustomFieldClass.Sense, CustomFieldType.PlainMultiText, "fr", label, null, ws, true);
        await devices.First.DataModel.AddChange(Guid.NewGuid(), Create("first", -3));
        await devices.Sync();

        await devices.First.Api.DeleteCustomFieldDefinition(id);
        await devices.Second.DataModel.AddChange(Guid.NewGuid(), Create("made again", -1));
        await devices.Sync(firstDeviceSyncsFirst);

        await devices.ShouldBothHave(async d => (await d.Api.GetCustomFieldDefinitions().ToArrayAsync()).Select(f => $"{f.Label} {f.WsSelector}").ToArray(), "made again -1");
    }

    /// <summary>Two codes that FW Lite treats as one writing system give two ids unless the id is made from a normalised code</summary>
    [Fact]
    public void AnIdMadeFromAWritingSystemCode_DiffersForTwoSpellingsOfOneWritingSystem()
    {
        var (upper, lower) = (new WritingSystemId("en-US"), new WritingSystemId("en-us"));
        upper.Should().Be(lower);

        Uuid.NewNameBased(LabNamespace, upper.Code).Should().NotBe(Uuid.NewNameBased(LabNamespace, lower.Code));
    }
}
