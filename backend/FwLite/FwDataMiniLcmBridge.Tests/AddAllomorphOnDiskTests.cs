using System.Xml.Linq;
using FluentValidation;
using FwDataMiniLcmBridge.Api;
using FwDataMiniLcmBridge.LcmUtils;
using FwDataMiniLcmBridge.Tests.Fixtures;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using MiniLcm;
using MiniLcm.Exceptions;
using MiniLcm.Models;
using MiniLcm.Normalization;
using MiniLcm.Validators;
using SIL.LCModel;
using SIL.LCModel.Core.KernelInterfaces;
using SIL.LCModel.Core.Text;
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

    private void Edit(Action action) => UndoableUnitOfWorkHelper.Do("test", "undo test", _fwApi.Cache.ActionHandlerAccessor, action);

    private async Task SaveAndReopen()
    {
        _fwApi.Save();
        await _factory.CloseProjectAsync(_project);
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

        var added = await Add(entryId, "sung", id: id);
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
        (await _fwApi.GetAllomorphs(entryId).LastAsync()).Should().BeEquivalentTo(added);
        added.Should().BeEquivalentTo(new Allomorph
        {
            Id = id, EntryId = entryId, Form = { { "en", "sung" } }, MorphType = MorphTypeKind.Stem, Kind = AllomorphKind.Stem,
        });
    }

    [Fact]
    public async Task EveryTypeItOffersFitsTheKindOfForm()
    {
        var added = new List<(Guid Id, MorphTypeKind Type)>();
        foreach (var entryType in Enum.GetValues<MorphTypeKind>().Except([MorphTypeKind.Unknown]))
        {
            var entryId = await NewEntry(entryType == MorphTypeKind.Circumfix ? "a- -b" : "word", entryType);
            var (type, problem) = await Api.GetNewAllomorphType(entryId);
            (type is null).Should().Be(problem is not null);
            if (type is null) continue;
            type.Should().Be(entryType);
            added.Add(((await Add(entryId, "form", type.Value)).Id, type.Value));
        }

        await SaveAndReopen();

        added.Select(a => a.Type).Should().BeEquivalentTo(
        [
            MorphTypeKind.Root, MorphTypeKind.BoundRoot, MorphTypeKind.Stem, MorphTypeKind.BoundStem,
            MorphTypeKind.Prefix, MorphTypeKind.Suffix, MorphTypeKind.Particle, MorphTypeKind.Phrase,
            MorphTypeKind.Clitic, MorphTypeKind.Enclitic, MorphTypeKind.Proclitic,
        ]);
        foreach (var (id, type) in added)
        {
            var form = _fwApi.Cache.ServiceLocator.GetInstance<IMoFormRepository>().GetObject(id);
            (form is IMoAffixAllomorph).Should().Be(type is MorphTypeKind.Prefix or MorphTypeKind.Suffix);
            LcmHelpers.FromLcmMorphType(form.MorphTypeRA).Should().Be(type);
            // what FieldWorks itself offers for this kind of form
            form.ReferenceTargetCandidates(MoFormTags.kflidMorphType).Should().Contain(form.MorphTypeRA);
            form.CheckConstraints(MoFormTags.kflidForm, false, out _).Should().BeTrue();
        }
    }

    // A bound and an unbound form have different conditions, so the parser would stop recognising the lexeme form
    [Theory]
    [InlineData(MorphTypeKind.Stem, MorphTypeKind.BoundStem)]
    [InlineData(MorphTypeKind.BoundStem, MorphTypeKind.Stem)]
    [InlineData(MorphTypeKind.Stem, MorphTypeKind.Root)]
    [InlineData(MorphTypeKind.Stem, MorphTypeKind.Suffix)]
    [InlineData(MorphTypeKind.Suffix, MorphTypeKind.Stem)]
    [InlineData(MorphTypeKind.Suffix, MorphTypeKind.Prefix)]
    [InlineData(MorphTypeKind.Stem, MorphTypeKind.Unknown)]
    [InlineData(MorphTypeKind.Circumfix, MorphTypeKind.Circumfix)]
    [InlineData(MorphTypeKind.Circumfix, MorphTypeKind.Prefix)]
    [InlineData(MorphTypeKind.Infix, MorphTypeKind.Infix)]
    public async Task RefusesAnotherTypeThanTheLexemeForms(MorphTypeKind entryType, MorphTypeKind type)
    {
        var entryId = await NewEntry("word", entryType);

        await RefusedWithoutATrace<ValidationException>(entryId, () => Add(entryId, "form", type));
    }

    [Fact]
    public async Task FollowsTheLexemeFormAndNotTheTypeOfTheEntry()
    {
        var entryId = await NewEntry("word");
        await Add(entryId, "form");
        Edit(() => LcmEntry(entryId).LexemeFormOA.MorphTypeRA = null);
        (await _fwApi.GetEntry(entryId))!.MorphType.Should().NotBe(MorphTypeKind.Suffix);

        (await Api.GetNewAllomorphType(entryId)).Should().Be(new NewAllomorphType(null, NewAllomorphProblem.MorphType));
        await RefusedWithoutATrace<ValidationException>(entryId, () => Add(entryId, "other"));
    }

    public static readonly TheoryData<string> Conditions = ["stem environment", "affix environment", "position", "inflection class", "part of speech", "features", "pattern", "affix process"];

    // The new form has none, so the parser would prefer it wherever the lexeme form fits
    [Theory]
    [MemberData(nameof(Conditions))]
    public async Task RefusesWhenTheLexemeFormHasConditions(string condition)
    {
        var type = condition == "stem environment" ? MorphTypeKind.Stem : MorphTypeKind.Suffix;
        var entryId = await NewEntry("word", type);
        (await Api.GetNewAllomorphType(entryId)).Should().Be(new NewAllomorphType(type, null));
        Edit(() => AddCondition(LcmEntry(entryId), condition));

        (await Api.GetNewAllomorphType(entryId)).Should().Be(new NewAllomorphType(null, NewAllomorphProblem.LexemeFormHasConditions));
        await RefusedWithoutATrace<ValidationException>(entryId, () => Add(entryId, "form", type));
    }

    private void AddCondition(ILexEntry entry, string condition)
    {
        var services = _fwApi.Cache.ServiceLocator;
        var affix = entry.LexemeFormOA as IMoAffixAllomorph;
        switch (condition)
        {
            case "stem environment": ((IMoStemAllomorph)entry.LexemeFormOA).PhoneEnvRC.Add(NewEnvironment()); break;
            case "affix environment": affix!.PhoneEnvRC.Add(NewEnvironment()); break;
            case "position": affix!.PositionRS.Add(NewEnvironment()); break;
            case "inflection class":
                var inflectionClass = services.GetInstance<IMoInflClassFactory>().Create();
                NewPartOfSpeech().InflectionClassesOC.Add(inflectionClass);
                affix!.InflectionClassesRC.Add(inflectionClass);
                break;
            case "part of speech": affix!.MsEnvPartOfSpeechRA = NewPartOfSpeech(); break;
            case "features":
                var feature = services.GetInstance<IFsClosedFeatureFactory>().Create();
                _fwApi.Cache.LangProject.MsFeatureSystemOA.FeaturesOC.Add(feature);
                affix!.MsEnvFeaturesOA = services.GetInstance<IFsFeatStrucFactory>().Create();
                var value = services.GetInstance<IFsClosedValueFactory>().Create();
                affix.MsEnvFeaturesOA.FeatureSpecsOC.Add(value);
                value.FeatureRA = feature;
                break;
            case "pattern": affix!.Form.VernacularDefaultWritingSystem = TsStringUtils.MakeString("[C^1][V^1]", _fwApi.Cache.DefaultVernWs); break;
            case "affix process":
                var process = services.GetInstance<IMoAffixProcessFactory>().Create();
                entry.ReplaceMoForm(affix, process);
                process.MorphTypeRA = services.GetInstance<IMoMorphTypeRepository>().GetObject(MoMorphTypeTags.kguidMorphSuffix);
                break;
            default: throw new ArgumentOutOfRangeException(nameof(condition));
        }
    }

    private IPhEnvironment NewEnvironment()
    {
        var environment = _fwApi.Cache.ServiceLocator.GetInstance<IPhEnvironmentFactory>().Create();
        _fwApi.Cache.LangProject.PhonologicalDataOA.EnvironmentsOS.Add(environment);
        environment.StringRepresentation = TsStringUtils.MakeString("/ _ a", _fwApi.Cache.DefaultVernWs);
        return environment;
    }

    private IPartOfSpeech NewPartOfSpeech()
    {
        var partOfSpeech = _fwApi.Cache.ServiceLocator.GetInstance<IPartOfSpeechFactory>().Create();
        _fwApi.Cache.LangProject.PartsOfSpeechOA.PossibilitiesOS.Add(partOfSpeech);
        return partOfSpeech;
    }

    [Fact]
    public async Task RefusesAPattern()
    {
        var entryId = await NewEntry("word", MorphTypeKind.Suffix);

        await RefusedWithoutATrace<ValidationException>(entryId, () => Add(entryId, "[C^1][V^1]", MorphTypeKind.Suffix));
    }

    [Fact]
    public async Task RefusesAnIdThatIsInUse()
    {
        var entryId = await NewEntry("word");
        var otherId = await NewEntry("other");
        var used = (await Add(otherId, "form")).Id;

        await RefusedWithoutATrace<DuplicateObjectException>(entryId, () => Add(entryId, "form", id: used));
        await RefusedWithoutATrace<DuplicateObjectException>(entryId, () => Add(entryId, "form", id: otherId));
        await RefusedWithoutATrace<ValidationException>(entryId, () => Add(entryId, "form", id: Guid.Empty));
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

        await RefusedWithoutATrace<ValidationException>(entryId, () => Add(entryId, form));
    }

    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData(null)]
    public async Task RefusesAFormWithoutText(string? form)
    {
        var entryId = await NewEntry("word");
        MultiString text = [];
        if (form is not null) text["en"] = form;
        await RefusedWithoutATrace<ValidationException>(entryId, () =>
            Api.AddAllomorph(entryId, Guid.NewGuid(), text, MorphTypeKind.Stem));
    }

    [Theory]
    [InlineData("fr")]
    [InlineData("en-Zxxx-x-audio")]
    public async Task RefusesAWritingSystemWithoutVernacularText(string wsId)
    {
        await _fwApi.CreateWritingSystem(new WritingSystem
        {
            Id = Guid.NewGuid(), WsId = "en-Zxxx-x-audio", Type = WritingSystemType.Vernacular, Name = "Audio", Abbreviation = "Aud", Font = "Charis SIL",
        });
        var entryId = await NewEntry("word");
        await RefusedWithoutATrace<ValidationException>(entryId, () =>
            Api.AddAllomorph(entryId, Guid.NewGuid(), new MultiString { { "en", "form" }, { wsId, "forme" } }, MorphTypeKind.Stem));
    }

    // FieldWorks takes the headword from the first allomorph where the entry has no form of its own
    [Fact]
    public async Task RefusesARecordingBesideARecordedLexemeForm()
    {
        const string audio = "en-Zxxx-x-audio";
        await _fwApi.CreateWritingSystem(new WritingSystem
        {
            Id = Guid.NewGuid(), WsId = audio, Type = WritingSystemType.Vernacular, Name = "English (Audio)", Abbreviation = "EnA", Font = "Charis SIL",
        });
        var entryId = await NewEntry("word");
        Edit(() => LcmEntry(entryId).LexemeFormOA.Form.set_String(_fwApi.Cache.WritingSystemFactory.GetWsFromStr(audio), "word.wav"));

        await RefusedWithoutATrace<ValidationException>(entryId, () =>
            Api.AddAllomorph(entryId, Guid.NewGuid(), new MultiString { { "en", "form" }, { audio, "form.wav" } }, MorphTypeKind.Stem));
    }

    [Fact]
    public async Task DoesNotAddAHeadwordInAnotherWritingSystem()
    {
        await _fwApi.CreateWritingSystem(new WritingSystem
        {
            Id = Guid.NewGuid(), WsId = "es", Type = WritingSystemType.Vernacular, Name = "Spanish", Abbreviation = "Es", Font = "Charis SIL",
        });
        var entryId = await NewEntry("word");
        var text = new MultiString { { "en", "form" }, { "es", "forma" } };
        var before = HeadWord();

        await RefusedWithoutATrace<ValidationException>(entryId, () => Api.AddAllomorph(entryId, Guid.NewGuid(), text, MorphTypeKind.Stem));
        HeadWord().Should().Be(before);

        Edit(() => LcmEntry(entryId).LexemeFormOA.Form.set_String(_fwApi.Cache.WritingSystemFactory.GetWsFromStr("es"), "palabra"));
        before = HeadWord();
        await Api.AddAllomorph(entryId, Guid.NewGuid(), text, MorphTypeKind.Stem);
        await SaveAndReopen();
        HeadWord().Should().Be(before).And.Contain("palabra");
        (await _fwApi.GetAllomorphs(entryId).LastAsync()).Form.Should().BeEquivalentTo(text);

        string HeadWord() => LcmEntry(entryId).HeadWordForWs(_fwApi.Cache.WritingSystemFactory.GetWsFromStr("es")).Text;
    }

    [Fact]
    public async Task FormsThatDifferInOneWritingSystemAreNotTheSame()
    {
        await _fwApi.CreateWritingSystem(new WritingSystem
        {
            Id = Guid.NewGuid(), WsId = "es", Type = WritingSystemType.Vernacular, Name = "Spanish", Abbreviation = "Es", Font = "Charis SIL",
        });
        var entryId = (await _fwApi.CreateEntry(new Entry { LexemeForm = { { "en", "word" }, { "es", "palabra" } }, MorphType = MorphTypeKind.Stem })).Id;
        await AddBoth("form", "forma");

        await AddBoth("form", "otra");
        await RefusedWithoutATrace<ValidationException>(entryId, () => Add(entryId, "form"));
        await RefusedWithoutATrace<ValidationException>(entryId, () => AddBoth("other", " "));
        (await Forms(entryId)).Should().Equal("word", "form", "form");

        Task AddBoth(string en, string es) =>
            Api.AddAllomorph(entryId, Guid.NewGuid(), new MultiString { { "en", en }, { "es", es } }, MorphTypeKind.Stem);
    }

    [Fact]
    public async Task TheSameTextWithAnotherTypeIsNotTheSame()
    {
        var entryId = await NewEntry("word");
        await Add(entryId, "form");
        Edit(() => LcmEntry(entryId).AlternateFormsOS[0].MorphTypeRA =
            _fwApi.Cache.ServiceLocator.GetInstance<IMoMorphTypeRepository>().GetObject(MoMorphTypeTags.kguidMorphBoundStem));

        await Add(entryId, "form");

        (await _fwApi.GetAllomorphs(entryId).Select(a => a.MorphType).ToArrayAsync())
            .Should().Equal(MorphTypeKind.Stem, MorphTypeKind.BoundStem, MorphTypeKind.Stem);
    }

    [Fact]
    public async Task NormalizesTheText()
    {
        var entryId = await NewEntry("word");

        var added = await new MiniLcmApiWriteNormalizationWrapperFactory().Create(_fwApi)
            .AddAllomorph(entryId, Guid.NewGuid(), new MultiString { { "en", "caf\u00e9" } }, MorphTypeKind.Stem);

        added.Form["en"].Should().Be("cafe\u0301");
    }

    [Fact]
    public async Task DoesNotRenameOrRenumberAnEntryWithoutALexemeForm()
    {
        var homographs = new[] { await NewEntry("word"), await NewEntry("word") };
        var unnamed = await NewEntry(null);
        (await Api.GetNewAllomorphType(unnamed)).Problem.Should().BeNull("the lexeme form can be filled in meanwhile");
        var formless = await NewEntry("gone");
        Edit(() => LcmEntry(formless).LexemeFormOA = null);
        Guid[] all = [.. homographs, unnamed, formless];
        var before = Names(all);

        await RefusedWithoutATrace<ValidationException>(unnamed, () => Add(unnamed, "word"));
        await RefusedWithoutATrace<ValidationException>(formless, () => Add(formless, "word"));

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
