using FwLiteProjectSync.Tests.Fixtures;
using LcmCrdt;
using Microsoft.Extensions.DependencyInjection;
using MiniLcm;
using MiniLcm.Models;
using SIL.Harmony;
using SIL.LCModel;
using SIL.LCModel.Infrastructure;

namespace FwLiteProjectSync.Tests;

/// <summary>
/// "Swap Lexeme Form with Allomorph" in FieldWorks puts another form, with its own id, in the lexeme form's place.
/// A change to the lexeme form in FwLite doesn't say which form was edited.
/// </summary>
public class LexemeFormSwapSyncTests : IAsyncLifetime
{
    private readonly SyncFixture _fixture = new();
    private readonly Guid _entryId = Guid.NewGuid();
    private AsyncServiceScope _offlineScope;
    private CrdtMiniLcmApi _offlineApi = null!;
    private ProjectSnapshot _lastSync = null!;
    private IMoForm _swappedOut = null!;
    private IMoForm _swappedIn = null!;

    private DataModel LexboxCopy => _fixture.Services.GetRequiredService<DataModel>();
    private DataModel OfflineCopy => _offlineScope.ServiceProvider.GetRequiredService<DataModel>();

    public async Task InitializeAsync()
    {
        await _fixture.InitializeAsync();
        await _fixture.FwDataApi.CreateEntry(new() { Id = _entryId, LexemeForm = { ["en"] = "sing" } });
        var entry = _fixture.FwDataApi.EntriesRepository.GetObject(_entryId);
        _swappedOut = entry.LexemeFormOA;
        EditInFieldWorks(() =>
        {
            _swappedIn = entry.Services.GetInstance<IMoStemAllomorphFactory>().Create();
            entry.AlternateFormsOS.Add(_swappedIn);
            _swappedIn.MorphTypeRA = _swappedOut.MorphTypeRA;
            _swappedIn.Form.set_String(entry.Cache.DefaultVernWs, "sang");
        });
        await _fixture.SyncService.Import(_fixture.CrdtApi, _fixture.FwDataApi);
        _lastSync = await _fixture.RegenerateAndGetSnapshot();

        _offlineScope = _fixture.Services.GetRequiredService<IServiceScopeFactory>().CreateAsyncScope();
        var code = $"offline-{_entryId:N}";
        var project = await _offlineScope.ServiceProvider.GetRequiredService<CrdtProjectsService>()
            .CreateProject(new(code, code, FwProjectId: _fixture.FwDataApi.ProjectId));
        _offlineApi = (CrdtMiniLcmApi)await _offlineScope.ServiceProvider.OpenCrdtProject(project);
        await OfflineCopy.SyncWith(LexboxCopy);
    }

    public async Task DisposeAsync()
    {
        await _offlineScope.DisposeAsync();
        await _fixture.DisposeAsync();
    }

    private void EditInFieldWorks(Action edit)
    {
        UndoableUnitOfWorkHelper.DoUsingNewOrCurrentUOW("test", "undo test", _fixture.FwDataApi.Cache.ActionHandlerAccessor, edit);
    }

    private void SwapLexemeFormWithAllomorph()
    {
        var entry = _fixture.FwDataApi.EntriesRepository.GetObject(_entryId);
        EditInFieldWorks(() =>
        {
            entry.AlternateFormsOS.Insert(_swappedIn.IndexInOwner, _swappedOut);
            entry.LexemeFormOA = _swappedIn;
        });
    }

    private async Task SyncWithFieldWorks()
    {
        await _fixture.SyncService.Sync(_fixture.CrdtApi, _fixture.FwDataApi, _lastSync);
        _lastSync = await _fixture.RegenerateAndGetSnapshot();
    }

    private async Task CorrectTheLexemeFormOffline()
    {
        var before = (await _offlineApi.GetEntry(_entryId))!;
        before.LexemeForm["en"].Should().Be("sing", "the offline user hasn't seen the swap");
        var after = before.Copy();
        after.LexemeForm["en"] = "sing-corrected";
        await _offlineApi.UpdateEntry(before, after);
    }

    private static string Text(IMoForm form) => form.Form.VernacularDefaultWritingSystem.Text;

    [Fact]
    public async Task WithoutASwap_AnOfflineEditReachesTheLexemeForm()
    {
        await SyncWithFieldWorks();
        await CorrectTheLexemeFormOffline();
        await LexboxCopy.SyncWith(OfflineCopy);
        await SyncWithFieldWorks();

        Text(_swappedOut).Should().Be("sing-corrected");
        Text(_swappedIn).Should().Be("sang");
    }

    [Fact]
    public async Task ASwap_SyncsWithoutChangingEitherForm()
    {
        SwapLexemeFormWithAllomorph();
        await SyncWithFieldWorks();

        (await _fixture.CrdtApi.GetEntry(_entryId))!.LexemeForm["en"].Should().Be("sang");
        Text(_swappedOut).Should().Be("sing");
        Text(_swappedIn).Should().Be("sang");
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AfterASwap_AnOfflineEditOfTheOldLexemeFormLeavesTheNewOneAlone(bool editedBeforeTheSync)
    {
        if (editedBeforeTheSync) await CorrectTheLexemeFormOffline();
        SwapLexemeFormWithAllomorph();
        await SyncWithFieldWorks();
        if (!editedBeforeTheSync) await CorrectTheLexemeFormOffline();
        await LexboxCopy.SyncWith(OfflineCopy);
        await SyncWithFieldWorks();

        Text(_swappedIn).Should().Be("sang", "nobody edited this form");
    }
}
