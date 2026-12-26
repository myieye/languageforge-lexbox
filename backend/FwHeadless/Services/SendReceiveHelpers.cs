using System.Globalization;
using Chorus.VcsDrivers.Mercurial;
using FwDataMiniLcmBridge;
using SIL.Progress;

namespace FwHeadless.Services;

public class SendReceiveException(string message, SendReceiveHelpers.LfMergeBridgeResult result)
    : Exception($"{message}. Output: {result.Output}")
{
    public SendReceiveHelpers.LfMergeBridgeResult Result { get; } = result;
}

public static class SendReceiveHelpers
{
    private const string HgUsername = "FieldWorks Lite";
    public record ProjectPath(string Code, string Dir)
    {
        public string FwDataFile { get; } = Path.Join(Dir, $"{Code}.fwdata");
    }

    public record SendReceiveAuth(string Username, string Password)
    {
        public SendReceiveAuth(FwHeadlessConfig config) : this(config.LexboxUsername, config.LexboxPassword) { }
    };

    public record LfMergeBridgeResult(string Output)
    {
        private readonly IProgress? _progress = null;
        public bool ErrorEncountered => _progress?.ErrorEncountered ?? false;

        /// <summary>
        /// Substring emitted by Chorus when it has decided to rollback the operation.
        /// We key off this because failures with rollback are special: it implies the local working
        /// copy may be in a bad/unstable state and we should block further syncing.
        ///
        /// Chorus reference:
        /// https://github.com/sillsdev/chorus/blob/master/src/LibChorus/sync/Synchronizer.cs#L651
        /// </summary>
        public const string RollbackIndicator = "Rolling back...";
        public bool RollbackDetected => !string.IsNullOrEmpty(Output)
                && Output.Contains(RollbackIndicator, StringComparison.Ordinal);

        /// <summary>
        /// This string in the output indicates a likely-temporary error that should be retried immediately.
        /// </summary>
        public const string Http500Indicator = "abort: HTTP Error 500";
        public bool InternalServerError => !string.IsNullOrEmpty(Output)
                && Output.Contains(Http500Indicator, StringComparison.Ordinal);

        /// <summary>
        /// This string in the output unambiguously indicates that the operation ultimately succeeded.
        /// </summary>
        private const string SUCCESS_INDICATOR = "Clone success";

        /// <summary>
        /// LfMergeBridge stops some Send/Receives before it commits, e.g. when the project was migrated to a newer FieldWorks version.
        /// It only says so in the output, and not as an error in the progress.
        /// </summary>
        private const string SyncFailureIndicator = "Sync failure";

        /// <summary>
        /// Indicates if the operation succeeded.
        ///
        /// Not all errors are fatal. E.g. This logged exception:
        /// https://github.com/sillsdev/chorus/blob/1ab24b9cd13563145e98a43e1551518c8f9cc303/src/LibChorus/VcsDrivers/Mercurial/HgRepository.cs#L2132
        /// ...results in ErrorEncountered being set to true:
        /// https://github.com/sillsdev/libpalaso/blob/a8fcda92501e349ac23db6dba179322eca7fe561/SIL.Core/Progress/MultiProgress.cs#L168
        /// ...even though the exception does not prevent success.
        /// </summary>
        public bool Success => !InternalServerError && !Output.Contains(SyncFailureIndicator, StringComparison.Ordinal) && (!ErrorEncountered ||
            Output.Contains(SUCCESS_INDICATOR, StringComparison.Ordinal));

        public LfMergeBridgeResult(string output, IProgress progress) : this(output)
        {
            _progress = progress;
        }
    }

    private static async Task<LfMergeBridgeResult> CallLfMergeBridge(string method, IDictionary<string, string> flexBridgeOptions, IProgress? progress = null)
    {
        var sbProgress = new StringBuilderProgress();
        var combinedProgress = new CombiningProgress(sbProgress, progress);
        var lfMergeBridgeOutputForClient = await Task.Run(() =>
        {
            FlexBridgeMetadataCache.Reset();
            LfMergeBridge.LfMergeBridge.Execute(method, combinedProgress, flexBridgeOptions.ToDictionary(), out var output);
            return output;
        });
        return new LfMergeBridgeResult(lfMergeBridgeOutputForClient, sbProgress);
    }

    private static Uri BuildSendReceiveUrl(string baseUrl, string projectCode, SendReceiveAuth? auth, bool forChorus = true)
    {
        var baseUri = new Uri(baseUrl);
        var projectUri = new Uri(baseUri, projectCode);
        if (auth == null) return projectUri;
        if (forChorus)
        {
            // Stop Chorus from saving passwords, since we're not a GUI app (and it calls Windows-only APIs anyway)
            var chorusSettings = new Chorus.Model.ServerSettingsModel
            {
                RememberPassword = false,
                Username = auth.Username,
                Password = auth.Password
            };
            // Chorus relies too much on its global ServerSettingsModel.PasswordForSession variable
            chorusSettings.SaveUserSettings();
        }
        // TODO: Consider a global S/R lock because of Chorus's PasswordForSession behavior
        var builder = new UriBuilder(projectUri);
        builder.UserName = auth.Username;
        builder.Password = auth.Password;
        return builder.Uri;
    }

    public enum PendingCommitDirection
    {
        Incoming,
        Outgoing,
    }

    public static async Task<int> PendingMercurialCommits(FwDataProject project, PendingCommitDirection direction, string? projectCode = null, string baseUrl = "http://localhost", SendReceiveAuth? auth = null, IProgress? progress = null)
    {
        using var activity = FwHeadlessActivitySource.Value.StartActivity();
        projectCode ??= project.Name;
        activity?.SetTag("app.project_code", projectCode);
        progress ??= new NullProgress();

        var fwdataInfo = new FileInfo(project.FilePath);
        if (!fwdataInfo.Exists) return -1; // If there's no local clone then `hg incoming` won't work, so -1 is used to mean "all the commits on the server will be pulled"
        if (fwdataInfo.Directory is null) throw new InvalidOperationException(
            $"Not allowed to Send/Receive root-level directories like C:\\, was '{project.FilePath}'");

        var repoUrl = BuildSendReceiveUrl(baseUrl, projectCode, auth, forChorus: false);
        var hgCmd = direction switch
        {
            PendingCommitDirection.Incoming => "incoming",
            PendingCommitDirection.Outgoing => "outgoing",
            _ => throw new ArgumentOutOfRangeException(nameof(direction), $"Unexpected {nameof(PendingCommitDirection)} value {direction}")
        };
        var hgResult = await Task.Run(() => HgRunner.Run($"hg {hgCmd} -T \"node: {{node}}\\n\" {repoUrl}", fwdataInfo.Directory.FullName, 9999, progress));
        if (hgResult.ExitCode == 1)
        {
            // hg incoming exits with 1 if there were no changes
            return 0;
        }
        var output = hgResult.StandardOutput;
        if (string.IsNullOrEmpty(output))
        {
            return 0;
        }
        var lines = output.Split('\n').Where(line => line.StartsWith("node"));
        return lines.Count();
    }

    public static Task<bool> ContainsCommit(string folder, string commitMessage, IProgress? progress = null) =>
        // When a commit doesn't pass validation, Chorus undoes it with a second commit on top. The first one stays in the history.
        HasRevision($"ancestors(.) and desc('{commitMessage}') and not parents(ancestors(.) and desc('Backout due to validation failure'))", folder, progress);

    public static async Task<bool> EverHadCommit(string folder, string commitMessage, IProgress? progress = null) =>
        // LfMergeBridge handles a missing repository itself
        Directory.Exists(Path.Join(folder, ".hg")) && await HasRevision($"desc('{commitMessage}')", folder, progress);

    private static async Task<bool> HasRevision(string revisions, string folder, IProgress? progress)
    {
        using var activity = FwHeadlessActivitySource.Value.StartActivity();
        activity?.SetTag("app.folder", folder);
        var result = await Task.Run(() => HgRunner.Run($"hg log -r {EscapeShellArg(revisions)} -T \"node: {{node}}\\n\"", folder, 60, progress ?? new NullProgress()));
        if (result.ExitCode != 0) throw new InvalidOperationException($"Failed to look for a commit, exit code {result.ExitCode}: {result.StandardError}");
        return result.StandardOutput.Contains("node: ");
    }

    /// <summary>
    /// Leaves out our own commits that were never pushed: a backup of the repository on Lexbox can't have those.
    /// </summary>
    public static Task<string[]> GetSharedHeads(string folder, IProgress? progress = null) =>
        FindCommits(folder, "heads(ancestors(.) and public())", progress);

    public static async Task<bool> BuildsOn(string folder, string[] commits, IProgress? progress = null)
    {
        // id() finds nothing if there is no such commit, where a plain hash would be an error
        var revisions = string.Join(" or ", commits.Select(commit => $"id({commit})"));
        return commits.Length > 0 && (await FindCommits(folder, $"ancestors(.) and ({revisions})", progress)).Length == commits.Length;
    }

    private static async Task<string[]> FindCommits(string folder, string revisions, IProgress? progress)
    {
        using var activity = FwHeadlessActivitySource.Value.StartActivity();
        activity?.SetTag("app.folder", folder);
        // Otherwise hg would use a repository in a folder above
        if (!Directory.Exists(Path.Join(folder, ".hg"))) throw new InvalidOperationException($"There is no hg repository in {folder}");
        var result = await Task.Run(() => HgRunner.Run($"hg log -r {EscapeShellArg(revisions)} -T \"node: {{node}}\\n\"", folder, 60, progress ?? new NullProgress()));
        if (result.ExitCode != 0) throw new InvalidOperationException($"Failed to look for commits, exit code {result.ExitCode}: {result.StandardError}");
        return [.. result.StandardOutput.Split('\n').Where(line => line.StartsWith("node: ")).Select(line => line["node: ".Length..].Trim())];
    }

    /// <summary>
    /// Whether FieldWorks users have moved on to a branch with a newer model than ours. LfMergeBridge refuses to work then,
    /// but only in a Send/Receive that pulls something. The next one would commit to the branch that they have left.
    /// </summary>
    public static async Task<bool> HasMovedToNewerModel(string folder, string ourBranch, IProgress? progress = null)
    {
        // LfMergeBridge handles that itself
        if (!Directory.Exists(Path.Join(folder, ".hg"))) return false;
        // Our own commits stay on the old branch, so they say nothing about where the others are
        var revision = $"max(not user('literal:{HgUsername}'))";
        var result = await Task.Run(() => HgRunner.Run($"hg log -r {EscapeShellArg(revision)} -T \"branch: {{branch}}\\n\"", folder, 60, progress ?? new NullProgress()));
        if (result.ExitCode != 0) throw new InvalidOperationException($"Failed to look for the newest branch, exit code {result.ExitCode}: {result.StandardError}");
        var branch = result.StandardOutput.Split('\n').FirstOrDefault(line => line.StartsWith("branch: "))?["branch: ".Length..].Trim();
        // Not all branches are model versions: a new repository starts on "default"
        return decimal.TryParse(branch, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var theirs)
            && theirs > decimal.Parse(ourBranch, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture);
    }

    public static async Task CommitFile(string filePath, string commitMessage, IProgress? progress = null)
    {
        using var activity = FwHeadlessActivitySource.Value.StartActivity();
        activity?.SetTag("app.file_path", filePath);
        progress ??= new NullProgress();
        var fileDir = Path.GetDirectoryName(filePath);
        ArgumentNullException.ThrowIfNull(fileDir);

        //nothing to commit if the parent revision doesn't have the file: hg never tracked it, or its removal is already committed
        if (!File.Exists(filePath) &&
            (await Task.Run(() => HgRunner.Run($"hg files -r . {EscapeShellArg(filePath)}", fileDir, 5, progress))).ExitCode == 1)
            return;

        //records the file as added if it exists, or as removed if it was deleted; hg won't commit an untracked file or a deletion it hasn't recorded
        await ExecuteHgSuccess($"hg addremove --config ui.username={EscapeShellArg(HgUsername)} {EscapeShellArg(filePath)}", fileDir, progress);
        //only commit this file, other pending changes in the working copy (e.g. from a Send/Receive in progress) must not be swept into it
        //hg commit exits with 1 when nothing changed, e.g. the same content was uploaded again
        await ExecuteHgSuccess($"hg commit --config ui.username={EscapeShellArg(HgUsername)} --message {EscapeShellArg(commitMessage)} {EscapeShellArg(filePath)}", fileDir, progress, allowedExitCodes: [0, 1]);
    }

    public static async Task InitRepo(string folder, IProgress? progress = null)
    {
        using var activity = FwHeadlessActivitySource.Value.StartActivity();
        activity?.SetTag("app.folder", folder);
        progress ??= new NullProgress();
        Directory.CreateDirectory(folder);
        // Use Chorus rather than a bare `hg init`: CreateOrUseExisting also wires up the custom hg
        // extensions FwHeadless relies on (e.g. fixutf8) so later send/receive works correctly.
        await Task.Run(() => HgRepository.CreateOrUseExisting(folder, progress));
    }

    public static async Task SwitchBranch(string folder, string branchName, bool createBranch = true, string commitMessage = "", IProgress? progress = null)
    {
        using var activity = FwHeadlessActivitySource.Value.StartActivity();
        activity?.SetTag("app.folder", folder);
        activity?.SetTag("app.branch", branchName);
        progress ??= new NullProgress();
        // FLEx repos keep their data on a branch named after the FLExBridge data + FDO model version
        // (e.g. 7500002.7000072); the initial commit of a repo needs to be on the 'default' branch
        // so that Chorus can use rev 0 to compare project origin, but then we need to switch branches
        // to the numbered branch. The `hg branch` command records the branch that will be used for
        // the next commit, but we need to add an empty commit in order to actually create the branch,
        // otherwise LfMergeBridge will refuse to create a new branch (since in the Language Forge code
        // that LfMergeBridge targets, creating a new branch would be an error). This results in a new
        // project being created by this process having three initial commits, rather than the two
        // initial commits that it would have if created by FieldWorks Classic, but that's an acceptable
        // price to pay for such a simple workaround. If LfMergeBridge is updated to be okay with creating
        // new branches on its own, then this method can be passed "createBranch: false" to skip running
        // the `hg commit` step that creates that empty commit.
        //
        // Commit message defaults to "Switching to branch {branchName}", pass `commitMessage` param to change
        await ExecuteHgSuccess($"hg branch --force {EscapeShellArg(branchName)}", folder, progress);
        if (createBranch)
        {
            // Could run "hg log -r . --template {desc}" to reuse previous commit message if we wanted to
            if (string.IsNullOrEmpty(commitMessage)) commitMessage = $"Switching to branch {branchName}";
            await ExecuteHgSuccess($"hg commit --config ui.username={EscapeShellArg(HgUsername)} --message {EscapeShellArg(commitMessage)}", folder, progress);
        }
    }

    private const string SettingsFolder = "ConfigurationSettings";
    private const string TrackedSettingsFolder = $"CachedSettings/{SettingsFolder}";

    /// <summary>
    /// Deletes our copies of settings that a FieldWorks user has deleted. Send/Receive copies new settings from CachedSettings,
    /// which is in the repository, to the project's own folder, but never deletes any there. The next Send/Receive copies
    /// everything back, and would add them to the project again.
    /// <para>
    /// Only deletes files that a commit below the current one deleted, so all of them can be restored from the history.
    /// In any doubt it deletes nothing, and never keeps a Send/Receive from running.
    /// </para>
    /// </summary>
    public static async Task RemoveDeletedSettings(string projectFolder, IProgress? progress = null)
    {
        progress ??= new NullProgress();
        try
        {
            var settingsFolder = Path.Join(projectFolder, SettingsFolder);
            if (!Directory.Exists(settingsFolder) || !Directory.Exists(Path.Join(projectFolder, ".hg"))) return;

            var tracked = await ListLines($"hg files -r . -T \"{{path}}\\n\" \"path:{TrackedSettingsFolder}\"", projectFolder, progress, noneExitCode: 1);
            var files = Directory.EnumerateFiles(settingsFolder, "*", new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = FileAttributes.ReparsePoint })
                .Select(file => $"{TrackedSettingsFolder}/{Path.GetRelativePath(settingsFolder, file).Replace(Path.DirectorySeparatorChar, '/')}")
                .ToHashSet();
            // A name that differs only in case could be the same file, unless both are there. Sending both would keep everyone
            // on Windows from getting anything, because Mercurial can't write both there.
            var maybeSameFile = tracked.Where(file => !files.Contains(file)).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var untracked = files.Where(file => !tracked.Contains(file) && !maybeSameFile.Contains(file)).ToArray();
            if (untracked.Length == 0) return;

            // An interrupted merge. The next Send/Receive has to sort that out first.
            if ((await ListLines("hg log -r \"parents()\" -T \"{node}\\n\"", projectFolder, progress)).Count != 1) return;

            var deleted = await ListLines($"hg log -r \"ancestors(.) and removes('glob:{TrackedSettingsFolder}/**')\" -T \"{{file_dels % '{{file}}\\n'}}\"", projectFolder, progress);
            foreach (var file in untracked.Where(deleted.Contains).Select(file => file[(TrackedSettingsFolder.Length + 1)..]))
            {
                File.Delete(Path.Join(settingsFolder, file));
                progress.WriteMessage("Removed {0}/{1}, because it was deleted in FieldWorks", SettingsFolder, file);
            }
        }
        catch (Exception e)
        {
            progress.WriteWarning("Couldn't look for settings that were deleted in FieldWorks: {0}", e);
        }
    }

    private static async Task<HashSet<string>> ListLines(string cmd, string folder, IProgress progress, int noneExitCode = 0)
    {
        var result = await Task.Run(() => HgRunner.Run(cmd, folder, 60, progress));
        if (result.ExitCode != 0 && result.ExitCode != noneExitCode) throw new InvalidOperationException($"{cmd} failed, exit code {result.ExitCode}: {result.StandardError}");
        return [.. result.StandardOutput.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)];
    }

    private static string EscapeShellArg(string arg)
    {
        var quote = """
                    "
                    """;
        var escaped = arg.Replace(
            quote,
            """
            \"
            """);
        return $"{quote}{escaped}{quote}";
    }

    private static async Task ExecuteHgSuccess(string cmd, string folder, IProgress? progress = null, int[]? allowedExitCodes = null)
    {
        var result = await Task.Run(() => HgRunner.Run(cmd, folder, 5, progress));
        //not using HgRepository because it does not fail when exit code is 1 because that means not added.
        if (!(allowedExitCodes ?? [0]).Contains(result.ExitCode))
        {
            throw new Exception($"""
                                 Failed to execute command {cmd}, with exit code {result.ExitCode},
                                 ======= output =======
                                 output: {result.StandardOutput}
                                 ======= error =======
                                 error: {result.StandardError}
                                 """);
        }
    }

    public static async Task<LfMergeBridgeResult> SendReceive(FwDataProject project, string? projectCode = null, string baseUrl = "http://localhost", SendReceiveAuth? auth = null, string fdoDataModelVersion = "7000072", string? commitMessage = null, IProgress? progress = null)
    {
        using var activity = FwHeadlessActivitySource.Value.StartActivity();
        projectCode ??= project.Name;
        activity?.SetTag("app.project_code", projectCode);
        var fwdataInfo = new FileInfo(project.FilePath);
        if (fwdataInfo.Directory is null) throw new InvalidOperationException(
            $"Not allowed to Send/Receive root-level directories like C:\\, was '{project.FilePath}'");

        var repoUrl = BuildSendReceiveUrl(baseUrl, projectCode, auth);

        var flexBridgeOptions = new Dictionary<string, string>
        {
            { "fullPathToProject", fwdataInfo.Directory.FullName },
            { "fwdataFilename", fwdataInfo.Name },
            { "fdoDataModelVersion", fdoDataModelVersion },
            { "languageDepotRepoName", "LexBox" },
            { "languageDepotRepoUri", repoUrl.AbsoluteUri },
            { "deleteRepoIfNoSuchBranch", "false" },
            { "user", HgUsername }, // Not necessary if username was set at clone time, but why not
        };
        if (commitMessage is not null) flexBridgeOptions["commitMessage"] = commitMessage;
        await RemoveDeletedSettings(project.ProjectFolder, progress);
        return await CallLfMergeBridge("Language_Forge_Send_Receive", flexBridgeOptions, progress);
    }

    public static async Task<LfMergeBridgeResult> CloneProject(FwDataProject project, string? projectCode = null, string baseUrl = "http://localhost", SendReceiveAuth? auth = null, string fdoDataModelVersion = "7000072", IProgress? progress = null)
    {
        using var activity = FwHeadlessActivitySource.Value.StartActivity();
        projectCode ??= project.Name;
        activity?.SetTag("app.project_code", projectCode);
        var fwdataInfo = new FileInfo(project.FilePath);
        if (fwdataInfo.Directory is null) throw new InvalidOperationException($"Not allowed to Send/Receive root-level directories like C:\\ '{project.FilePath}'");

        var repoUrl = BuildSendReceiveUrl(baseUrl, projectCode, auth);

        var flexBridgeOptions = new Dictionary<string, string>
        {
            { "fullPathToProject", fwdataInfo.Directory.FullName },
            { "fdoDataModelVersion", fdoDataModelVersion },
            { "languageDepotRepoName", "LexBox" },
            { "languageDepotRepoUri", repoUrl.ToString() },
            { "deleteRepoIfNoSuchBranch", "false" },
            { "user", HgUsername }
        };
        return await CallLfMergeBridge("Language_Forge_Clone", flexBridgeOptions, progress);
    }
}
