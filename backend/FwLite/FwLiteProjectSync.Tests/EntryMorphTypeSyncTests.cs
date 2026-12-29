using FwDataMiniLcmBridge.LcmUtils;
using FwDataMiniLcmBridge.Api;
using FwLiteProjectSync.Tests.Fixtures;
using LexCore.Sync;
using Microsoft.Extensions.DependencyInjection;
using MiniLcm;
using MiniLcm.Models;
using MiniLcm.Tests;
using SIL.LCModel.Infrastructure;

namespace FwLiteProjectSync.Tests;

[Trait("Category", "Integration")]
public class EntryMorphTypeSyncTests(SyncFixture fixture) : IClassFixture<SyncFixture>, IAsyncLifetime
{
    // The CRDT as a user edits it, with the morph type rule
    private readonly IMiniLcmApi _lite = TestMiniLcmWrappers.CreateUserFacingWrappers().Apply(fixture.CrdtApi, null!);
    private IMiniLcmApi FwData => fixture.FwDataApi;

    public Task InitializeAsync()
    {
        fixture.DeleteSyncSnapshot();
        return Task.CompletedTask;
    }

    public async Task DisposeAsync()
    {
        foreach (var entry in await FwData.GetAllEntries().ToArrayAsync()) await FwData.DeleteEntry(entry.Id);
        foreach (var entry in await fixture.CrdtApi.GetAllEntries().ToArrayAsync()) await fixture.CrdtApi.DeleteEntry(entry.Id);
        fixture.DeleteSyncSnapshot();
    }

    private async Task Import()
    {
        await fixture.SyncService.Import(fixture.CrdtApi, fixture.FwDataApi);
        await fixture.RegenerateAndGetSnapshot();
    }

    private async Task<SyncResult> Sync()
    {
        var snapshot = await fixture.Services.GetRequiredService<ProjectSnapshotService>().GetProjectSnapshot(fixture.FwDataApi.Project);
        var result = await fixture.SyncService.Sync(fixture.CrdtApi, fixture.FwDataApi, snapshot!);
        await fixture.RegenerateAndGetSnapshot();
        return result;
    }

    private async Task ExpectNothingToSync()
    {
        var result = await Sync();
        result.CrdtChanges.Should().Be(0);
        result.FwdataChanges.Should().Be(0);
    }

    private Task<Entry> CreateInFwData(string word, MorphTypeKind morphType) =>
        FwData.CreateEntry(new Entry { Id = Guid.NewGuid(), LexemeForm = { { "en", word } }, MorphType = morphType });

    private static async Task Change(IMiniLcmApi api, Guid id, Action<Entry> change)
    {
        var before = (await api.GetEntry(id))!;
        var after = before.Copy();
        change(after);
        await api.UpdateEntry(before, after);
    }

    private async Task ExpectMorphType(Guid id, MorphTypeKind lite, MorphTypeKind fwData)
    {
        (await _lite.GetEntry(id))!.MorphType.Should().Be(lite);
        (await FwData.GetEntry(id))!.MorphType.Should().Be(fwData);
    }

    [Theory]
    [InlineData(MorphTypeKind.Stem, MorphTypeKind.Phrase)]
    [InlineData(MorphTypeKind.Stem, MorphTypeKind.Root)]
    [InlineData(MorphTypeKind.Prefix, MorphTypeKind.Suffix)]
    public async Task ChangeInLiteReachesFieldWorksAndStays(MorphTypeKind from, MorphTypeKind to)
    {
        var entry = await CreateInFwData("word", from);
        await Import();
        await Change(_lite, entry.Id, e => e.MorphType = to);

        var result = await Sync();

        result.CrdtChanges.Should().Be(0);
        result.FwdataChanges.Should().Be(1);
        await ExpectMorphType(entry.Id, to, to);
        await ExpectNothingToSync();
        await ExpectMorphType(entry.Id, to, to);
    }

    // FieldWorks removes the components of a new root, which are stored like the links of a variant
    [Theory]
    [InlineData(MorphTypeKind.Root)]
    [InlineData(MorphTypeKind.BoundRoot)]
    [InlineData(MorphTypeKind.Phrase)]
    public async Task AVariantKeepsItsLinksWhenItsTypeChanges(MorphTypeKind to)
    {
        var main = await CreateInFwData("main", MorphTypeKind.Stem);
        var variant = await CreateInFwData("variant", MorphTypeKind.Stem);
        await FwData.CreateVariant(Variant.FromEntries(variant, main));
        await Import();
        await Change(_lite, variant.Id, e => e.MorphType = to);

        await Sync();

        await ExpectMorphType(variant.Id, to, to);
        await ExpectNothingToSync();
        foreach (var api in new[] { _lite, FwData })
            (await api.GetEntry(variant.Id))!.VariantOf.Should().ContainSingle(v => v.MainEntryId == main.Id);
    }

    [Theory]
    [InlineData(MorphTypeKind.Prefix)]
    [InlineData(MorphTypeKind.Suffix)]
    public async Task ChangeInFieldWorksReachesLite(MorphTypeKind to)
    {
        var entry = await CreateInFwData("word", MorphTypeKind.Infix);
        await Import();
        await Change(FwData, entry.Id, e => e.MorphType = to);

        var result = await Sync();

        result.CrdtChanges.Should().Be(1);
        result.FwdataChanges.Should().Be(0);
        await ExpectMorphType(entry.Id, to, to);
        await ExpectNothingToSync();
    }

    [Fact]
    public async Task ChangeBetweenFamiliesInFieldWorksReachesLite()
    {
        var entry = await CreateInFwData("word", MorphTypeKind.Stem);
        await Import();
        ReplaceLexemeForm(entry.Id, MorphTypeKind.Suffix);

        await Sync();

        await ExpectMorphType(entry.Id, MorphTypeKind.Suffix, MorphTypeKind.Suffix);
        await ExpectNothingToSync();
        // A user can edit such an entry, and change its type within the new family
        await Change(_lite, entry.Id, e => e.MorphType = MorphTypeKind.Prefix);
        await Sync();
        await ExpectMorphType(entry.Id, MorphTypeKind.Prefix, MorphTypeKind.Prefix);
    }

    private void ReplaceLexemeForm(Guid id, MorphTypeKind morphType)
    {
        var cache = fixture.FwDataApi.Cache;
        UndoableUnitOfWorkHelper.DoUsingNewOrCurrentUOW("Replace form", "Restore form", cache.ActionHandlerAccessor, () =>
        {
            var lexEntry = fixture.FwDataApi.EntriesRepository.GetObject(id);
            var text = lexEntry.LexemeFormOA.Form.VernacularDefaultWritingSystem;
            var form = LcmHelpers.SetLexemeForm(lexEntry, morphType, cache);
            form.Form.VernacularDefaultWritingSystem = text;
        });
    }

    [Fact]
    public async Task FieldWorksWinsWhenBothChanged()
    {
        var entry = await CreateInFwData("word", MorphTypeKind.Stem);
        await Import();
        await Change(_lite, entry.Id, e => { e.MorphType = MorphTypeKind.Phrase; e.CitationForm["en"] = "citation"; });
        await Change(FwData, entry.Id, e => e.MorphType = MorphTypeKind.Particle);

        await Sync();

        await ExpectMorphType(entry.Id, MorphTypeKind.Particle, MorphTypeKind.Particle);
        (await FwData.GetEntry(entry.Id))!.CitationForm["en"].Should().Be("citation");
        await ExpectNothingToSync();
    }

    [Theory]
    [InlineData(MorphTypeKind.Stem, MorphTypeKind.Suffix)]
    [InlineData(MorphTypeKind.Stem, MorphTypeKind.Circumfix)]
    [InlineData(MorphTypeKind.Stem, MorphTypeKind.Unknown)]
    // The same kind of form object, but a circumfix has extra parts
    [InlineData(MorphTypeKind.Suffix, MorphTypeKind.Circumfix)]
    [InlineData(MorphTypeKind.Circumfix, MorphTypeKind.Suffix)]
    public async Task BlockedChangeFromAnOldAppIsResetAndSettles(MorphTypeKind from, MorphTypeKind blocked)
    {
        var entry = await CreateInFwData("word", from);
        await Import();
        // Straight to the CRDT, like an app without the rule
        await Change(fixture.CrdtApi, entry.Id, e => { e.MorphType = blocked; e.CitationForm["en"] = "citation"; });

        await Sync();
        await ExpectMorphType(entry.Id, blocked, from);
        (await FwData.GetEntry(entry.Id))!.CitationForm["en"].Should().Be("citation");

        await Sync();
        await ExpectMorphType(entry.Id, from, from);
        await ExpectNothingToSync();
    }

    private async Task<(Entry ComplexForm, Entry Component)> CreateComplexForm()
    {
        var component = await CreateInFwData("part", MorphTypeKind.Stem);
        var complexForm = await CreateInFwData("whole", MorphTypeKind.Stem);
        await FwData.CreateComplexFormComponent(ComplexFormComponent.FromEntries(complexForm, component));
        return ((await FwData.GetEntry(complexForm.Id))!, component);
    }

    [Fact]
    public async Task RemovingTheComponentAndThenChangingToRootSyncsTogether()
    {
        var (complexForm, _) = await CreateComplexForm();
        await Import();
        await Change(_lite, complexForm.Id, e => e.Components = []);
        await Change(_lite, complexForm.Id, e => e.MorphType = MorphTypeKind.Root);

        await Sync();

        await ExpectMorphType(complexForm.Id, MorphTypeKind.Root, MorphTypeKind.Root);
        (await FwData.GetEntry(complexForm.Id))!.Components.Should().BeEmpty();
        await ExpectNothingToSync();
    }

    [Fact]
    public async Task RootInLiteAndComponentInFieldWorksSettles()
    {
        var component = await CreateInFwData("part", MorphTypeKind.Stem);
        var word = await CreateInFwData("whole", MorphTypeKind.Stem);
        await Import();
        await Change(_lite, word.Id, e => e.MorphType = MorphTypeKind.Root);
        await FwData.CreateComplexFormComponent(ComplexFormComponent.FromEntries(word, component));

        await Sync();
        await Sync();

        await ExpectNothingToSync();
        var (lite, fwData) = ((await _lite.GetEntry(word.Id))!, (await FwData.GetEntry(word.Id))!);
        lite.MorphType.Should().Be(fwData.MorphType);
        lite.Components.Should().ContainSingle();
        fwData.Components.Should().ContainSingle();
    }

    [Fact]
    public async Task RootAndComponentFromTwoOfflineDevicesSettles()
    {
        var component = await CreateInFwData("part", MorphTypeKind.Stem);
        var word = await CreateInFwData("whole", MorphTypeKind.Stem);
        await Import();
        await Change(_lite, word.Id, e => e.MorphType = MorphTypeKind.Root);
        await _lite.CreateComplexFormComponent(ComplexFormComponent.FromEntries(word, component));

        await Sync();
        await Sync();

        await ExpectNothingToSync();
        var (lite, fwData) = ((await _lite.GetEntry(word.Id))!, (await FwData.GetEntry(word.Id))!);
        lite.MorphType.Should().Be(fwData.MorphType);
        lite.Components.Should().ContainSingle();
        fwData.Components.Should().ContainSingle();
    }

    [Fact]
    public async Task HomographNumbersSettleAfterAMorphTypeChange()
    {
        var first = await CreateInFwData("same", MorphTypeKind.Stem);
        var second = await CreateInFwData("same", MorphTypeKind.Stem);
        (await FwData.GetEntry(second.Id))!.HomographNumber.Should().Be(2);
        await Import();
        await Change(_lite, first.Id, e => e.MorphType = MorphTypeKind.Phrase);

        await Sync();
        await Sync();

        await ExpectNothingToSync();
        await ExpectMorphType(first.Id, MorphTypeKind.Phrase, MorphTypeKind.Phrase);
        foreach (var id in new[] { first.Id, second.Id })
        {
            (await _lite.GetEntry(id))!.HomographNumber.Should().Be(0);
            (await FwData.GetEntry(id))!.HomographNumber.Should().Be(0);
        }
    }

    [Fact]
    public async Task WordWithoutAMorphTypeCanGetOneInLite()
    {
        var word = await CreateInFwData("word", MorphTypeKind.Stem);
        await fixture.FwDataApi.Cache.DoUsingNewOrCurrentUOW("Clear morph type", "Restore morph type", () =>
        {
            fixture.FwDataApi.EntriesRepository.GetObject(word.Id).LexemeFormOA.MorphTypeRA = null;
            return ValueTask.CompletedTask;
        });
        await Import();
        await ExpectMorphType(word.Id, MorphTypeKind.Unknown, MorphTypeKind.Unknown);
        await Change(_lite, word.Id, e => e.MorphType = MorphTypeKind.Phrase);

        await Sync();

        await ExpectMorphType(word.Id, MorphTypeKind.Phrase, MorphTypeKind.Phrase);
        await ExpectNothingToSync();
    }
}
