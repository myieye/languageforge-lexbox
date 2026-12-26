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
    /// <summary>
    /// Whether the project has a commit with this text in its message, and that commit wasn't undone again.
    /// Only about the local copy, so do a Send/Receive or a clone first.
    /// </summary>
    Task<bool> ContainsCommit(FwDataProject project, string commitMessage);
    /// <summary>Like <see cref="ContainsCommit"/>, but also true if the commit was undone</summary>
    Task<bool> EverHadCommit(FwDataProject project, string commitMessage);
    Task CommitFile(string filePath, string commitMessage);
    Task InitRepo(string folder);
    Task SwitchBranch(string folder, string branchName, bool createBranch = true, string commitMessage = "");
}
