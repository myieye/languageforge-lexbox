using FwLiteProjectSync.Tests.Fixtures;
using LexCore.Sync;
using MiniLcm;
using MiniLcm.Models;
using SIL.LCModel;
using SIL.LCModel.Core.Cellar;
using SIL.LCModel.Infrastructure;

namespace FwLiteProjectSync.Tests;

/// <summary>One device merges words while another one undoes an earlier merge, so a sense can become part of one that is in another word again</summary>
[Trait("Category", "Integration")]
public class MergeBesideUndoSyncTests : IAsyncLifetime
{
    private readonly SwapSyncFixture _project = new();

    public Task InitializeAsync() => _project.InitializeAsync();
    public Task DisposeAsync() => _project.DisposeAsync();

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task TextsFromFieldWorks_GoWithTheirSenseIntoTheOtherWord(bool undone)
    {
        var fieldWorks = _project.FieldWorks;
        fieldWorks.ReadCustomFieldValues = true;
        var description = new FieldDescription(fieldWorks.Cache) { Class = LexSenseTags.kClassId, Name = "Text", Userlabel = "Text", HelpString = "", Type = CellarPropertyType.String, WsSelector = -1 };
        _project.InFieldWorks(description.UpdateCustomField);
        var field = CustomFieldDefinition.MakeId(CustomFieldClass.Sense, "String", "Text");
        async Task<Entry> Create(string name) => await fieldWorks.CreateEntry(new Entry { LexemeForm = { ["en"] = name }, Senses = [new Sense { Id = Guid.NewGuid(), Gloss = { ["en"] = name } }] });
        var (target, earlier, later) = (await Create("target"), await Create("earlier"), await Create("later"));
        await _project.FirstSync();
        var (ann, ben) = (await _project.AddDevice(), await _project.AddDevice());
        async Task Merge(Guid from, params (Sense Sense, Sense Into)[] combine)
        {
            var into = await ben.Open(target.Id);
            await ben.Api.MergeEntries(await ben.Open(from), into, into.Copy(), combine.ToDictionary(c => c.Sense.Id, c => c.Into.Id));
            await Task.Delay(5);
        }
        async Task Everyone()
        {
            foreach (var device in new[] { ann, ben, ann }) await device.Sync();
        }
        await Merge(earlier.Id);
        await Everyone();
        await _project.SyncWithFieldWorks();
        await Everyone();

        if (undone) await ann.Api.UndoMergeEntries(earlier.Id);
        await Merge(later.Id, (target.Senses[0], earlier.Senses[0]));
        await fieldWorks.SetCustomFieldTexts<Sense>(target.Id, target.Senses[0].Id, [new(field, "en", new RichString("from FieldWorks", "en"))]);
        await fieldWorks.UpdateSense(target.Id, target.Senses[0].Id, new UpdateObjectInput<Sense>().Set(s => s.Definition["en"], new RichString("defined in FieldWorks", "en")));
        await Everyone();
        await _project.SyncWithFieldWorks();

        foreach (var api in new IMiniLcmApi[] { _project.Server, fieldWorks })
        {
            var senses = await api.GetAllEntries().SelectMany(e => e.Senses).ToArrayAsync();
            senses.Should().NotContain(s => s.Id == target.Senses[0].Id);
            var remaining = senses.Single(s => s.Id == earlier.Senses[0].Id);
            remaining.Definition["en"].GetPlainText().Should().Be("defined in FieldWorks");
            remaining.CustomFields!.Texts.GetValueOrDefault(field)?["en"].GetPlainText().Should().Be("from FieldWorks");
        }
        (await _project.SyncWithFieldWorks()).Should().Be(new SyncResult(0, 0));
    }
}
