using FwDataMiniLcmBridge;

namespace FwHeadless.Services;

public interface ISendReceiveService
{
    Task<SendReceiveHelpers.LfMergeBridgeResult> SendReceive(FwDataProject project, string? projectCode, string? commitMessage = null);
    Task<SendReceiveHelpers.LfMergeBridgeResult> Clone(FwDataProject project, string? projectCode);
    /// <summary>Rebuilds the fwdata file if a Send/Receive was stopped after it had changed the files in hg. Call it before anything is saved to FwData.</summary>
    Task RecoverInterruptedSendReceive(FwDataProject project);
    Task<int> PendingCommitCountIncoming(FwDataProject project, string? projectCode);
    Task<int> PendingCommitCountOutgoing(FwDataProject project, string? projectCode);
    Task<int> PendingCommitCountBothWays(FwDataProject project, string? projectCode);
    Task CommitFile(string filePath, string commitMessage);
    Task InitRepo(string folder);
    Task SwitchBranch(string folder, string branchName, bool createBranch = true, string commitMessage = "");
}
