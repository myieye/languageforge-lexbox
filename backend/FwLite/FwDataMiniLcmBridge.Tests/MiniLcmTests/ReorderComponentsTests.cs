using FwDataMiniLcmBridge.Api;
using FwDataMiniLcmBridge.LcmUtils;
using FwDataMiniLcmBridge.Tests.Fixtures;
using MiniLcm.Models;
using MiniLcm.SyncHelpers;
using SIL.LCModel;

namespace FwDataMiniLcmBridge.Tests.MiniLcmTests;

/// <summary>
/// FieldWorks keeps two more lists beside a complex form's components: which of them it is a subentry of (PrimaryLexemes),
/// and which ones show it (ShowComplexFormsIn). FW Lite doesn't know them, so reordering components has to leave them alone.
/// </summary>
[Collection(ProjectLoaderFixture.Name)]
public class ReorderComponentsTests(ProjectLoaderFixture fixture) : IAsyncLifetime
{
    private readonly FwDataMiniLcmApi _api = fixture.NewProjectApi("reorder-components-test", "en", "en");
    private readonly Entry[] _components = [NewEntry("a"), NewEntry("b"), NewEntry("c")];
    private readonly Entry _complexForm = NewEntry("abc");

    private static Entry NewEntry(string form) => new() { Id = Guid.NewGuid(), LexemeForm = { ["en"] = form } };

    public async Task InitializeAsync()
    {
        foreach (var component in _components) await _api.CreateEntry(component);
        await _api.CreateEntry(_complexForm);
        foreach (var component in _components)
            await _api.CreateComplexFormComponent(ComplexFormComponent.FromEntries(_complexForm, component));
    }

    public Task DisposeAsync()
    {
        _api.Dispose();
        return Task.CompletedTask;
    }

    private ILexEntryRef Reference => _api.EntriesRepository.GetObject(_complexForm.Id).ComplexFormEntryRefs.First();

    [Theory]
    [InlineData("bca")]
    [InlineData("bac")]
    [InlineData("cab")]
    [InlineData("acb")]
    [InlineData("cba")]
    public async Task ReorderingComponents_KeepsWhereFieldWorksShowsTheComplexForm(string newOrder)
    {
        // each component is in one, both or none of the lists in one of the cases
        foreach (var (primary, shownIn) in new[] { ("a", "a"), ("b", "bc"), ("ca", "a"), ("", "") })
        {
            await SetLists(primary, shownIn);
            var before = (await _api.GetEntry(_complexForm.Id))!;
            var after = before.Copy();
            after.Components = [.. newOrder.Select(form => before.Components.Single(c => c.ComponentHeadword == form.ToString()))];

            await EntrySync.SyncComplexFormsAndComponents(before, after, _api);

            Forms(Reference.ComponentLexemesRS).Should().Be(newOrder);
            Forms(Reference.PrimaryLexemesRS).Should().Be(primary);
            Forms(Reference.ShowComplexFormsInRS).Should().Be(shownIn);
        }
    }

    [Fact]
    public async Task MovingAComponentToTheEnd_KeepsItInItsOwnReference()
    {
        var lexEntry = _api.EntriesRepository.GetObject(_complexForm.Id);
        await _api.Cache.DoUsingNewOrCurrentUOW("Set up", "Undo set up", () =>
        {
            var second = _api.AddComplexFormLexEntryRef(lexEntry);
            foreach (var component in Reference.ComponentLexemesRS.Skip(1).ToArray())
            {
                Reference.ComponentLexemesRS.Remove(component);
                second.ComponentLexemesRS.Add(component);
            }
            return ValueTask.CompletedTask;
        });
        var before = (await _api.GetEntry(_complexForm.Id))!;
        var after = before.Copy();
        after.Components = [before.Components[0], before.Components[2], before.Components[1]];

        await EntrySync.SyncComplexFormsAndComponents(before, after, _api);

        lexEntry.ComplexFormEntryRefs.Select(r => Forms(r.ComponentLexemesRS)).Should().Equal("a", "cb");
    }

    private async Task SetLists(string primary, string shownIn)
    {
        await _api.Cache.DoUsingNewOrCurrentUOW("Set up", "Undo set up", () =>
        {
            Set(Reference.ComponentLexemesRS, "abc");
            Set(Reference.PrimaryLexemesRS, primary);
            Set(Reference.ShowComplexFormsInRS, shownIn);
            return ValueTask.CompletedTask;
        });

        void Set(ILcmReferenceSequence<ICmObject> list, string forms)
        {
            list.Clear();
            foreach (var form in forms)
                list.Add(_api.EntriesRepository.GetObject(_components.Single(c => c.LexemeForm["en"] == form.ToString()).Id));
        }
    }

    private static string Forms(IEnumerable<ICmObject> entries) => string.Concat(entries.Cast<ILexEntry>().Select(e => e.HeadWord.Text));
}
