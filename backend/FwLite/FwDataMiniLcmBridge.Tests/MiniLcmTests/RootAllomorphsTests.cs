using FwDataMiniLcmBridge.Api;
using FwDataMiniLcmBridge.LcmUtils;
using FwDataMiniLcmBridge.Tests.Fixtures;
using MiniLcm;
using MiniLcm.Models;
using MiniLcm.Tests;
using SIL.LCModel;

namespace FwDataMiniLcmBridge.Tests.MiniLcmTests;

/// <summary>FLEx also turns the other root allomorphs into stems when an entry gets its first component</summary>
[Collection(ProjectLoaderFixture.Name)]
public class RootAllomorphsTests(ProjectLoaderFixture fixture) : IDisposable
{
    private readonly FwDataMiniLcmApi _api = fixture.NewProjectApi("root-allomorphs-test", "en", "en");

    public void Dispose() => _api.Dispose();

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task FirstComponentOfARoot(bool byAPerson)
    {
        var api = byAPerson ? TestMiniLcmWrappers.CreateUserFacingWrappers().Apply(_api, null!) : _api;
        var (component, complexForm) = await CreateEntries();

        await api.CreateComplexFormComponent(ComplexFormComponent.FromEntries(complexForm, component));

        var expected = byAPerson ? MoMorphTypeTags.kguidMorphStem : MoMorphTypeTags.kguidMorphRoot;
        MorphTypes(complexForm).Should().Equal(expected, expected);
    }

    [Fact]
    public async Task FirstComponentThatTheSyncCopies()
    {
        var (component, complexForm) = await CreateEntries();

        // the order of the sync
        await _api.UpdateEntry(complexForm.Id, new UpdateObjectInput<Entry>().Set(e => e.MorphType, MorphTypeKind.Stem));
        MorphTypes(complexForm).Should().Equal(MoMorphTypeTags.kguidMorphStem, MoMorphTypeTags.kguidMorphRoot);
        await _api.CreateComplexFormComponent(ComplexFormComponent.FromEntries(complexForm, component));

        MorphTypes(complexForm).Should().Equal(MoMorphTypeTags.kguidMorphStem, MoMorphTypeTags.kguidMorphStem);
    }

    private async Task<(Entry Component, Entry ComplexForm)> CreateEntries()
    {
        var component = await _api.CreateEntry(new() { LexemeForm = { ["en"] = "component" } });
        var complexForm = await _api.CreateEntry(new() { LexemeForm = { ["en"] = "root" }, MorphType = MorphTypeKind.Root });
        await _api.Cache.DoUsingNewOrCurrentUOW("Add allomorph", "Remove allomorph", () =>
        {
            var allomorph = _api.Cache.ServiceLocator.GetInstance<IMoStemAllomorphFactory>().Create();
            _api.EntriesRepository.GetObject(complexForm.Id).AlternateFormsOS.Add(allomorph);
            allomorph.MorphTypeRA = _api.Cache.ServiceLocator.GetInstance<IMoMorphTypeRepository>().GetObject(MoMorphTypeTags.kguidMorphRoot);
            return ValueTask.CompletedTask;
        });
        return (component, complexForm);
    }

    private IEnumerable<Guid> MorphTypes(Entry entry) => _api.EntriesRepository.GetObject(entry.Id).AllAllomorphs.Select(a => a.MorphTypeRA.Guid);
}
