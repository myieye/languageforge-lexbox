using System.Runtime.CompilerServices;
using FwDataMiniLcmBridge.Api;
using FwDataMiniLcmBridge.LcmUtils;
using FwDataMiniLcmBridge.Tests.Fixtures;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using MiniLcm.Models;
using MiniLcm.SyncHelpers;
using SIL.LCModel;
using SIL.LCModel.Core.Text;
using SIL.LCModel.Infrastructure;

namespace FwDataMiniLcmBridge.Tests.MiniLcmTests;

public static class VariantTestHelpers
{
    public static void Do(this FwDataMiniLcmApi api, Action action) =>
        UndoableUnitOfWorkHelper.DoUsingNewOrCurrentUOW("Do", "Undo", api.Cache.ActionHandlerAccessor, action);

    public static bool HasCustomField(this FwDataMiniLcmApi api, int classId, string name) =>
        api.Cache.ServiceLocator.GetInstance<IFwMetaDataCacheManaged>().FieldExists(classId, name, false);

    /// <summary>
    /// To change a custom field as FLEx does. liblcm has one list of fields for all projects: a test beside this one can put another project's there
    /// even right after ClearDataAbout, so this asks until the list is this project's.
    /// </summary>
    public static FieldDescription GetCustomField(this LcmCache cache, int classId, string name)
    {
        while (true)
        {
            FieldDescription.ClearDataAbout();
            if (FieldDescription.FieldDescriptors(cache)?.SingleOrDefault(f => f.IsCustomField && f.Class == classId && f.Name == name) is { } field && CacheOf(field) == cache) return field;
            if (!cache.ServiceLocator.GetInstance<IFwMetaDataCacheManaged>().FieldExists(classId, name, false)) throw new InvalidOperationException($"No custom field {name}");
        }
    }

    [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "m_cache")]
    private static extern ref LcmCache CacheOf(FieldDescription field);

    public static ILexEntryType VariantType(this FwDataMiniLcmApi api, Guid id) => api.VariantTypesFlattened.Single(t => t.Guid == id);

    /// <summary>Adds a ref as FLEx can hold it, without the bridge</summary>
    public static ILexEntryRef AddVariantRef(this FwDataMiniLcmApi api, Guid variantEntryId, Guid[] types, params Guid[] targets)
    {
        var entryRef = null as ILexEntryRef;
        api.Do(() =>
        {
            entryRef = api.Cache.ServiceLocator.GetInstance<ILexEntryRefFactory>().Create();
            api.EntriesRepository.GetObject(variantEntryId).EntryRefsOS.Add(entryRef);
            entryRef.RefType = LexEntryRefTags.krtVariant;
            foreach (var type in types) entryRef.VariantEntryTypesRS.Add(api.VariantType(type));
            foreach (var target in targets) entryRef.ComponentLexemesRS.Add(api.Cache.ServiceLocator.GetObject(target));
        });
        return entryRef!;
    }
}

[Collection(ProjectLoaderFixture.Name)]
public class VariantTests(ProjectLoaderFixture fixture) : VariantTestsBase
{
    private static readonly Guid Spelling = LexEntryTypeTags.kguidLexTypSpellingVar;
    private static readonly Guid Dialectal = LexEntryTypeTags.kguidLexTypDialectalVar;
    private static readonly Guid Irregular = LexEntryTypeTags.kguidLexTypIrregInflectionVar;
    private static readonly Guid Plural = LexEntryTypeTags.kguidLexTypPluralVar;
    private static readonly Guid Past = LexEntryTypeTags.kguidLexTypPastVar;

    protected override Task<IMiniLcmApi> NewApi()
    {
        return Task.FromResult<IMiniLcmApi>(fixture.NewProjectApi("variant-test", "en", "en"));
    }

    private FwDataMiniLcmApi FwDataApi => (FwDataMiniLcmApi)BaseApi;
    private ILexEntry VariantLexEntry => FwDataApi.EntriesRepository.GetObject(_variantEntryId);
    private async Task<List<Variant>> VariantOf() => (await Api.GetEntry(_variantEntryId))!.VariantOf;

    private void NestPluralAndPast() => FwDataApi.Do(() =>
    {
        var parent = FwDataApi.VariantType(Irregular);
        parent.SubPossibilitiesOS.Add(FwDataApi.VariantType(Plural));
        parent.SubPossibilitiesOS.Add(FwDataApi.VariantType(Past));
    });

    [Fact]
    public async Task GetVariantTypes_IncludesSubTypes()
    {
        NestPluralAndPast();

        var types = await Api.GetVariantTypes().Select(t => t.Id).ToArrayAsync();

        types.Should().HaveCount(7).And.Contain([Irregular, Plural, Past, Spelling]);
        (await Api.GetVariantType(Past)).Should().NotBeNull();
    }

    [Fact]
    public async Task CreateVariantType_IsAPlainTopLevelType()
    {
        var created = await Api.CreateVariantType(new VariantType { Id = Guid.NewGuid(), Name = new() { { "en", "custom type" } } });

        FwDataApi.Cache.LangProject.LexDbOA.VariantEntryTypesOA.PossibilitiesOS.Last().Guid.Should().Be(created.Id);
        FwDataApi.VariantType(created.Id).ClassID.Should().Be(LexEntryTypeTags.kClassId);
    }

    [Fact]
    public async Task DeleteVariantType_KeepsItsSubTypes()
    {
        NestPluralAndPast();
        var plural = (ILexEntryInflType)FwDataApi.VariantType(Plural);
        FwDataApi.Do(() =>
        {
            plural.GlossAppend.SetAnalysisDefaultWritingSystem(".pl");
            plural.InflFeatsOA = FwDataApi.Cache.ServiceLocator.GetInstance<IFsFeatStrucFactory>().Create();
        });
        FwDataApi.AddVariantRef(_variantEntryId, [Irregular, Plural, Past], _mainEntryId);
        var typesBefore = FwDataApi.VariantTypesFlattened.Select(t => t.Guid).ToArray();

        await Api.DeleteVariantType(Irregular);

        FwDataApi.VariantTypesFlattened.Select(t => t.Guid).Should().Equal(typesBefore.Where(t => t != Irregular));
        plural.GlossAppend.AnalysisDefaultWritingSystem.Text.Should().Be(".pl");
        plural.InflFeatsOA.Should().NotBeNull();
        (await VariantOf()).Single().Types.Select(t => t.Id).Should().Equal(Plural, Past);
    }

    [Fact]
    public async Task DeleteVariantType_KeepsAProtectedType()
    {
        FwDataApi.AddVariantRef(_variantEntryId, [Spelling], _mainEntryId);

        await Api.DeleteVariantType(Spelling);

        (await VariantOf()).Single().Types.Should().ContainSingle(t => t.Id == Spelling);
    }

    [Fact]
    public async Task CreateVariant_InTheSync_AddsNoUnspecifiedType()
    {
        await BaseApi.CreateVariant(Variant.FromEntries(_variantEntry, _mainEntry));

        VariantLexEntry.VariantEntryRefs.Single().VariantEntryTypesRS.Should().BeEmpty();
    }

    [Fact]
    public async Task UpdateVariant_KeepsAnUnusualHideMinorEntryValue()
    {
        var created = await Api.CreateVariant(Variant.FromEntries(_variantEntry, _mainEntry) with { HideMinorEntry = true });
        FwDataApi.Do(() => VariantLexEntry.VariantEntryRefs.Single().HideMinorEntry = 2);

        await Api.UpdateVariant(created with { HideMinorEntry = false }, created);

        VariantLexEntry.VariantEntryRefs.Single().HideMinorEntry.Should().Be(2);
        (await VariantOf()).Single().HideMinorEntry.Should().BeTrue();
    }

    [Fact]
    public async Task TwoRefsToOneTarget_ReadAndEditTheSameRef()
    {
        var other = await Api.CreateEntry(new() { Id = Guid.NewGuid(), LexemeForm = { { "en", "other" } } });
        var shared = FwDataApi.AddVariantRef(_variantEntryId, [Spelling], _mainEntryId, other.Id);
        var ignored = FwDataApi.AddVariantRef(_variantEntryId, [Dialectal], _mainEntryId);

        var link = (await VariantOf()).Should().HaveCount(2).And.ContainSingle(v => v.MainEntryId == _mainEntryId).Subject;
        link.Types.Select(t => t.Id).Should().Equal(Spelling);
        (await Api.GetEntry(_mainEntryId))!.Variants.Should().ContainSingle().Which.Should().BeEquivalentTo(link);

        await Api.AddVariantType(link, Plural);

        (await VariantOf()).Single(v => v.MainEntryId == _mainEntryId).Types.Select(t => t.Id).Should().Equal(Spelling, Plural);
        shared.VariantEntryTypesRS.Should().ContainSingle();
        ignored.VariantEntryTypesRS.Should().ContainSingle();

        await Api.DeleteVariant(link);

        (await VariantOf()).Should().ContainSingle().Which.MainEntryId.Should().Be(other.Id);
        VariantLexEntry.EntryRefsOS.Should().Equal(shared);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task WhenAnotherTargetLeavesASharedRef_TheLinkKeepsItsFields(bool delete)
    {
        var other = await Api.CreateEntry(new() { Id = Guid.NewGuid(), LexemeForm = { { "en", "other" } } });
        FwDataApi.AddVariantRef(_variantEntryId, [Dialectal], _mainSenseId1, _mainEntryId);
        FwDataApi.AddVariantRef(_variantEntryId, [Spelling], _mainEntryId, other.Id);
        FwDataApi.AddVariantRef(_variantEntryId, [Past], _mainEntryId);
        var before = (await VariantOf()).Single(v => v.MainEntryId == _mainEntryId && v.MainSenseId is null);

        foreach (var link in (await VariantOf()).Where(v => v.Key() != before.Key()))
        {
            if (delete) await Api.DeleteVariant(link);
            else await Api.AddVariantType(link, Plural);
            (await VariantOf()).Single(v => v.Key() == before.Key()).Should().BeEquivalentTo(before);
        }
    }

    [Fact]
    public async Task AVariantOfItsOwnSense_IsLeftAlone()
    {
        FwDataApi.AddVariantRef(_variantEntryId, [Spelling], _mainSenseId1);
        await Api.MoveSense(_variantEntryId, _mainSenseId1, new BetweenPosition(null, null), MoveKind.Reparent);

        var entry = (await Api.GetEntry(_variantEntryId))!;

        entry.VariantOf.Should().BeEmpty();
        entry.Variants.Should().BeEmpty();
        VariantLexEntry.EntryRefsOS.Should().ContainSingle();
    }

    [Fact]
    public async Task TheSameTargetAndTypeTwiceInOneRef_AreOne()
    {
        var entryRef = FwDataApi.AddVariantRef(_variantEntryId, [Spelling, Dialectal, Spelling], _mainEntryId, _mainEntryId);

        var link = (await VariantOf()).Should().ContainSingle().Subject;
        link.Types.Select(t => t.Id).Should().Equal(Spelling, Dialectal);

        await Api.RemoveVariantType(link, Spelling);
        entryRef.VariantEntryTypesRS.Should().ContainSingle();

        await Api.DeleteVariant(link);
        VariantLexEntry.EntryRefsOS.Should().BeEmpty();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task DeletingAnEntryOrSense_KeepsTheRefsThatSaySomething(bool deleteSense)
    {
        var alreadyEmpty = FwDataApi.AddVariantRef(_variantEntryId, []);
        var typed = FwDataApi.AddVariantRef(_variantEntryId, [Spelling], _mainSenseId1);
        var commented = FwDataApi.AddVariantRef(_variantEntryId, [], _mainSenseId1);
        var hidden = FwDataApi.AddVariantRef(_variantEntryId, [], _mainSenseId1);
        var withComplexFormType = FwDataApi.AddVariantRef(_variantEntryId, [], _mainSenseId1);
        FwDataApi.AddVariantRef(_variantEntryId, [], _mainSenseId1);
        var commentCleared = FwDataApi.AddVariantRef(_variantEntryId, [], _mainSenseId1);
        var shared = FwDataApi.AddVariantRef(_variantEntryId, [], _mainSenseId1, _mainSenseId2);
        FwDataApi.Do(() =>
        {
            commented.Summary.SetAnalysisDefaultWritingSystem("a comment");
            commentCleared.Summary.SetAnalysisDefaultWritingSystem("a comment");
            commentCleared.Summary.SetAnalysisDefaultWritingSystem("");
            hidden.HideMinorEntry = 1;
            withComplexFormType.ComplexEntryTypesRS.Add((ILexEntryType)FwDataApi.Cache.LangProject.LexDbOA.ComplexEntryTypesOA.PossibilitiesOS[0]);
        });

        if (deleteSense) await Api.DeleteSense(_mainEntryId, _mainSenseId1);
        else await Api.DeleteEntry(_mainEntryId);

        VariantLexEntry.EntryRefsOS.Should().Equal(deleteSense ? [alreadyEmpty, typed, commented, hidden, withComplexFormType, shared] : [alreadyEmpty, typed, commented, hidden, withComplexFormType]);
        typed.VariantEntryTypesRS.Should().ContainSingle(t => t.Guid == Spelling);
        commented.Summary.AnalysisDefaultWritingSystem.Text.Should().Be("a comment");
        (await VariantOf()).Should().HaveCount(deleteSense ? 1 : 0, "Lite doesn't show a variant of nothing");
    }

    /// <summary>What FieldWorks itself leaves, which the sync should leave too</summary>
    [Fact]
    public void LiblcmKeepsARefWhoseMainEntryIsDeleted()
    {
        var variantRef = FwDataApi.AddVariantRef(_variantEntryId, [Spelling], _mainEntryId);
        FwDataApi.Do(() =>
        {
            variantRef.Summary.SetAnalysisDefaultWritingSystem("a comment");
            FwDataApi.EntriesRepository.GetObject(_mainEntryId).Delete();
        });

        VariantLexEntry.EntryRefsOS.Should().Equal(variantRef);
        variantRef.ComponentLexemesRS.Should().BeEmpty();
        variantRef.VariantEntryTypesRS.Should().ContainSingle();
        variantRef.Summary.AnalysisDefaultWritingSystem.Text.Should().Be("a comment");
    }

    [Theory]
    [InlineData("same", true)]
    [InlineData("more", true)]
    [InlineData("other type", false)]
    [InlineData("other comment", false)]
    [InlineData("no comment", false)]
    [InlineData("shown", false)]
    public async Task ANewLink_FillsAnEmptyRefThatSaysNothingElse(string linkIs, bool fills)
    {
        var ofAnotherSense = FwDataApi.AddVariantRef(_variantEntryId, [Spelling], _mainSenseId1);
        var blank = FwDataApi.AddVariantRef(_variantEntryId, []);
        var emptied = FwDataApi.AddVariantRef(_variantEntryId, [Spelling]);
        FwDataApi.Do(() =>
        {
            ofAnotherSense.HideMinorEntry = blank.HideMinorEntry = emptied.HideMinorEntry = 3;
            foreach (var entryRef in new[] { ofAnotherSense, emptied }) entryRef.Summary.SetAnalysisDefaultWritingSystem("a comment");
        });
        Guid[] types = linkIs switch { "more" => [Dialectal, Spelling], "other type" => [Dialectal], _ => [Spelling] };
        var link = Variant.FromEntries(_variantEntry, _mainEntry) with
        {
            Types = [.. types.Select(t => new VariantTypeRef { Id = t })],
            HideMinorEntry = linkIs != "shown",
            Comment = linkIs == "no comment" ? new() : new() { { "en", new RichString(linkIs == "other comment" ? "another" : "a comment", "en") } }
        };

        var created = await Api.CreateVariant(link);

        created.Should().BeEquivalentTo(link, o => o.Excluding(v => v.Id).Excluding(v => v.MaybeId).Excluding(v => v.Types));
        created.Types.Select(t => t.Id).Should().BeEquivalentTo(types);
        emptied.VariantEntryTypesRS.Should().HaveCount(linkIs == "more" ? 2 : 1).And.OnlyHaveUniqueItems();
        emptied.Summary.AnalysisDefaultWritingSystem.Text.Should().Be("a comment");
        emptied.HideMinorEntry.Should().Be(3);
        emptied.ComponentLexemesRS.Should().HaveCount(fills ? 1 : 0);
        ofAnotherSense.ComponentLexemesRS.Should().ContainSingle();
        VariantLexEntry.EntryRefsOS.Should().HaveCount(linkIs == "shown" ? 4 : 3);
    }

    /// <summary>The bridge asks liblcm's rule before it adds a link, so liblcm must decide the same</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ALoop_IsRefusedWhenLiblcmRefusesIt(bool throughSense)
    {
        foreach (var kinds in new[] { "vvv", "vvc", "vcv", "cvv" })
        foreach (var order in new[] { "012", "021", "102", "120", "201", "210" })
        {
            var expected = throughSense && order is "012" or "102" ? 3 : 2;
            (await AddLoop(kinds, order, throughSense)).Should().Be(expected, "{0} in order {1}", kinds, order);
        }
    }

    private async Task<int> AddLoop(string kinds, string order, bool throughSense)
    {
        var entries = new List<Entry>();
        for (var i = 0; i < 3; i++)
            entries.Add(await Api.CreateEntry(new() { LexemeForm = { { "en", "loop" } }, Senses = [new Sense { Gloss = { { "en", "loop" } } }] }));
        var added = 0;

        foreach (var i in order.Select(c => c - '0'))
        {
            var (owner, target) = (entries[i], entries[(i + 1) % 3]);
            Guid? senseId = throughSense && i == 0 ? target.Senses[0].Id : null;
            var lexOwner = FwDataApi.EntriesRepository.GetObject(owner.Id);
            var isVariant = kinds[i] == 'v';
            if (isVariant) await FwDataApi.SubmitCreateVariant(Variant.FromEntries(owner, target, senseId));
            else await FwDataApi.SubmitCreateComplexFormComponent(ComplexFormComponent.FromEntries(owner, target, senseId));
            if (lexOwner.EntryRefsOS.Any(r => r.ComponentLexemesRS.Any()))
            {
                added++;
                continue;
            }

            lexOwner.EntryRefsOS.Should().BeEmpty();
            FluentActions.Invoking(() =>
            {
                if (isVariant) FwDataApi.AddVariantRef(owner.Id, [], senseId ?? target.Id);
                else FwDataApi.Do(() => lexOwner.AddComponent(FwDataApi.Cache.ServiceLocator.GetObject(senseId ?? target.Id)));
            }).Should().Throw<ArgumentException>();
            if (isVariant)
                await FwDataApi.Invoking(api => api.CreateVariant(Variant.FromEntries(owner, target, senseId))).Should().ThrowAsync<FluentValidation.ValidationException>();
        }

        return added;
    }

    [Fact]
    public async Task UpdateEntry_ThrowsWhenFieldWorksRefusesANewVariant()
    {
        FwDataApi.AddVariantRef(_variantEntryId, [], _mainEntryId);
        var after = _mainEntry.Copy();
        after.LexemeForm["en"] = "changed";
        after.VariantOf = [Variant.FromEntries(_mainEntry, _variantEntry)];

        await FwDataApi.Invoking(api => api.UpdateEntry(_mainEntry, after)).Should().ThrowAsync<FluentValidation.ValidationException>();

        (await Api.GetEntry(_mainEntryId))!.LexemeForm["en"].Should().Be("main entry", "nothing is saved");
    }
}

/// <summary>In FLEx one LexEntryRef can have several targets, which then share its types, flag and comment</summary>
[Collection(ProjectLoaderFixture.Name)]
public class VariantTestsSharedRef(ProjectLoaderFixture fixture) : MiniLcmTestBase
{
    private static readonly Guid Spelling = LexEntryTypeTags.kguidLexTypSpellingVar;
    private static readonly Guid Dialectal = LexEntryTypeTags.kguidLexTypDialectalVar;
    private readonly Guid _senseId = Guid.NewGuid();
    private Entry _variantEntry = null!;
    private Entry _main = null!;
    private Entry _other = null!;
    private ILexEntryRef _sharedRef = null!;
    private ILexEntryRef _lastRef = null!;

    private FwDataMiniLcmApi FwDataApi => (FwDataMiniLcmApi)BaseApi;

    protected override Task<IMiniLcmApi> NewApi()
    {
        return Task.FromResult<IMiniLcmApi>(fixture.NewProjectApi("variant-test-sharedRef", "en", "en"));
    }

    public override async Task InitializeAsync()
    {
        await base.InitializeAsync();
        _variantEntry = await Api.CreateEntry(new() { LexemeForm = { { "en", "variant" } } });
        _main = await Api.CreateEntry(new() { LexemeForm = { { "en", "main" } } });
        _other = await Api.CreateEntry(new() { LexemeForm = { { "en", "other" } }, Senses = [new Sense { Id = _senseId, Gloss = { { "en", "other" } } }] });
        _sharedRef = FwDataApi.AddVariantRef(_variantEntry.Id, [Dialectal], _main.Id, _senseId);
        _lastRef = FwDataApi.AddVariantRef(_variantEntry.Id, [], _other.Id);
        FwDataApi.Do(() =>
        {
            _sharedRef.HideMinorEntry = 3;
            _sharedRef.Summary.SetAnalysisDefaultWritingSystem("shared comment");
        });
    }

    private async Task<(Variant Main, Variant Sense)> GetLinks()
    {
        var links = (await Api.GetEntry(_variantEntry.Id))!.VariantOf;
        links.Should().HaveCount(3);
        return (links.Single(v => v.MainEntryId == _main.Id), links.Single(v => v.MainSenseId == _senseId));
    }

    [Fact]
    public async Task ReadsAsOneLinkPerTarget()
    {
        var (main, sense) = await GetLinks();

        foreach (var link in new[] { main, sense })
        {
            link.HideMinorEntry.Should().BeTrue();
            link.Types.Should().ContainSingle(t => t.Id == Dialectal);
            link.Comment["en"].GetPlainText().Should().Be("shared comment");
        }
        (await Api.GetEntry(_other.Id))!.Variants.Should().HaveCount(2).And.ContainEquivalentOf(sense);
    }

    [Theory]
    [InlineData("add")]
    [InlineData("remove")]
    [InlineData("flag")]
    [InlineData("comment")]
    public async Task EditingOneLink_LeavesTheOtherAlone(string edit)
    {
        var (main, senseBefore) = await GetLinks();
        var after = main.Copy();
        if (edit == "add") after.Types.Add(new() { Id = Spelling });
        if (edit == "remove") after.Types = [new() { Id = MiniLcm.Wrappers.MiniLcmApiVariantDefaultsWrapper.UnspecifiedVariantTypeId }];
        if (edit == "flag") after.HideMinorEntry = false;
        if (edit == "comment") after.Comment["en"] = new RichString("own comment", "en");

        await Api.UpdateVariant(main, after);

        var (mainAfter, senseAfter) = await GetLinks();
        mainAfter.Should().BeEquivalentTo(after, o => o.Excluding(v => v.Types));
        mainAfter.Types.Select(t => t.Id).Should().Equal(after.Types.Select(t => t.Id));
        senseAfter.Should().BeEquivalentTo(senseBefore);
        _sharedRef.HideMinorEntry.Should().Be(3);
        var refs = FwDataApi.EntriesRepository.GetObject(_variantEntry.Id).EntryRefsOS;
        refs.Should().HaveCount(3).And.StartWith(_sharedRef).And.EndWith(_lastRef);
        refs[1].HideMinorEntry.Should().Be(edit == "flag" ? 0 : 3);
        refs[1].ComponentLexemesRS.Should().ContainSingle();
    }

    [Fact]
    public async Task EditsThatChangeNothing_DontSplitTheRef()
    {
        var (main, _) = await GetLinks();

        await Api.AddVariantType(main, Dialectal);
        await Api.RemoveVariantType(main, Spelling);

        _sharedRef.ComponentLexemesRS.Should().HaveCount(2);
    }

    [Fact]
    public async Task DeletingOneLink_KeepsTheOther()
    {
        var (main, sense) = await GetLinks();

        await Api.DeleteVariant(main);

        (await Api.GetEntry(_variantEntry.Id))!.VariantOf.Should().HaveCount(2).And.ContainEquivalentOf(sense);
        _sharedRef.ComponentLexemesRS.Should().ContainSingle();
    }

    /// <summary>In a loop through a sense, liblcm doesn't take the target in a new ref</summary>
    [Fact]
    public async Task EditingALinkInALoop_IsSkippedWhenLiblcmRefusesToSplit()
    {
        var variantSense = await Api.CreateSense(_variantEntry.Id, new Sense { Gloss = { { "en", "variant" } } });
        var third = await Api.CreateEntry(new() { LexemeForm = { { "en", "third" } } });
        FwDataApi.AddVariantRef(third.Id, [], variantSense.Id);
        FwDataApi.AddVariantRef(_main.Id, [], third.Id);
        var (main, _) = await GetLinks();

        await FwDataApi.AddVariantType(main, Spelling);

        (await GetLinks()).Main.Types.Should().ContainSingle();
        _sharedRef.ComponentLexemesRS.Should().HaveCount(2);
        await FwDataApi.Invoking(api => api.UpdateVariant(main, main with { HideMinorEntry = false })).Should().ThrowAsync<FluentValidation.ValidationException>();
    }
}

/// <summary>liblcm never makes a loop of entries, but a merge of the file in a Send/Receive could</summary>
public class VariantLoopOnDiskTests
{
    [Fact]
    public async Task LinksInALoopOfEntries_ArentRead()
    {
        await using var services = new ServiceCollection().AddTestFwDataBridge(mockProjectLoader: false).BuildServiceProvider();
        var projectsFolder = services.GetRequiredService<IOptions<FwDataBridgeConfig>>().Value.ProjectsFolder;
        Directory.CreateDirectory(projectsFolder);
        var project = new FwDataProject($"variant-loop_{Guid.NewGuid()}", projectsFolder);
        try
        {
            services.GetRequiredService<IProjectLoader>().NewProject(project, "en", "en").Dispose();
            var factory = services.GetRequiredService<FwDataFactory>();
            Guid[] ids = [Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid()];
            using (var api = factory.GetFwDataMiniLcmApi(project, false))
            {
                foreach (var id in ids) await api.CreateEntry(new() { Id = id, LexemeForm = { { "en", "entry" } } });
                api.AddVariantRef(ids[0], [], ids[1]);
                api.AddVariantRef(ids[1], [], ids[2]);
                api.Save();
            }
            await factory.CloseProjectAsync(project);

            // the second link now goes back to the first entry
            var refs = (await File.ReadAllTextAsync(project.FilePath)).Split("<rt ");
            for (var i = 0; i < refs.Length; i++)
            {
                if (refs[i].Contains("class=\"LexEntryRef\"")) refs[i] = refs[i].Replace(ids[2].ToString(), ids[0].ToString());
            }
            await File.WriteAllTextAsync(project.FilePath, string.Join("<rt ", refs));

            using var reloaded = factory.GetFwDataMiniLcmApi(project, false);
            reloaded.EntriesRepository.GetObject(ids[1]).VariantEntryRefs.Single().ComponentLexemesRS.Single().Guid.Should().Be(ids[0]);
            reloaded.EntriesRepository.GetObject(ids[0]).VariantEntryRefs.Single().ComponentLexemesRS.Single().Guid.Should().Be(ids[1]);
            foreach (var id in ids)
            {
                var entry = (await reloaded.GetEntry(id))!;
                entry.VariantOf.Should().BeEmpty();
                entry.Variants.Should().BeEmpty();
            }

            // Lite doesn't know of the link, so someone can add it there. That must not stop the sync
            var hidden = new Variant { VariantEntryId = ids[0], MainEntryId = ids[1] };
            await reloaded.Invoking(api => api.SubmitCreateVariant(hidden)).Should().NotThrowAsync();
            reloaded.EntriesRepository.GetObject(ids[0]).VariantEntryRefs.Should().ContainSingle();
        }
        finally
        {
            services.GetRequiredService<FwDataFactory>().Dispose();
            if (Directory.Exists(project.ProjectFolder)) Directory.Delete(project.ProjectFolder, true);
        }
    }
}
