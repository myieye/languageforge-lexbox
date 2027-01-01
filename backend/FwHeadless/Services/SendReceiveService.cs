using FwDataMiniLcmBridge;
using Microsoft.Extensions.Options;

namespace FwHeadless.Services;

public class SendReceiveService(IOptions<FwHeadlessConfig> config, SafeLoggingProgress progress) : ISendReceiveService
{
    public async Task<SendReceiveHelpers.LfMergeBridgeResult> SendReceive(FwDataProject project, string? projectCode, string? commitMessage = null)
    {
        // If something is incoming, LfMergeBridge pulls it and then does this check itself. Refusing it here would keep out
        // the very commit that makes the project usable again. If hg can't tell (-1), it's refused too: should the pull then bring nothing,
        // LfMergeBridge would commit to the branch that they have left.
        if (await SendReceiveHelpers.HasMovedToNewerModel(project.ProjectFolder, config.Value.SendReceiveBranchName, progress)
            && await PendingCommitCountIncoming(project, projectCode) <= 0)
        {
            return new SendReceiveHelpers.LfMergeBridgeResult(
                $"Sync failure: Somebody opened this project in a newer version of FieldWorks than Lexbox can sync with (it has a newer data model than {config.Value.FdoDataModelVersion}). Nothing is lost. FieldWorks and FieldWorks Lite can be synced again once Lexbox is updated.");
        }

        return await SendReceiveHelpers.SendReceive(
            project: project,
            projectCode: projectCode,
            baseUrl: config.Value.HgWebUrl,
            auth: new SendReceiveHelpers.SendReceiveAuth(config.Value),
            fdoDataModelVersion: config.Value.FdoDataModelVersion,
            commitMessage: commitMessage,
            progress: progress
        );
    }

    public async Task<SendReceiveHelpers.LfMergeBridgeResult> Clone(FwDataProject project, string? projectCode)
    {
        return await SendReceiveHelpers.CloneProject(
            project: project,
            projectCode: projectCode,
            baseUrl: config.Value.HgWebUrl,
            auth: new SendReceiveHelpers.SendReceiveAuth(config.Value),
            fdoDataModelVersion: config.Value.FdoDataModelVersion,
            progress: progress
        );
    }

    public async Task RecoverInterruptedSendReceive(FwDataProject project)
    {
        if (await SendReceiveHelpers.RecoverInterruptedSendReceive(project, config.Value.FdoDataModelVersion, progress))
            progress.WriteWarning("The last Send/Receive was interrupted, so the project file was rebuilt");
    }

    public async Task<int> PendingCommitCountIncoming(FwDataProject project, string? projectCode)
    {
        return await SendReceiveHelpers.PendingMercurialCommits(
            project: project,
            direction: SendReceiveHelpers.PendingCommitDirection.Incoming,
            projectCode: projectCode,
            baseUrl: config.Value.HgWebUrl,
            auth: new SendReceiveHelpers.SendReceiveAuth(config.Value),
            progress: progress
        );
    }

    public async Task<int> PendingCommitCountOutgoing(FwDataProject project, string? projectCode)
    {
        return await SendReceiveHelpers.PendingMercurialCommits(
            project: project,
            direction: SendReceiveHelpers.PendingCommitDirection.Outgoing,
            projectCode: projectCode,
            baseUrl: config.Value.HgWebUrl,
            auth: new SendReceiveHelpers.SendReceiveAuth(config.Value),
            progress: progress
        );
    }

    public async Task<int> PendingCommitCountBothWays(FwDataProject project, string? projectCode)
    {
        return await SendReceiveHelpers.PendingMercurialCommitsBothWays(project, projectCode, config.Value.HgWebUrl, new SendReceiveHelpers.SendReceiveAuth(config.Value), progress);
    }

    public async Task<bool> ContainsCommit(FwDataProject project, string commitMessage)
    {
        return await SendReceiveHelpers.ContainsCommit(project.ProjectFolder, commitMessage, progress);
    }

    public async Task<string[]> GetSharedHeads(FwDataProject project)
    {
        return await SendReceiveHelpers.GetSharedHeads(project.ProjectFolder, progress);
    }

    public async Task<bool> BuildsOn(FwDataProject project, string[] commits)
    {
        return await SendReceiveHelpers.BuildsOn(project.ProjectFolder, commits, progress);
    }

    public async Task<bool> EverHadCommit(FwDataProject project, string commitMessage)
    {
        return await SendReceiveHelpers.EverHadCommit(project.ProjectFolder, commitMessage, progress);
    }

    public async Task CommitFile(string filePath, string commitMessage)
    {
        await SendReceiveHelpers.CommitFile(filePath, commitMessage, progress);
    }

    public async Task InitRepo(string folder)
    {
        await SendReceiveHelpers.InitRepo(folder, progress);
    }

    public async Task SwitchBranch(string folder, string branchName, bool createBranch = true, string commitMessage = "")
    {
        await SendReceiveHelpers.SwitchBranch(folder, branchName, createBranch, commitMessage, progress);
    }
}
