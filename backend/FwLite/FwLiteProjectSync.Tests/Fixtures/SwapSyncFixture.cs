using System.Text.Json;
using FwDataMiniLcmBridge.Api;
using LcmCrdt;
using LcmCrdt.Changes;
using LcmCrdt.Harmony;
using LcmCrdt.Utils;
using LexCore.Sync;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using MiniLcm;
using MiniLcm.Models;
using SIL.Harmony;
using SIL.Harmony.Config;
using SIL.Harmony.Core;
using SIL.LCModel;
using SIL.LCModel.Infrastructure;
using SystemTextJsonPatch;

namespace FwLiteProjectSync.Tests.Fixtures;

/// <summary>
/// A FieldWorks project, the server that merges with it (its database also plays Lexbox) and devices with FW Lite.
/// The server writes with the client id that FwHeadless has, because the devices note which of its commits they have seen.
/// </summary>
public class SwapSyncFixture : IAsyncLifetime
{
    private readonly SyncFixture _fixture = new();
    private readonly List<Device> _devices = [];
    private ProjectSnapshot _lastSync = null!;

    public FwDataMiniLcmApi FieldWorks => _fixture.FwDataApi;
    public CrdtMiniLcmApi Server => _fixture.CrdtApi;
    public IServiceProvider Services => _fixture.Services;
    public DataModel ServerModel => _fixture.Services.GetRequiredService<DataModel>();
    private LcmCache Cache => FieldWorks.Cache;
    private ILexEntryRepository Entries => Cache.ServiceLocator.GetInstance<ILexEntryRepository>();

    /// <summary>Whether the sync repeats merges made in FieldWorks in FW Lite. Off, as in FwHeadless, unless a test needs it</summary>
    public bool RepeatsMerges { set => _fixture.SyncConfig.RepeatFieldWorksMergesInCrdt = value; }

    public async Task InitializeAsync()
    {
        await _fixture.InitializeAsync();
        await _fixture.Services.GetRequiredService<CurrentProjectService>().ChangeClientId(CommitHelpers.FieldWorksClientId);
        await FieldWorks.CreateWritingSystem(new WritingSystem
        {
            Id = Guid.NewGuid(), Type = WritingSystemType.Vernacular, WsId = "fr", Name = "French", Abbreviation = "fr", Font = "Arial"
        });
    }

    public async Task DisposeAsync()
    {
        foreach (var device in _devices) await device.DisposeAsync();
        await _fixture.DisposeAsync();
    }

    public async Task FirstSync()
    {
        await _fixture.SyncService.Import(Server, FieldWorks);
        await SaveSnapshot(new(FieldWorks.GetLexemeFormIds(), FieldWorks.GetAllomorphIds(), []));
    }

    public Task<SyncResult> SyncWithFieldWorks() => SyncWithFieldWorks(_fixture.SyncService);

    public async Task<SyncResult> SyncWithFieldWorks(CrdtFwdataProjectSyncService service)
    {
        LexemeFormRecord lexemeForms = null!;
        var result = await service.Sync(Server, FieldWorks, _lastSync, beforeSave: record =>
        {
            lexemeForms = record;
            return Task.CompletedTask;
        });
        await SaveSnapshot(lexemeForms);
        return result;
    }

    /// <param name="lexemeForms">Null as in a snapshot from an older version or from an admin</param>
    public async Task SaveSnapshot(LexemeFormRecord? lexemeForms)
    {
        var snapshots = _fixture.Services.GetRequiredService<ProjectSnapshotService>();
        await snapshots.RegenerateProjectSnapshot(Server, FieldWorks.Project, keepBackup: false, lexemeForms);
        _lastSync = (await snapshots.GetProjectSnapshot(FieldWorks.Project))!;
    }

    public Task<CrdtFwdataProjectSyncService.DryRunSyncResult> SyncDryRun() => _fixture.SyncService.SyncDryRun(Server, FieldWorks, _lastSync);

    public async Task<Device> AddDevice()
    {
        var scope = _fixture.Services.GetRequiredService<IServiceScopeFactory>().CreateAsyncScope();
        var code = $"device-{Guid.NewGuid():N}";
        var project = await scope.ServiceProvider.GetRequiredService<CrdtProjectsService>()
            .CreateProject(new(code, code, FwProjectId: FieldWorks.ProjectId));
        var device = new Device(scope, (CrdtMiniLcmApi)await scope.ServiceProvider.OpenCrdtProject(project), ServerModel);
        _devices.Add(device);
        await device.Sync();
        return device;
    }

    /// <summary>One copy of the project in FW Lite. It has nothing new until <see cref="Sync"/>.</summary>
    public sealed class Device(AsyncServiceScope scope, CrdtMiniLcmApi api, DataModel server) : IAsyncDisposable
    {
        public CrdtMiniLcmApi Api => api;
        public DataModel Model => scope.ServiceProvider.GetRequiredService<DataModel>();
        public IServiceProvider Services => scope.ServiceProvider;
        public T Get<T>() where T : notnull => scope.ServiceProvider.GetRequiredService<T>();
        public Task Sync() => Model.SyncWith(server);
        public async Task<Entry> Open(Guid entryId) => (await api.GetEntry(entryId))!;

        public async Task Save(Entry shown, Action<Entry> edit)
        {
            var after = shown.Copy();
            edit(after);
            await api.UpdateEntry(shown, after);
        }

        public async Task Edit(Guid entryId, Action<Entry> edit) => await Save(await Open(entryId), edit);
        public Task Type(Guid entryId, string text, string ws = "en") => Edit(entryId, e => e.LexemeForm[ws] = text);

        public Task Undelete(Guid entryId) =>
            Model.AddChange(api.ProjectData.ClientId, new JsonPatchChange<Entry>(entryId, new JsonPatchDocument<Entry>().Replace(e => e.DeletedAt, null)));

        /// <param name="note">Null as in an app from before the notes on lexeme form edits</param>
        public Task TypeWithNote(Guid entryId, string text, string? note) =>
            Model.AddChange(api.ProjectData.ClientId, new JsonPatchChange<Entry>(entryId, new JsonPatchDocument<Entry>().Replace(e => e.LexemeForm["en"], text)),
                new CommitMetadata { [LexemeFormEdit.MetadataKey] = note });

        /// <summary>As if the clock had been an hour ahead for a moment. Everyone who has this commit gives later ones a later time.</summary>
        public Task AddCommitInTheFuture()
        {
            var commit = new ServerCommit(Guid.NewGuid())
            {
                ClientId = api.ProjectData.ClientId,
                HybridDateTime = new HybridDateTime(DateTimeOffset.UtcNow.AddHours(1), 0)
            };
            var options = scope.ServiceProvider.GetRequiredService<IOptions<HarmonyConfig>>().Value.JsonSerializerOptions;
            return ((ISyncable)Model).AddRangeFromSync([JsonSerializer.Deserialize<Commit>(JsonSerializer.Serialize(commit), options)!]);
        }

        public ValueTask DisposeAsync() => scope.DisposeAsync();
    }

    public void InFieldWorks(Action edit) => UndoableUnitOfWorkHelper.DoUsingNewOrCurrentUOW("test", "undo test", Cache.ActionHandlerAccessor, edit);

    public ILexEntry LexEntry(Guid entryId) => Entries.GetObject(entryId);

    public async Task<IMoForm> CreateWord(Guid entryId, string text, string? french = null)
    {
        var entry = new Entry { Id = entryId, LexemeForm = { ["en"] = text } };
        if (french is not null) entry.LexemeForm["fr"] = french;
        await FieldWorks.CreateEntry(entry);
        return LexEntry(entryId).LexemeFormOA;
    }

    public IMoForm AddAllomorph(Guid entryId, string text, string? french = null, bool? isAffix = null)
    {
        IMoForm form = null!;
        InFieldWorks(() =>
        {
            var entry = LexEntry(entryId);
            var likeLexemeForm = isAffix is null || isAffix == entry.LexemeFormOA is IMoAffixAllomorph;
            form = isAffix ?? entry.LexemeFormOA is IMoAffixAllomorph
                ? Cache.ServiceLocator.GetInstance<IMoAffixAllomorphFactory>().Create()
                : Cache.ServiceLocator.GetInstance<IMoStemAllomorphFactory>().Create();
            entry.AlternateFormsOS.Add(form);
            form.MorphTypeRA = likeLexemeForm ? entry.LexemeFormOA.MorphTypeRA : MorphType(isAffix is true);
            SetText(form, text);
            if (french is not null) SetText(form, french, "fr");
        });
        return form;
    }

    private IMoMorphType MorphType(bool isAffix) => Cache.ServiceLocator.GetInstance<IMoMorphTypeRepository>()
        .GetObject(isAffix ? MoMorphTypeTags.kguidMorphSuffix : MoMorphTypeTags.kguidMorphStem);

    public void SetText(IMoForm form, string text, string ws = "en") =>
        InFieldWorks(() => form.Form.set_String(Cache.ServiceLocator.WritingSystemManager.Get(ws).Handle, text));

    public string Text(IMoForm form, string ws = "en") =>
        form.Form.get_String(Cache.ServiceLocator.WritingSystemManager.Get(ws).Handle).Text ?? "";

    /// <summary>As the command "Swap Lexeme Form with Allomorph" does it</summary>
    public void Swap(Guid entryId, IMoForm allomorph) => InFieldWorks(() =>
    {
        var entry = LexEntry(entryId);
        entry.AlternateFormsOS.Insert(allomorph.IndexInOwner, entry.LexemeFormOA);
        entry.LexemeFormOA = allomorph;
    });

    /// <summary>As when the morph type is changed between stem and affix: FieldWorks replaces the object, which gets a new id</summary>
    public IMoForm Convert(Guid entryId)
    {
        IMoForm form = null!;
        InFieldWorks(() =>
        {
            var entry = LexEntry(entryId);
            var toAffix = entry.LexemeFormOA is IMoStemAllomorph;
            form = toAffix
                ? Cache.ServiceLocator.GetInstance<IMoAffixAllomorphFactory>().Create()
                : Cache.ServiceLocator.GetInstance<IMoStemAllomorphFactory>().Create();
            entry.ReplaceMoForm(entry.LexemeFormOA, form);
            form.MorphTypeRA = MorphType(toAffix);
        });
        return form;
    }

    public async Task<Entry?> InLite(Guid entryId) => await Server.GetEntry(entryId);
}
