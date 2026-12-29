using FwDataMiniLcmBridge.Api;
using FwDataMiniLcmBridge.LcmUtils;
using FwDataMiniLcmBridge.Tests.Fixtures;
using MiniLcm.Models;
using MiniLcm.SyncHelpers;
using SIL.LCModel;

namespace FwDataMiniLcmBridge.Tests.MiniLcmTests;

/// <summary>
/// Which components FieldWorks shows a complex form under (PrimaryLexemes and ShowComplexFormsIn), after FW Lite adds a component.
/// Expected is what FLEx does when a user adds one to the Components field.
/// </summary>
[Collection(ProjectLoaderFixture.Name)]
public class AddComponentTests(ProjectLoaderFixture fixture) : IAsyncLifetime
{
    private readonly FwDataMiniLcmApi _api = fixture.NewProjectApi("add-component-test", "en", "en");
    private readonly Dictionary<char, Entry> _components = "abcd".ToDictionary(form => form, form => NewEntry(form.ToString()));
    private readonly Entry _complexForm = NewEntry("complex");

    private static Entry NewEntry(string form) => new() { Id = Guid.NewGuid(), LexemeForm = { ["en"] = form } };

    public async Task InitializeAsync()
    {
        foreach (var component in _components.Values) await _api.CreateEntry(component);
        await _api.CreateEntry(_complexForm);
    }

    public Task DisposeAsync()
    {
        _api.Dispose();
        return Task.CompletedTask;
    }

    private ILexEntry LexEntry => _api.EntriesRepository.GetObject(_complexForm.Id);
    private ILexEntryRef Reference => LexEntry.ComplexFormEntryRefs.First();

    [Theory]
    [InlineData("ab", "abc")]
    [InlineData("ab", "cab")]
    [InlineData("ab", "acb")]
    public async Task AddedComponentShowsTheComplexForm(string start, string newComponents)
    {
        await SetComponents(start);

        await SetComponents(newComponents);

        Lists(Reference).Should().Be($"{newComponents}/a/abc");
    }

    [Fact]
    public async Task SeveralAddedComponentsShowTheComplexForm()
    {
        await SetComponents("ab");

        await SetComponents("cadb");

        Forms(Reference.ComponentLexemesRS).Should().Be("cadb");
        Forms(Reference.PrimaryLexemesRS).Should().Be("a");
        Forms(Reference.ShowComplexFormsInRS).Should().HaveLength(4).And.ContainAll("a", "b", "c", "d");
    }

    [Theory]
    [InlineData("cb")]
    [InlineData("bc")]
    public async Task AddedComponentBecomesPrimaryIfThereIsNone(string newComponents)
    {
        await SetComponents("ab");
        await SetComponents("b");
        Reference.PrimaryLexemesRS.Should().BeEmpty();

        await SetComponents(newComponents);

        Lists(Reference).Should().Be($"{newComponents}/c/bc");
    }

    [Theory]
    [InlineData("abc")]
    [InlineData("cab")]
    [InlineData("acb")]
    public async Task DerivativeIsNotShownUnderAnAddedComponent(string newComponents)
    {
        await _api.AddComplexFormType(_complexForm.Id, LexEntryTypeTags.kguidLexTypDerivation);
        await SetComponents("ab");

        await SetComponents(newComponents);

        // liblcm itself shows it under the primary one
        Lists(Reference).Should().Be($"{newComponents}/a/a");
    }

    [Theory]
    [InlineData("abc")]
    [InlineData("cab")]
    public async Task OldComponentsStayHidden(string newComponents)
    {
        await SetComponents("ab");
        await _api.Cache.DoUsingNewOrCurrentUOW("Set up", "Undo set up", () =>
        {
            Reference.ShowComplexFormsInRS.Remove(_api.EntriesRepository.GetObject(_components['b'].Id));
            return ValueTask.CompletedTask;
        });

        await SetComponents(newComponents);

        Lists(Reference).Should().Be($"{newComponents}/a/ac");
    }

    [Fact]
    public async Task ComponentAddedAfterTheLastOneOfAnotherReferenceStaysInOrder()
    {
        await SetComponents("ab");
        await _api.Cache.DoUsingNewOrCurrentUOW("Set up", "Undo set up", () =>
        {
            _api.AddComplexFormLexEntryRef(LexEntry).ComponentLexemesRS.Add(_api.EntriesRepository.GetObject(_components['c'].Id));
            return ValueTask.CompletedTask;
        });

        await SetComponents("abcd");

        LexEntry.ComplexFormEntryRefs.Select(Lists).Should().Equal("ab/a/ab", "cd/d/d");
    }

    [Fact]
    public async Task ComponentCanBeInsertedWithoutADerivativeType()
    {
        await SetComponents("ab");
        await _api.DeleteComplexFormType(LexEntryTypeTags.kguidLexTypDerivation);

        await SetComponents("abc");

        Lists(Reference).Should().Be("abc/a/abc");
    }

    private async Task SetComponents(string forms)
    {
        var before = (await _api.GetEntry(_complexForm.Id))!;
        var after = before.Copy();
        after.Components = [.. forms.Select(form =>
            before.Components.SingleOrDefault(c => c.ComponentHeadword == form.ToString())
            ?? ComplexFormComponent.FromEntries(before, _components[form]))];
        await EntrySync.SyncComplexFormsAndComponents(before, after, _api);
    }

    private static string Lists(ILexEntryRef entryRef) =>
        $"{Forms(entryRef.ComponentLexemesRS)}/{Forms(entryRef.PrimaryLexemesRS)}/{Forms(entryRef.ShowComplexFormsInRS)}";

    private static string Forms(IEnumerable<ICmObject> entries) => string.Concat(entries.Cast<ILexEntry>().Select(e => e.HeadWord.Text));
}
