using System.Diagnostics;
using FwDataMiniLcmBridge;
using FwLiteProjectSync.Tests.Fixtures;
using SyncChecks.Projects;

namespace SyncChecks.Simulator;

/// <summary>
/// The Mercurial side of Lexbox: the bundled Mercurial serving a folder of repositories over HTTP.
/// A plain path won't do, because Send/Receive then reports success without pushing.
/// </summary>
public sealed class HgHub : IDisposable
{
    private readonly string _folder;
    private readonly Process _server;
    private int _copies;
    private (string Commit, NewClone Clone)? _lastRead;

    public HgHub(string folder)
    {
        _folder = folder;
        Directory.CreateDirectory(folder);
        var config = Path.Combine(folder, "hgweb.config");
        // Without refreshinterval, a repository added later stays unknown for 20 seconds
        File.WriteAllText(config, $"""
            [paths]
            / = {folder}/*
            [web]
            push_ssl = false
            allow_push = *
            refreshinterval = 0
            """);
        _server = Process.Start(new ProcessStartInfo(PrivateRuntime.Mercurial("hg"),
            ["serve", "--web-conf", config, "--address", "127.0.0.1", "--port", "0", "--print-url"])
        {
            RedirectStandardOutput = true,
        })!;
        // Stops the server too if the test process ends without disposing this
        AppDomain.CurrentDomain.ProcessExit += (_, _) => Dispose();
        var port = new Uri(_server.StandardOutput.ReadLine() ?? throw new InvalidOperationException("hg serve didn't start")).Port;
        Url = $"http://127.0.0.1:{port}/";
    }

    public string Url { get; }

    public string RepositoryFolder(string code) => Path.Combine(_folder, code);

    /// <summary>A repository that stays as it is now. Send/Receive with it commits the sender's edits without bringing in anyone else's.</summary>
    public string FreezeCopy(string code)
    {
        var copy = $"{code}-frozen-{++_copies}";
        ProjectFiles.Copy(RepositoryFolder(code), RepositoryFolder(copy));
        return copy;
    }

    /// <summary>
    /// Builds the files from what the hub holds, so nobody's working copy can hide that something didn't arrive.
    /// Returns the same object as last time if nothing has been sent since.
    /// </summary>
    public NewClone ReadNewClone(string code)
    {
        var head = Heads(code).Should().ContainSingle("everybody's work has to end up in one commit").Subject;
        if (_lastRead?.Commit != head) _lastRead = (head, Clone(code, head));
        return _lastRead.Value.Clone;
    }

    private NewClone Clone(string code, string head)
    {
        var project = new FwDataProject(code, Path.Combine(Path.GetDirectoryName(_folder)!, $"clone-{++_copies}"));
        Directory.CreateDirectory(project.ProjectsPath);
        new ProjectHistory(RepositoryFolder(code)).CheckOut(head, project);
        CheckOutLinkedFiles(code, head, project);
        // Says which commit the files are from, and isn't part of the project
        File.Delete(Path.Combine(project.ProjectFolder, ".hg_archival.txt"));
        return NewClone.Read(project);
    }

    // ProjectHistory leaves them out, because in other projects they are large
    private void CheckOutLinkedFiles(string code, string head, FwDataProject project)
    {
        var everything = project.ProjectFolder + "-with-media";
        MercurialTestHelper.HgArchive(RepositoryFolder(code), head, everything, exclude: ".hg*");
        var linkedFiles = Path.Combine(everything, "LinkedFiles");
        if (Directory.Exists(linkedFiles)) Directory.Move(linkedFiles, Path.Combine(project.ProjectFolder, "LinkedFiles"));
        Directory.Delete(everything, true);
    }

    public string[] Heads(string code) => Log(code, "head() and not branch(default)", "{node}");

    public int CountCommits(string code) => Log(code, "all()", "{node}").Length;

    /// <summary>The merge commits, each as the names of the people whose commits it joined.</summary>
    public string[] Merges(string code) => Log(code, "merge()", "{p1.user} + {p2.user}");

    private string[] Log(string code, string revisions, string template) =>
        MercurialTestHelper.HgLog(RepositoryFolder(code), revisions, template + "\\n").Split('\n', StringSplitOptions.RemoveEmptyEntries);

    public void Dispose()
    {
        if (!_server.HasExited) _server.Kill(entireProcessTree: true);
    }
}
