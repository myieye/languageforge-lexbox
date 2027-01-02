using System.Runtime.CompilerServices;
using SIL.LCModel;
using SIL.LCModel.Infrastructure;

namespace FwDataMiniLcmBridge.LcmUtils;

/// <summary>
/// Every change to a loaded project goes through here, one at a time. Windows and web requests share the cache, and liblcm doesn't
/// keep them apart: it takes an edit begun on another thread for a mistake and rolls back the one that is running, or a nested edit
/// joins the wrong one. The project then refuses edits, or never answers, until it is closed.
/// Reading goes on side by side, but not during an edit: what is half made or just being deleted can't be read.
/// </summary>
public static class ActionHandlerHelpers
{
    private sealed class Edits
    {
        // Belongs to a thread, like liblcm's own lock
        public readonly ReaderWriterLockSlim Lock = new(LockRecursionPolicy.SupportsRecursion);
        public bool Unsaved;
        private readonly Lock _next = new();

        /// <summary>One after the other, because the lock alone prefers edits, and three programs that edit all the time would keep all reading out.</summary>
        public void InTurn(Action enter)
        {
            if (Lock.IsWriteLockHeld || Lock.IsReadLockHeld) enter();
            else lock (_next) enter();
        }
    }

    private static readonly ConditionalWeakTable<LcmCache, Edits> AllEdits = [];

    public static void DoUsingNewOrCurrentUOW(this LcmCache cache, string description, string revertDescription, Action action)
    {
        Do(cache, () => UndoableUnitOfWorkHelper.DoUsingNewOrCurrentUOW(description, revertDescription, cache.ActionHandlerAccessor, action));
    }

    /// <param name="action">Can't wait for anything outside this project, because liblcm ends an edit on the thread that began it.</param>
    public static ValueTask DoUsingNewOrCurrentUOW(this LcmCache cache, string description, string revertDescription, Func<ValueTask> action)
    {
        cache.DoUsingNewOrCurrentUOW(description, revertDescription, () =>
        {
            var running = action();
            if (!running.IsCompleted) throw new InvalidOperationException("An edit of a FieldWorks project can't wait for something else");
            running.GetAwaiter().GetResult();
        });
        return ValueTask.CompletedTask;
    }

    public static void DoUsingNewOrCurrentNonUndoableUOW(this LcmCache cache, Action action)
    {
        Do(cache, () => NonUndoableUnitOfWorkHelper.DoUsingNewOrCurrentUOW(cache.ActionHandlerAccessor, action));
    }

    /// <summary>For what reads something and then edits accordingly.</summary>
    public static T WithoutOtherEdits<T>(this LcmCache cache, Func<T> readAndEdit)
    {
        T result = default!;
        Alone(AllEdits.GetOrCreateValue(cache), () => result = readAndEdit());
        return result;
    }

    private static void Do(LcmCache cache, Action edit)
    {
        var edits = AllEdits.GetOrCreateValue(cache);
        Alone(edits, () =>
        {
            ThrowIfClosed(cache);
            edit();
            edits.Unsaved = true;
        });
    }

    /// <summary>Hands everything edited so far to liblcm, which writes the file on a thread of its own.</summary>
    public static void Save(this LcmCache cache)
    {
        var edits = AllEdits.GetOrCreateValue(cache);
        Alone(edits, () =>
        {
            // Closed between an edit and its save, so the edit is lost
            if (edits.Unsaved) ThrowIfClosed(cache);
            if (cache.IsDisposed) return;
            // liblcm only does this when it closes the project, but the files can be sent before that. FieldWorks' own dialog saves them at once too.
            // First, so the project never lists a writing system that has no file
            var writingSystems = cache.ServiceLocator.WritingSystemManager;
            if (writingSystems.WritingSystems.Any(ws => ws.IsChanged)) writingSystems.Save();
            cache.ActionHandlerAccessor.Commit();
            edits.Unsaved = false;
        });
    }

    /// <summary>Closes the project once the edit that is running has ended.</summary>
    public static void DisposeAfterEdit(this LcmCache cache)
    {
        Alone(AllEdits.GetOrCreateValue(cache), cache.Dispose);
    }

    /// <param name="read">Must be finished when it returns, not lazy</param>
    public static T Read<T>(this LcmCache cache, Func<T> read)
    {
        var edits = AllEdits.GetOrCreateValue(cache);
        edits.InTurn(edits.Lock.EnterReadLock);
        try
        {
            // Or it would look as if there were no words
            ThrowIfClosed(cache);
            return read();
        }
        finally
        {
            edits.Lock.ExitReadLock();
        }
    }

    private static void Alone(Edits edits, Action action)
    {
        edits.InTurn(edits.Lock.EnterWriteLock);
        try
        {
            action();
        }
        finally
        {
            edits.Lock.ExitWriteLock();
        }
    }

    private static void ThrowIfClosed(this LcmCache cache)
    {
        if (cache.IsDisposed)
            throw new ObjectDisposedException(nameof(LcmCache),
                "The FwData project was closed during this request (likely opened in FieldWorks or evicted from cache).");
    }
}
