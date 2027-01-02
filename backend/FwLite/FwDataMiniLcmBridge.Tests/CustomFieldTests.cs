using FwDataMiniLcmBridge.Tests.MiniLcmTests;
using System.Xml.Linq;
using FluentAssertions.Execution;
using FwDataMiniLcmBridge.Api;
using FwDataMiniLcmBridge.LcmUtils;
using FwDataMiniLcmBridge.Tests.Fixtures;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using MiniLcm.Exceptions;
using MiniLcm.Media;
using MiniLcm.Models;
using SIL.LCModel;
using SIL.LCModel.Application;
using SIL.LCModel.Core.Cellar;
using SIL.LCModel.Core.Text;
using SIL.LCModel.DomainServices;
using SIL.LCModel.Infrastructure;

namespace FwDataMiniLcmBridge.Tests;

/// <summary>On disk, because what matters most is what ends up in the file</summary>
public class CustomFieldTests : IAsyncLifetime
{
    private readonly ServiceProvider _services;
    private readonly FwDataProject _project;
    private readonly FwDataBridgeConfig _config;
    private readonly Guid _entryId = Guid.NewGuid();
    private readonly Guid _senseId = Guid.NewGuid();
    private readonly Guid _exampleId = Guid.NewGuid();

    public CustomFieldTests()
    {
        _services = new ServiceCollection().AddTestFwDataBridge(mockProjectLoader: false).BuildServiceProvider();
        _config = _services.GetRequiredService<IOptions<FwDataBridgeConfig>>().Value;
        _config.ReadCustomFieldValues = true;
        Directory.CreateDirectory(_config.ProjectsFolder);
        _project = new FwDataProject($"custom-fields_{Guid.NewGuid()}", _config.ProjectsFolder);
        _services.GetRequiredService<IProjectLoader>().NewProject(_project, "en", "en").Dispose();
    }

    private FwDataFactory Factory => _services.GetRequiredService<FwDataFactory>();
    private FwDataMiniLcmApi Api => Factory.GetFwDataMiniLcmApi(_project, false);

    public async Task InitializeAsync()
    {
        await Api.CreateWritingSystem(new WritingSystem { Id = Guid.NewGuid(), WsId = "fr", Name = "fr", Abbreviation = "fr", Font = "Arial", Type = WritingSystemType.Analysis });
        await Api.CreateEntry(new Entry
        {
            Id = _entryId, LexemeForm = { ["en"] = "word" },
            Senses = [new Sense { Id = _senseId, Gloss = { ["en"] = "gloss" }, ExampleSentences = [new ExampleSentence { Id = _exampleId }] }]
        });
    }

    public async Task DisposeAsync()
    {
        await Factory.CloseProjectAsync(_project);
        await _services.DisposeAsync();
        Directory.Delete(_project.ProjectFolder, true);
    }

    private static void Do(LcmCache cache, Action action) => NonUndoableUnitOfWorkHelper.Do(cache.ActionHandlerAccessor, action);

    /// <summary>The way FieldWorks's own dialog makes a field</summary>
    private int AddField(int classId, string name, CellarPropertyType type, int wsSelector = 0, int destination = 0, Guid list = default)
    {
        var cache = Api.Cache;
        var field = new FieldDescription(cache)
        {
            Class = classId, Name = name, Userlabel = "Label of " + name, HelpString = "", Type = type, WsSelector = wsSelector, DstCls = destination, ListRootId = list
        };
        Do(cache, field.UpdateCustomField);
        return field.Id;
    }

    private void DeleteOnlyField()
    {
        FieldDescription.ClearDataAbout();
        var field = FieldDescription.FieldDescriptors(Api.Cache).Single(f => f.IsCustomField);
        field.MarkForDeletion = true;
        Do(Api.Cache, field.UpdateCustomField);
    }

    private static Guid Id(string name, string type, string @class = CustomFieldClass.Sense) => CustomFieldDefinition.MakeId(@class, type, name);

    private Task Set(Guid fieldId, string ws, RichString? text) => Api.SetCustomFieldTexts<Sense>(_entryId, _senseId, [new(fieldId, ws, text)]);

    private async Task<Dictionary<Guid, RichMultiString>> Read() => (await Api.GetSense(_senseId))!.CustomFields!.Texts;

    /// <summary>Saves, closes and returns the custom fields and values in the file. The next use of the api reads that file</summary>
    private async Task<string[]> SaveAndClose()
    {
        Api.Save();
        await Factory.CloseProjectAsync(_project);
        var file = XDocument.Load(_project.FilePath);
        return
        [
            .. file.Descendants("CustomField").Select(e => e.ToString(SaveOptions.DisableFormatting)).Order(),
            .. file.Descendants("Custom").Select(e => $"{e.Parent!.Attribute("class")!.Value} {e.ToString(SaveOptions.DisableFormatting)}").Order()
        ];
    }

    private static RichString TwoLanguages() => new([
        new RichSpan { Text = "deux ", Ws = "fr" }, new RichSpan { Text = "two", Ws = "en", Bold = RichTextToggle.On }
    ]);

    private Guid PartsOfSpeechList => Api.Cache.LangProject.PartsOfSpeechOA.Guid;

    /// <summary>A field of every type FieldWorks's dialog offers, with values in those we don't support</summary>
    private void AddUnsupportedFields()
    {
        var date = AddField(LexSenseTags.kClassId, "Date", CellarPropertyType.GenDate);
        var number = AddField(LexSenseTags.kClassId, "Number", CellarPropertyType.Integer);
        var paragraphs = AddField(LexSenseTags.kClassId, "Paragraphs", CellarPropertyType.OwningAtomic, WritingSystemServices.kwsAnal, StTextTags.kClassId);
        var item = AddField(LexSenseTags.kClassId, "Item", CellarPropertyType.ReferenceAtomic, 0, CmPossibilityTags.kClassId, PartsOfSpeechList);
        var items = AddField(LexSenseTags.kClassId, "Items", CellarPropertyType.ReferenceCollection, 0, CmPossibilityTags.kClassId, PartsOfSpeechList);
        var cache = Api.Cache;
        var data = cache.DomainDataByFlid;
        var sense = cache.ServiceLocator.GetInstance<ILexSenseRepository>().GetObject(_senseId);
        Do(cache, () =>
        {
            var pos = cache.ServiceLocator.GetInstance<IPartOfSpeechFactory>().Create();
            cache.LangProject.PartsOfSpeechOA.PossibilitiesOS.Add(pos);
            ((ISilDataAccessManaged)data).SetGenDate(sense.Hvo, date, new GenDate(GenDate.PrecisionType.Exact, 2, 3, 1950, true));
            data.SetInt(sense.Hvo, number, 7);
            data.SetObjProp(sense.Hvo, item, pos.Hvo);
            data.Replace(sense.Hvo, items, 0, 0, [pos.Hvo], 1);
            var text = (IStText)cache.ServiceLocator.GetObject(data.MakeNewObject(StTextTags.kClassId, sense.Hvo, paragraphs, -2));
            ((IStTxtPara)text.AddNewTextPara(null)).Contents = TsStringUtils.MakeString("paragraph", cache.DefaultAnalWs);
        });
    }

    [Fact]
    public void ReadingIsOn_ForProjectsOpenedDirectly()
    {
        new FwDataBridgeConfig().ReadCustomFieldValues.Should().BeTrue();
    }

    /// <summary>The viewer's custom-fields.ts has the same numbers, and shows a field in the wrong languages if they differ</summary>
    [Fact]
    public void TheNumbersOfFieldWorksWritingSystemChoices_AreTheOnesTheViewerKnows()
    {
        int[] choices =
        [
            WritingSystemServices.kwsAnal, WritingSystemServices.kwsVern, WritingSystemServices.kwsAnals,
            WritingSystemServices.kwsVerns, WritingSystemServices.kwsAnalVerns, WritingSystemServices.kwsVernAnals
        ];
        choices.Should().Equal(-1, -2, -3, -4, -5, -6);
    }

    [Fact]
    public async Task Definitions_AreReadAsFieldWorksHasThem()
    {
        AddField(LexSenseTags.kClassId, "Speaker", CellarPropertyType.MultiUnicode, WritingSystemServices.kwsAnalVerns);
        AddField(LexEntryTags.kClassId, "Speaker", CellarPropertyType.String, WritingSystemServices.kwsVern);
        AddField(LexExampleSentenceTags.kClassId, "Speaker", CellarPropertyType.MultiString, WritingSystemServices.kwsAnals);
        AddField(MoStemAllomorphTags.kClassId, "Allomorph", CellarPropertyType.String, WritingSystemServices.kwsAnal);
        AddUnsupportedFields();

        CustomFieldDefinition Field(string @class, string type, string name, int ws, bool synced, string? destination = null, Guid? list = null) => new()
        {
            Id = CustomFieldDefinition.MakeId(@class, type, name), Class = @class, Type = type, Name = name, Label = "Label of " + name, WsSelector = ws,
            DestinationClass = destination, ListId = list, ValuesAreSynced = synced
        };
        var list = PartsOfSpeechList;
        CustomFieldDefinition[] expected =
        [
            Field("LexEntry", "String", "Speaker", -2, true), Field("LexSense", "MultiUnicode", "Speaker", -5, true), Field("LexExampleSentence", "MultiString", "Speaker", -3, true),
            Field("LexSense", "GenDate", "Date", 0, false), Field("LexSense", "Integer", "Number", 0, false), Field("LexSense", "OA", "Paragraphs", -1, false, "StText"),
            Field("LexSense", "RA", "Item", 0, false, "CmPossibility", list), Field("LexSense", "RC", "Items", 0, false, "CmPossibility", list)
        ];
        (await Api.GetCustomFieldDefinitions().ToArrayAsync()).Should().BeEquivalentTo(expected);
        await SaveAndClose();
        XDocument.Load(_project.FilePath).Descendants("CustomField").Select(e => (e.Attribute("class")!.Value, e.Attribute("type")!.Value, e.Attribute("name")!.Value))
            .Should().Contain(expected.Select(f => (f.Class, f.Type, f.Name)), "that is how FieldWorks writes them");
        (await Api.GetCustomFieldDefinitions().ToArrayAsync()).Should().BeEquivalentTo(expected, "the numeric ids are given out again at each load, ours are the same");
    }

    [Fact]
    public async Task AListFieldRemadeWithAnotherList_HasTheSameIdAndTheNewList()
    {
        AddField(LexSenseTags.kClassId, "Item", CellarPropertyType.ReferenceAtomic, 0, CmPossibilityTags.kClassId, PartsOfSpeechList);
        var before = await Api.GetCustomFieldDefinitions().SingleAsync();
        DeleteOnlyField();
        var otherList = Api.Cache.LangProject.SemanticDomainListOA.Guid;
        AddField(LexSenseTags.kClassId, "Item", CellarPropertyType.ReferenceAtomic, 0, CmSemanticDomainTags.kClassId, otherList);

        (await Api.GetCustomFieldDefinitions().SingleAsync()).Should().Be(before with { ListId = otherList, DestinationClass = "CmSemanticDomain" });
    }

    [Fact]
    public async Task AListFieldWithoutAKnownList_IsRead()
    {
        var goneList = new Guid("33333333-3333-3333-3333-333333333333");
        AddField(LexSenseTags.kClassId, "Item", CellarPropertyType.ReferenceAtomic, 0, CmPossibilityTags.kClassId, goneList);
        var field = await Api.GetCustomFieldDefinitions().SingleAsync();
        (field.DestinationClass, field.ListId).Should().Be(("CmPossibility", goneList));

        DeleteOnlyField();
        // Class 0 is the base of all others, and FieldWorks writes nothing for it
        AddField(LexSenseTags.kClassId, "Item", CellarPropertyType.ReferenceAtomic);
        field = await Api.GetCustomFieldDefinitions().SingleAsync();
        (field.DestinationClass, field.ListId).Should().Be((null, null));
    }

    /// <summary>
    /// The spelling is part of the ids, which are stored for good. If this fails, fix the code.
    /// The ids are made with another implementation (Python's uuid5)
    /// </summary>
    [Fact]
    public async Task ATypeIsSpelledAsInTheFile_AndItsIdNeverChanges()
    {
        (CellarPropertyType Type, string Spelling, string Id)[] types =
        [
            (CellarPropertyType.Boolean, "Boolean", "b420a0cf-9abe-561f-9f29-3a3119afe701"),
            (CellarPropertyType.Integer, "Integer", "6e37e73d-f579-5611-9f73-ecb6f64e6f38"),
            (CellarPropertyType.Numeric, "Numeric", "928b7918-5409-57b5-921c-e9f5b7033d55"),
            (CellarPropertyType.Float, "Float", "ed45bf57-331d-5886-9888-2873c0d97157"),
            (CellarPropertyType.Time, "Time", "83871e2e-3536-56b0-bc2f-63456c36779e"),
            (CellarPropertyType.Guid, "Guid", "d42bb41f-bba9-56f8-9ad1-5d5e0ca1b9fd"),
            (CellarPropertyType.Image, "Image", "68fed7f2-1b0e-5690-8167-7ff9c4b3fc24"),
            (CellarPropertyType.GenDate, "GenDate", "e06adf5d-29bf-5d81-b00f-93da3701879f"),
            (CellarPropertyType.Binary, "Binary", "76126f9f-b3f6-57a4-8a92-df9d3daea6e0"),
            (CellarPropertyType.String, "String", "8319838c-b155-5272-9a7c-38958fcf1067"),
            (CellarPropertyType.MultiString, "MultiString", "cc55d2f1-c9a6-5889-a53a-9a9ba6326afa"),
            (CellarPropertyType.Unicode, "Unicode", "bee8d711-509f-5336-94bb-5e0ff55783cd"),
            (CellarPropertyType.MultiUnicode, "MultiUnicode", "bce3ca36-fddd-5539-8cd4-5c70ecbbf8fc"),
            (CellarPropertyType.OwningAtomic, "OA", "5692a5c2-469b-54e4-9da4-64c697c91fd8"),
            (CellarPropertyType.ReferenceAtomic, "RA", "410e7e93-3047-55a6-9692-fa08599cc7e4"),
            (CellarPropertyType.OwningCollection, "OC", "b7668a44-6301-5f72-8600-fea50996d933"),
            (CellarPropertyType.ReferenceCollection, "RC", "573e0f59-b526-5266-bf7c-f792d1ae0e20"),
            (CellarPropertyType.OwningSequence, "OS", "c850152a-11fb-589f-af19-54e9602a1381"),
            (CellarPropertyType.ReferenceSequence, "RS", "c42c14e8-ab19-58e7-872b-2eea40d4cf69"),
        ];
        types.Select(t => t.Type).Should().BeEquivalentTo(Enum.GetValues<CellarPropertyType>().Except([CellarPropertyType.Nil, CellarPropertyType.Lim]).Distinct());
        // One project for all: making one takes a second
        foreach (var (type, spelling, id) in types)
        {
            AddField(LexSenseTags.kClassId, "Speaker", type, 0, type >= CellarPropertyType.MinObj ? CmPossibilityTags.kClassId : 0);

            var field = await Api.GetCustomFieldDefinitions().SingleAsync();

            (field.Type, field.Id).Should().Be((spelling, new Guid(id)));
            // liblcm can't save an object that has one of these, so no project does
            if (type is not (CellarPropertyType.Numeric or CellarPropertyType.Float))
                (await SaveAndClose()).Single(e => e.StartsWith("<CustomField ")).Should().Contain($"type=\"{spelling}\"");
            DeleteOnlyField();
        }
    }

    [Fact]
    public async Task ANameHasOneId_HoweverItsAccentsAreStored()
    {
        foreach (var name in new[] { "Caf\u00e9", "Cafe\u0301" })
        {
            AddField(LexSenseTags.kClassId, name, CellarPropertyType.ReferenceAtomic, 0, CmPossibilityTags.kClassId, PartsOfSpeechList);

            var field = await Api.GetCustomFieldDefinitions().SingleAsync();

            field.Id.Should().Be(new Guid("d21b2894-9525-5b6b-b76b-c5baef9a4457"));
            field.Name.Should().Be(name, "that is what FieldWorks calls it");
            DeleteOnlyField();
        }
    }

    /// <summary>When this fails, FieldWorks knows something new about its fields: decide whether FW Lite has to store it, and add it to ADR 0003</summary>
    [Fact]
    public async Task AllThatFieldWorksKeepsAboutAField_IsStoredOrLeftOutOnPurpose()
    {
        var field = new FieldDescription(Api.Cache)
        {
            Class = LexSenseTags.kClassId, Name = "Item", Userlabel = "Label", HelpString = "Help", Type = CellarPropertyType.ReferenceAtomic,
            WsSelector = WritingSystemServices.kwsAnals, DstCls = CmPossibilityTags.kClassId, ListRootId = PartsOfSpeechList,
            Min = 1, Max = 2, Big = true, XmlUI = "<xml/>"
        };
        Do(Api.Cache, field.UpdateCustomField);

        typeof(FieldDescription).GetProperties().Select(p => p.Name).Should().BeEquivalentTo(
            // stored
            "Class", "Type", "Name", "Userlabel", "HelpString", "WsSelector", "DstCls", "ListRootId",
            // FieldWorks doesn't write these to its file
            "Min", "Max", "Big", "XmlUI", "CustomId",
            // given out again at each load, or the state of an edit
            "Id", "Custom", "IsCustomField", "IsDirty", "IsInstalled", "MarkForDeletion", "DataOccurrenceCount");
        var element = XElement.Parse((await SaveAndClose()).Single(e => e.StartsWith("<CustomField ")));
        element.Attributes().Select(a => a.Name.LocalName).Should().BeEquivalentTo("class", "type", "name", "label", "helpString", "wsSelector", "destclass", "listRoot");
        element.HasElements.Should().BeFalse();
    }

    [Fact]
    public async Task ARename_KeepsTheIdAndTheValues()
    {
        AddField(LexSenseTags.kClassId, "Speaker", CellarPropertyType.MultiUnicode, WritingSystemServices.kwsAnals);
        await Set(Id("Speaker", "MultiUnicode"), "en", new RichString("text"));
        var field = Api.Cache.GetCustomField(LexSenseTags.kClassId, "Speaker");
        field.Userlabel = "Sprecher";
        Do(Api.Cache, field.UpdateCustomField);

        (await Api.GetCustomFieldDefinitions().SingleAsync()).Should().BeEquivalentTo(new { Id = Id("Speaker", "MultiUnicode"), Name = "Speaker", Label = "Sprecher" });
        (await Read()).Keys.Should().Equal(Id("Speaker", "MultiUnicode"));
    }

    [Theory]
    [InlineData(CellarPropertyType.String)]
    [InlineData(CellarPropertyType.MultiUnicode)]
    [InlineData(CellarPropertyType.MultiString)]
    public async Task Texts_AreTheSameAfterSavingAndLoading(CellarPropertyType type)
    {
        foreach (var classId in new[] { LexEntryTags.kClassId, LexSenseTags.kClassId, LexExampleSentenceTags.kClassId })
            AddField(classId, "Text", type, WritingSystemServices.kwsAnal);
        // What Lite would store too
        CustomFieldValues Expected(string @class)
        {
            var field = new CustomFieldDefinition { Id = Id("Text", type.ToString(), @class), Class = @class, Type = type.ToString(), Name = "Text", Label = "Text" };
            var values = new CustomFieldValues();
            values.SetText(field, "en", new RichString("one", "en"));
            values.SetText(field, "fr", TwoLanguages());
            return values;
        }

        CustomFieldText[] Texts(string @class) => [new(Id("Text", type.ToString(), @class), "en", new RichString("one")), new(Id("Text", type.ToString(), @class), "fr", TwoLanguages())];
        await Api.SetCustomFieldTexts<Entry>(_entryId, _entryId, Texts(CustomFieldClass.Entry));
        await Api.SetCustomFieldTexts<Sense>(_entryId, _senseId, Texts(CustomFieldClass.Sense));
        await Api.SetCustomFieldTexts<ExampleSentence>(_entryId, _exampleId, Texts(CustomFieldClass.ExampleSentence));

        foreach (var reload in new[] { false, true })
        {
            if (reload) await SaveAndClose();
            var entry = (await Api.GetEntry(_entryId))!;
            using var _ = new AssertionScope(reload ? "loaded" : "in memory");
            entry.CustomFields.Should().BeEquivalentTo(Expected(CustomFieldClass.Entry));
            entry.Senses[0].CustomFields.Should().BeEquivalentTo(Expected(CustomFieldClass.Sense));
            entry.Senses[0].ExampleSentences[0].CustomFields.Should().BeEquivalentTo(Expected(CustomFieldClass.ExampleSentence));
        }
    }

    [Fact]
    public async Task ANewEntry_IsCreatedWithItsTexts()
    {
        CustomFieldValues Values(int classId, string @class)
        {
            AddField(classId, "Text", CellarPropertyType.MultiUnicode, WritingSystemServices.kwsAnals);
            return new() { Texts = { [Id("Text", "MultiUnicode", @class)] = new() { ["en"] = new RichString(@class) } } };
        }

        var entry = new Entry
        {
            Id = Guid.NewGuid(), LexemeForm = { ["en"] = "new" }, CustomFields = Values(LexEntryTags.kClassId, CustomFieldClass.Entry),
            Senses =
            [
                new Sense
                {
                    Id = Guid.NewGuid(), CustomFields = Values(LexSenseTags.kClassId, CustomFieldClass.Sense),
                    ExampleSentences = [new ExampleSentence { Id = Guid.NewGuid(), CustomFields = Values(LexExampleSentenceTags.kClassId, CustomFieldClass.ExampleSentence) }]
                }
            ]
        };
        await Api.CreateEntry(entry.Copy());
        await SaveAndClose();
        var created = (await Api.GetEntry(entry.Id))!;
        created.CustomFields.Should().BeEquivalentTo(entry.CustomFields);
        created.Senses[0].CustomFields.Should().BeEquivalentTo(entry.Senses[0].CustomFields);
        created.Senses[0].ExampleSentences[0].CustomFields.Should().BeEquivalentTo(entry.Senses[0].ExampleSentences[0].CustomFields);
    }

    /// <summary>In sena-3 every value of a field for the first analysis language, which is Portuguese, is in English</summary>
    [Fact]
    public async Task ASingleText_IsFiledUnderTheLanguageOfItsFirstRun()
    {
        var flid = AddField(LexSenseTags.kClassId, "Text", CellarPropertyType.String, WritingSystemServices.kwsAnal);
        var fieldId = Id("Text", "String");
        var cache = Api.Cache;
        var hvo = cache.ServiceLocator.GetInstance<ILexSenseRepository>().GetObject(_senseId).Hvo;
        Do(cache, () => cache.DomainDataByFlid.SetString(hvo, flid, TsStringUtils.MakeString("un", cache.ServiceLocator.WritingSystemManager.GetWsFromStr("fr"))));
        (await Read())[fieldId].Keys.Should().Equal("fr");

        await Set(fieldId, "en", null);
        (await Read())[fieldId]["fr"].GetPlainText().Should().Be("un", "there is no English text to clear");
        await Set(fieldId, "fr", null);
        (await Read()).Should().BeEmpty();
        await Set(fieldId, "en", new RichString("one"));
        (await Read())[fieldId].Keys.Should().Equal("en");
    }

    private const string AudioWs = "en-Zxxx-x-audio";

    [Fact]
    public async Task ASingleTextThatSomebodyElseWroteInAnotherLanguage_IsNotReplacedUnseen()
    {
        AddField(LexSenseTags.kClassId, "Single", CellarPropertyType.String, WritingSystemServices.kwsAnal);
        var field = Id("Single", "String");
        var before = (await Api.GetEntry(_entryId))!;
        await Set(field, "fr", new RichString("theirs"));
        var own = before.Copy();
        own.Senses.Single(s => s.Id == _senseId).CustomFields!.Texts[field] = new() { ["en"] = new RichString("mine", "en") };

        var refusal = await FluentActions.Awaiting(() => Api.UpdateEntry(before, own, api: null, onlyIfStill: before)).Should().ThrowAsync<ChangedMeanwhileException>();
        (await Read())[field].Values.Single().GetPlainText().Should().Be("theirs");

        await Api.UpdateEntry(before, own, api: null, onlyIfStill: refusal.Which.Current);
        (await Read())[field].Values.Single().GetPlainText().Should().Be("mine");
    }

    [Fact]
    public async Task ARecordingThatIsNotThereYet_KeepsTheTextItReplaces()
    {
        await Api.CreateWritingSystem(new WritingSystem { Id = Guid.NewGuid(), WsId = AudioWs, Name = "audio", Abbreviation = "audio", Font = "Arial", Type = WritingSystemType.Analysis });
        AddField(LexSenseTags.kClassId, "Text", CellarPropertyType.String, WritingSystemServices.kwsAnal);
        var fieldId = Id("Text", "String");
        await Set(fieldId, "en", new RichString("one"));
        var before = new CustomFieldValues { Texts = await Read() };
        var after = new CustomFieldValues { Texts = { [fieldId] = new() { [AudioWs] = new RichString(MediaUri.NotFoundString, AudioWs) } } };

        await Api.SetCustomFieldTexts<Sense>(_entryId, _senseId, CustomFieldValues.Diff(before, after));
        (await Read())[fieldId]["en"].GetPlainText().Should().Be("one");
    }

    [Fact]
    public async Task ATextThatStartsInAnAudioLanguage_IsTheSameAfterWritingItBack()
    {
        await Api.CreateWritingSystem(new WritingSystem { Id = Guid.NewGuid(), WsId = AudioWs, Name = "audio", Abbreviation = "audio", Font = "Arial", Type = WritingSystemType.Analysis });
        AddField(LexSenseTags.kClassId, "Text", CellarPropertyType.String, WritingSystemServices.kwsAnal);
        var text = new RichString([new RichSpan { Text = "rec.wav", Ws = AudioWs }, new RichSpan { Text = " see note", Ws = "en" }]);
        await Set(Id("Text", "String"), AudioWs, text);
        await SaveAndClose();
        (await Read())[Id("Text", "String")][AudioWs].Should().BeEquivalentTo(text);
    }

    /// <summary>The app reads entries on several threads, and liblcm fills one dictionary with the values of all objects</summary>
    [Fact]
    public async Task ReadingOnSeveralThreads_Works()
    {
        for (var i = 0; i < 12; i++) AddField(LexSenseTags.kClassId, "Unused" + i, CellarPropertyType.MultiUnicode, WritingSystemServices.kwsAnals);
        var api = Api;
        for (var i = 0; i < 60; i++)
        {
            await api.CreateEntry(new Entry { Id = Guid.NewGuid(), LexemeForm = { ["en"] = "word" + i }, Senses = [.. Enumerable.Range(0, 50).Select(_ => new Sense { Id = Guid.NewGuid() })] });
        }

        await SaveAndClose();
        api = Api;
        var entryIds = api.EntriesRepository.AllInstances().Select(e => e.Guid).ToArray();
        await Task.WhenAll(Enumerable.Range(0, 8).Select(thread => Task.Run(async () =>
        {
            for (var i = 0; i < entryIds.Length; i++) await api.GetEntry(entryIds[(i + thread * 7) % entryIds.Length]);
        })));
    }

    [Theory]
    [InlineData(CellarPropertyType.MultiUnicode)]
    [InlineData(CellarPropertyType.MultiString)]
    public async Task ClearingOneLanguage_KeepsTheOther(CellarPropertyType type)
    {
        AddField(LexSenseTags.kClassId, "Text", type, WritingSystemServices.kwsAnals);
        var fieldId = Id("Text", type.ToString());
        await Set(fieldId, "en", new RichString("one"));
        await Set(fieldId, "fr", new RichString("un"));
        await Set(fieldId, "en", null);
        await SaveAndClose();
        (await Read())[fieldId].Keys.Should().Equal("fr");
        await Set(fieldId, "fr", new RichString(""));
        await SaveAndClose();
        (await Read()).Should().BeEmpty();
    }

    [Fact]
    public async Task ValuesOfOtherTypes_AreByteForByteTheSameAfterWritingText()
    {
        AddUnsupportedFields();
        AddField(LexSenseTags.kClassId, "Text", CellarPropertyType.MultiUnicode, WritingSystemServices.kwsAnals);
        AddField(LexSenseTags.kClassId, "Single", CellarPropertyType.String, WritingSystemServices.kwsAnal);
        var before = await SaveAndClose();
        foreach (var name in new[] { "Date", "Number", "Paragraphs", "Item", "Items" }) before.Should().ContainSingle(c => c.StartsWith($"LexSense <Custom name=\"{name}\""));

        await Set(Id("Text", "MultiUnicode"), "en", new RichString("text"));
        await Set(Id("Single", "String"), "en", new RichString("single"));
        await Api.UpdateSense(_entryId, _senseId, new UpdateObjectInput<Sense>().Set(s => s.Gloss["en"], "changed"));
        var after = await SaveAndClose();

        after.Except(before).Should().HaveCount(2).And.OnlyContain(c => c.Contains("name=\"Text\"") || c.Contains("name=\"Single\""));
        before.Except(after).Should().BeEmpty();
        (await Read()).Keys.Should().BeEquivalentTo([Id("Text", "MultiUnicode"), Id("Single", "String")]);
    }

    [Fact]
    public async Task WhatFieldWorksCantHold_IsRefusedAndNothingIsWritten()
    {
        AddUnsupportedFields();
        AddField(LexSenseTags.kClassId, "Text", CellarPropertyType.MultiUnicode, WritingSystemServices.kwsAnals);
        AddField(LexEntryTags.kClassId, "Text", CellarPropertyType.MultiUnicode, WritingSystemServices.kwsAnals);
        var good = new CustomFieldText(Id("Text", "MultiUnicode"), "en", new RichString("text"));
        Task SetBeside(CustomFieldText bad) => Api.SetCustomFieldTexts<Sense>(_entryId, _senseId, [good, bad]);

        await FluentActions.Awaiting(() => SetBeside(good with { FieldId = Guid.NewGuid() })).Should().ThrowAsync<InvalidOperationException>();
        await FluentActions.Awaiting(() => SetBeside(good with { FieldId = Id("Text", "MultiUnicode", CustomFieldClass.Entry) })).Should().ThrowAsync<InvalidOperationException>();
        await FluentActions.Awaiting(() => SetBeside(good with { FieldId = Id("Number", "Integer") })).Should().ThrowAsync<NotSupportedException>();
        await FluentActions.Awaiting(() => SetBeside(new(Id("Number", "Integer"), "en", null))).Should().ThrowAsync<NotSupportedException>();
        await FluentActions.Awaiting(() => SetBeside(new(good.FieldId, "de", new RichString("not a language of the project")))).Should().ThrowAsync<Exception>();
        await FluentActions.Awaiting(() => Api.SetCustomFieldTexts<Sense>(_entryId, Guid.NewGuid(), [good])).Should().ThrowAsync<NotFoundException>();
        await FluentActions.Awaiting(() => Api.SetCustomFieldTexts<Sense>(_entryId, _entryId, [good])).Should().ThrowAsync<NotFoundException>();
        (await Read()).Should().BeEmpty();

        await Set(Guid.NewGuid(), "en", null);
    }

    [Fact]
    public async Task Definitions_CantBeWritten()
    {
        AddField(LexSenseTags.kClassId, "Text", CellarPropertyType.MultiUnicode, WritingSystemServices.kwsAnals);
        var field = await Api.GetCustomFieldDefinitions().SingleAsync();
        await FluentActions.Awaiting(() => Api.CreateCustomFieldDefinition(field)).Should().ThrowAsync<NotSupportedException>();
        await FluentActions.Awaiting(() => Api.UpdateCustomFieldDefinition(field)).Should().ThrowAsync<NotSupportedException>();
        await FluentActions.Awaiting(() => Api.DeleteCustomFieldDefinition(field.Id)).Should().ThrowAsync<NotSupportedException>();
    }

    /// <summary>liblcm writes an empty element for every multilingual field that it was asked for</summary>
    [Theory, InlineData(false), InlineData(true)]
    public async Task ReadingValues_ChangesNoCustomFieldInTheFile(bool readValues)
    {
        int[] classes = [LexEntryTags.kClassId, LexSenseTags.kClassId, LexExampleSentenceTags.kClassId];
        CellarPropertyType[] types = [CellarPropertyType.String, CellarPropertyType.MultiUnicode, CellarPropertyType.MultiString];
        foreach (var classId in classes)
        foreach (var type in types) AddField(classId, "Unused" + type, type, WritingSystemServices.kwsAnals);
        foreach (var type in types) AddField(LexSenseTags.kClassId, "Used" + type, type, WritingSystemServices.kwsAnals);
        await Set(Id("UsedString", "String"), "en", new RichString("single"));
        await Set(Id("UsedMultiUnicode", "MultiUnicode"), "en", new RichString("one"));
        await Set(Id("UsedMultiUnicode", "MultiUnicode"), "fr", new RichString("un"));
        await Set(Id("UsedMultiString", "MultiString"), "fr", TwoLanguages());
        var before = await SaveAndClose();
        before.Where(c => c.Contains("<Custom ")).Should().HaveCount(3).And.OnlyContain(c => c.Contains("name=\"Used"));
        _config.ReadCustomFieldValues = readValues;

        var entries = await Api.GetEntries().ToArrayAsync();
        entries.Should().OnlyContain(e => (e.CustomFields != null) == readValues && e.Senses.All(s => (s.CustomFields != null) == readValues));
        (await Api.GetCustomFieldDefinitions().ToArrayAsync()).Should().OnlyContain(f => f.ValuesAreSynced == readValues);
        await Api.UpdateEntry(_entryId, new UpdateObjectInput<Entry>().Set(e => e.CitationForm["en"], "changed"));
        await Api.UpdateSense(_entryId, _senseId, new UpdateObjectInput<Sense>().Set(s => s.Gloss["en"], "changed"));
        await Api.UpdateExampleSentence(_entryId, _senseId, _exampleId, new UpdateObjectInput<ExampleSentence>().Set(e => e.Reference, new RichString("changed", "en")));

        (await SaveAndClose()).Should().Equal(before);
        XDocument.Load(_project.FilePath).Descendants().Count(e => e.Value.Trim() == "changed" && e.Name.LocalName is "CitationForm" or "Gloss" or "Reference")
            .Should().Be(3, "all three objects were saved again");
    }

    [Fact]
    public async Task WritingNothingToAFieldWithoutTexts_WritesNothing()
    {
        await Api.CreateWritingSystem(new WritingSystem { Id = Guid.NewGuid(), WsId = AudioWs, Name = "audio", Abbreviation = "audio", Font = "Arial", Type = WritingSystemType.Analysis });
        AddField(LexSenseTags.kClassId, "Text", CellarPropertyType.MultiUnicode, WritingSystemServices.kwsAnals);
        AddField(LexSenseTags.kClassId, "Styled", CellarPropertyType.MultiString, WritingSystemServices.kwsAnals);
        foreach (var fieldId in new[] { Id("Text", "MultiUnicode"), Id("Styled", "MultiString") })
        {
            await Set(fieldId, "en", null);
            await Set(fieldId, "fr", new RichString(""));
            await Set(fieldId, AudioWs, new RichString(MediaUri.NotFoundString, AudioWs));
        }
        await Api.UpdateSense(_entryId, _senseId, new UpdateObjectInput<Sense>().Set(s => s.Gloss["en"], "changed"));

        (await SaveAndClose()).Should().NotContain(c => c.Contains("<Custom "));
    }

    [Fact]
    public async Task APatchOfCustomFields_IsRefused()
    {
        var update = new UpdateObjectInput<Sense>().Set(s => s.CustomFields, new CustomFieldValues());
        await FluentActions.Awaiting(() => Api.UpdateSense(_entryId, _senseId, update)).Should().ThrowAsync<Exception>();
    }
}
