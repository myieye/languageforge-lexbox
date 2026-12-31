using System.Xml.Linq;
using FwDataMiniLcmBridge;
using FwHeadless.Services;
using SIL.Progress;

namespace Testing.FwHeadless.Services;

/// <summary>What can go wrong in a Send/Receive, in the order of its steps</summary>
public enum SendReceiveFault
{
    CrashBefore,
    PullFails,
    StopsWithoutReportingAnError,
    /// <summary>Chorus doesn't accept the commit, and undoes it with another commit</summary>
    ValidationFails,
    CrashAfterCommit,
    MergeFails,
    PushFails,
    /// <summary>The server has the commits, but we don't know</summary>
    AnswerLost,
    CrashAfterPush,
}

public class SimulatedCrashException() : Exception("FwHeadless was killed here");

/// <summary>
/// Send/Receive against an in-memory hg history whose revisions are whole fwdata files. It does what LfMergeBridge does,
/// in the same order: pull, commit, merge the heads, push, update. Merges take whole objects, and ours win.
/// Custom fields are always theirs, because only FieldWorks changes them.
/// It outlives the FwHeadless "process", like a repository on disk and a server do.
/// </summary>
internal sealed class FakeHgHub : ISendReceiveService
{
    private sealed class Revision(int number, string fwData, string message, Revision[] parents)
    {
        public int Number { get; } = number;
        public string FwData { get; } = fwData;
        public string Message { get; } = message;
        public Revision[] Parents { get; } = parents;
    }

    private const string BackoutMessage = "[Backout due to validation failure]";

    private readonly HashSet<Revision> _server = [];
    private readonly HashSet<Revision> _local = [];
    private Revision _serverHead;
    private Revision? _workingCopy;
    private int _nextNumber;
    private readonly DirectoryInfo _writingSystems;

    public List<string> SendReceiveMessages { get; } = [];

    /// <summary>Happens in the next Send/Receive that has something to commit or an own commit to push</summary>
    public SendReceiveFault? NextFault { get; set; }

    /// <summary>A file next to the fwdata file, such as a picture, that the next Send/Receive commits</summary>
    public bool HasOtherUncommittedFile { get; set; }

    public bool KillAfterNextClone { get; set; }

    /// <summary>The next question to hg about a commit gets no answer</summary>
    public bool NextContainsCommitFails { get; set; }

    /// <summary>Runs right before the next Send/Receive that has something to send</summary>
    public Action? BeforeNextSend { get; set; }

    /// <param name="writingSystems">The project's folder with its writing system files. They never change here.</param>
    public FakeHgHub(string fwdata, DirectoryInfo writingSystems)
    {
        _writingSystems = writingSystems;
        _serverHead = NewRevision(fwdata, "initial");
        _server.Add(_serverHead);
    }

    public string ServerFwData => _serverHead.FwData;

    /// <summary>Each revision is 10 MB, and mocks keep this object alive</summary>
    public void Forget()
    {
        _server.Clear();
        _local.Clear();
        _workingCopy = null;
        _serverHead = NewRevision("", "forgotten");
    }

    /// <summary>A FieldWorks user changes the project and does a Send/Receive</summary>
    public void EditInFieldWorks(Func<string, string> edit)
    {
        _serverHead = NewRevision(edit(ServerFwData), "FieldWorks", _serverHead);
        _server.Add(_serverHead);
    }

    public Task<SendReceiveHelpers.LfMergeBridgeResult> SendReceive(FwDataProject project, string? projectCode, string? commitMessage = null)
    {
        SendReceiveMessages.Add(commitMessage ?? "sync");
        var fwdata = File.ReadAllText(project.FilePath);
        var workingCopy = _workingCopy ?? throw new InvalidOperationException("There is no repository, it needs a clone first");
        var hasEdits = HasOtherUncommittedFile || !SameObjects(fwdata, workingCopy.FwData);
        SendReceiveFault? fault = null;
        if (hasEdits || !_server.Contains(workingCopy))
        {
            (fault, NextFault) = (NextFault, null);
            var beforeSend = BeforeNextSend;
            BeforeNextSend = null;
            beforeSend?.Invoke();
        }

        if (fault == SendReceiveFault.CrashBefore) throw new SimulatedCrashException();
        if (fault == SendReceiveFault.PullFails) return Failure("no connection");
        _local.UnionWith(_server);
        if (fault == SendReceiveFault.StopsWithoutReportingAnError)
            return Task.FromResult(new SendReceiveHelpers.LfMergeBridgeResult("Sync failure: Sync stopped before local commit.", new NullProgress()));
        // Chorus merges all heads. From which one it starts makes no difference here.
        if (!hasEdits) workingCopy = _local.Except(_local.Append(_serverHead).SelectMany(revision => revision.Parents)).SingleOrDefault(head => head != _serverHead) ?? workingCopy;
        if (hasEdits) workingCopy = Commit(NewRevision(fwdata, commitMessage ?? "sync", workingCopy));
        HasOtherUncommittedFile = false;
        if (hasEdits && fault == SendReceiveFault.ValidationFails)
        {
            var parent = workingCopy.Parents.Single();
            Update(project, Commit(NewRevision(parent.FwData, BackoutMessage, workingCopy)));
            return Failure("validation failed");
        }
        if (fault == SendReceiveFault.CrashAfterCommit) throw new SimulatedCrashException();

        if (Ancestors(_serverHead).Contains(workingCopy))
        {
            workingCopy = _serverHead;
        }
        else if (!Ancestors(workingCopy).Contains(_serverHead))
        {
            // Chorus goes back to our own commit
            if (fault == SendReceiveFault.MergeFails) return Failure("the merge failed");
            var common = Ancestors(workingCopy).Intersect(Ancestors(_serverHead)).MaxBy(revision => revision.Number)!;
            var merged = Merge(common.FwData, workingCopy.FwData, _serverHead.FwData);
            workingCopy = Commit(NewRevision(merged, "merge", workingCopy, _serverHead));
            // Chorus rebuilds the project file even before it commits the merge
            Update(project, workingCopy);
        }
        if (fault == SendReceiveFault.PushFails) return Failure("could not push");
        _server.UnionWith(Ancestors(workingCopy));
        _serverHead = workingCopy;
        if (fault == SendReceiveFault.CrashAfterPush) throw new SimulatedCrashException();
        if (fault == SendReceiveFault.AnswerLost) return Failure("no answer");
        Update(project, workingCopy);
        return Task.FromResult(new SendReceiveHelpers.LfMergeBridgeResult("Sync success"));
    }

    private static Task<SendReceiveHelpers.LfMergeBridgeResult> Failure(string reason)
    {
        var progress = new StringBuilderProgress();
        progress.WriteError(reason);
        return Task.FromResult(new SendReceiveHelpers.LfMergeBridgeResult($"Sync failure: {reason}", progress));
    }

    public Task<SendReceiveHelpers.LfMergeBridgeResult> Clone(FwDataProject project, string? projectCode)
    {
        // The real one would clone into a folder with another name
        if (Directory.Exists(project.ProjectFolder)) return Failure("the folder already exists");
        CheckOut(project);
        if (KillAfterNextClone)
        {
            KillAfterNextClone = false;
            throw new SimulatedCrashException();
        }
        return Task.FromResult(new SendReceiveHelpers.LfMergeBridgeResult("Clone success"));
    }

    /// <summary>Makes the project's folder a clone of the server</summary>
    public void CheckOut(FwDataProject project)
    {
        Directory.CreateDirectory(project.ProjectFolder);
        CopyWritingSystems(project);
        _local.Clear();
        _local.UnionWith(_server);
        Update(project, _serverHead);
    }

    /// <summary>
    /// Without these files, liblcm takes the writing systems from a folder that all projects of a user share. Simulations that run at the same time
    /// then get in each other's way: while one replaces a file there, it is gone for a moment.
    /// </summary>
    public void CopyWritingSystems(FwDataProject project)
    {
        var folder = Directory.CreateDirectory(Path.Combine(project.ProjectFolder, _writingSystems.Name)).FullName;
        foreach (var file in _writingSystems.GetFiles("*.ldml")) file.CopyTo(Path.Combine(folder, file.Name), overwrite: true);
    }

    /// <summary>
    /// Pulls and checks out the server's newest commit instead of ours, with the given project file. LfMergeBridge does that when it rebuilds the file
    /// after a Send/Receive that was killed while it merged.
    /// </summary>
    public void SwitchToServerHead(FwDataProject project, string fwdata)
    {
        _local.UnionWith(_server);
        _workingCopy = _serverHead;
        File.WriteAllText(project.FilePath, fwdata);
    }

    // The same rule as SendReceiveHelpers.ContainsCommit, which has its own tests with a real repository
    public Task<bool> ContainsCommit(FwDataProject project, string commitMessage)
    {
        if (NextContainsCommitFails)
        {
            NextContainsCommitFails = false;
            return Task.FromException<bool>(new InvalidOperationException("hg failed"));
        }
        var ancestors = Ancestors(_workingCopy!);
        var undone = ancestors.Where(revision => revision.Message == BackoutMessage).SelectMany(revision => revision.Parents);
        return Task.FromResult(ancestors.Except(undone).Any(revision => revision.Message == commitMessage));
    }

    public Task<string[]> GetSharedHeads(FwDataProject project)
    {
        if (!Directory.Exists(project.ProjectFolder)) throw new InvalidOperationException("There is no repository");
        var shared = Ancestors(_workingCopy!).Intersect(_server).ToArray();
        return Task.FromResult(shared.Except(shared.SelectMany(revision => revision.Parents)).Select(Id).ToArray());
    }

    public Task<bool> BuildsOn(FwDataProject project, string[] commits) =>
        Task.FromResult(commits.Length > 0 && commits.All(Ancestors(_workingCopy!).Select(Id).Contains));

    private static string Id(Revision revision) => revision.Number.ToString();

    /// <summary>What an admin downloads before a reset, for <see cref="Restore"/></summary>
    public object Backup() => _serverHead;

    public void Restore(object backup)
    {
        _serverHead = (Revision)backup;
        _server.Clear();
        _server.UnionWith(Ancestors(_serverHead));
    }

    /// <summary>A FieldWorks user who still has everything sends it to a server that was reset</summary>
    public void SendFromFieldWorks(object project)
    {
        Ancestors((Revision)project).Should().Contain(_serverHead, "this fake can't merge here");
        Restore(project);
    }

    /// <summary>For example because FieldWorks users have upgraded the project</summary>
    public bool CannotRecover { get; set; }

    // Nothing is ever left unfinished here, but the file can be damaged
    public Task RecoverInterruptedSendReceive(FwDataProject project)
    {
        if (!Directory.Exists(project.ProjectFolder)) return Task.CompletedTask;
        if (CannotRecover) throw new SendReceiveException("can't recover", new SendReceiveHelpers.LfMergeBridgeResult("newer model"));
        if (!SendReceiveHelpers.HasWholeFwData(project)) File.WriteAllText(project.FilePath, _workingCopy!.FwData);
        return Task.CompletedTask;
    }

    public Task<bool> EverHadCommit(FwDataProject project, string commitMessage) =>
        Task.FromResult(_local.Any(revision => revision.Message == commitMessage));

    public Task<int> PendingCommitCountIncoming(FwDataProject project, string? projectCode) => Task.FromResult(_server.Except(_local).Count());
    public Task<int> PendingCommitCountOutgoing(FwDataProject project, string? projectCode) => Task.FromResult(_local.Except(_server).Count());
    public async Task<int> PendingCommitCountBothWays(FwDataProject project, string? projectCode) =>
        await PendingCommitCountIncoming(project, projectCode) + await PendingCommitCountOutgoing(project, projectCode);

    public Task CommitFile(string filePath, string commitMessage) => throw new NotSupportedException();
    public Task InitRepo(string folder) => throw new NotSupportedException();
    public Task SwitchBranch(string folder, string branchName, bool createBranch = true, string commitMessage = "") => throw new NotSupportedException();

    private Revision NewRevision(string fwdata, string message, params Revision[] parents) => new(_nextNumber++, fwdata, message, parents);

    private Revision Commit(Revision revision)
    {
        _local.Add(revision);
        return _workingCopy = revision;
    }

    private void Update(FwDataProject project, Revision revision)
    {
        _workingCopy = revision;
        if (!File.Exists(project.FilePath) || !SameObjects(File.ReadAllText(project.FilePath), revision.FwData))
        {
            File.WriteAllText(project.FilePath, revision.FwData);
            AgeFwDataFile(project);
        }
    }

    /// <summary>After a recent write, <see cref="PendingMergeService.Start"/> waits for two seconds. In most tests, that was most of the time.</summary>
    public static void AgeFwDataFile(FwDataProject project)
    {
        if (File.Exists(project.FilePath)) File.SetLastWriteTimeUtc(project.FilePath, File.GetLastWriteTimeUtc(project.FilePath).AddSeconds(-10));
    }

    private static HashSet<Revision> Ancestors(Revision revision)
    {
        var found = new HashSet<Revision>();
        var toVisit = new Stack<Revision>([revision]);
        while (toVisit.TryPop(out var next))
        {
            if (!found.Add(next)) continue;
            foreach (var parent in next.Parents) toVisit.Push(parent);
        }
        return found;
    }

    private static Dictionary<string, string> Objects(XDocument fwdata) =>
        fwdata.Root!.Elements("rt").ToDictionary(rt => rt.Attribute("guid")!.Value.ToLowerInvariant(), rt => rt.ToString(SaveOptions.DisableFormatting));

    private static HashSet<string> CustomFields(XDocument fwdata) =>
        [.. fwdata.Descendants("CustomField").Select(f => string.Join('|', f.Attribute("class")!.Value, f.Attribute("name")!.Value, f.Attribute("type")!.Value, f.Attribute("label")?.Value))];

    private static bool SameObjects(string fwdata, string otherFwdata)
    {
        if (fwdata == otherFwdata) return true;
        var (document, other) = (XDocument.Parse(fwdata), XDocument.Parse(otherFwdata));
        if (!CustomFields(document).SetEquals(CustomFields(other))) return false;
        var objects = Objects(document);
        var others = Objects(other);
        return objects.Count == others.Count && objects.All(o => others.GetValueOrDefault(o.Key) == o.Value);
    }

    private static string Merge(string ancestor, string ours, string theirs)
    {
        var before = Objects(XDocument.Parse(ancestor));
        var theirDocument = XDocument.Parse(theirs);
        var theirObjects = Objects(theirDocument);
        var ourObjects = Objects(XDocument.Parse(ours));
        foreach (var guid in before.Keys.Union(ourObjects.Keys))
        {
            var our = ourObjects.GetValueOrDefault(guid);
            if (our == before.GetValueOrDefault(guid)) continue;
            theirDocument.Root!.Elements("rt").FirstOrDefault(rt => rt.Attribute("guid")!.Value.ToLowerInvariant() == guid)?.Remove();
            if (our is not null) theirDocument.Root!.Add(XElement.Parse(our));
        }
        // liblcm reads the objects of a file in the order of their ids
        var sorted = theirDocument.Root!.Elements("rt").OrderBy(rt => rt.Attribute("guid")!.Value, StringComparer.OrdinalIgnoreCase).ToArray();
        theirDocument.Root!.Elements("rt").Remove();
        theirDocument.Root!.Add(sorted);
        return theirDocument.Declaration + Environment.NewLine + theirDocument;
    }
}
