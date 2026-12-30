using LcmCrdt.FullTextSearch;
using Microsoft.EntityFrameworkCore;

namespace LcmCrdt.Tests.MiniLcmTests;

public class CustomFieldSearchTests : CustomFieldSearchTestsBase
{
    private readonly MiniLcmApiFixture _fixture = new();

    protected override async Task<IMiniLcmApi> NewApi()
    {
        await _fixture.InitializeAsync();
        return _fixture.Api;
    }

    public override async Task DisposeAsync()
    {
        await base.DisposeAsync();
        await _fixture.DisposeAsync();
    }

    protected override Task AddField(string @class, string type, string name)
    {
        var field = new CustomFieldDefinition { Id = CustomFieldDefinition.MakeId(@class, type, name), Class = @class, Type = type, Name = name, Label = name, WsSelector = -3 };
        return BaseApi.CreateCustomFieldDefinition(field with { ValuesAreSynced = field.IsText });
    }

    protected override Task AddRecording<T>(Guid entryId, T obj, Guid fieldId, string fileName) =>
        BaseApi.SetCustomFieldTexts<T>(entryId, obj.Id, [new(fieldId, AudioWs, new RichString("sil-media://test/" + fileName, AudioWs))]);

    private async Task<CustomFieldDefinition> GetField(Guid id) => await BaseApi.GetCustomFieldDefinitions().SingleAsync(f => f.Id == id);

    private async Task<EntrySearchRecord[]> IndexInOrder()
    {
        await using var service = _fixture.GetService<EntrySearchServiceFactory>().CreateSearchService();
        return await service.EntrySearchRecords.OrderBy(r => r.Id).ToArrayAsync();
    }

    [Fact]
    public async Task Filter_ByAFieldThatWasntSyncedYet_DoesntCallItEmpty()
    {
        await BaseApi.UpdateCustomFieldDefinition(await GetField(Region) with { ValuesAreSynced = false });

        (await Filter($"CustomFields[{Region}]=")).Should().BeEmpty();
        (await Filter($"CustomFields[{Region}]!=")).Should().BeEmpty();
        (await Filter($"Senses.CustomFields[{Remark}]!=")).Should().NotBeEmpty();
    }

    [Fact]
    public async Task ADeletedField_LeavesTheIndex()
    {
        (await IndexInOrder()).Should().Contain(r => r.CustomFields.Contains("coast"));

        foreach (var field in new[] { Region, Remark, Speaker }) await BaseApi.DeleteCustomFieldDefinition(field);

        var index = await IndexInOrder();
        index.Should().OnlyContain(r => r.CustomFields == "");
        (await Filter($"CustomFields[{Region}]=")).Should().BeEmpty();
        await using var service = _fixture.GetService<EntrySearchServiceFactory>().CreateSearchService();
        await service.RegenerateEntrySearchTable();
        (await IndexInOrder()).Should().BeEquivalentTo(index);
    }

    [Fact]
    public async Task TextThatTheIndexKeepsApart_IsFoundToo()
    {
        await Api.CreateEntry(new Entry
        {
            LexemeForm = { ["en"] = "pointed" },
            CustomFields = new() { Texts = { [Region] = new() { ["en"] = new RichString("שָׁלוֹם", "en") } } }
        });

        var options = new QueryOptions { SearchFields = ExtraSearchFields.CustomFields };
        (await Api.SearchEntries("שלום", options).Select(e => e.LexemeForm["en"]).ToArrayAsync()).Should().Equal("pointed");
    }
}
