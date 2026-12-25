using System.Xml.Linq;
using FwDataMiniLcmBridge.Api;
using FwDataMiniLcmBridge.LcmUtils;
using FwDataMiniLcmBridge.Tests.Fixtures;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using MiniLcm;
using MiniLcm.Exceptions;
using MiniLcm.Models;
using MiniLcm.Validators;
using SIL.LCModel;
using SIL.LCModel.Core.KernelInterfaces;
using SIL.LCModel.Infrastructure;

namespace FwDataMiniLcmBridge.Tests;

/// <summary>What could damage a FieldWorks project. Each test saves, closes and reopens the file.</summary>
public class AddAllomorphOnDiskTests : IDisposable
{
    private readonly ServiceProvider _services;
    private readonly FwDataFactory _factory;
    private readonly FwDataProject _project;
    private FwDataMiniLcmApi _fwApi;

    public AddAllomorphOnDiskTests()
    {
        _services = new ServiceCollection()
            .AddTestFwDataBridge(mockProjectLoader: false)
            .PostConfigure<FwDataBridgeConfig>(config => config.TemplatesFolder = Path.GetFullPath("Templates"))
            .BuildServiceProvider();
        var projectsFolder = _services.GetRequiredService<IOptions<FwDataBridgeConfig>>().Value.ProjectsFolder;
        Directory.CreateDirectory(projectsFolder);
        _project = new FwDataProject($"add-allomorph_{Guid.NewGuid()}", projectsFolder);
        _services.GetRequiredService<IProjectLoader>().NewProject(_project, "en", "en").Dispose();
        _factory = _services.GetRequiredService<FwDataFactory>();
        _fwApi = _factory.GetFwDataMiniLcmApi(_project, false);
    }

    public void Dispose()
    {
        _services.Dispose();
        if (Directory.Exists(_project.ProjectFolder))
            Directory.Delete(_project.ProjectFolder, true);
    }

    /// <summary>As a user's calls arrive: with the validation</summary>
    private IMiniLcmApi Api => _services.GetRequiredService<MiniLcmApiValidationWrapperFactory>().Create(_fwApi);

    private async Task<Guid> NewEntry(string? lexemeForm, MorphTypeKind morphType = MorphTypeKind.Stem)
    {
        var entry = new Entry { MorphType = morphType };
        if (lexemeForm is not null) entry.LexemeForm["en"] = lexemeForm;
        return (await _fwApi.CreateEntry(entry)).Id;
    }

    private Task<Allomorph> Add(Guid entryId, string form, MorphTypeKind morphType = MorphTypeKind.Stem, Guid? id = null) =>
        Api.AddAllomorph(entryId, id ?? Guid.NewGuid(), new MultiString { { "en", form } }, morphType);

    private async Task SaveAndReopen()
    {
        _fwApi.Save();
        await _factory.CloseSavedProjectAsync(_project);
        _fwApi = _factory.GetFwDataMiniLcmApi(_project, false);
    }

    private Dictionary<Guid, XElement> ReadFile() => XDocument.Load(_project.FilePath).Descendants("rt").ToDictionary(rt => (Guid)rt.Attribute("guid")!);

    private ILexEntry LcmEntry(Guid id) => _fwApi.EntriesRepository.GetObject(id);

    private async Task<string[]> Forms(Guid entryId) => await _fwApi.GetAllomorphs(entryId).Select(a => a.Form["en"]).ToArrayAsync();

    [Fact]
    public async Task ChangesNothingElseInTheFile()
    {
        var entryId = await NewEntry("sing");
        await Add(entryId, "sang");
        await SaveAndReopen();
        var before = ReadFile();
        var id = Guid.NewGuid();

        var added = await Add(entryId, "sung", MorphTypeKind.BoundStem, id);
        await SaveAndReopen();

        var after = ReadFile();
        after.Keys.Except(before.Keys).Should().Equal(id);
        before.Keys.Except(after.Keys).Should().BeEmpty();
        before.Keys.Where(key => !XNode.DeepEquals(before[key], after[key])).Should().Equal(entryId);
        var entryBefore = before[entryId];
        var entryAfter = after[entryId];
        entryAfter.Element("AlternateForms")!.Elements().Select(e => (Guid)e.Attribute("guid")!).Should().HaveCount(2).And.HaveElementAt(1, id);
        foreach (var element in new[] { entryBefore, entryAfter }) element.Elements().Where(e => e.Name == "AlternateForms" || e.Name == "DateModified").Remove();
        XNode.DeepEquals(entryBefore, entryAfter).Should().BeTrue();
        (await _fwApi.GetAllomorph(id)).Should().BeEquivalentTo(added);
        added.Should().BeEquivalentTo(new Allomorph
        {
            Id = id, EntryId = entryId, Form = { { "en", "sung" } }, MorphType = MorphTypeKind.BoundStem, Kind = AllomorphKind.Stem,
        });
    }

    private static IEnumerable<(MorphTypeKind EntryType, bool HasComponents, MorphTypeKind Type)> EveryCombination() =>
        from entryType in Enum.GetValues<MorphTypeKind>()
        from hasComponents in new[] { false, true }
        from type in entryType.AllomorphTypes(hasComponents)
        select (entryType, hasComponents, type);

    [Fact]
    public async Task EveryOfferedTypeFitsTheKindOfForm()
    {
        var added = new List<(Guid Id, MorphTypeKind Type)>();
        foreach (var (entryType, hasComponents, type) in EveryCombination())
        {
            var entryId = await NewEntry(entryType == MorphTypeKind.Circumfix ? "a- -b" : "word", entryType);
            if (hasComponents)
            {
                var componentId = await NewEntry("part");
                await _fwApi.CreateComplexFormComponent(new() { ComplexFormEntryId = entryId, ComponentEntryId = componentId });
            }
            added.Add(((await Add(entryId, "form", type)).Id, type));
        }

        await SaveAndReopen();

        added.Should().NotBeEmpty();
        foreach (var (id, type) in added)
        {
            var form = _fwApi.Cache.ServiceLocator.GetInstance<IMoFormRepository>().GetObject(id);
            (form is IMoAffixAllomorph).Should().Be(type.IsAffix());
            (form is IMoStemAllomorph).Should().Be(!type.IsAffix());
            LcmHelpers.FromLcmMorphType(form.MorphTypeRA).Should().Be(type);
            // what FieldWorks itself offers for this kind of form
            form.ReferenceTargetCandidates(MoFormTags.kflidMorphType).Should().Contain(form.MorphTypeRA);
            form.CheckConstraints(MoFormTags.kflidForm, false, out _).Should().BeTrue();
        }
    }

    [Theory]
    [InlineData(MorphTypeKind.Stem, MorphTypeKind.Suffix)]
    [InlineData(MorphTypeKind.Suffix, MorphTypeKind.Stem)]
    [InlineData(MorphTypeKind.Suffix, MorphTypeKind.Prefix)]
    [InlineData(MorphTypeKind.Stem, MorphTypeKind.Unknown)]
    [InlineData(MorphTypeKind.Circumfix, MorphTypeKind.Circumfix)]
    [InlineData(MorphTypeKind.Infix, MorphTypeKind.Infix)]
    public async Task RefusesATypeThatIsNotOffered(MorphTypeKind entryType, MorphTypeKind type)
    {
        var entryId = await NewEntry("word", entryType);

        await RefusedWithoutATrace<FluentValidation.ValidationException>(entryId, () => Add(entryId, "form", type));
    }

    [Fact]
    public async Task RefusesARootInAnEntryWithComponents()
    {
        var entryId = await NewEntry("word");
        await _fwApi.CreateComplexFormComponent(new() { ComplexFormEntryId = entryId, ComponentEntryId = await NewEntry("part") });

        await RefusedWithoutATrace<FluentValidation.ValidationException>(entryId, () => Add(entryId, "form", MorphTypeKind.Root));
    }

    // Past the validation, so that it fails when the form is already in the entry
    [Fact]
    public async Task AFailureHalfwayLeavesNoForm()
    {
        var entryId = await NewEntry("word");

        await RefusedWithoutATrace<Exception>(entryId, () =>
            _fwApi.AddAllomorph(entryId, Guid.NewGuid(), new MultiString { { "en", "form" }, { "fr", "forme" } }, MorphTypeKind.Stem));
    }

    [Fact]
    public async Task RefusesAnIdThatIsInUse()
    {
        var entryId = await NewEntry("word");
        var otherId = await NewEntry("other");
        var used = (await Add(otherId, "form")).Id;

        await RefusedWithoutATrace<DuplicateObjectException>(entryId, () => Add(entryId, "form", id: used));
        await RefusedWithoutATrace<DuplicateObjectException>(entryId, () => Add(entryId, "form", id: otherId));
        (await Forms(otherId)).Should().Equal("other", "form");
    }

    [Theory]
    [InlineData("word")]
    [InlineData("form")]
    [InlineData("caf\u00e9")]
    public async Task RefusesTheSameFormTwice(string form)
    {
        var entryId = await NewEntry("word");
        await Add(entryId, "form");
        await Add(entryId, "cafe\u0301");

        await RefusedWithoutATrace<FluentValidation.ValidationException>(entryId, () => Add(entryId, form));
        await Add(entryId, form, MorphTypeKind.BoundStem);
        await SaveAndReopen();
        (await Forms(entryId)).Should().HaveCount(4);
    }

    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    public async Task RefusesAFormWithoutText(string form)
    {
        var entryId = await NewEntry("word");
        await RefusedWithoutATrace<FluentValidation.ValidationException>(entryId, () => Add(entryId, form));
    }

    [Fact]
    public async Task RefusesAnUnknownWritingSystem()
    {
        var entryId = await NewEntry("word");
        await RefusedWithoutATrace<FluentValidation.ValidationException>(entryId, () =>
            Api.AddAllomorph(entryId, Guid.NewGuid(), new MultiString { { "fr", "forme" } }, MorphTypeKind.Stem));
    }

    [Fact]
    public async Task DoesNotRenameOrRenumberAnEntryWithoutALexemeForm()
    {
        var homographs = new[] { await NewEntry("word"), await NewEntry("word") };
        var unnamed = await NewEntry(null);
        var formless = await NewEntry("gone");
        UndoableUnitOfWorkHelper.Do("test", "undo test", _fwApi.Cache.ActionHandlerAccessor, () => LcmEntry(formless).LexemeFormOA = null);
        Guid[] all = [.. homographs, unnamed, formless];
        var before = Names(all);

        await RefusedWithoutATrace<FluentValidation.ValidationException>(unnamed, () => Add(unnamed, "word"));
        await RefusedWithoutATrace<FluentValidation.ValidationException>(formless, () => Add(formless, "word"));

        Names(all).Should().Equal(before);
    }

    [Fact]
    public async Task DoesNotRenumberHomographs()
    {
        Guid[] homographs = [await NewEntry("word"), await NewEntry("word")];
        await NewEntry("form");
        var before = Names(homographs);
        before.Select(name => name.Number).Should().BeEquivalentTo([1, 2]);

        await Add(homographs[0], "form");
        await SaveAndReopen();

        Names(homographs).Should().Equal(before);
    }

    [Fact]
    public async Task UndoTakesBackOnlyTheAllomorph()
    {
        var entryId = await NewEntry("word");
        await Add(entryId, "first");
        await Add(entryId, "second");
        var actions = _fwApi.Cache.ActionHandlerAccessor;

        actions.Undo().Should().Be(UndoResult.kuresSuccess);
        (await Forms(entryId)).Should().Equal("word", "first");
        actions.Redo().Should().Be(UndoResult.kuresSuccess);
        (await Forms(entryId)).Should().Equal("word", "first", "second");

        actions.Undo();
        await SaveAndReopen();
        (await Forms(entryId)).Should().Equal("word", "first");
    }

    private (string Name, int Number)[] Names(Guid[] entries) => [.. entries.Select(LcmEntry).Select(e => (e.HomographForm, e.HomographNumber))];

    private async Task RefusedWithoutATrace<TException>(Guid entryId, Func<Task> add) where TException : Exception
    {
        await SaveAndReopen();
        var before = ReadFile();

        await add.Should().ThrowAsync<TException>();
        // another edit, so that there is something to save
        var other = await NewEntry("unrelated");
        await SaveAndReopen();

        var after = ReadFile();
        XNode.DeepEquals(before[entryId], after[entryId]).Should().BeTrue();
        after.Where(rt => !before.ContainsKey(rt.Key) && rt.Key != other)
            .Should().OnlyContain(rt => (Guid)rt.Value.Attribute("ownerguid")! == other);
    }
}
