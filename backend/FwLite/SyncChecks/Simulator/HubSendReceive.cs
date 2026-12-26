using LexCore.Utils;
using FwDataMiniLcmBridge;
using FwHeadless.Services;
using SIL.Progress;

namespace SyncChecks.Simulator;

/// <summary>What the server's Send/Receives go through, so that a test can act right before one and see what came of it.</summary>
public class SendReceiveObserver(MergeSteps steps)
{
    private readonly Queue<Func<Task>> _interruptions = [];

    /// <summary>The next Send/Receive works, but the server is told that it failed.</summary>
    public bool LoseNextAnswer { get; set; }

    public bool HubIsUnreachable { get; private set; }

    /// <summary>The server can't reach the Mercurial hub until the result is disposed.</summary>
    public IDisposable DisconnectHub()
    {
        HubIsUnreachable = true;
        return Defer.Action(() => HubIsUnreachable = false);
    }

    /// <summary>Gets every message of the next Send/Receive. That is the last thing the server does: whatever would follow didn't happen if it was killed.</summary>
    public Action<string>? OnMessage { get; set; }

    private sealed class MessageProgress(Action<string> onMessage) : GenericProgress
    {
        public override void WriteMessage(string message, params object[] args) => onMessage(message);
        public override void WriteMessageWithColor(string color, string message, params object[] args) => onMessage(message);
    }

    public List<SendReceiveReport> Reports { get; } = [];

    /// <summary>Does this right before the server's next Send/Receive, when the server has already put its own changes in its FLEx project.</summary>
    public void BeforeNextSendReceive(Func<Task> action) => _interruptions.Enqueue(action);

    public async Task<SendReceiveHelpers.LfMergeBridgeResult> Observe(FwDataProject project, IProgress progress, Func<IProgress, Task<SendReceiveHelpers.LfMergeBridgeResult>> sendReceive)
    {
        if (_interruptions.TryDequeue(out var action)) await action();
        var written = File.GetLastWriteTimeUtc(project.FilePath) != steps.FlexFileBeforeSync;
        var chorusLog = new StringBuilderProgress();
        var onMessage = OnMessage;
        OnMessage = null;
        var result = await sendReceive(new CombiningProgress(progress, chorusLog, onMessage is null ? null : new MessageProgress(onMessage)));
        if (onMessage is not null) throw new InvalidOperationException("The server was killed in this Send/Receive");
        if (LoseNextAnswer)
        {
            LoseNextAnswer = false;
            result = new SendReceiveHelpers.LfMergeBridgeResult("Sync failure: no answer");
        }
        Reports.Add(new SendReceiveReport(result, chorusLog.Text, written));
        return result;
    }
}

/// <param name="Result">What FwHeadless was told. Never proof of what happened.</param>
/// <param name="ChorusLog">What Chorus said it did, which FwHeadless only writes to its log</param>
/// <param name="FlexFileWasWritten">Whether liblcm had written what the sync changed when this started</param>
public record SendReceiveReport(SendReceiveHelpers.LfMergeBridgeResult Result, string ChorusLog, bool FlexFileWasWritten)
{
    public bool ChorusRolledBack => ChorusLog.Contains(SendReceiveHelpers.LfMergeBridgeResult.RollbackIndicator);
}

/// <summary>
/// The product's <see cref="SendReceiveService"/> for the simulated hub.
/// The original can't be used, because it always looks for Mercurial at the same address as Lexbox.
/// </summary>
public class HubSendReceive(HgHub hub, SendReceiveObserver observer, SafeLoggingProgress progress) : ISendReceiveService
{
    public async Task<SendReceiveHelpers.LfMergeBridgeResult> SendReceive(FwDataProject project, string? projectCode, string? commitMessage = null)
    {
        // The same check as in the product
        if (await SendReceiveHelpers.HasMovedToNewerModel(project.ProjectFolder, Branch, progress) && await PendingCommitCountIncoming(project, projectCode) == 0)
            return new SendReceiveHelpers.LfMergeBridgeResult("Sync failure: FieldWorks users have upgraded the project");
        return await observer.Observe(project, progress, observed => SendReceiveHelpers.SendReceive(project, projectCode, HubUrl, FlexUser.HubLogin, commitMessage: commitMessage, progress: observed));
    }

    public const string Branch = "7500002.7000072";

    // Nothing listens on port 1
    private string HubUrl => observer.HubIsUnreachable ? "http://127.0.0.1:1/" : hub.Url;

    public Task<SendReceiveHelpers.LfMergeBridgeResult> Clone(FwDataProject project, string? projectCode) =>
        SendReceiveHelpers.CloneProject(project, projectCode, hub.Url, FlexUser.HubLogin, progress: progress);

    public Task RecoverInterruptedSendReceive(FwDataProject project) => SendReceiveHelpers.RecoverInterruptedSendReceive(project, progress: progress);

    public Task<int> PendingCommitCountIncoming(FwDataProject project, string? projectCode) =>
        CountPending(project, projectCode, SendReceiveHelpers.PendingCommitDirection.Incoming);

    public Task<int> PendingCommitCountOutgoing(FwDataProject project, string? projectCode) =>
        CountPending(project, projectCode, SendReceiveHelpers.PendingCommitDirection.Outgoing);

    public async Task<int> PendingCommitCountBothWays(FwDataProject project, string? projectCode)
    {
        var incoming = await PendingCommitCountIncoming(project, projectCode);
        var outgoing = await PendingCommitCountOutgoing(project, projectCode);
        // Negative means that there is no local clone
        return incoming < 0 ? incoming : outgoing < 0 ? outgoing : incoming + outgoing + await SendReceiveHelpers.CountPulledButNotUpdatedTo(project.ProjectFolder, progress);
    }

    public Task<bool> ContainsCommit(FwDataProject project, string commitMessage) =>
        SendReceiveHelpers.ContainsCommit(project.ProjectFolder, commitMessage, progress);

    public Task<bool> EverHadCommit(FwDataProject project, string commitMessage) =>
        SendReceiveHelpers.EverHadCommit(project.ProjectFolder, commitMessage, progress);

    public Task<string[]> GetSharedHeads(FwDataProject project) =>
        SendReceiveHelpers.GetSharedHeads(project.ProjectFolder, progress);

    public Task<bool> BuildsOn(FwDataProject project, string[] commits) =>
        SendReceiveHelpers.BuildsOn(project.ProjectFolder, commits, progress);

    public Task CommitFile(string filePath, string commitMessage) => SendReceiveHelpers.CommitFile(filePath, commitMessage, progress);

    public Task InitRepo(string folder) => throw new NotSupportedException("Only for creating projects");

    public Task SwitchBranch(string folder, string branchName, bool createBranch = true, string commitMessage = "") =>
        throw new NotSupportedException("Only for creating projects");

    private Task<int> CountPending(FwDataProject project, string? projectCode, SendReceiveHelpers.PendingCommitDirection direction) =>
        SendReceiveHelpers.PendingMercurialCommits(project, direction, projectCode, hub.Url, FlexUser.HubLogin, progress);
}
