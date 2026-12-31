using FwLiteProjectSync.Tests.Fixtures;
using LexCore.Sync;
using Microsoft.Extensions.DependencyInjection;
using MiniLcm.Models;
using SIL.LCModel.Infrastructure;

namespace FwLiteProjectSync.Tests;

/// <summary>In FLEx, clearing the checkbox of a writing system only hides it. That must not stop the sync.</summary>
public class WritingSystemHiddenInFieldWorksTests : IAsyncLifetime
{
    private readonly SyncFixture _fixture = SyncFixture.Create("hidden-" + Guid.NewGuid().ToString("N")[..8], nameof(WritingSystemHiddenInFieldWorksTests));
    private readonly Guid _entryId = Guid.NewGuid();
    private string ShownInFieldWorks => _fixture.FwDataApi.Cache.LangProject.CurVernWss;

    public async Task InitializeAsync()
    {
        await _fixture.InitializeAsync();
        await _fixture.FwDataApi.CreateWritingSystem(French());
        await _fixture.FwDataApi.CreateEntry(new() { Id = _entryId, LexemeForm = { { "en", "apple" }, { "fr", "pomme" } } });
    }

    public Task DisposeAsync() => _fixture.DisposeAsync();

    [Theory]
    [InlineData("fr", "en")]
    [InlineData("en", "fr")] // the default
    public async Task StaysHidden_AndItsTextsAreStillSynced(string hidden, string shown)
    {
        await Import();
        Hide(hidden);

        await Sync();
        (await Sync()).Should().Be(new SyncResult(0, 0));
        var before = (await _fixture.CrdtApi.GetEntry(_entryId))!;
        (before.LexemeForm["en"], before.LexemeForm["fr"]).Should().Be(("apple", "pomme"));

        var after = before.Copy();
        after.LexemeForm[hidden] = "changed";
        await _fixture.CrdtApi.UpdateEntry(before, after);
        (await Sync()).FwdataChanges.Should().Be(1);

        ShownInFieldWorks.Should().Be(shown);
        (await _fixture.FwDataApi.GetEntry(_entryId))!.LexemeForm[hidden].Should().Be("changed");
        (await _fixture.CrdtApi.GetWritingSystems()).Vernacular.Select(ws => ws.WsId.Code).Should().BeEquivalentTo("en", "fr");
    }

    [Fact]
    public async Task IsShownAgain_WhenItIsAddedInFwLite()
    {
        Hide("fr");
        await Import();
        await _fixture.CrdtApi.CreateWritingSystem(French());

        await Sync();
        ShownInFieldWorks.Should().Be("en fr");
        await Sync(); // FieldWorks' details of it reach FW Lite
        (await Sync()).Should().Be(new SyncResult(0, 0));
    }

    private static WritingSystem French() => new()
    {
        Id = Guid.NewGuid(), Type = WritingSystemType.Vernacular, WsId = "fr", Name = "French", Abbreviation = "Fr", Font = "",
    };

    private void Hide(string code)
    {
        var cache = _fixture.FwDataApi.Cache;
        UndoableUnitOfWorkHelper.DoUsingNewOrCurrentUOW("hide", "show", cache.ActionHandlerAccessor, () =>
            cache.ServiceLocator.WritingSystems.CurrentVernacularWritingSystems.Remove(cache.ServiceLocator.WritingSystemManager.Get(code)));
    }

    private async Task Import()
    {
        await _fixture.SyncService.Import(_fixture.CrdtApi, _fixture.FwDataApi);
        await _fixture.RegenerateAndGetSnapshot();
    }

    private async Task<SyncResult> Sync()
    {
        var snapshot = await _fixture.Services.GetRequiredService<ProjectSnapshotService>().GetProjectSnapshot(_fixture.FwDataApi.Project);
        var result = await _fixture.SyncService.Sync(_fixture.CrdtApi, _fixture.FwDataApi, snapshot!);
        await _fixture.RegenerateAndGetSnapshot();
        return result;
    }
}
