using FwDataMiniLcmBridge;
using SIL.Harmony.Db;

namespace SyncChecks.Simulator;

/// <summary>Moments at which the server can be killed, in the order they come</summary>
public enum CrashPoint
{
    /// <summary>It has the commits of both hubs, and nothing is synced yet.</summary>
    Pulled,
    /// <summary>It has put part of what FLEx users did in its FwLite project.</summary>
    PartOfFwLiteWritten,
    /// <summary>It has synced, but liblcm hasn't written the .fwdata file yet, which it does on another thread.</summary>
    SyncedButNotWritten,
    /// <summary>Everything is in both of its projects, and nothing is sent.</summary>
    Synced,
    /// <summary>FLEx users can get everything, and it hasn't noted that yet.</summary>
    Sent,
    /// <summary>It is writing down what is synced, and has got halfway.</summary>
    HalfNoted,
    /// <summary>Its own FwLite project has taken the merge from the fork, and it has noted nothing of that.</summary>
    Taken,
    /// <summary>It has noted what is synced, and Lexbox doesn't have it yet.</summary>
    Noted,
    /// <summary>FwLite users can get everything too.</summary>
    Uploaded,
}

/// <summary>
/// The server's files at the moment it is killed. A thrown exception alone is not a crash, because everything still gets closed and saved.
/// So the files are copied before the exception, and the next server starts with the copy.
/// </summary>
public class CrashImage(string storage)
{
    private readonly string _image = storage + "-crashed";

    public bool Taken { get; private set; }

    /// <summary>Arranges the crash for the next merge.</summary>
    public void Plan(CrashPoint point, HeadlessServer server)
    {
        switch (point)
        {
            case CrashPoint.Pulled: server.Steps.At(MergeStep.Pulled, Crash); break;
            case CrashPoint.PartOfFwLiteWritten: server.Steps.At(MergeStep.Pulled, () => { server.FwLiteWrites.AtWrite(2, Crash); return Task.CompletedTask; }); break;
            case CrashPoint.SyncedButNotWritten:
                server.Steps.At(MergeStep.Pulled, () => { ProjectFiles.Copy(storage, _image + "-before"); return Task.CompletedTask; });
                server.Steps.At(MergeStep.Synced, () => CrashWith(UseFlexProjectFromBefore));
                break;
            case CrashPoint.Synced: server.Steps.At(MergeStep.Synced, Crash); break;
            case CrashPoint.Sent: server.Steps.At(MergeStep.Sent, Crash); break;
            case CrashPoint.HalfNoted: server.Steps.At(MergeStep.Noted, () => CrashWith(CutNoteShort)); break;
            case CrashPoint.Taken: server.Steps.At(MergeStep.Taken, Crash); break;
            case CrashPoint.Noted: server.Steps.At(MergeStep.Noted, Crash); break;
            case CrashPoint.Uploaded: server.Steps.At(MergeStep.Uploaded, Crash); break;
            default: throw new ArgumentOutOfRangeException(nameof(point));
        }
    }

    /// <summary>Puts the files of the moment of the crash back. The old server has to be gone.</summary>
    public void Restore()
    {
        Directory.Delete(storage, true);
        Directory.Move(_image, storage);
    }

    private Task Crash() => CrashWith(() => { });

    private Task CrashWith(Action changeImage)
    {
        ProjectFiles.Copy(storage, _image);
        changeImage();
        Taken = true;
        throw new ServerKilledException();
    }

    private void UseFlexProjectFromBefore()
    {
        var project = Path.GetFileName(Directory.GetDirectories(_image).Single());
        var flex = Path.Combine(project, "fw");
        Directory.Delete(Path.Combine(_image, flex), true);
        Directory.Move(Path.Combine(_image + "-before", flex), Path.Combine(_image, flex));
        Directory.Delete(_image + "-before", true);
    }

    private void CutNoteShort()
    {
        using var note = File.OpenWrite(Directory.GetFiles(_image, "*_snapshot.json", SearchOption.AllDirectories).Single());
        note.SetLength(note.Length / 2);
    }

    private sealed class ServerKilledException : Exception;
}

/// <summary>Counts what is written to the server's FwLite project, so that a test can act partway.</summary>
public class FwLiteWrites : IProjectedEntityInterceptor
{
    private int _writesLeft;
    private Func<Task>? _action;

    /// <param name="number">1 is the next write</param>
    public void AtWrite(int number, Func<Task> action) => (_writesLeft, _action) = (number, action);

    public async ValueTask OnProjectedEntitiesChanged(ProjectedEntityBatch batch)
    {
        if (_action is not { } action || --_writesLeft > 0) return;
        _action = null;
        await action();
    }
}
