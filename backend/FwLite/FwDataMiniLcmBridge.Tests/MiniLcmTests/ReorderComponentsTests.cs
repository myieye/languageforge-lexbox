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

    /// <summary>
    /// FW Lite shows the components of all references as one list. Each part of a case is a reference, as
    /// components/PrimaryLexemes/ShowComplexFormsIn.
    /// </summary>
    [Theory]
    [InlineData("ab/a/a c/c/c", "cab", "cab/ac/ac //")]
    [InlineData("ab/a/ab c//c", "acb", "a/a/a cb//cb")]
    [InlineData("ab/a/b c/c/c", "bca", "b//b ca/ca/c")]
    [InlineData("ab/a/a c/c/", "cab", "cab/ac/a //")]
    // in both references: FW Lite only knows the first place
    [InlineData("ab/a/a ac/a/a", "bca", "b// ca/a/a")]
    [InlineData("ab/a/a ac//", "bca", "b// ca/a/a")]
    [InlineData("ab//a ac/a/", "bca", "b// ca/a/a")]
    [InlineData("ab// ac/c/c", "cab", "cab/c/c a//")]
    public async Task ReorderingComponents_OfTwoReferences_KeepsEachComponentInOne(string start, string newOrder, string expected)
    {
        await SetReferences(start);
        var before = (await _api.GetEntry(_complexForm.Id))!;
        var after = before.Copy();
        after.Components = [.. newOrder.Select(form => before.Components.Single(c => c.ComponentHeadword == form.ToString()))];

        await EntrySync.SyncComplexFormsAndComponents(before, after, _api);

        (await _api.GetEntry(_complexForm.Id))!.Components.Select(c => c.ComponentHeadword).Should().Equal(newOrder.Select(form => form.ToString()));
        References().Should().Be(expected);
    }

    [Fact]
    public async Task MovingAComponentBetweenTwoReferences_KeepsItInItsOwn()
    {
        await SetReferences("a/a/a bc/c/bc");
        var components = (await _api.GetEntry(_complexForm.Id))!.Components;

        await _api.MoveComplexFormComponent(components[2], new(components[0], components[1]));

        References().Should().Be("a/a/a cb/c/bc");
    }

    [Fact]
    public async Task AddingAComponentOfTheSecondReferenceAgain_DoesNothing()
    {
        await SetReferences("a/a/a bc//");

        // a sync adds a relation from both of its entries, the second time without a position
        await _api.CreateComplexFormComponent(ComplexFormComponent.FromEntries(_complexForm, _components[1]));

        References().Should().Be("a/a/a bc//");
    }

    private string References() => string.Join(' ', _api.EntriesRepository.GetObject(_complexForm.Id).ComplexFormEntryRefs
        .Select(r => $"{Forms(r.ComponentLexemesRS)}/{Forms(r.PrimaryLexemesRS)}/{Forms(r.ShowComplexFormsInRS)}"));

    private async Task SetReferences(string references)
    {
        await _api.Cache.DoUsingNewOrCurrentUOW("Set up", "Undo set up", () =>
        {
            var lexEntry = _api.EntriesRepository.GetObject(_complexForm.Id);
            _api.AddComplexFormLexEntryRef(lexEntry);
            foreach (var (entryRef, lists) in lexEntry.ComplexFormEntryRefs.Zip(references.Split(' '), (entryRef, r) => (entryRef, r.Split('/'))))
            {
                Set(entryRef.ComponentLexemesRS, lists[0]);
                Set(entryRef.PrimaryLexemesRS, lists[1]);
                Set(entryRef.ShowComplexFormsInRS, lists[2]);
            }
            return ValueTask.CompletedTask;
        });
        References().Should().Be(references);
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
    }

    private void Set(ILcmReferenceSequence<ICmObject> list, string forms)
    {
        list.Clear();
        foreach (var form in forms)
            list.Add(_api.EntriesRepository.GetObject(_components.Single(c => c.LexemeForm["en"] == form.ToString()).Id));
    }

    private static string Forms(IEnumerable<ICmObject> entries) => string.Concat(entries.Cast<ILexEntry>().Select(e => e.HeadWord.Text));
}
