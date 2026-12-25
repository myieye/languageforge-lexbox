using System.Xml.Linq;
using FwDataMiniLcmBridge;
using FwHeadless.Services;

namespace Testing.FwHeadless.Services;

/// <summary>
/// Send/Receive against an in-memory hg history whose revisions are whole fwdata files. It does what LfMergeBridge does,
/// in the same order: pull, commit, merge the heads, push, update. Merges take whole objects, and ours win.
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

    private readonly HashSet<Revision> _server = [];
    private readonly HashSet<Revision> _local = [];
    private Revision _serverHead;
    private Revision? _workingCopy;
    private int _nextNumber;

    public List<string> SendReceiveMessages { get; } = [];

    public FakeHgHub(string fwdata)
    {
        _serverHead = NewRevision(fwdata, "initial");
        _server.Add(_serverHead);
    }

    public string ServerFwData => _serverHead.FwData;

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
        _local.UnionWith(_server);
        if (!SameObjects(fwdata, workingCopy.FwData))
            workingCopy = Commit(NewRevision(fwdata, commitMessage ?? "sync", workingCopy));

        if (Ancestors(_serverHead).Contains(workingCopy))
        {
            workingCopy = _serverHead;
        }
        else if (!Ancestors(workingCopy).Contains(_serverHead))
        {
            var common = Ancestors(workingCopy).Intersect(Ancestors(_serverHead)).MaxBy(revision => revision.Number)!;
            var merged = Merge(common.FwData, workingCopy.FwData, _serverHead.FwData);
            workingCopy = Commit(NewRevision(merged, "merge", workingCopy, _serverHead));
        }
        _server.UnionWith(Ancestors(workingCopy));
        _serverHead = workingCopy;
        Update(project, workingCopy);
        return Task.FromResult(new SendReceiveHelpers.LfMergeBridgeResult("Sync success"));
    }

    public Task<SendReceiveHelpers.LfMergeBridgeResult> Clone(FwDataProject project, string? projectCode)
    {
        Directory.CreateDirectory(project.ProjectFolder);
        _local.Clear();
        _local.UnionWith(_server);
        Update(project, _serverHead);
        return Task.FromResult(new SendReceiveHelpers.LfMergeBridgeResult("Clone success"));
    }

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
            File.WriteAllText(project.FilePath, revision.FwData);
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

    private static bool SameObjects(string fwdata, string otherFwdata)
    {
        if (fwdata == otherFwdata) return true;
        var objects = Objects(XDocument.Parse(fwdata));
        var others = Objects(XDocument.Parse(otherFwdata));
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
