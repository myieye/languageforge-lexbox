using FwDataMiniLcmBridge.Api;
using FwDataMiniLcmBridge.Tests.Fixtures;
using FwDataMiniLcmBridge.Tests.MiniLcmTests;
using MiniLcm.Models;
using SIL.LCModel;
using Xunit.Abstractions;

namespace FwDataMiniLcmBridge.Tests.StoredFormats;

/// <summary>
/// Lab tests for the choice of stored formats (lab-notes/stored-formats): what of a FieldWorks entry reference
/// is left once it is read as links between two words. Each test builds two projects' worth of data that FieldWorks
/// tells apart and asks whether the links do.
/// </summary>
[Collection(ProjectLoaderFixture.Name)]
public class EntryRefShapeTests(ProjectLoaderFixture fixture, ITestOutputHelper output) : MiniLcmTestBase
{
    private static readonly Guid Dialectal = LexEntryTypeTags.kguidLexTypDialectalVar;
    private FwDataMiniLcmApi FwDataApi => (FwDataMiniLcmApi)BaseApi;

    protected override Task<IMiniLcmApi> NewApi()
    {
        return Task.FromResult<IMiniLcmApi>(fixture.NewProjectApi("stored-formats-entry-refs", "en", "en"));
    }

    private async Task<Entry> NewEntry(string form) => await Api.CreateEntry(new() { LexemeForm = { { "en", form } } });

    private async Task<string[]> Links(Entry entry)
    {
        var read = (await Api.GetEntry(entry.Id))!;
        return
        [
            .. read.VariantOf.Select(v => $"variant of {v.MainHeadword} [{string.Join(",", v.Types.Select(t => t.Id))}] hide={v.HideMinorEntry} {v.Comment["en"].GetPlainText()}"),
            .. read.Components.Select(c => $"component {c.ComponentHeadword}"),
            .. read.ComplexFormTypes.Select(t => $"type {t.Id}"),
        ];
    }

    private ILexEntryRef AddComplexRef(Guid entryId, Guid[] components, Guid[] primary, Guid[] showIn)
    {
        ILexEntryRef entryRef = null!;
        FwDataApi.Do(() =>
        {
            entryRef = FwDataApi.Cache.ServiceLocator.GetInstance<ILexEntryRefFactory>().Create();
            FwDataApi.EntriesRepository.GetObject(entryId).EntryRefsOS.Add(entryRef);
            entryRef.RefType = LexEntryRefTags.krtComplexForm;
            foreach (var id in components) entryRef.ComponentLexemesRS.Add(FwDataApi.Cache.ServiceLocator.GetObject(id));
            foreach (var id in primary) entryRef.PrimaryLexemesRS.Add(FwDataApi.Cache.ServiceLocator.GetObject(id));
            foreach (var id in showIn) entryRef.ShowComplexFormsInRS.Add(FwDataApi.Cache.ServiceLocator.GetObject(id));
        });
        return entryRef;
    }

    [Fact]
    public async Task OneReferenceWithTwoTargets_AndTwoReferencesWithOneEach_ReadAsTheSameLinks()
    {
        var (a, b) = (await NewEntry("a"), await NewEntry("b"));
        var (together, apart) = (await NewEntry("together"), await NewEntry("apart"));
        FwDataApi.AddVariantRef(together.Id, [Dialectal], a.Id, b.Id);
        FwDataApi.AddVariantRef(apart.Id, [Dialectal], a.Id);
        FwDataApi.AddVariantRef(apart.Id, [Dialectal], b.Id);
        FwDataApi.EntriesRepository.GetObject(together.Id).EntryRefsOS.Should().HaveCount(1);
        FwDataApi.EntriesRepository.GetObject(apart.Id).EntryRefsOS.Should().HaveCount(2);

        var (linksTogether, linksApart) = (await Links(together), await Links(apart));

        output.WriteLine(string.Join("\n", linksTogether));
        linksTogether.Should().HaveCount(2);
        linksTogether.Should().BeEquivalentTo(linksApart, "the links don't say which of them were one reference");
    }

    [Fact]
    public async Task TheOrderOfTheTargetsInOneReference_IsNotInTheLinks()
    {
        var (a, b) = (await NewEntry("a"), await NewEntry("b"));
        var (ab, ba) = (await NewEntry("ab"), await NewEntry("ba"));
        var first = FwDataApi.AddVariantRef(ab.Id, [Dialectal], a.Id, b.Id);
        var second = FwDataApi.AddVariantRef(ba.Id, [Dialectal], b.Id, a.Id);
        first.ComponentLexemesRS.Select(c => c.Guid).Should().Equal(a.Id, b.Id);
        second.ComponentLexemesRS.Select(c => c.Guid).Should().Equal(b.Id, a.Id);

        var (linksAb, linksBa) = (await Links(ab), await Links(ba));

        output.WriteLine($"{string.Join(" | ", linksAb)}\n{string.Join(" | ", linksBa)}");
        // A variant link has no order of its own. Whatever order the lists come in, it isn't stored:
        // see Variant.Types' and the model's comments, and VariantSync, which compares by the two ends
        linksAb.Should().BeEquivalentTo(linksBa);
        typeof(Variant).GetProperty("Order").Should().BeNull("a variant link has nowhere to keep its place");
    }

    [Fact]
    public async Task WhereFieldWorksShowsAComplexForm_IsNotInTheLinks()
    {
        var (a, b) = (await NewEntry("a"), await NewEntry("b"));
        var (underA, underB) = (await NewEntry("under a"), await NewEntry("under b"));
        var first = AddComplexRef(underA.Id, [a.Id, b.Id], primary: [a.Id], showIn: [b.Id]);
        var second = AddComplexRef(underB.Id, [a.Id, b.Id], primary: [b.Id], showIn: []);
        first.PrimaryLexemesRS.Single().Guid.Should().Be(a.Id);
        second.PrimaryLexemesRS.Single().Guid.Should().Be(b.Id);
        // liblcm lists a complex form in the entry it is shown under as well
        first.ShowComplexFormsInRS.Select(c => c.Guid).Should().BeEquivalentTo([a.Id, b.Id]);
        second.ShowComplexFormsInRS.Select(c => c.Guid).Should().Equal(b.Id);

        var (linksA, linksB) = (await Links(underA), await Links(underB));

        linksA.Should().Equal("component a", "component b");
        linksB.Should().Equal(linksA, "the links don't say under which component the complex form is shown, or in which entries it is listed");
        // Both choices are subsets of the components, so a yes or no on each link could hold them
        first.PrimaryLexemesRS.Concat(first.ShowComplexFormsInRS).Should().BeSubsetOf(first.ComponentLexemesRS);
    }

    [Fact]
    public async Task TwoComplexFormReferencesOfOneEntry_ReadAsOneListOfComponents()
    {
        var (a, b) = (await NewEntry("a"), await NewEntry("b"));
        var (one, two) = (await NewEntry("one ref"), await NewEntry("two refs"));
        AddComplexRef(one.Id, [a.Id, b.Id], [a.Id], [a.Id]);
        AddComplexRef(two.Id, [a.Id], [a.Id], [a.Id]);
        AddComplexRef(two.Id, [b.Id], [b.Id], [b.Id]);

        var (linksOne, linksTwo) = (await Links(one), await Links(two));

        output.WriteLine($"{string.Join(" | ", linksOne)}\n{string.Join(" | ", linksTwo)}");
        linksTwo.Should().BeEquivalentTo(linksOne);
    }

    // Lab tests for lab-notes/stored-formats/03-attack.md: is a yes or no on each link enough for "show under" and "listed in"?

    [Fact]
    public async Task ShowUnder_HasAnOrderOfItsOwn_AndListedInNeedNotBeAComponent()
    {
        var (a, b, c) = (await NewEntry("a"), await NewEntry("b"), await NewEntry("elsewhere"));
        var complexForm = await NewEntry("ab");

        var entryRef = AddComplexRef(complexForm.Id, [a.Id, b.Id], primary: [b.Id, a.Id], showIn: [c.Id]);

        entryRef.ComponentLexemesRS.Select(o => o.Guid).Should().Equal(a.Id, b.Id);
        entryRef.PrimaryLexemesRS.Select(o => o.Guid).Should().Equal([b.Id, a.Id], "its own order, which a yes or no on each link can't hold");
        entryRef.ShowComplexFormsInRS.Select(o => o.Guid).Should().Contain(c.Id, "liblcm accepts an entry that isn't a component");
        (await Links(complexForm)).Should().Equal("component a", "component b");
    }

    [Fact]
    public async Task OneComponentTwiceInAReference_IsOneLink()
    {
        var a = await NewEntry("a");
        var complexForm = await NewEntry("aa");

        var entryRef = AddComplexRef(complexForm.Id, [a.Id, a.Id], primary: [a.Id], showIn: []);

        output.WriteLine($"FieldWorks has {entryRef.ComponentLexemesRS.Count} components");
        entryRef.ComponentLexemesRS.Should().HaveCount(2);
        (await Links(complexForm)).Should().Equal("component a");
    }
}
