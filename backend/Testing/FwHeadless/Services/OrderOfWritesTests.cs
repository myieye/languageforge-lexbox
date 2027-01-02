using FwHeadless.Services;
using LexCore.Sync;
using Microsoft.Data.Sqlite;

namespace Testing.FwHeadless.Services;

/// <summary>
/// FwData with the values of a merge, the snapshot from before it, and no record of the merge: from that, the next sync takes the merge's own values
/// for edits made in FieldWorks, and deletes for example a word whose merge was undone in FW Lite since. This watches the disk during a whole sync,
/// so it shows that no kill can leave the files like that, wherever it happens.
/// </summary>
public class OrderOfWritesTests(SyncSimulationTemplate template) : IClassFixture<SyncSimulationTemplate>
{
    private const string Record = "state.json";

    public static TheoryData<SendReceiveFault?, CrashPoint?> Interruptions
    {
        get
        {
            var data = new TheoryData<SendReceiveFault?, CrashPoint?> { { null, null } };
            foreach (var fault in Enum.GetValues<SendReceiveFault>()) data.Add(fault, null);
            foreach (var crash in Enum.GetValues<CrashPoint>()) data.Add(null, crash);
            return data;
        }
    }

    [Theory]
    [MemberData(nameof(Interruptions))]
    public async Task FwDataNeverHasAMergeThatNeitherTheRecordNorTheSnapshotHas(SendReceiveFault? fault, CrashPoint? crash)
    {
        await using var simulation = await template.StartSimulation();
        var fwDataFile = Path.GetFileName(simulation.FwDataProject.FilePath);
        var snapshotFile = Path.GetFileName(simulation.SnapshotPath);
        await simulation.EditInLite("one");
        simulation.Hub.NextFault = fault;
        simulation.NextCrash = crash;
        // The other faults don't need it, but without it there is nothing for hg to merge
        if (fault is SendReceiveFault.MergeFails) simulation.Hub.BeforeNextSend = () => simulation.EditInFieldWorks("fieldworks");
        // Chorus can have undone the merge, and a merge can stop before it is saved
        var isInFwDataAtRemoval = new Queue<bool>();
        simulation.BeforeRemovingPendingMerge = () => isInFwDataAtRemoval.Enqueue(simulation.GlossesInFwDataFile().LiteWord == "one");
        using var disk = new DiskLog(simulation.FwDataProject.ProjectsPath, fwDataFile, snapshotFile, Record);

        if (fault is not null || crash is not null) (await simulation.SyncUnlessKilled())?.Status.Should().NotBe(SyncJobStatusEnum.Success);
        (await simulation.Sync()).Status.Should().Be(SyncJobStatusEnum.Success);
        var log = await disk.ReadAll();

        simulation.GlossesInFwDataFile().LiteWord.Should().Be("one");
        log.Should().Contain($"{fwDataFile} written").And.Contain($"{snapshotFile} written").And.EndWith($"{Record} deleted");
        var (isRecorded, onlyFwDataHasIt) = (false, false);
        foreach (var (file, what) in log.Select(l => l.Split(' ', 2)).Select(l => (l[0], l[1])))
        {
            if (file == Record) isRecorded = what == "written";
            if (file == Record && !isRecorded && !isInFwDataAtRemoval.Dequeue()) onlyFwDataHasIt = false;
            if (file == fwDataFile) onlyFwDataHasIt = true;
            if (file == snapshotFile) onlyFwDataHasIt = false;
            (isRecorded || !onlyFwDataHasIt).Should().BeTrue($"this is the order: {string.Join(", ", log)}");
        }
    }

    [Fact]
    public async Task ASnapshotThatCantBeReplaced_IsReplacedByTheNextSync()
    {
        await using var simulation = await template.StartSimulation();
        var (snapshot, elsewhere) = (simulation.SnapshotPath, simulation.SnapshotPath + ".elsewhere");
        await simulation.EditInLite("one");
        simulation.Hub.BeforeNextSend = () =>
        {
            File.Move(snapshot, elsewhere);
            Directory.CreateDirectory(Path.Combine(snapshot, "in the way"));
        };

        await simulation.Invoking(s => s.Sync()).Should().ThrowAsync<SystemException>();

        simulation.GlossesInFwDataFile().LiteWord.Should().Be("one");
        PendingMergeService.Exists(simulation.FwDataProject).Should().BeTrue();
        Directory.Delete(snapshot, recursive: true);
        File.Move(elsewhere, snapshot);
        await simulation.EditInLite("two");
        (await simulation.Sync()).Status.Should().Be(SyncJobStatusEnum.Success);
        (await simulation.GlossesEverywhere()).Should().AllBeEquivalentTo(new SyncSimulation.Glosses("two", SyncSimulation.InitialGloss));
    }

    /// <summary>Everything that the record promises has to survive a power cut that FwData survives</summary>
    [Fact]
    public async Task TheDatabaseOfTheMergeIsFlushedToTheDisk()
    {
        await using var simulation = await template.StartSimulation();
        await simulation.EditInLite("one");
        simulation.NextCrash = CrashPoint.BeforeSavingFwData;
        await simulation.SyncUnlessKilled();

        await using var connection = new SqliteConnection($"Data Source={PendingMergeService.ForkPath(simulation.FwDataProject)}");
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = "PRAGMA synchronous";
        (await command.ExecuteScalarAsync()).Should().Be(2L, "FULL: with NORMAL, a power cut can undo the last commits of a database that uses a write-ahead log");
    }

    /// <summary>Which files appear, are replaced or go away. All three are written elsewhere and then moved into place.</summary>
    private sealed class DiskLog : IDisposable
    {
        private readonly FileSystemWatcher _watcher;
        private readonly string[] _files;
        private readonly List<string> _log = [];
        private const string EndMarker = "everything before this was seen";
        private readonly TaskCompletionSource _end = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public DiskLog(string folder, params string[] files)
        {
            _files = files;
            _watcher = new FileSystemWatcher(folder) { IncludeSubdirectories = true, NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName };
            _watcher.Created += (_, e) => Add(e.FullPath, "written");
            _watcher.Deleted += (_, e) => Add(e.FullPath, "deleted");
            _watcher.Renamed += (_, e) =>
            {
                Add(e.OldFullPath, "moved away");
                Add(e.FullPath, "written");
            };
            _watcher.Error += (_, e) => Add(files[0], "not watched: " + e.GetException().Message);
            _watcher.EnableRaisingEvents = true;
        }

        private void Add(string path, string what)
        {
            var file = Path.GetFileName(path);
            if (file == EndMarker) _end.TrySetResult();
            if (!_files.Contains(file)) return;
            lock (_log)
            {
                if (_log.LastOrDefault() != $"{file} {what}") _log.Add($"{file} {what}");
            }
        }

        /// <summary>The events come late when the machine is busy, but in order. So those of the sync are there once that of a newer file is.</summary>
        public async Task<string[]> ReadAll()
        {
            await File.WriteAllTextAsync(Path.Combine(_watcher.Path, EndMarker), "");
            await _end.Task.WaitAsync(TimeSpan.FromMinutes(1));
            lock (_log) return [.. _log];
        }

        public void Dispose() => _watcher.Dispose();
    }
}
