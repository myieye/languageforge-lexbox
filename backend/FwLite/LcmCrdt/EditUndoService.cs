using System.Text.Json.Serialization;
using LcmCrdt.Changes;
using LcmCrdt.Changes.Entries;
using LcmCrdt.Data;
using LcmCrdt.Harmony;
using LcmCrdt.Utils;
using Microsoft.EntityFrameworkCore;
using SIL.Harmony;
using SIL.Harmony.Changes;
using SIL.Harmony.Core;
using SIL.Harmony.Db;

namespace LcmCrdt;

/// <param name="EntryIds">the entries that changed, or would have</param>
/// <param name="Remaining">how many more edits can be undone, and redone</param>
public record UndoResult(UndoOutcome Outcome, Guid[] EntryIds, UndoDepth Remaining);

public record UndoDepth(int Undo, int Redo);

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum UndoOutcome
{
    NothingToUndo,
    Done,
    /// <summary>somebody has since changed the rest, which stays as they left it</summary>
    DoneInPart,
    /// <summary>somebody has since changed or deleted all of it, so nothing was written</summary>
    ChangedSince,
}

/// <summary>
/// Undoes the edits made in this scope (one window), newest first, by writing the previous values back as a normal commit.
/// So it doesn't matter whether the edit was already sent. A value that somebody else has changed since is left alone.
/// Only uses existing change types.
/// </summary>
public class EditUndoService(
    DataModel dataModel,
    IDbContextFactory<LcmCrdtDbContext> dbContextFactory,
    HarmonyChangeWriter changeWriter,
    EditRecorder recorder)
{
    private const int MaxDepth = 50;
    private readonly SemaphoreSlim _lock = new(1, 1);
    private readonly List<Guid[]> _undo = [];
    private readonly List<Guid[]> _redo = [];

    public UndoDepth Depth => new(_undo.Count, _redo.Count);

    /// <summary>After the edits that are being saved.</summary>
    public async Task<UndoDepth> GetDepth()
    {
        await _lock.WaitAsync();
        _lock.Release();
        return Depth;
    }

    /// <summary>
    /// Everything written inside <paramref name="edit"/> is undone together. An undo waits for the edits before it.
    /// </summary>
    public async Task<T> Edit<T>(Func<Task<T>> edit)
    {
        await _lock.WaitAsync();
        using var recording = recorder.Start();
        try
        {
            return await edit();
        }
        finally
        {
            // also when it failed halfway: what was written can be undone
            Remember(recording);
            _lock.Release();
        }
    }

    private void Remember(EditRecorder.Recording recording)
    {
        if (recording.CommitIds is [] && !recording.IsIncomplete) return;
        _redo.Clear();
        // undoing an older edit instead would surprise
        if (recording.IsIncomplete) _undo.Clear();
        else Push(_undo, [.. recording.CommitIds]);
    }

    public Task<UndoResult> Undo() => Revert(_undo, _redo, CommitHelpers.UndoProp);

    /// <summary>A redo undoes the undo.</summary>
    public Task<UndoResult> Redo() => Revert(_redo, _undo, CommitHelpers.RedoProp);

    private async Task<UndoResult> Revert(List<Guid[]> from, List<Guid[]> to, string label)
    {
        await _lock.WaitAsync();
        try
        {
            if (from is []) return new UndoResult(UndoOutcome.NothingToUndo, [], Depth);
            var edit = from[^1];
            var (changes, leftOut, entryIds) = await GetRevertingChanges(edit);
            if (changes.Count > 0)
            {
                var commit = await changeWriter.AddCommit(changes, metadata => metadata[label] = edit[0].ToString());
                Push(to, [commit.Id]);
            }
            from.RemoveAt(from.Count - 1);
            var outcome = !leftOut ? UndoOutcome.Done : changes.Count > 0 ? UndoOutcome.DoneInPart : UndoOutcome.ChangedSince;
            return new UndoResult(outcome, entryIds, Depth);
        }
        finally
        {
            _lock.Release();
        }
    }

    private static void Push(List<Guid[]> stack, Guid[] edit)
    {
        stack.Add(edit);
        if (stack.Count > MaxDepth) stack.RemoveAt(0);
    }

    /// <summary>What an edit did to one object.</summary>
    private class ObjectEdit
    {
        public required IObjectWithId? Before { get; init; }
        public IObjectWithId? After { get; set; }
        public Dictionary<string, (object? Before, object? After)> Fields { get; } = [];
        public bool Created => !IsAlive(Before) && IsAlive(After);
        public bool Deleted => IsAlive(Before) && !IsAlive(After);
    }

    private static bool IsAlive(IObjectWithId? obj) => obj is { DeletedAt: null };

    private async Task<(List<IChange> Changes, bool LeftOut, Guid[] EntryIds)> GetRevertingChanges(Guid[] commitIds)
    {
        var edits = await GetEdits(commitIds);
        var changes = new List<IChange>();
        var leftOut = false;
        await using var db = await dbContextFactory.CreateDbContextAsync();
        var inUse = await GetCreatedButInUse(edits, db);
        // parents first, so that a part is only brought back into something that exists
        var alive = new Dictionary<Guid, bool>();
        async Task<bool> WillExist(Guid id) => alive.TryGetValue(id, out var known) ? known : IsAlive(await dataModel.GetLatest<IObjectWithId>(id));

        foreach (var (id, edit) in edits.OrderBy(e => Rank(e.Value.Before ?? e.Value.After)))
        {
            var current = await dataModel.GetLatest<IObjectWithId>(id);
            if (edit.Deleted)
            {
                // it may be back already, or somebody deleted what it belonged to
                if (IsAlive(current) || !await AllExist(Parents(edit.Before!), WillExist))
                {
                    leftOut |= !IsAlive(current);
                    continue;
                }
                alive[id] = true;
                changes.AddRange(BringBack(edit.Before!));
            }
            else if (edit.Created)
            {
                if (!IsAlive(current)) continue; // gone already
                // with the parts that the edit gave it
                if (inUse.Contains(id) || Parents(current!).Any(inUse.Contains))
                {
                    inUse.Add(id);
                    leftOut = true;
                    continue;
                }
                alive[id] = false;
                // deleting an entry or sense deletes its parts
                if (!Parents(current!).Any(p => alive.TryGetValue(p, out var exists) && !exists)) changes.Add(Delete(current!));
            }
            if (edit.Created || edit.Fields.Count == 0) continue;
            if (!IsAlive(current) && !edit.Deleted)
            {
                leftOut = true;
                continue;
            }

            var currentFields = ObjectFields.Read(current!);
            var writeBack = new Dictionary<string, object?>();
            foreach (var (field, (before, after)) in edit.Fields)
            {
                var value = currentFields.GetValueOrDefault(field);
                if (Equals(value, before)) continue;
                if (Equals(value, after)) writeBack[field] = before;
                else leftOut = true;
            }
            if (writeBack.TryGetValue(ObjectFields.Parent, out var parentId) && !await WillExist((Guid)parentId!))
            {
                leftOut = true;
                writeBack.Remove(ObjectFields.Parent);
                writeBack.Remove(ObjectFields.Order);
            }
            changes.AddRange(ObjectFields.Write(current!, edit.Before!, currentFields, writeBack));
        }
        return (changes, leftOut, await GetEntryIds(edits.Values, db));
    }

    private async Task<Dictionary<Guid, ObjectEdit>> GetEdits(Guid[] commitIds)
    {
        var edits = new Dictionary<Guid, ObjectEdit>();
        await using ICrdtDbContext db = await dbContextFactory.CreateDbContextAsync();
        foreach (var commitId in commitIds)
        {
            var changedIds = await db.Set<ChangeEntity<IChange>>().Where(c => c.CommitId == commitId).Select(c => c.EntityId).Distinct().ToArrayAsync();
            await using var before = await dataModel.OpenBeforeCommit(commitId);
            await using var after = await dataModel.OpenAtCommit(commitId);
            var pending = new Queue<Guid>(changedIds);
            var seen = changedIds.ToHashSet();
            while (pending.TryDequeue(out var id))
            {
                var beforeObj = before is null ? null : (await before.GetSnapshot(id))?.Entity.Copy().DbObject as IObjectWithId;
                var afterObj = (await after.GetSnapshot(id))?.Entity.Copy().DbObject as IObjectWithId;
                if ((beforeObj ?? afterObj) is not (Entry or Sense or ExampleSentence or ComplexFormComponent)) continue;
                if (!edits.TryGetValue(id, out var edit)) edits[id] = edit = new ObjectEdit { Before = beforeObj };
                edit.After = afterObj;
                if (IsAlive(beforeObj) && afterObj is not null)
                {
                    var (beforeFields, afterFields) = (ObjectFields.Read(beforeObj!), ObjectFields.Read(afterObj));
                    foreach (var field in beforeFields.Keys.Union(afterFields.Keys))
                    {
                        var (oldValue, newValue) = (beforeFields.GetValueOrDefault(field), afterFields.GetValueOrDefault(field));
                        if (Equals(oldValue, newValue)) continue;
                        edit.Fields[field] = (edit.Fields.TryGetValue(field, out var earlier) ? earlier.Before : oldValue, newValue);
                    }
                }
                if (IsAlive(beforeObj) && !IsAlive(afterObj))
                {
                    // what was deleted with it has no change of its own
                    await foreach (var part in before!.WhereReferences(id))
                    {
                        if (seen.Add(part.EntityId)) pending.Enqueue(part.EntityId);
                    }
                }
            }
        }
        return edits;
    }

    private static int Rank(IObjectWithId? obj) => obj switch { Entry => 0, Sense => 1, ExampleSentence => 2, _ => 3 };

    private static Guid[] Parents(IObjectWithId obj) => obj switch
    {
        Sense sense => [sense.EntryId],
        ExampleSentence example => [example.SenseId],
        ComplexFormComponent link => link.GetReferences(),
        _ => [],
    };

    private static async Task<bool> AllExist(Guid[] ids, Func<Guid, Task<bool>> exists)
    {
        foreach (var id in ids)
        {
            if (!await exists(id)) return false;
        }
        return true;
    }

    /// <summary>Its content isn't touched, see <see cref="Undelete"/>.</summary>
    private static IEnumerable<IChange> BringBack(IObjectWithId before) => before switch
    {
        Entry => [Undelete.Entry(before.Id, newHomographNumber: null)],
        // the move deletes it again if a delete of its parent, made before this undo, arrives later
        Sense s => [Undelete.Sense(s.Id, s.EntryId), new MoveSenseToEntryChange(s.Id, s.EntryId, s.Order)],
        ExampleSentence e => [Undelete.Example(e.Id, e.SenseId), new MoveExampleSentenceToSenseChange(e.Id, e.SenseId, e.Order)],
        ComplexFormComponent link => [new AddEntryComponentChange(link)],
        _ => throw new NotSupportedException(before.GetType().Name),
    };

    private static IChange Delete(IObjectWithId obj) => obj switch
    {
        Entry => new DeleteChange<Entry>(obj.Id),
        Sense => new DeleteChange<Sense>(obj.Id),
        ExampleSentence => new DeleteChange<ExampleSentence>(obj.Id),
        ComplexFormComponent => new DeleteChange<ComplexFormComponent>(obj.Id),
        _ => throw new NotSupportedException(obj.GetType().Name),
    };

    private static bool SameContent(IObjectWithId a, IObjectWithId b)
    {
        var (fieldsA, fieldsB) = (ObjectFields.Read(a), ObjectFields.Read(b));
        // assigned by the app, also when somebody else adds a homograph
        fieldsA.Remove(nameof(Entry.HomographNumber));
        fieldsB.Remove(nameof(Entry.HomographNumber));
        return fieldsA.Count == fieldsB.Count && fieldsA.All(f => Equals(f.Value, fieldsB.GetValueOrDefault(f.Key)));
    }

    /// <summary>What the edit created, but somebody has since changed or added something to.</summary>
    private async Task<HashSet<Guid>> GetCreatedButInUse(Dictionary<Guid, ObjectEdit> edits, LcmCrdtDbContext db)
    {
        var inUse = new HashSet<Guid>();
        // parts first, so that their parent is in use too
        foreach (var (id, edit) in edits.Where(e => e.Value.Created).OrderByDescending(e => Rank(e.Value.After)))
        {
            var current = await dataModel.GetLatest<IObjectWithId>(id);
            if (!IsAlive(current)) continue;
            var parts = await db.Senses.Where(s => s.EntryId == id).Select(s => s.Id)
                .Concat(db.ExampleSentences.Where(e => e.SenseId == id).Select(e => e.Id))
                .Concat(db.ComplexFormComponents.Where(c => c.ComplexFormEntryId == id || c.ComponentEntryId == id || c.ComponentSenseId == id).Select(c => c.Id))
                .ToArrayAsync();
            if (!SameContent(edit.After!, current!) || parts.Any(p => inUse.Contains(p) || !edits.TryGetValue(p, out var part) || !part.Created)) inUse.Add(id);
        }
        return inUse;
    }

    private static async Task<Guid[]> GetEntryIds(IEnumerable<ObjectEdit> edits, LcmCrdtDbContext db)
    {
        var ids = new HashSet<Guid>();
        foreach (var obj in edits.SelectMany(e => new[] { e.Before, e.After }).OfType<IObjectWithId>())
        {
            switch (obj)
            {
                case Entry: ids.Add(obj.Id); break;
                case Sense sense: ids.Add(sense.EntryId); break;
                case ExampleSentence example:
                    if (await db.Senses.Where(s => s.Id == example.SenseId).Select(s => (Guid?)s.EntryId).FirstOrDefaultAsync() is { } entryId) ids.Add(entryId);
                    break;
                case ComplexFormComponent link: ids.UnionWith([link.ComplexFormEntryId, link.ComponentEntryId]); break;
            }
        }
        return [.. ids];
    }
}

/// <summary>Collects the ids of the commits written in the async flow of an edit.</summary>
public class EditRecorder
{
    private readonly AsyncLocal<Recording?> _current = new();

    public Recording Start() => _current.Value = new Recording(this);
    public void Add(Guid commitId) => _current.Value?.CommitIds.Add(commitId);
    public void MarkIncomplete() { if (_current.Value is { } recording) recording.IsIncomplete = true; }

    public sealed class Recording(EditRecorder recorder) : IDisposable
    {
        public List<Guid> CommitIds { get; } = [];
        /// <summary>too large to undo</summary>
        public bool IsIncomplete { get; set; }
        public void Dispose() => recorder._current.Value = null;
    }
}
