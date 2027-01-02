using FwDataMiniLcmBridge;
using FwDataMiniLcmBridge.Api;
using FwDataMiniLcmBridge.LcmUtils;
using FwHeadless.Services;
using FwLiteProjectSync;
using LcmCrdt;
using LcmCrdt.Project;
using LcmCrdt.RemoteSync;
using LexCore.Sync;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MiniLcm;
using MiniLcm.Validators;
using SIL.Harmony;
using SIL.Harmony.Config;
using SIL.LCModel;

namespace SyncChecks.Simulator;

/// <summary>Moments in a merge, in the order they come</summary>
public enum MergeStep
{
    /// <summary>The server has the commits of both hubs, and hasn't touched either project yet.</summary>
    Pulled,
    /// <summary>Both of the server's projects have everything, and FLEx users don't.</summary>
    Synced,
    /// <summary>FLEx users can get everything, and the server hasn't noted that yet.</summary>
    Sent,
    /// <summary>FwLite users can get everything too, and the server's own FwLite project doesn't have it yet.</summary>
    Published,
    /// <summary>The server has noted what is synced.</summary>
    Noted,
}

/// <summary>Lets a test act in the middle of a merge. Each action runs once.</summary>
public class MergeSteps
{
    private readonly Dictionary<MergeStep, Func<Task>> _actions = [];

    public void At(MergeStep step, Func<Task> action) => _actions.Add(step, action);

    /// <summary>When the server's .fwdata file was last written before the sync</summary>
    public DateTime FlexFileBeforeSync { get; set; }

    /// <summary>What a test asked for and the merge never came to</summary>
    public IReadOnlyCollection<MergeStep> NotReached => _actions.Keys;

    public bool IsWatched(MergeStep step) => _actions.ContainsKey(step);

    public async Task Reach(MergeStep step)
    {
        if (_actions.Remove(step, out var action)) await action();
    }
}

public class ObservedSync(MergeSteps steps, MiniLcmImport import, ILogger<CrdtFwdataProjectSyncService> logger, MiniLcmApiValidationWrapperFactory validation,
    CrdtProjectsService projects, FwDataFactory factory, IOptions<FwLiteProjectSyncConfig> config)
    : CrdtFwdataProjectSyncService(import, logger, validation, projects, factory, config)
{
    public override async Task<SyncResult> Sync(IMiniLcmApi crdtApi, FwDataMiniLcmApi fwdataApi, ProjectSnapshot projectSnapshot, bool dryRun = false,
        Func<LexemeFormRecord, Task>? beforeSave = null)
    {
        await steps.Reach(MergeStep.Pulled);
        steps.FlexFileBeforeSync = File.GetLastWriteTimeUtc(fwdataApi.Project.FilePath);
        var result = await base.Sync(crdtApi, fwdataApi, projectSnapshot, dryRun, beforeSave);
        if (steps.IsWatched(MergeStep.Synced)) WaitUntilWritten(fwdataApi);
        await steps.Reach(MergeStep.Synced);
        return result;
    }

    // The first merge of a project
    public override async Task<SyncResult> Import(IMiniLcmApi crdtApi, FwDataMiniLcmApi fwdataApi, bool dryRun = false)
    {
        await steps.Reach(MergeStep.Pulled);
        return await base.Import(crdtApi, fwdataApi, dryRun);
    }

    // Only for tests that act here. Without this, what they find would depend on how fast liblcm's other thread is.
    private static void WaitUntilWritten(FwDataMiniLcmApi api)
    {
        // liblcm keeps this to itself
        var storer = typeof(LcmCache).Assembly.GetTypes().Single(type => type.Name == "IDataStorer");
        var instance = ((IServiceProvider)api.Cache.ServiceLocator).GetService(storer)!;
        storer.GetMethod("CompleteAllCommits")!.Invoke(instance, null);
    }
}

/// <summary>How the server notes a merge</summary>
public class ObservedPendingMerges(MergeSteps steps, ProjectSnapshotService snapshots, ILogger<PendingMergeService> logger) : PendingMergeService(snapshots, logger)
{
    public override async Task<PendingMerge> MarkSent(FwDataProject project, PendingMerge pendingMerge)
    {
        await steps.Reach(MergeStep.Sent);
        return await base.MarkSent(project, pendingMerge);
    }

    public override void Finish(FwDataProject project)
    {
        base.Finish(project);
        steps.Reach(MergeStep.Noted).GetAwaiter().GetResult();
    }
}

/// <summary>The server's syncs with Lexbox</summary>
public class ObservedLexboxSync(MergeSteps steps, CrdtHttpSyncService http, IHttpClientFactory clients, CurrentProjectService project, DataModel dataModel, ILogger<CrdtSyncService> logger)
    : CrdtSyncService(http, clients, project, dataModel, logger)
{
    public override async Task SyncHarmonyProject()
    {
        await base.SyncHarmonyProject();
        // Only a merge has a database of its own
        if (Path.GetFileName(Path.GetDirectoryName(project.Project.DbPath)) == "pending_merge") await steps.Reach(MergeStep.Published);
    }
}

/// <summary>How the server notes the first merge</summary>
public class ObservedSnapshots(MergeSteps steps, IOptions<HarmonyConfig> config) : ProjectSnapshotService(config)
{
    public override async Task RegenerateProjectSnapshot(IMiniLcmReadApi crdtApi, FwDataProject project, bool keepBackup, LexemeFormRecord? lexemeForms = null)
    {
        await steps.Reach(MergeStep.Sent);
        await base.RegenerateProjectSnapshot(crdtApi, project, keepBackup, lexemeForms);
        await steps.Reach(MergeStep.Noted);
    }
}
