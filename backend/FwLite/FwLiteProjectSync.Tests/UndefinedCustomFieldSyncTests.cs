using System.Xml.Linq;
using FwDataMiniLcmBridge;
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
/// The file has a text of a custom field that isn't defined, for example because one person deleted the field while another wrote in it,
/// and nothing repaired the merged file. liblcm stops loading the word there, so all custom fields after it look empty.
/// </summary>
[Trait("Category", "Integration")]
public class UndefinedCustomFieldSyncTests : IAsyncLifetime
{
    private static readonly Guid FieldId = CustomFieldDefinition.MakeId(CustomFieldClass.Entry, "MultiUnicode", "Healthy");
    private readonly SyncFixture _fixture = SyncFixture.Create("undefined-field-" + Guid.NewGuid().ToString("N")[..8], nameof(UndefinedCustomFieldSyncTests), mockFwProjectLoader: false);
    private FwDataMiniLcmApi FwData => _fixture.FwDataApi;
    private CrdtMiniLcmApi Crdt => _fixture.CrdtApi;
    private readonly Entry _entry = new() { Id = Guid.NewGuid(), LexemeForm = { ["en"] = "word" } };

    public Task InitializeAsync() => _fixture.InitializeAsync();
    public Task DisposeAsync() => _fixture.DisposeAsync();

    private async Task EditFile(Action<XDocument> edit)
    {
        var factory = _fixture.Services.GetRequiredService<FwDataFactory>();
        await factory.CloseProjectAsync(FwData.Project);
        var file = XDocument.Load(FwData.Project.FilePath);
        edit(file);
        file.Save(FwData.Project.FilePath);
        _fixture.FwDataApi = factory.GetFwDataMiniLcmApi(FwData.Project, false);
    }

    private async Task<string?> HealthyText(IMiniLcmApi api) =>
        (await api.GetEntry(_entry.Id))!.CustomFields!.Texts.GetValueOrDefault(FieldId)?["en"].GetPlainText();

    [Fact]
    public async Task ATextOfAnUndefinedField_StopsTheSync()
    {
        FwData.ReadCustomFieldValues = true;
        await FwData.CreateEntry(_entry.Copy());
        var field = new FieldDescription(FwData.Cache)
        {
            Class = LexEntryTags.kClassId, Name = "Healthy", Userlabel = "Healthy", HelpString = "", Type = CellarPropertyType.MultiUnicode, WsSelector = WritingSystemServices.kwsAnal
        };
        NonUndoableUnitOfWorkHelper.Do(FwData.Cache.ActionHandlerAccessor, field.UpdateCustomField);
        await FwData.SetCustomFieldTexts<Entry>(_entry.Id, _entry.Id, [new(FieldId, "en", new RichString("healthy", "en"))]);
        await _fixture.SyncService.Import(Crdt, FwData);
        (await HealthyText(Crdt)).Should().Be("healthy");
        var snapshot = await _fixture.RegenerateAndGetSnapshot();
        FwData.Save();
        await EditFile(file => file.Descendants("Custom").Single().AddBeforeSelf(XElement.Parse("""<Custom name="Undefined"><AUni ws="en">other</AUni></Custom>""")));

        var sync = () => _fixture.SyncService.Sync(Crdt, FwData, snapshot);
        await sync.Should().ThrowAsync<UnreadableFwDataException>();

        (await HealthyText(Crdt)).Should().Be("healthy");
        // as if the field had been defined again
        await EditFile(file => file.Descendants("Custom").First().Remove());
        FwData.ReadCustomFieldValues = true;
        (await _fixture.SyncService.Sync(Crdt, FwData, snapshot)).Should().BeEquivalentTo(new { CrdtChanges = 0, FwdataChanges = 0 });
        (await HealthyText(FwData)).Should().Be("healthy");
        (await HealthyText(Crdt)).Should().Be("healthy");
    }
}
