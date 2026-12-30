// SyncChecks holds a copy of this class
extern alias FwHeadlessProject;
using FwDataMiniLcmBridge;
using FwDataMiniLcmBridge.Api;
using FwDataMiniLcmBridge.LcmUtils;
using FwHeadless.Services;
using L10NSharp;
using Microsoft.Extensions.DependencyInjection;
using MiniLcm;
using SIL.LCModel;
using SIL.LCModel.Infrastructure;
using SIL.Progress;
using SyncChecks.RawFwData;
using FlexBridgeMetadataCache = FwHeadlessProject::FwHeadless.Services.FlexBridgeMetadataCache;

namespace SyncChecks.Simulator;

/// <summary>Someone who edits in FLEx and uses Send/Receive.</summary>
public class FlexUser(string name, string folder, HgHub hub, IProjectLoader loader)
{
    private readonly FwDataProject _project = new(SimulatedProject.Code, folder);

    public async Task Clone()
    {
        Directory.CreateDirectory(folder);
        var result = await SendReceiveHelpers.CloneProject(_project, SimulatedProject.Code, hub.Url, HubLogin);
        if (!result.Success) throw new InvalidOperationException($"{name} couldn't clone: {result.Output}");
    }

    /// <summary>Opens the project, edits it and closes it again.</summary>
    public void Edit(Action<LcmCache> edit)
    {
        using var cache = loader.LoadCache(_project);
        UndoableUnitOfWorkHelper.Do("Undo", "Redo", cache.ActionHandlerAccessor, () => edit(cache));
        cache.ActionHandlerAccessor.Commit();
    }

    /// <summary>For what liblcm makes an undo step of its own for</summary>
    public void EditWithoutTask(Action<LcmCache> edit)
    {
        using var cache = loader.LoadCache(_project);
        edit(cache);
        cache.ActionHandlerAccessor.Commit();
    }

    /// <summary>Does something with our own API that would be tedious with liblcm, such as making many words.</summary>
    public async Task EditWithApi(Func<FwDataMiniLcmApi, Task> edit)
    {
        await using var services = FlexServices.Create();
        await using var scope = services.CreateAsyncScope();
        var factory = scope.ServiceProvider.GetRequiredService<FwDataFactory>();
        using (var api = factory.GetFwDataMiniLcmApi(_project, saveOnDispose: false))
        {
            await edit(api);
            api.Save();
        }
        await factory.CloseProjectAsync(_project);
    }

    /// <summary>Everything in the project that FwLite knows of</summary>
    public Task<ProjectSnapshot> ReadAll() => Read(api => api.TakeProjectSnapshot());

    public async Task<T> Read<T>(Func<FwDataMiniLcmApi, Task<T>> read)
    {
        T contents;
        await using var services = FlexServices.Create();
        await using var scope = services.CreateAsyncScope();
        var factory = scope.ServiceProvider.GetRequiredService<FwDataFactory>();
        using (var api = factory.GetFwDataMiniLcmApi(_project, saveOnDispose: false)) contents = await read(api);
        await factory.CloseProjectAsync(_project);
        return contents;
    }

    /// <summary>The project's files, without what Mercurial keeps beside them.</summary>
    public RawProject ReadFiles() => new(RawProject.Load(_project).Objects.Where(file => !file.Key.StartsWith(".hg/")).ToDictionary());

    /// <summary>Commits the edits as they are now, so that work the others send in the meantime has to be merged with it.</summary>
    public Task CommitBeforePulling() => SendReceive(hub.FreezeCopy(SimulatedProject.Code));

    public Task SendReceive() => SendReceive(SimulatedProject.Code);

    // FwHeadless's own helper always commits as "FieldWorks Lite"
    private async Task SendReceive(string repository)
    {
        var progress = new StringBuilderProgress();
        var options = new Dictionary<string, string>
        {
            ["fullPathToProject"] = _project.ProjectFolder,
            ["fwdataFilename"] = _project.FileName,
            ["fdoDataModelVersion"] = SimulatedProject.ModelVersion,
            ["languageDepotRepoName"] = "LexBox",
            ["languageDepotRepoUri"] = hub.Url.Replace("://", "://user:password@") + repository,
            ["deleteRepoIfNoSuchBranch"] = "false",
            ["user"] = name,
        };
        await Task.Run(() =>
        {
            FlexBridgeMetadataCache.Reset();
            // FLEx sets up translated messages for Chorus when it starts. FwHeadless doesn't, so this must not stay on.
            var strict = LocalizationManager.StrictInitializationMode;
            LocalizationManager.StrictInitializationMode = false;
            try
            {
                LfMergeBridge.LfMergeBridge.Execute("Language_Forge_Send_Receive", progress, options, out _);
            }
            finally
            {
                LocalizationManager.StrictInitializationMode = strict;
            }
        });
        if (progress.ErrorEncountered) throw new InvalidOperationException($"{name}'s Send/Receive failed: {progress.Text}");
    }

    public static SendReceiveHelpers.SendReceiveAuth HubLogin { get; } = new("user", "password");
}
