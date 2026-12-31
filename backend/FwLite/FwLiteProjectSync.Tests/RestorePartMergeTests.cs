using FwDataMiniLcmBridge.Api;
using FwDataMiniLcmBridge.Tests.MiniLcmTests;
using FwLiteProjectSync.Tests.Fixtures;
using LcmCrdt;
using Microsoft.Extensions.DependencyInjection;
using MiniLcm.Models;
using SIL.LCModel;
using SIL.LCModel.Core.Cellar;

namespace FwLiteProjectSync.Tests;

/// <summary>A deleted meaning or example is restored in a project with merges, variants, custom fields and subsenses</summary>
[Trait("Category", "Integration")]
public class RestorePartMergeTests(SyncFixture fixture) : MergeSyncTestsBase(fixture)
{
    public override async Task InitializeAsync()
    {
        await base.InitializeAsync();
        await CreateEntry(FwData, "A", Sense("a1", "ea"), Sense("a2", "ea2"));
        await CreateEntry(FwData, "B", Sense("b1", "eb"));
        await CreateEntry(FwData, "C", Sense("c1"));
        await AddPicture(FwData, "a1", "pa");
    }

    private EntryRestoreService Service => Fixture.Services.GetRequiredService<EntryRestoreService>();

    private async Task<string> Restore(string name)
    {
        var (entry, leftOut) = await Service.RestorePart(Id(name));
        leftOut.Should().BeEmpty();
        return Names[entry.Id];
    }

    private Task DeleteSense(string entry, string sense) => Crdt.DeleteSense(Id(entry), Id(sense));

    private async Task<string> Deleted(string entry)
    {
        var parts = await Service.GetDeletedParts(Id(entry));
        return string.Join(' ', parts.Senses.Select(s => Names[s.Id]).Concat(parts.ExampleSentences.Select(e => Names[e.Id])).Order());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ItsWordWasMergedMeanwhile_ComesBackInTheOtherWord(bool syncEachTime)
    {
        await Import();
        await DeleteSense("A", "a2");
        if (syncEachTime) await SyncTwice();
        await MergeInLite("A", "B");
        if (syncEachTime) await SyncTwice();
        (await Deleted("B")).Should().Be("a2");

        (await Restore("a2")).Should().Be("B");

        (await SyncTwice()).Should().Be("B(b1:eb a1:ea+pa a2:ea2) C(c1)");
        (await Deleted("B")).Should().BeEmpty();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task TheMergeIsUndone(bool undoneFirst)
    {
        await Import();
        await DeleteSense("A", "a2");
        await MergeInLite("A", "B");
        await SyncTwice();
        if (undoneFirst) await Crdt.UndoMergeEntries(Id("A"));
        await Restore("a2");
        if (!undoneFirst) await Crdt.UndoMergeEntries(Id("A"));

        // It was restored into B, and the undo only takes back what the merge moved
        (await SyncTwice()).Should().Be(undoneFirst ? "A(a1:ea+pa a2:ea2) B(b1:eb) C(c1)" : "A(a1:ea+pa) B(b1:eb a2:ea2) C(c1)");
    }

    [Fact]
    public async Task TheOtherWordWasDeleted_ComesBackWithIt()
    {
        await Import();
        await DeleteSense("A", "a2");
        await MergeInLite("A", "B");
        await SyncTwice();
        await Crdt.DeleteEntry(Id("B"));
        await SyncTwice();

        (await Restore("a2")).Should().Be("B");

        (await SyncTwice()).Should().Be("B(b1:eb a1:ea+pa a2:ea2) C(c1)");
    }

    [Fact]
    public async Task ACombinedMeaningIsNotADeletedOne()
    {
        await Import();
        await MergeInLite("A", "B", ("a1", "b1"));
        await SyncTwice();
        (await Deleted("B")).Should().BeEmpty();

        (await Restore("a1")).Should().Be("B");

        (await SyncTwice()).Should().Be("B(b1:eb:ea+pa a2:ea2) C(c1)");
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AMeaningThatAnotherWasCombinedWith_ComesBackWithBoth(bool syncEachTime)
    {
        await Import();
        await MergeInLite("A", "B", ("a1", "b1"));
        if (syncEachTime) await SyncTwice();
        await DeleteSense("B", "b1");
        if (syncEachTime) (await SyncTwice()).Should().Be("B(a2:ea2) C(c1)");
        (await Deleted("B")).Should().Be("b1");

        await Restore("b1");

        (await SyncTwice()).Should().Be("B(b1:eb:ea+pa a2:ea2) C(c1)");
    }

    [Fact]
    public async Task AnExampleOfACombinedMeaning_ComesBackInTheOtherOne()
    {
        await Import();
        await Crdt.DeleteExampleSentence(Id("A"), Id("a1"), Id("ea"));
        await MergeInLite("A", "B", ("a1", "b1"));
        await SyncTwice();
        (await Deleted("B")).Should().Be("ea");

        (await Restore("ea")).Should().Be("B");

        // Both were the first one of their meaning. It goes behind, as those that the merge moves
        (await SyncTwice()).Should().Be("B(b1:eb:ea+pa a2:ea2) C(c1)");
    }

    [Theory]
    [InlineData(true, true)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(false, false)]
    public async Task AVariantOfTheMeaning_IsLinkedAgain(bool variantDeletedToo, bool restoreVariantFirst)
    {
        await VariantLink(FwData, "C", "A", "a1", "a comment");
        await Import();
        await DeleteSense("A", "a1");
        await SyncTwice();
        if (variantDeletedToo)
        {
            await Crdt.DeleteEntry(Id("C"));
            await SyncTwice();
            if (restoreVariantFirst) await Service.RestoreEntry(Id("C"));
        }
        var leftOut = (await Service.RestorePart(Id("a1"))).LeftOut;
        leftOut.Select(l => (l.Kind, l.Name)).Should().Equal(variantDeletedToo && !restoreVariantFirst ? [(LeftOutPartKind.Variant, "C")] : []);
        if (variantDeletedToo && !restoreVariantFirst) await Service.RestoreEntry(Id("C"));

        (await SyncTwice()).Should().Be("A(a1:ea+pa a2:ea2) B(b1:eb) C(c1) C~a1");
        (await Entry(FwData, "C")).VariantOf[0].Comment["en"].GetPlainText().Should().Be("a comment");
    }

    [Fact]
    public async Task ThePartnerOfItsLinkWasMerged_TheLinkFollows()
    {
        await Component(FwData, "C", "A", "a1");
        await Import();
        await DeleteSense("A", "a1");
        await MergeInLite("C", "B");
        await SyncTwice();

        await Restore("a1");

        (await SyncTwice()).Should().Be("A(a1:ea+pa a2:ea2) B(b1:eb c1) B>a1");
    }

    [Fact]
    public async Task CustomFieldsComeBack()
    {
        CreateCustomFields(CellarPropertyType.String, CellarPropertyType.Integer);
        FwData.Do(() =>
        {
            var data = FwData.Cache.DomainDataByFlid;
            var meta = FwData.Cache.MetaDataCacheAccessor;
            data.SetInt(LexSense("a1").Hvo, meta.GetFieldId("LexSense", nameof(CellarPropertyType.Integer), false), 7);
        });
        await Import();
        var before = (await Entry(FwData, "A")).Senses[0];
        before.CustomFields.Should().NotBeNull();
        await DeleteSense("A", "a1");
        await SyncTwice();

        await Restore("a1");

        (await SyncTwice()).Should().StartWith("A(a1:ea+pa a2:ea2)");
        (await Entry(Crdt, "A")).Senses[0].CustomFields.Should().BeEquivalentTo(before.CustomFields);
        (await Entry(FwData, "A")).Senses[0].CustomFields.Should().BeEquivalentTo(before.CustomFields);
    }

    /// <summary>a2 is a subsense of a1</summary>
    [Theory]
    [InlineData("a2", false)]
    [InlineData("a2", true)]
    [InlineData("a1", false)]
    [InlineData("a1", true)]
    public async Task Subsenses(string deleted, bool syncBefore)
    {
        FwData.Do(() => LexSense("a1").SensesOS.Add(LexSense("a2")));
        await Import();
        await DeleteSense("A", deleted);
        if (syncBefore) await SyncTwice();

        await Restore(deleted);

        (await SyncTwice()).Should().StartWith("A(a1:ea+pa a2:ea2)");
        var isStillSubsense = (await Entry(Crdt, "A")).Senses[1].ParentSenseId == Id("a1");
        (await Entry(FwData, "A")).Senses[1].ParentSenseId.Should().Be((await Entry(Crdt, "A")).Senses[1].ParentSenseId);
        // Known limit, the same as for a word: once FieldWorks has deleted a meaning, its subsenses stay where that put them
        isStillSubsense.Should().Be(deleted == "a2" || !syncBefore);
    }

    /// <summary>FieldWorks moves another sense in or out of the word's subsenses while one is deleted, before it knows that it is back</summary>
    [Theory]
    [InlineData("a3", "a4", "a1", 1, "A(a1:ea+pa a2:ea2 a4 a3)")]
    [InlineData("a4", "a3", "a1", 0, "A(a1:ea+pa a3 a2:ea2 a4)")]
    [InlineData("a2", "a3", "A", 0, "A(a3 a1:ea+pa a2:ea2 a4)")]
    [InlineData("a3", "a2", "A", 0, "A(a2:ea2 a1:ea+pa a3 a4)")]
    public async Task ASenseThatFieldWorksMovedAmongSubsensesMeanwhile(string deleted, string moved, string to, int index, string expected)
    {
        await AddSense(FwData, "A", Sense("a3"));
        await AddSense(FwData, "A", Sense("a4"));
        FwData.Do(() => LexSense("a1").SensesOS.Add(LexSense("a2")));
        await Import();
        await DeleteSense("A", deleted);
        await SyncTwice();
        FwData.Do(() => (to == "A" ? LexEntry("A").SensesOS : LexSense(to).SensesOS).Insert(index, LexSense(moved)));

        await Restore(deleted);

        (await SyncTwice()).Should().StartWith(expected);
        var parents = (await Entry(FwData, "A")).Senses.ToDictionary(s => s.Id, s => s.ParentSenseId);
        parents.Should().BeEquivalentTo((await Entry(Crdt, "A")).Senses.ToDictionary(s => s.Id, s => s.ParentSenseId));
        parents[Id(moved)].Should().Be(to == "A" ? null : Id(to));
        parents[Id(deleted)].Should().Be(deleted == "a2" ? Id("a1") : null);
    }
}
