using System.Text.Json.Nodes;
using FwDataMiniLcmBridge.Api;
using FwLiteProjectSync.Tests.Fixtures;
using LcmCrdt;
using Microsoft.Extensions.DependencyInjection;
using MiniLcm;
using MiniLcm.Models;
using SIL.LCModel;
using SIL.LCModel.Core.Cellar;
using SIL.LCModel.DomainServices;
using SIL.LCModel.Infrastructure;

namespace FwLiteProjectSync.Tests;

/// <summary>
/// The model and the FieldWorks bridge know custom fields, but the sync doesn't compare them yet.
/// Until it does, it may neither copy nor clear a value, on either side. Goes when the sync learns custom fields.
/// </summary>
[Trait("Category", "Integration")]
public class CustomFieldsAreNotSyncedYetTests : IAsyncLifetime
{
    private static readonly string[] Classes = [CustomFieldClass.Entry, CustomFieldClass.Sense, CustomFieldClass.ExampleSentence];
    private readonly SyncFixture _fixture = SyncFixture.Create("custom-fields-" + Guid.NewGuid().ToString("N")[..8], "CustomFieldsAreNotSyncedYet");
    private FwDataMiniLcmApi FwData => _fixture.FwDataApi;
    private CrdtMiniLcmApi Crdt => _fixture.CrdtApi;
    private readonly Entry _entry = new()
    {
        Id = Guid.NewGuid(), LexemeForm = { ["en"] = "word" },
        Senses = [new Sense { Id = Guid.NewGuid(), Gloss = { ["en"] = "gloss" }, ExampleSentences = [new ExampleSentence { Id = Guid.NewGuid() }] }]
    };

    public async Task InitializeAsync()
    {
        await _fixture.InitializeAsync();
        await FwData.CreateEntry(_entry.Copy());
        foreach (var classId in new[] { LexEntryTags.kClassId, LexSenseTags.kClassId, LexExampleSentenceTags.kClassId })
        foreach (var type in new[] { CellarPropertyType.String, CellarPropertyType.MultiUnicode, CellarPropertyType.GenDate })
        {
            var field = new FieldDescription(FwData.Cache) { Class = classId, Name = type.ToString(), Userlabel = type.ToString(), HelpString = "", Type = type, WsSelector = WritingSystemServices.kwsAnal };
            NonUndoableUnitOfWorkHelper.Do(FwData.Cache.ActionHandlerAccessor, field.UpdateCustomField);
        }

        await SetTexts(FwData, "from FieldWorks");
        await _fixture.SyncService.Import(Crdt, FwData);
    }

    public Task DisposeAsync() => _fixture.DisposeAsync();

    private async Task SetTexts(IMiniLcmApi api, string text)
    {
        CustomFieldText[] Texts(string @class) =>
        [
            .. new[] { CustomFieldType.SingleText, CustomFieldType.PlainMultiText }.Select(t => new CustomFieldText(CustomFieldDefinition.MakeId(@class, t, t), "en", new RichString(text)))
        ];
        await api.SetCustomFieldTexts<Entry>(_entry.Id, _entry.Id, Texts(CustomFieldClass.Entry));
        await api.SetCustomFieldTexts<Sense>(_entry.Id, _entry.Senses[0].Id, Texts(CustomFieldClass.Sense));
        await api.SetCustomFieldTexts<ExampleSentence>(_entry.Id, _entry.Senses[0].ExampleSentences[0].Id, Texts(CustomFieldClass.ExampleSentence));
    }

    private string[] TextsInFieldWorks()
    {
        var metadata = (IFwMetaDataCacheManaged)FwData.Cache.MetaDataCacheAccessor;
        var data = FwData.Cache.DomainDataByFlid;
        var english = FwData.Cache.DefaultAnalWs;
        return
        [
            .. new[] { _entry.Id, _entry.Senses[0].Id, _entry.Senses[0].ExampleSentences[0].Id }.Select(id => FwData.Cache.ServiceLocator.GetObject(id)).SelectMany(o => new[]
            {
                data.get_StringProp(o.Hvo, metadata.GetFieldId2(o.ClassID, "String", false)).Text,
                data.get_MultiStringAlt(o.Hvo, metadata.GetFieldId2(o.ClassID, "MultiUnicode", false), english).Text
            })
        ];
    }

    private async Task<string[]> TextsInLite()
    {
        var entry = (await Crdt.GetEntry(_entry.Id))!;
        return
        [
            .. new[] { entry.CustomFields, entry.Senses[0].CustomFields, entry.Senses[0].ExampleSentences[0].CustomFields }
                .SelectMany(c => c!.Texts.Values).SelectMany(t => t.Values).Select(t => t.GetPlainText())
        ];
    }

    private async Task ShouldSync(int crdtChanges, int fwDataChanges, bool oldRecord)
    {
        var record = await _fixture.RegenerateAndGetSnapshot();
        if (oldRecord) record = await WithoutCustomFields();
        var result = await _fixture.SyncService.Sync(Crdt, FwData, record);
        (result.CrdtChanges, result.FwdataChanges).Should().Be((crdtChanges, fwDataChanges));
    }

    /// <summary>As a server from before custom fields saved it</summary>
    private async Task<ProjectSnapshot> WithoutCustomFields()
    {
        var path = ProjectSnapshotService.SnapshotPath(FwData.Project);
        var json = JsonNode.Parse(await File.ReadAllTextAsync(path))!;
        foreach (var entry in json[nameof(ProjectSnapshot.Entries)]!.AsArray())
        {
            entry!.AsObject().Remove(nameof(Entry.CustomFields)).Should().BeTrue();
            foreach (var sense in entry[nameof(Entry.Senses)]!.AsArray())
            {
                sense!.AsObject().Remove(nameof(Sense.CustomFields)).Should().BeTrue();
                foreach (var example in sense[nameof(Sense.ExampleSentences)]!.AsArray())
                    example!.AsObject().Remove(nameof(ExampleSentence.CustomFields)).Should().BeTrue();
            }
        }

        await File.WriteAllTextAsync(path, json.ToJsonString());
        var record = (await _fixture.Services.GetRequiredService<ProjectSnapshotService>().GetProjectSnapshot(FwData.Project))!;
        record.Entries.Should().OnlyContain(e => e.CustomFields == null && e.Senses.All(s => s.CustomFields == null));
        return record;
    }

    [Theory, InlineData(false), InlineData(true)]
    public async Task OnlyFieldWorksHasValues_NothingIsCopiedOrCleared(bool oldRecord)
    {
        TextsInFieldWorks().Should().HaveCount(6).And.OnlyContain(t => t == "from FieldWorks");

        await ShouldSync(0, 0, oldRecord);
        await ShouldSync(0, 0, oldRecord);

        TextsInFieldWorks().Should().HaveCount(6).And.OnlyContain(t => t == "from FieldWorks");
        (await TextsInLite()).Should().BeEmpty();
        (await Crdt.GetCustomFieldDefinitions().ToArrayAsync()).Should().BeEmpty();
    }

    /// <summary>Can't happen before the sync brings the definitions, but if it did</summary>
    [Theory, InlineData(false), InlineData(true)]
    public async Task BothSidesHaveValues_NothingIsCopiedOrCleared(bool oldRecord)
    {
        foreach (var @class in Classes)
        foreach (var type in new[] { CustomFieldType.SingleText, CustomFieldType.PlainMultiText })
            await Crdt.CreateCustomFieldDefinition(new CustomFieldDefinition { Id = CustomFieldDefinition.MakeId(@class, type, type), Class = @class, Type = type, Name = type, Label = type });
        await SetTexts(Crdt, "from Lite");

        await ShouldSync(0, 0, oldRecord);
        // Other edits of the same objects still sync, and take no custom value along
        await FwData.UpdateSense(_entry.Id, _entry.Senses[0].Id, new UpdateObjectInput<Sense>().Set(s => s.Gloss["en"], "edited in FieldWorks"));
        await Crdt.UpdateEntry(_entry.Id, new UpdateObjectInput<Entry>().Set(e => e.CitationForm["en"], "edited in Lite"));
        // The record of the first sync, from before the edits
        var record = await _fixture.Services.GetRequiredService<ProjectSnapshotService>().GetProjectSnapshot(FwData.Project);
        var result = await _fixture.SyncService.Sync(Crdt, FwData, record!);
        (result.CrdtChanges, result.FwdataChanges).Should().Be((1, 1));
        await ShouldSync(0, 0, oldRecord);

        TextsInFieldWorks().Should().HaveCount(6).And.OnlyContain(t => t == "from FieldWorks");
        (await TextsInLite()).Should().HaveCount(6).And.OnlyContain(t => t == "from Lite");
    }
}
