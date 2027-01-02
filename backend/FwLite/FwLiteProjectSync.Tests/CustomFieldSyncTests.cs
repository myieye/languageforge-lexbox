using FwDataMiniLcmBridge.Tests.MiniLcmTests;
using System.Text;
using System.Text.Json.Nodes;
using FwDataMiniLcmBridge.Api;
using FwLiteProjectSync.Tests.Fixtures;
using LcmCrdt;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using MiniLcm;
using MiniLcm.Models;
using MiniLcm.Normalization;
using MiniLcm.SyncHelpers;
using SIL.LCModel;
using SIL.LCModel.Core.Cellar;
using SIL.LCModel.Core.Text;
using SIL.LCModel.DomainServices;
using SIL.LCModel.Infrastructure;

namespace FwLiteProjectSync.Tests;

/// <summary>
/// Every text type on every class. What a failed or repeated sync does to the file is tested with the real <c>SyncWorker</c>
/// in Testing/FwHeadless/Services/CustomFieldSyncWorkerTests.cs
/// </summary>
[Trait("Category", "Integration")]
public class CustomFieldSyncTests : IAsyncLifetime
{
    private static readonly Dictionary<string, int> Classes = new()
    {
        [CustomFieldClass.Entry] = LexEntryTags.kClassId,
        [CustomFieldClass.Sense] = LexSenseTags.kClassId,
        [CustomFieldClass.ExampleSentence] = LexExampleSentenceTags.kClassId
    };
    private static readonly CellarPropertyType[] TextTypes = [CellarPropertyType.String, CellarPropertyType.MultiUnicode, CellarPropertyType.MultiString];
    private readonly SyncFixture _fixture = SyncFixture.Create("custom-fields-" + Guid.NewGuid().ToString("N")[..8], nameof(CustomFieldSyncTests));
    private FwDataMiniLcmApi FwData => _fixture.FwDataApi;
    private CrdtMiniLcmApi Crdt => _fixture.CrdtApi;
    private ProjectSnapshot _snapshot = null!;
    private readonly Entry _entry = NewEntry();

    private static Entry NewEntry(string word = "word") => new()
    {
        Id = Guid.NewGuid(), LexemeForm = { ["en"] = word },
        Senses = [new Sense { Id = Guid.NewGuid(), Gloss = { ["en"] = "gloss" }, ExampleSentences = [new ExampleSentence { Id = Guid.NewGuid() }] }]
    };

    public async Task InitializeAsync()
    {
        await _fixture.InitializeAsync();
        await FwData.CreateWritingSystem(new WritingSystem { Id = Guid.NewGuid(), WsId = "fr", Name = "fr", Abbreviation = "fr", Font = "Arial", Type = WritingSystemType.Analysis });
        await FwData.CreateEntry(_entry.Copy());
        FwData.ReadCustomFieldValues = true;
    }

    public Task DisposeAsync() => _fixture.DisposeAsync();

    private void AddField(string @class, CellarPropertyType type)
    {
        var field = new FieldDescription(FwData.Cache) { Class = Classes[@class], Name = type.ToString(), Userlabel = type.ToString(), HelpString = "", Type = type, WsSelector = WritingSystemServices.kwsAnal };
        Do(field.UpdateCustomField);
    }

    private void AddFields()
    {
        foreach (var @class in Classes.Keys)
        foreach (var type in (CellarPropertyType[])[.. TextTypes, CellarPropertyType.GenDate])
            AddField(@class, type);
    }

    private void Do(Action action) => NonUndoableUnitOfWorkHelper.Do(FwData.Cache.ActionHandlerAccessor, action);

    private FieldDescription FieldInFieldWorks(string @class, string type) => FwData.Cache.GetCustomField(Classes[@class], type);

    private static Guid Id(string @class, string type) => CustomFieldDefinition.MakeId(@class, type, type);

    /// <summary>In every text field of the word, its sense and its example sentence</summary>
    private Task SetTexts(IMiniLcmApi api, string? text, string ws = "en") => SetTexts(api, _entry, text is null ? null : new RichString(text), ws);

    private static async Task SetTexts(IMiniLcmApi api, Entry entry, RichString? text, string ws = "en")
    {
        CustomFieldText[] Texts(string @class) => [.. TextTypes.Select(t => new CustomFieldText(Id(@class, t.ToString()), ws, text?.Copy()))];
        await api.SetCustomFieldTexts<Entry>(entry.Id, entry.Id, Texts(CustomFieldClass.Entry));
        await api.SetCustomFieldTexts<Sense>(entry.Id, entry.Senses[0].Id, Texts(CustomFieldClass.Sense));
        await api.SetCustomFieldTexts<ExampleSentence>(entry.Id, entry.Senses[0].ExampleSentences[0].Id, Texts(CustomFieldClass.ExampleSentence));
    }

    private Task<string[]> Texts(IMiniLcmApi api) => Texts(api, _entry.Id);

    /// <summary>All texts of one word, such as "en: text"</summary>
    private static async Task<string[]> Texts(IMiniLcmApi api, Guid entryId)
    {
        var entry = (await api.GetEntry(entryId))!;
        return
        [
            .. ((CustomFieldValues?[])[entry.CustomFields, .. entry.Senses.Select(s => s.CustomFields), .. entry.Senses.SelectMany(s => s.ExampleSentences).Select(e => e.CustomFields)])
                .SelectMany(c => c!.Texts.Values).SelectMany(t => t).Select(t => $"{t.Key}: {t.Value.GetPlainText()}").Order(StringComparer.Ordinal)
        ];
    }

    private async Task ShouldHaveTexts(params string[] expected)
    {
        (await Texts(FwData)).Should().Equal(expected.Order(StringComparer.Ordinal), "FieldWorks should have them");
        (await Texts(Crdt)).Should().Equal(expected.Order(StringComparer.Ordinal), "FW Lite should have them");
    }

    private static string[] Nine(string text) => [.. Enumerable.Repeat(text, 9)];

    private async Task Import()
    {
        await _fixture.SyncService.Import(Crdt, FwData);
        _snapshot = await _fixture.RegenerateAndGetSnapshot();
    }

    private async Task<(int Crdt, int FwData)> Sync()
    {
        var result = await _fixture.SyncService.Sync(Crdt, FwData, _snapshot);
        _snapshot = await _fixture.RegenerateAndGetSnapshot();
        return (result.CrdtChanges, result.FwdataChanges);
    }

    private async Task SecondSyncShouldDoNothing()
    {
        (await Sync()).Should().Be((0, 0));
    }

    private bool FwDataHasUnsavedChanges => FwData.Cache.ServiceLocator.GetInstance<IUndoStackManager>().HasUnsavedChanges;

    /// <summary>As a server from before custom fields saved it</summary>
    private async Task UseSnapshotFromBeforeCustomFields()
    {
        _snapshot = await _fixture.RegenerateAndGetSnapshot();
        var path = ProjectSnapshotService.SnapshotPath(FwData.Project);
        var json = JsonNode.Parse(await File.ReadAllTextAsync(path))!;
        json.AsObject().Remove(nameof(ProjectSnapshot.CustomFieldDefinitions)).Should().BeTrue();
        RemoveCustomFields(json);
        await File.WriteAllTextAsync(path, json.ToJsonString());
        _snapshot = (await _fixture.Services.GetRequiredService<ProjectSnapshotService>().GetProjectSnapshot(FwData.Project))!;
        _snapshot.CustomFieldDefinitions.Should().BeNull();
        _snapshot.Entries.Should().OnlyContain(e => e.CustomFields == null && e.Senses.All(s => s.CustomFields == null && s.ExampleSentences.All(x => x.CustomFields == null)));
    }

    private static void RemoveCustomFields(JsonNode? node)
    {
        if (node is JsonObject obj)
        {
            obj.Remove(nameof(Entry.CustomFields));
            foreach (var (_, value) in obj) RemoveCustomFields(value);
        }
        else if (node is JsonArray array)
        {
            foreach (var item in array) RemoveCustomFields(item);
        }
    }

    private async Task ExecuteInCrdtDatabase(string sql)
    {
        await using var dbContext = await _fixture.Services.GetRequiredService<IDbContextFactory<LcmCrdtDbContext>>().CreateDbContextAsync();
        await dbContext.Database.ExecuteSqlRawAsync(sql);
    }

    [Fact]
    public async Task Import_BringsTheFieldsAndTheirTexts()
    {
        AddFields();
        await SetTexts(FwData, "text");

        await Import();

        await ShouldHaveTexts(Nine("en: text"));
        var fields = await Crdt.GetCustomFieldDefinitions().ToArrayAsync();
        fields.Should().HaveCount(12).And.BeEquivalentTo(await FwData.GetCustomFieldDefinitions().ToArrayAsync());
        fields.Should().OnlyContain(f => f.ValuesAreSynced == (f.Type != "GenDate"));
        _snapshot.CustomFieldDefinitions.Should().BeEquivalentTo(fields);
        await SecondSyncShouldDoNothing();
    }

    [Fact]
    public async Task ImportFromTheApp_BringsTheFieldsAndTheirTexts()
    {
        AddFields();
        await SetTexts(FwData, "text");

        // it creates the FW Lite project itself, with the same name
        var projects = _fixture.Services.GetRequiredService<IOptions<LcmCrdtConfig>>().Value;
        projects.ProjectPath = Path.Combine(projects.ProjectPath, "app-" + FwData.Project.Name);
        Directory.CreateDirectory(projects.ProjectPath);

        var project = await _fixture.Services.GetRequiredService<MiniLcmImport>().Import(FwData.Project);

        await using var scope = _fixture.Services.CreateAsyncScope();
        var api = await scope.ServiceProvider.OpenCrdtProject((CrdtProject)project);
        (await Texts(api, _entry.Id)).Should().Equal(Nine("en: text"));
        (await api.GetCustomFieldDefinitions().CountAsync()).Should().Be(12);
    }

    [Fact]
    public async Task AFirstSyncAfterTheUpdate_OnlyAdds()
    {
        await Import();
        AddFields();
        await SetTexts(FwData, "text");
        await UseSnapshotFromBeforeCustomFields();

        // 12 fields and 3 objects
        (await Sync()).Should().Be((15, 0));

        await ShouldHaveTexts(Nine("en: text"));
        await SecondSyncShouldDoNothing();
    }

    /// <summary>The snapshot lacks the texts after an older server ran for a while</summary>
    [Fact]
    public async Task WithAnOldSnapshot_NothingIsCleared()
    {
        AddFields();
        await SetTexts(FwData, "both");
        await Import();
        await SetTexts(FwData, "fieldworks");
        await SetTexts(Crdt, "lite");
        // "en" is cleared in FieldWorks or in Lite
        await FwData.SetCustomFieldTexts<Entry>(_entry.Id, _entry.Id, [new(Id("LexEntry", "MultiUnicode"), "en", null)]);
        await Crdt.SetCustomFieldTexts<Sense>(_entry.Id, _entry.Senses[0].Id, [new(Id("LexSense", "MultiUnicode"), "en", null)]);
        await UseSnapshotFromBeforeCustomFields();

        await Sync();

        await ShouldHaveTexts([.. Enumerable.Repeat("en: fieldworks", 8), "en: lite"]);
        await SecondSyncShouldDoNothing();
    }

    [Fact]
    public async Task ChangesGoBothWays()
    {
        AddFields();
        await SetTexts(FwData, "old");
        await Import();

        await SetTexts(Crdt, "lite");
        (await Sync()).Should().Be((0, 3));
        await ShouldHaveTexts(Nine("en: lite"));

        await SetTexts(FwData, "fieldworks");
        (await Sync()).Should().Be((3, 0));
        await ShouldHaveTexts(Nine("en: fieldworks"));

        await SetTexts(Crdt, null);
        (await Sync()).Should().Be((0, 3));
        await ShouldHaveTexts();

        await SetTexts(Crdt, "again");
        await Sync();
        await ShouldHaveTexts(Nine("en: again"));

        await SetTexts(FwData, null);
        (await Sync()).Should().Be((3, 0));
        await ShouldHaveTexts();
        await SecondSyncShouldDoNothing();
    }

    [Theory]
    [InlineData("lite", "fieldworks")]
    [InlineData(null, "fieldworks")]
    [InlineData("lite", null)]
    public async Task BothSidesChangeTheSameText_FieldWorksWins(string? lite, string? fieldWorks)
    {
        AddFields();
        await SetTexts(FwData, "old");
        await Import();
        await SetTexts(Crdt, lite);
        await SetTexts(FwData, fieldWorks);

        (await Sync()).FwData.Should().Be(0);

        await ShouldHaveTexts(fieldWorks is null ? [] : Nine("en: " + fieldWorks));
        await SecondSyncShouldDoNothing();
    }

    [Fact]
    public async Task BothSidesAddTextsInDifferentLanguages()
    {
        AddFields();
        await Import();
        await SetTexts(Crdt, "lite", "fr");
        await SetTexts(FwData, "fieldworks");

        await Sync();

        // a single text can only be one of them, and FieldWorks wins
        await ShouldHaveTexts([.. Nine("en: fieldworks"), .. Enumerable.Repeat("fr: lite", 6)]);
        await SecondSyncShouldDoNothing();
    }

    [Fact]
    public async Task ASingleTextChangesItsLanguage()
    {
        AddFields();
        await SetTexts(FwData, "old");
        await Import();

        await SetTexts(Crdt, "lite", "fr");
        await Sync();
        await ShouldHaveTexts([.. Nine("fr: lite"), .. Enumerable.Repeat("en: old", 6)]);

        await SetTexts(FwData, "fieldworks");
        await Sync();
        await ShouldHaveTexts([.. Nine("en: fieldworks"), .. Enumerable.Repeat("fr: lite", 6)]);
        await SecondSyncShouldDoNothing();
    }

    [Fact]
    public async Task NewWordsAreCreatedWithTheirTexts()
    {
        AddFields();
        await Import();
        var liteWord = NewEntry("lite");
        var fieldWorksWord = NewEntry("fieldworks");
        await Crdt.CreateEntry(liteWord.Copy());
        await SetTexts(Crdt, liteWord, new RichString("lite"));
        await FwData.CreateEntry(fieldWorksWord.Copy());
        await SetTexts(FwData, fieldWorksWord, new RichString("fieldworks"));

        (await Sync()).Should().Be((1, 1));

        foreach (var api in new IMiniLcmApi[] { FwData, Crdt })
        {
            (await Texts(api, liteWord.Id)).Should().Equal(Nine("en: lite"));
            (await Texts(api, fieldWorksWord.Id)).Should().Equal(Nine("en: fieldworks"));
        }
        await SecondSyncShouldDoNothing();
    }

    /// <summary>The texts of the last sync are then under another parent</summary>
    [Fact]
    public async Task AMovedSenseKeepsItsTexts()
    {
        AddFields();
        await SetTexts(FwData, "old");
        var other = await FwData.CreateEntry(new Entry { Id = Guid.NewGuid(), LexemeForm = { ["en"] = "other" } });
        await Import();
        await SetTexts(Crdt, null);
        await FwData.SubmitMoveSense(other.Id, _entry.Senses[0].Id, new BetweenPosition(null, null), MoveKind.Reparent);

        await Sync();

        foreach (var api in new IMiniLcmApi[] { FwData, Crdt })
        {
            (await api.GetEntry(other.Id))!.Senses.Should().ContainSingle();
            (await Texts(api, other.Id)).Should().BeEmpty("they were cleared in FW Lite");
        }
        await SecondSyncShouldDoNothing();
    }

    [Fact]
    public async Task AFieldRenamedInFieldWorks_KeepsItsTexts()
    {
        AddFields();
        await SetTexts(FwData, "text");
        await Import();
        var field = FieldInFieldWorks("LexSense", "String");
        field.Userlabel = "New label";
        Do(field.UpdateCustomField);

        (await Sync()).Should().Be((1, 0));

        (await Crdt.GetCustomFieldDefinitions().SingleAsync(f => f.Id == Id("LexSense", "String"))).Label.Should().Be("New label");
        await ShouldHaveTexts(Nine("en: text"));
        await SecondSyncShouldDoNothing();
    }

    private void AddListField(string name, int destination, Guid list) => Do(new FieldDescription(FwData.Cache)
    {
        Class = LexSenseTags.kClassId, Name = name, Userlabel = "Item", HelpString = "", Type = CellarPropertyType.ReferenceAtomic, DstCls = destination, ListRootId = list
    }.UpdateCustomField);

    private void DeleteField(string name)
    {
        var field = FieldInFieldWorks("LexSense", name);
        field.MarkForDeletion = true;
        Do(field.UpdateCustomField);
    }

    /// <summary>It has the same class, type and name, so nothing but the list says that it isn't the old one</summary>
    [Theory, InlineData(false), InlineData(true)]
    public async Task AListFieldRemadeInFieldWorks_GetsItsNewList(bool syncedInBetween)
    {
        var (list, otherList) = (FwData.Cache.LangProject.PartsOfSpeechOA.Guid, FwData.Cache.LangProject.SemanticDomainListOA.Guid);
        AddListField("Item", PartOfSpeechTags.kClassId, list);
        await Import();
        var field = await Crdt.GetCustomFieldDefinitions().SingleAsync();
        (field.DestinationClass, field.ListId).Should().Be(("PartOfSpeech", list));
        _snapshot.CustomFieldDefinitions.Should().Equal(field);

        DeleteField("Item");
        if (syncedInBetween) (await Sync()).Should().Be((1, 0));
        AddListField("Item", CmSemanticDomainTags.kClassId, otherList);
        (await Sync()).Should().Be((1, 0));

        (await Crdt.GetCustomFieldDefinitions().SingleAsync()).Should().Be(field with { DestinationClass = "CmSemanticDomain", ListId = otherList });
        await SecondSyncShouldDoNothing();
    }

    [Fact]
    public async Task AFieldRemadeWithItsNameSpelledInOtherCharacters_IsNotUpdatedForever()
    {
        var list = FwData.Cache.LangProject.PartsOfSpeechOA.Guid;
        AddListField("Caf\u00e9", PartOfSpeechTags.kClassId, list);
        await Import();
        DeleteField("Caf\u00e9");
        AddListField("Cafe\u0301", PartOfSpeechTags.kClassId, list);

        await SecondSyncShouldDoNothing();
        (await Crdt.GetCustomFieldDefinitions().CountAsync()).Should().Be(1);
    }

    [Fact]
    public async Task AFieldRemadeWithItsNameSpelledInOtherCharactersAndAnotherList_GetsItsNewList()
    {
        AddListField("Caf\u00e9", PartOfSpeechTags.kClassId, FwData.Cache.LangProject.PartsOfSpeechOA.Guid);
        await Import();
        var field = await Crdt.GetCustomFieldDefinitions().SingleAsync();
        DeleteField("Caf\u00e9");
        var otherList = FwData.Cache.LangProject.SemanticDomainListOA.Guid;
        AddListField("Cafe\u0301", CmSemanticDomainTags.kClassId, otherList);

        (await Sync()).Should().Be((1, 0));
        (await Crdt.GetCustomFieldDefinitions().SingleAsync()).Should().Be(field with { DestinationClass = "CmSemanticDomain", ListId = otherList });
        await SecondSyncShouldDoNothing();
    }

    /// <summary>An edit carries all properties, so one from a server that doesn't know some of them clears those</summary>
    [Theory, InlineData(true, true), InlineData(true, false), InlineData(false, true)]
    public async Task WhatAnOlderServerCleared_ComesBackOnce(bool destination, bool list)
    {
        AddListField("Item", PartOfSpeechTags.kClassId, FwData.Cache.LangProject.PartsOfSpeechOA.Guid);
        await Import();
        var field = await Crdt.GetCustomFieldDefinitions().SingleAsync();
        await Crdt.UpdateCustomFieldDefinition(field with { DestinationClass = destination ? null : field.DestinationClass, ListId = list ? null : field.ListId });
        (await Crdt.GetCustomFieldDefinitions().SingleAsync()).Should().NotBe(field);

        (await Sync()).Should().Be((1, 0));
        (await Crdt.GetCustomFieldDefinitions().SingleAsync()).Should().Be(field);
        await SecondSyncShouldDoNothing();
    }

    /// <summary>Two fields whose names differ only in how the accents are stored have one id. One would hide the other's texts, so nothing is synced</summary>
    [Fact]
    public async Task TwoFieldsWithOneId_StopTheSyncBeforeItChangesAnything()
    {
        AddListField("Caf\u00e9", PartOfSpeechTags.kClassId, FwData.Cache.LangProject.PartsOfSpeechOA.Guid);
        await Import();
        var fields = await Crdt.GetCustomFieldDefinitions().ToArrayAsync();
        AddListField("Cafe\u0301", CmSemanticDomainTags.kClassId, FwData.Cache.LangProject.SemanticDomainListOA.Guid);
        await FwData.CreateEntry(NewEntry("only in FieldWorks"));
        await Crdt.CreateEntry(NewEntry("only in FW Lite"));

        await FluentActions.Awaiting(Sync).Should().ThrowAsync<ArgumentException>();

        (await Crdt.GetCustomFieldDefinitions().ToArrayAsync()).Should().Equal(fields);
        (await Crdt.GetAllEntries().Select(e => e.LexemeForm["en"]).ToArrayAsync()).Should().BeEquivalentTo("word", "only in FW Lite");
        (await FwData.GetAllEntries().Select(e => e.LexemeForm["en"]).ToArrayAsync()).Should().BeEquivalentTo("word", "only in FieldWorks");
    }

    [Theory, InlineData(false), InlineData(true)]
    public async Task AFieldDeletedInFieldWorks_TakesItsTextsWithIt(bool alsoDeleteTheSense)
    {
        AddFields();
        await SetTexts(FwData, "text");
        await Import();
        // somebody edits it without knowing
        await SetTexts(Crdt, "lite");
        foreach (var type in TextTypes)
        {
            var field = FieldInFieldWorks("LexSense", type.ToString());
            field.MarkForDeletion = true;
            Do(field.UpdateCustomField);
        }
        if (alsoDeleteTheSense) await FwData.DeleteSense(_entry.Id, _entry.Senses[0].Id);

        // the fields, and not each text
        (await Sync()).Crdt.Should().Be(alsoDeleteTheSense ? 4 : 3);

        await ShouldHaveTexts([.. Enumerable.Repeat("en: lite", alsoDeleteTheSense ? 3 : 6)]);
        (await Crdt.GetCustomFieldDefinitions().CountAsync()).Should().Be(9);
        await SecondSyncShouldDoNothing();

        foreach (var type in TextTypes) AddField("LexSense", type);
        (await Sync()).Should().Be((3, 0));
        await ShouldHaveTexts([.. Enumerable.Repeat("en: lite", alsoDeleteTheSense ? 3 : 6)]);
        await SecondSyncShouldDoNothing();
    }

    /// <summary>For example because somebody went back to a FieldWorks backup from before the deletion</summary>
    [Theory, InlineData(false), InlineData(true)]
    public async Task FieldsThatWereGoneForASync_ComeBackWithTheirTexts(bool liteDeviceWasOffline)
    {
        AddFields();
        await SetTexts(FwData, "text");
        await Import();
        foreach (var @class in Classes.Keys)
        foreach (var type in TextTypes)
        {
            var field = FieldInFieldWorks(@class, type.ToString());
            field.MarkForDeletion = true;
            Do(field.UpdateCustomField);
        }
        (await Sync()).Should().Be((9, 0));
        await ShouldHaveTexts();

        if (liteDeviceWasOffline)
        {
            // it doesn't know of the deletion, and the server's fields are gone when its texts arrive
            await SetTexts(Crdt, "offline");
            (await Sync()).Should().Be((0, 0));
        }
        foreach (var @class in Classes.Keys)
        foreach (var type in TextTypes) AddField(@class, type);
        await SetTexts(FwData, "text");

        (await Sync()).Should().Be((12, 0));

        await ShouldHaveTexts(Nine("en: text"));
        await SecondSyncShouldDoNothing();
    }

    [Fact]
    public async Task AFieldRemadeInFieldWorksBeforeTheNextSync_LosesItsOldTexts()
    {
        AddFields();
        await SetTexts(FwData, "text");
        await Import();
        var field = FieldInFieldWorks("LexSense", "MultiUnicode");
        field.MarkForDeletion = true;
        Do(field.UpdateCustomField);
        AddField("LexSense", CellarPropertyType.MultiUnicode);

        (await Sync()).Should().Be((1, 0));

        await ShouldHaveTexts([.. Enumerable.Repeat("en: text", 8)]);
        await SecondSyncShouldDoNothing();
    }

    /// <summary>Nothing in the app can do that. But then all texts look cleared, and FieldWorks must not lose them</summary>
    [Theory, InlineData(false), InlineData(true)]
    public async Task AFieldDeletedInLite_ComesBackWithTheTextsOfFieldWorks(bool liteAddedAnotherLanguage)
    {
        AddFields();
        await SetTexts(FwData, "text");
        await Import();
        if (liteAddedAnotherLanguage) await SetTexts(Crdt, "lite", "fr");
        foreach (var @class in Classes.Keys)
        foreach (var type in TextTypes) await Crdt.DeleteCustomFieldDefinition(Id(@class, type.ToString()));
        await FwData.SetCustomFieldTexts<Entry>(_entry.Id, _entry.Id, [new(Id("LexEntry", "String"), "en", new RichString("edited", "en"))]);

        (await Sync()).Should().Be((12, 0));

        await ShouldHaveTexts([.. Enumerable.Repeat("en: text", 8), "en: edited"]);
        await SecondSyncShouldDoNothing();
    }

    /// <summary>The texts that come back have to find their sense wherever it is now</summary>
    [Theory]
    [InlineData("moved in FW Lite")]
    [InlineData("moved in FieldWorks")]
    [InlineData("deleted in FW Lite")]
    [InlineData("deleted in FieldWorks")]
    [InlineData("deleted and restored in FW Lite")]
    public async Task AFieldDeletedInLite_ComesBack_WhenItsSenseWas(string change)
    {
        AddFields();
        await SetTexts(FwData, "text");
        var other = await FwData.CreateEntry(new Entry { Id = Guid.NewGuid(), LexemeForm = { ["en"] = "other" } });
        await Import();
        var sense = _entry.Senses[0];
        var start = new BetweenPosition(null, null);
        if (change == "deleted and restored in FW Lite") await Crdt.DeleteSense(_entry.Id, sense.Id);
        foreach (var @class in Classes.Keys)
        foreach (var type in TextTypes) await Crdt.DeleteCustomFieldDefinition(Id(@class, type.ToString()));
        switch (change)
        {
            case "moved in FW Lite": await Crdt.MoveSense(other.Id, sense.Id, start, MoveKind.Reparent); break;
            case "moved in FieldWorks": await FwData.SubmitMoveSense(other.Id, sense.Id, start, MoveKind.Reparent); break;
            case "deleted in FW Lite": await Crdt.DeleteSense(_entry.Id, sense.Id); break;
            case "deleted in FieldWorks": await FwData.DeleteSense(_entry.Id, sense.Id); break;
            case "deleted and restored in FW Lite": await Crdt.SubmitCreateSense(_entry.Id, sense.Copy()); break;
        }

        await Sync();

        var (here, there) = change[..5] == "moved" ? (3, 6) : change.StartsWith("deleted in") ? (3, 0) : (9, 0);
        foreach (var api in new IMiniLcmApi[] { FwData, Crdt })
        {
            (await Texts(api, _entry.Id)).Should().Equal(Enumerable.Repeat("en: text", here));
            (await Texts(api, other.Id)).Should().Equal(Enumerable.Repeat("en: text", there));
        }
        await SecondSyncShouldDoNothing();
    }

    /// <summary>
    /// After a project reset an admin can restore an older backup, and take the snapshot from that time so that newer words go back to FieldWorks.
    /// FW Lite can't create a field there, but its texts must not go the other way and disappear
    /// </summary>
    [Fact]
    public async Task ABackupFromBeforeAField_StopsTheSyncUntilTheFieldIsCreatedAgain()
    {
        await Import();
        var snapshotOfTheBackup = _snapshot;
        AddFields();
        await SetTexts(FwData, "text");
        await Sync();
        DeleteTextFields();
        FwData.Save();
        _snapshot = snapshotOfTheBackup;

        for (var i = 0; i < 2; i++)
        {
            await this.Invoking(t => t._fixture.SyncService.Sync(Crdt, FwData, _snapshot)).Should().ThrowAsync<CustomFieldsDifferException>()
                .WithMessage("*'LexSense/MultiUnicode/MultiUnicode'*");
            FwDataHasUnsavedChanges.Should().BeFalse();
            (await Texts(Crdt)).Should().Equal(Nine("en: text"));
        }

        foreach (var @class in Classes.Keys)
        foreach (var type in TextTypes)
            AddField(@class, type);
        (await Sync()).Should().Be((0, 3));
        await ShouldHaveTexts(Nine("en: text"));
        await SecondSyncShouldDoNothing();
    }

    [Fact]
    public async Task ABackupFromBeforeAFieldWithoutTexts_DeletesTheField()
    {
        await Import();
        var snapshotOfTheBackup = _snapshot;
        AddFields();
        await Sync();
        DeleteTextFields();
        _snapshot = snapshotOfTheBackup;

        (await Sync()).Should().Be((9, 0));

        (await Crdt.GetCustomFieldDefinitions().CountAsync()).Should().Be(3);
        await SecondSyncShouldDoNothing();
    }

    private void DeleteTextFields()
    {
        foreach (var @class in Classes.Keys)
        foreach (var type in TextTypes)
        {
            var field = FieldInFieldWorks(@class, type.ToString());
            field.MarkForDeletion = true;
            Do(field.UpdateCustomField);
        }
    }

    [Fact]
    public async Task AFieldDeletedOnBothSides_StopsNothing()
    {
        AddFields();
        await SetTexts(FwData, "text");
        await Import();
        await Crdt.DeleteCustomFieldDefinition(Id("LexSense", "String"));
        var field = FieldInFieldWorks("LexSense", "String");
        field.MarkForDeletion = true;
        Do(field.UpdateCustomField);

        (await Sync()).Should().Be((0, 0));

        await ShouldHaveTexts([.. Enumerable.Repeat("en: text", 8)]);
    }

    [Fact]
    public async Task AFieldThatLiteDoesNotStore_StopsTheSync()
    {
        await Import();
        AddFields();
        await SetTexts(FwData, "text");
        await Crdt.CreateEntry(NewEntry("new"));
        FwData.Save();
        await ExecuteInCrdtDatabase("CREATE TRIGGER lose BEFORE INSERT ON CustomFieldDefinition WHEN new.Name = 'String' BEGIN SELECT RAISE(IGNORE); END");

        await this.Invoking(t => t.Sync()).Should().ThrowAsync<CustomFieldsDifferException>().WithMessage("Nothing was synced, because FieldWorks Lite has the custom fields*, but FieldWorks has *");

        FwDataHasUnsavedChanges.Should().BeFalse("the sync stops before it writes anything");
        (await Texts(FwData)).Should().Equal(Nine("en: text"));
    }

    [Theory, InlineData(false), InlineData(true)]
    public async Task TextsThatLiteDoesNotStore_StayInFieldWorks(bool liteHadATextInAnotherLanguage)
    {
        AddFields();
        await Import();
        if (liteHadATextInAnotherLanguage) await SetTexts(Crdt, "lite", "fr");
        await SetTexts(FwData, "fieldworks");
        foreach (var table in new[] { "Entry", "Sense", "ExampleSentence" })
            await ExecuteInCrdtDatabase($"CREATE TRIGGER lose{table} AFTER UPDATE ON {table} WHEN new.CustomFields <> old.CustomFields BEGIN UPDATE {table} SET CustomFields = old.CustomFields WHERE Id = new.Id; END");

        await Sync();

        (await Texts(FwData)).Should().Equal(((string[])[.. Nine("en: fieldworks"), .. Enumerable.Repeat("fr: lite", liteHadATextInAnotherLanguage ? 6 : 0)]).Order(StringComparer.Ordinal));
        (await Texts(Crdt)).Should().NotContain("en: fieldworks", "otherwise this tests nothing");
    }

    [Fact]
    public async Task AWritingSystemThatFieldWorksLacks_StopsTheSyncUntilItExists()
    {
        AddFields();
        await SetTexts(FwData, "text");
        await Import();
        await SetTexts(Crdt, "lite", "aaa");

        await this.Invoking(t => t.Sync()).Should().ThrowAsync<Exception>();

        await Crdt.CreateWritingSystem(new WritingSystem { Id = Guid.NewGuid(), WsId = "aaa", Name = "new", Abbreviation = "new", Font = "Arial", Type = WritingSystemType.Analysis });
        await Sync();
        await ShouldHaveTexts([.. Nine("aaa: lite"), .. Enumerable.Repeat("en: text", 6)]);
        // FieldWorks chooses the font of a new writing system itself, and FW Lite gets it in the same sync
        var fwDataFont = (await FwData.GetWritingSystems()).Analysis.Single(ws => ws.WsId == "aaa").Font;
        (await Crdt.GetWritingSystems()).Analysis.Single(ws => ws.WsId == "aaa").Font.Should().Be(fwDataFont).And.NotBe("Arial");
        await SecondSyncShouldDoNothing();
    }

    private const string SpacesOnly = "spaces only";

    public static TheoryData<string, RichString> UnusualTexts => new()
    {
        { "formatting", new RichString([new RichSpan { Text = "bold", Ws = "en", Bold = RichTextToggle.On }, new RichSpan { Text = " deux", Ws = "fr" }]) },
        { SpacesOnly, new RichString("  ", "en") },
        { "composed", new RichString("é".Normalize(NormalizationForm.FormC), "en") },
        { "decomposed", new RichString("é".Normalize(NormalizationForm.FormD), "en") },
        { "another language", new RichString("deux", "fr") },
        { "a line break", new RichString("one\ntwo", "en") },
    };

    /// <summary>If both sides never became equal, each sync would write again</summary>
    [Theory]
    [MemberData(nameof(UnusualTexts))]
    public async Task UnusualTexts_ArriveOnce(string name, RichString text)
    {
        AddFields();
        await Import();
        var ws = text.Spans[0].Ws.Code;
        await SetTexts(FwData, _entry, text, ws);

        await Sync();
        (await Texts(Crdt)).Should().HaveCount(9, "{0} should arrive", name).And.Equal(await Texts(FwData));
        await SecondSyncShouldDoNothing();

        // and the other way, through what the app's edits go through
        await SetTexts(FwData, _entry, null, ws);
        await Sync();
        var userApi = _fixture.Services.GetRequiredService<MiniLcmApiWriteNormalizationWrapperFactory>().Create(Crdt);
        await SetTexts(userApi, _entry, text, ws);
        if (name == SpacesOnly)
        {
            // What FieldWorks has arrives, but one that is typed in the app counts as none
            (await Texts(Crdt)).Should().BeEmpty();
            await SecondSyncShouldDoNothing();
            return;
        }
        (await Sync()).Should().Be((0, 3));
        (await Texts(Crdt)).Should().HaveCount(9).And.Equal(await Texts(FwData));
        await SecondSyncShouldDoNothing();
    }

    /// <summary>
    /// FieldWorks drops the empty part, and a single text is in the language of its first part with text.
    /// Not for the other types: there Lite keeps the empty part, and the second sync takes it out.
    /// </summary>
    [Fact]
    public async Task ASingleTextWithAnEmptyPartFirst_ArrivesOnce()
    {
        AddFields();
        await Import();
        var text = new RichString([new RichSpan { Text = "", Ws = "en" }, new RichSpan { Text = "deux", Ws = "fr" }]);
        var userApi = _fixture.Services.GetRequiredService<MiniLcmApiWriteNormalizationWrapperFactory>().Create(Crdt);

        await userApi.SetCustomFieldTexts<Entry>(_entry.Id, _entry.Id, [new CustomFieldText(Id(CustomFieldClass.Entry, nameof(CellarPropertyType.String)), "en", text)]);

        (await Sync()).Should().Be((0, 1));
        await ShouldHaveTexts("fr: deux");
        await SecondSyncShouldDoNothing();
    }

    /// <summary>FieldWorks keeps the form that another program wrote, until it changes the text</summary>
    [Fact]
    public async Task AComposedAccentInTheFieldWorksFile_ArrivesOnce()
    {
        AddFields();
        await Import();
        var data = FwData.Cache.DomainDataByFlid;
        var sense = FwData.Cache.ServiceLocator.GetObject(_entry.Senses[0].Id);
        var metadata = (IFwMetaDataCacheManaged)FwData.Cache.MetaDataCacheAccessor;
        var text = TsStringUtils.MakeString("é".Normalize(NormalizationForm.FormC), FwData.Cache.DefaultAnalWs);
        Do(() =>
        {
            data.SetString(sense.Hvo, metadata.GetFieldId2(sense.ClassID, "String", false), text);
            data.SetMultiStringAlt(sense.Hvo, metadata.GetFieldId2(sense.ClassID, "MultiUnicode", false), FwData.Cache.DefaultAnalWs, text);
        });

        (await Sync()).Should().Be((1, 0));

        (await Texts(Crdt)).Should().HaveCount(2);
        await SecondSyncShouldDoNothing();
    }

    /// <summary>For example one that was removed from the lists, while old texts are still in it</summary>
    [Fact]
    public async Task ATextInAWritingSystemThatIsNotInUse_ArrivesOnce()
    {
        AddFields();
        await Import();
        FwData.Cache.ServiceLocator.WritingSystemManager.GetOrSet("pt", out _);
        await SetTexts(FwData, "um", "pt");

        (await Sync()).Should().Be((3, 0));
        await ShouldHaveTexts(Nine("pt: um"));
        await SecondSyncShouldDoNothing();

        await SetTexts(Crdt, "dois", "pt");
        await Sync();
        await ShouldHaveTexts(Nine("pt: dois"));
    }

    [Fact]
    public async Task ADryRunWritesNothing()
    {
        AddFields();
        await SetTexts(FwData, "text");
        await Import();
        await SetTexts(Crdt, "lite");
        AddField("LexSense", CellarPropertyType.Integer);
        FwData.Save();

        var dryRun = await _fixture.SyncService.SyncDryRun(Crdt, FwData, _snapshot);

        (dryRun.CrdtChanges, dryRun.FwdataChanges).Should().Be((1, 3));
        FwDataHasUnsavedChanges.Should().BeFalse();
        (await Texts(FwData)).Should().Equal(Nine("en: text"));
        (await Crdt.GetCustomFieldDefinitions().CountAsync()).Should().Be(12);
        (await Sync()).Should().Be((1, 3));
    }
}
