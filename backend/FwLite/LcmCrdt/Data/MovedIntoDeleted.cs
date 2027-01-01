using LcmCrdt.Changes;
using LcmCrdt.Changes.Entries;
using LcmCrdt.Changes.Merging;
using LcmCrdt.Utils;
using LinqToDB;
using LinqToDB.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using SIL.Harmony;
using SIL.Harmony.Changes;
using SIL.Harmony.Core;
using SIL.Harmony.Db;

namespace LcmCrdt.Data;

/// <summary>
/// Somebody who moves a sense or example into something that was deleted in FieldWorks, and hasn't heard of that yet, loses it: it is deleted along with that.
/// FieldWorks still has it where it was, so nobody wanted to delete it. The same goes for what was moved into something that never arrived here,
/// and for what somebody in FieldWorks took out of something that FW Lite deleted, for example with a merge: whoever deleted that didn't know that it is wanted elsewhere.
/// </summary>
/// <param name="Parts">What is gone because FieldWorks deleted what it was in, or because that never arrived, and not because anybody in FW Lite deleted that or it, unless FieldWorks had taken it out of that. With everything FW Lite changed in it. By id</param>
/// <param name="Deleted">The others that are gone</param>
public record MovedIntoDeleted(Dictionary<Guid, IObjectWithId> Parts, HashSet<Guid> Deleted)
{
    private record Step(IChange Change, (DateTimeOffset, long, Guid, int) Time, bool ByFieldWorks);

    /// <param name="ids">Senses, examples, complex form components and variant links that FieldWorks still has</param>
    /// <param name="leftInFieldWorks">What senses and examples were in before FieldWorks moved them since the last sync</param>
    internal static async Task<MovedIntoDeleted> Find(LcmCrdtDbContext dbContext, IEnumerable<Guid> ids, IReadOnlyDictionary<Guid, Guid> leftInFieldWorks)
    {
        var existing = await dbContext.Senses.Select(s => s.Id).ToHashSetAsync();
        existing.UnionWith(await dbContext.ExampleSentences.Select(e => e.Id).ToArrayAsync());
        existing.UnionWith(await dbContext.ComplexFormComponents.Select(c => c.Id).ToArrayAsync());
        existing.UnionWith(await dbContext.Variants.Select(v => v.Id).ToArrayAsync());
        Guid[] gone = [.. ids.Where(id => !existing.Contains(id))];

        Dictionary<Guid, Step[]> history = [];
        // A merge isn't a delete: what was in there is in the other one since
        Dictionary<Guid, (Guid IntoId, (DateTimeOffset, long, Guid, int) Time)> merges = [];
        var canBeMerged = gone.Length > 0 ? await GetMergeSources() : [];
        var lost = await OnlyLost(gone);
        // FieldWorks doesn't know the examples that FW Lite added to them. It can have deleted others itself
        if (lost.Count > 0)
        {
            HashSet<Guid> added = [];
            // In chunks, because each id becomes a parameter, and SQLite allows no more than 32,766
            foreach (var lostIds in lost.Chunk(500))
            {
                added.UnionWith(await ((ICrdtDbContext)dbContext).Snapshots.Where(s => s.TypeName == nameof(ExampleSentence) && s.References.Any(r => lostIds.Contains(r)))
                    .Select(s => s.EntityId).Distinct().ToArrayAsync());
            }
            lost.UnionWith((await OnlyLost([.. added.Where(id => !existing.Contains(id)).Except(gone)])).Where(id => !history[id].Any(step => step.Change is DeleteChange<ExampleSentence>)));
        }

        Dictionary<Guid, IObjectWithId> parts = [];
        foreach (var id in lost)
        {
            var latest = await ((ICrdtDbContext)dbContext).Snapshots.AsNoTracking().Where(s => s.EntityId == id).DefaultOrder().LastAsync();
            parts[id] = (IObjectWithId)latest.Entity.DbObject;
        }
        return new(parts, [.. gone.Except(lost)]);

        async Task<HashSet<Guid>> OnlyLost(Guid[] candidates)
        {
            await LoadHistory(candidates);
            // What is merged itself isn't lost, see MergeSync
            return [.. candidates.Where(id => !merges.ContainsKey(id)).Where(id => Deletes(id, (DateTimeOffset.MaxValue, 0, default, 0), []).ToArray() is { Length: > 0 } deletes ? deletes.All(d => d.ByFieldWorks) : IsInMissing(id, []))];
        }

        // Moved into something whose create hasn't arrived yet. Nobody deleted it, and once the create is here it is there
        bool IsInMissing(Guid id, HashSet<Guid> visited) => visited.Add(id) && history[id].Select(step => NewParent(step.Change)).LastOrDefault(p => p is not null) is { } parent
            && (!history[parent].Any(step => step.Change.SupportsNewEntity()) || IsInMissing(parent, visited));

        // One query for all of them, one for what they were in, and one for what that was in. And one for each merge that these went through
        async Task LoadHistory(Guid[] next)
        {
            while (next.Length > 0)
            {
                // As one parameter: SQLite allows no more than 32,766, and somebody can have deleted more than that
                var changes = await dbContext.Set<ChangeEntity<IChange>>().Where(c => EF.Parameter(next).Contains(c.EntityId))
                    .Join(((ICrdtDbContext)dbContext).Commits, change => change.CommitId, commit => commit.Id,
                        (change, commit) => new { change.EntityId, change.Change, change.Index, commit.HybridDateTime.DateTime, commit.HybridDateTime.Counter, commit.Id, commit.Metadata })
                    .ToArrayAsync();
                var steps = changes.ToLookup(c => c.EntityId, c => new Step(c.Change, (c.DateTime, c.Counter, c.Id, c.Index), c.Metadata.AuthorName == CommitHelpers.FieldWorksAuthorName));
                foreach (var id in next) history[id] = [.. steps[id].OrderBy(step => step.Time)];
                await LoadMerges([.. next.Where(canBeMerged.Contains)]);
                next = [.. changes.Select(c => NewParent(c.Change)).OfType<Guid>().Concat(next.Where(merges.ContainsKey).Select(id => merges[id].IntoId)).Distinct().Where(id => !history.ContainsKey(id))];
            }
        }

        bool IsOrWentInto(Guid id, Guid intoId, HashSet<Guid> visited) =>
            id == intoId || (visited.Add(id) && merges.TryGetValue(id, out var merge) && IsOrWentInto(merge.IntoId, intoId, visited));

        // Applied or not, and maybe undone since
        async Task<HashSet<Guid>> GetMergeSources()
        {
            string[] types = [MergeChange<Entry>.TypeName, MergeChange<Sense>.TypeName];
            var changes = await dbContext.Set<ChangeEntity<IChange>>().ToLinqToDB().Where(c => types.Contains(Sql.Expr<string>("json_extract({0}, '$.\"$type\"')", c.Change))).ToArrayAsyncLinqToDB();
            return [.. changes.Select(c => c.Change.EntityId), .. changes.Select(c => c.Change).OfType<MergeChange<Entry>>().SelectMany(merge => merge.CombinedSenses ?? []).Select(c => c.SenseId)];
        }

        // As it is now, and not from the changes: a merge can have done nothing, or somebody undid it, also with a delete
        async Task LoadMerges(Guid[] ids)
        {
            foreach (var id in ids)
            {
                var latest = await ((ICrdtDbContext)dbContext).Snapshots.AsNoTracking().Where(s => s.EntityId == id).DefaultOrder().LastOrDefaultAsync();
                if (latest?.Entity.DbObject is not IMergeable { Merged: { } merged }) continue;
                var time = await ((ICrdtDbContext)dbContext).Commits.Where(c => c.Id == merged.CommitId).Select(c => c.HybridDateTime).SingleAsync();
                merges[id] = (merged.IntoId, (time.DateTime, time.Counter, merged.CommitId, 0));
            }
        }

        // inside: what this is about and is in it. Something can be moved back to where it was, so only these are left out, not everything that was looked at
        IEnumerable<Step> Deletes(Guid id, (DateTimeOffset, long, Guid, int) until, Guid[] inside)
        {
            if (inside.Contains(id)) return [];
            inside = [.. inside, id];
            if (merges.TryGetValue(id, out var merge) && merge.Time.CompareTo(until) < 0) return Deletes(merge.IntoId, until, inside);
            var steps = Array.FindAll(history[id], step => step.Time.CompareTo(until) < 0);
            // Creating it again undoes a delete
            var lastCreate = Array.FindLastIndex(steps, step => step.Change.SupportsNewEntity());
            var own = steps.Skip(lastCreate + 1).Where(step => step.Change is DeleteChange<Entry> or DeleteChange<Sense> or DeleteChange<ExampleSentence> or DeleteChange<ComplexFormComponent> or DeleteChange<Variant>);

            // A delete of something that it had left by then doesn't matter
            var moves = Array.FindAll(steps, step => NewParent(step.Change) is not null);
            return own.Concat(moves.Index().SelectMany(move =>
            {
                var parentId = NewParent(move.Item.Change)!.Value;
                Step? next = move.Index + 1 < moves.Length ? moves[move.Index + 1] : null;
                var deletes = Deletes(parentId, next?.Time ?? until, inside);
                // Maybe after FW Lite moved it on. Whoever moved it in FieldWorks hadn't heard of a delete before that, or it wouldn't have been there
                var wasTakenOutByFieldWorks = history[id].Any(later => later.ByFieldWorks && later.Time.CompareTo(move.Item.Time) > 0 && NewParent(later.Change) is not null)
                    || (leftInFieldWorks.TryGetValue(id, out var leftId) && IsOrWentInto(parentId, leftId, []));
                return wasTakenOutByFieldWorks ? deletes.Select(d => d with { ByFieldWorks = true }) : deletes;
            }));
        }
    }

    private static Guid? NewParent(IChange change) => change switch
    {
        CreateSenseChange create => create.EntryId,
        MoveSenseToEntryChange move => move.EntryId,
        CreateExampleSentenceChange create => create.SenseId,
        MoveExampleSentenceToSenseChange move => move.SenseId,
        AddEntryComponentChange create => create.ComponentSenseId,
        AddVariantChange create => create.MainSenseId,
        _ => null,
    };
}
