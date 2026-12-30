using FwDataMiniLcmBridge.Api;
using FwDataMiniLcmBridge.Tests.Fixtures;
using MiniLcm.Models;
using SIL.LCModel;
using SIL.LCModel.Core.Cellar;
using SIL.LCModel.Core.Text;
using SIL.LCModel.Infrastructure;

namespace FwDataMiniLcmBridge.Tests.MiniLcmTests;

[Collection(ProjectLoaderFixture.Name)]
public class CustomFieldSearchTests(ProjectLoaderFixture fixture) : CustomFieldSearchTestsBase
{
    private FwDataMiniLcmApi FwApi => (FwDataMiniLcmApi)BaseApi;

    protected override Task<IMiniLcmApi> NewApi()
    {
        var api = fixture.NewProjectApi("custom-field-search-test", "en", "en");
        api.ReadCustomFieldValues = true;
        return Task.FromResult<IMiniLcmApi>(api);
    }

    protected override Task AddField(string @class, string type, string name)
    {
        var field = new FieldDescription(FwApi.Cache)
        {
            Class = FwApi.Cache.MetaDataCacheAccessor.GetClassId(@class),
            Name = name, Userlabel = name, HelpString = "", Type = Enum.Parse<CellarPropertyType>(type), WsSelector = -3
        };
        NonUndoableUnitOfWorkHelper.Do(FwApi.Cache.ActionHandlerAccessor, field.UpdateCustomField);
        return Task.CompletedTask;
    }

    protected override Task AddRecording<T>(Guid entryId, T obj, Guid fieldId, string fileName)
    {
        var cache = FwApi.Cache;
        var lcmObject = cache.ServiceLocator.ObjectRepository.GetObject(obj.Id);
        var ws = cache.ServiceLocator.WritingSystemManager.Get(AudioWs).Handle;
        var text = TsStringUtils.MakeString(fileName, ws);
        NonUndoableUnitOfWorkHelper.Do(cache.ActionHandlerAccessor, () =>
        {
            if (fieldId == Region) cache.DomainDataByFlid.get_MultiStringProp(lcmObject.Hvo, Flid("LexEntry", "Region")).set_String(ws, text);
            else cache.DomainDataByFlid.SetString(lcmObject.Hvo, Flid("LexSense", "Remark"), text);
        });
        return Task.CompletedTask;
    }

    private int Flid(string @class, string name) => FwApi.Cache.MetaDataCacheAccessor.GetFieldId(@class, name, false);

    [Fact]
    public async Task Filter_WhenTextsArentRead_DoesntCallThemEmpty()
    {
        FwApi.ReadCustomFieldValues = false;

        (await Filter($"CustomFields[{Region}]=")).Should().BeEmpty();
        (await Filter($"CustomFields[{Region}]!=")).Should().BeEmpty();
    }

    [Fact]
    public async Task TextOfASubsense_IsFound()
    {
        var entry = await Api.CreateEntry(new Entry { LexemeForm = { ["en"] = "nested" }, Senses = [new Sense()] });
        var cache = FwApi.Cache;
        NonUndoableUnitOfWorkHelper.Do(cache.ActionHandlerAccessor, () =>
        {
            var subsense = cache.ServiceLocator.GetInstance<ILexSenseFactory>().Create();
            FwApi.EntriesRepository.GetObject(entry.Id).SensesOS[0].SensesOS.Add(subsense);
            cache.DomainDataByFlid.SetString(subsense.Hvo, Flid("LexSense", "Remark"), TsStringUtils.MakeString("giraffe", cache.DefaultAnalWs));
        });

        var options = new QueryOptions { SearchFields = ExtraSearchFields.CustomFields };
        (await Api.SearchEntries("giraffe", options).Select(e => e.Id).ToArrayAsync()).Should().Equal(entry.Id);
        (await Filter($"Senses.CustomFields[{Remark}]#di*giraffe")).Should().Equal("nested");
    }

    [Fact]
    public async Task Filter_AddsNoEmptyTexts()
    {
        int CountMultiStrings() => FwApi.EntriesRepository.AllInstances()
            .Count(e => CustomFieldTexts.FindMultiString(e, Flid("LexEntry", "Region")) is not null);
        var before = CountMultiStrings();

        await Filter($"CustomFields[{Region}]=");

        CountMultiStrings().Should().Be(before);
    }
}
