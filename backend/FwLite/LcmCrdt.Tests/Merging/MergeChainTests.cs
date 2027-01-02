using System.Reflection;
using LcmCrdt.Changes;
using LcmCrdt.Changes.Comments;
using LcmCrdt.Changes.Entries;
using LcmCrdt.Changes.Merging;
using LcmCrdt.Merging;
using LcmCrdt.Tests.Utils;
using Microsoft.Extensions.Logging.Abstractions;
using MiniLcm.Media;
using SIL.Harmony;
using SIL.Harmony.Changes;
using SIL.Harmony.Config;
using SIL.Harmony.Core;
using SIL.Harmony.Db;
using Xunit.Abstractions;

namespace LcmCrdt.Tests.Merging;

/// <summary>
/// Every way in which somebody merges and undoes something with three words, one after the other, while somebody else, who has seen
/// none, some or all of that, deletes words and meanings, in every order. Nothing that nobody knowingly deleted may be gone.
/// Random histories meet these cases too rarely: one of the losses that this found is in 1 of 1000 of them.
/// </summary>
public class MergeChainTests(ITestOutputHelper output)
{
    private const int MaxDeletes = 2;
    private static readonly string[] Entries = ["A", "B", "C"], Senses = ["a", "b", "c"], All = [.. Entries, .. Senses];

    /// <summary><c>A>B</c> merges a word, <c>A>>B</c> combines its meanings with the first one there too, <c>a>b</c> combines a meaning, <c>-A</c> undoes that</summary>
    private static readonly string[] Merges =
    [
        .. from a in Entries from b in Entries where a != b from arrow in new[] { ">", ">>" } select a + arrow + b,
        .. from a in Senses from b in Senses where a != b select $"{a}>{b}",
        .. All.Select(name => "-" + name)
    ];

    private readonly Dictionary<string, Guid> _ids = [];
    private readonly List<string> _lost = [];
    private Model _start = null!;
    private int _count;

    private Guid Id(string name) => _ids.TryGetValue(name, out var id) ? id : _ids[name] = Guid.NewGuid();

    [Fact]
    public async Task NothingIsLost()
    {
        var config = new HarmonyConfig();
        LcmCrdtKernel.ConfigureCrdt(config);
        _start = await Model.Empty(config).With([new Step("start",
        [
            new CreateEntryChange(new Entry { Id = Id("D"), LexemeForm = { { "en", "D" } } }),
            .. Entries.Select(name => new CreateEntryChange(new Entry { Id = Id(name), LexemeForm = { { "en", name } } })),
            .. Entries.Zip(Senses).SelectMany(n => new IChange[]
            {
                new CreateSenseChange(new Sense { Id = Id(n.Second), Order = 1, Gloss = { { "en", n.Second } } }, Id(n.First)),
                new CreateExampleSentenceChange(new ExampleSentence { Id = Id("example " + n.Second), Order = 1 }, Id(n.Second)),
                new CreateSensePictureChange(new Picture { Id = Id("picture " + n.Second), MediaUri = new MediaUri(Guid.NewGuid(), "test") }, Id(n.Second)),
                new CreateCommentThreadChange(new CommentThread { Id = Id("comment " + n.First), SubjectId = Id(n.First), SubjectType = SubjectType.Entry }),
                new CreateCommentThreadChange(new CommentThread { Id = Id("comment " + n.Second), SubjectId = Id(n.Second), SubjectType = SubjectType.Sense }),
                new AddEntryComponentChange(Guid.NewGuid(), 1, Id("D"), Id(n.First)),
                new AddVariantChange(Guid.NewGuid(), Id("D"), Id(n.First), Id(n.Second))
            })
        ])]);

        foreach (var first in Merges)
        {
            if (await Write(_start, first) is not { } one) continue;
            foreach (var second in Merges)
            {
                // The three words are alike
                if (!"ABC".StartsWith(string.Concat((first + second).ToUpper().Where(char.IsLetter).Distinct()))) continue;
                foreach (var knowsTheFirst in new[] { true, false })
                {
                    if (await Write(knowsTheFirst ? await _start.With([one]) : _start, second) is not { } two) continue;
                    Step[] merges = [one, knowsTheFirst ? two : two with { Name = second + " unaware" }];
                    await Check(merges, 0, [], []);
                    for (var known = 0; known <= merges.Length; known++) await Delete(merges, known, [], []);
                }
            }
        }

        output.WriteLine($"{_count} histories");
        _count.Should().BeGreaterThan(20_000);
        _lost.Should().BeEmpty();
    }

    /// <summary>Deletes everything that somebody can delete who knows the first merges, and goes on from there</summary>
    /// <param name="meant">what that person knows to be deleted by now</param>
    private async Task Delete(Step[] merges, int known, Step[] deletes, HashSet<Guid> meant)
    {
        if (deletes.Length == MaxDeletes) return;
        var seen = await _start.With([.. merges[..known], .. deletes]);
        foreach (var name in All)
        {
            var id = Id(name);
            if (!await seen.IsLive(id)) continue;
            Guid[] merged = [.. await seen.MergedHere(id)];
            if (char.IsUpper(name[0])) foreach (var sense in await SensesOf(seen, id)) merged = [.. merged, .. await seen.MergedHere(sense)];
            IChange change = char.IsUpper(name[0])
                ? merged.Length > 0 ? new DeleteWithMergedChange<Entry>(id, merged) : new DeleteChange<Entry>(id)
                : merged.Length > 0 ? new DeleteWithMergedChange<Sense>(id, merged) : new DeleteChange<Sense>(id);
            Step[] nowDeleted = [.. deletes, new Step("delete " + name, change)];
            HashSet<Guid> nowMeant = [.. meant, .. await WithContents(seen, id)];
            foreach (var steps in Interleave(merges[known..], nowDeleted)) await Check([.. merges[..known], .. steps], known, nowDeleted, nowMeant);
            await Delete(merges, known, nowDeleted, nowMeant);
        }
    }

    private async Task Check(Step[] steps, int known, Step[] deletes, HashSet<Guid> meant)
    {
        _count++;
        var lost = await FindLost(await _start.With(steps), meant);
        if (lost.Length == 0 || await IsPutBackIntoADeletedWord(steps, known, deletes)) return;
        _lost.Add($"{string.Join(", ", lost)} after {string.Join(", ", steps.Select(s => s.Name))} by somebody who knew {known}");
    }

    /// <summary>
    /// Somebody took a merge back, and somebody else deletes the word where the meaning is again, without having seen that.
    /// It goes along, as a new one does that somebody adds to a word meanwhile
    /// </summary>
    private async Task<bool> IsPutBackIntoADeletedWord(Step[] steps, int known, Step[] deletes)
    {
        foreach (var (i, delete) in steps.Index().Where(s => deletes.Contains(s.Item) && s.Item.Changes is [IChange { EntityType: var type }] && type == typeof(Entry)))
        {
            var unseenUndo = steps[known..i].Any(s => s.Name[0] == '-');
            if (!unseenUndo) continue;
            var there = await SensesOf(await _start.With(steps[..i]), delete.Changes[0].EntityId);
            var seen = await SensesOf(await _start.With([.. steps[..known], .. steps[known..i].Where(deletes.Contains)]), delete.Changes[0].EntityId);
            if (there.Except(seen).Any()) return true;
        }
        return false;
    }

    private async Task<string[]> FindLost(Model end, HashSet<Guid> meant)
    {
        List<string> lost = [];
        var components = await end.Referencing<ComplexFormComponent>(Id("D"));
        var variants = await end.Referencing<Variant>(Id("D"));
        foreach (var word in Entries.Where(name => !meant.Contains(Id(name))))
        {
            var now = await end.Follow(Id(word));
            Expect(word, await end.IsLive(now));
            Expect("comment " + word, (await end.Get<CommentThread>(Id("comment " + word)))?.SubjectId == now);
            Expect("link to " + word, components.Any(c => c.ComponentEntryId == now));
        }
        foreach (var meaning in Senses)
        {
            List<Sense> withPicture = [];
            foreach (var id in Senses.Select(Id))
            {
                if (await end.Get<Sense>(id) is { DeletedAt: null } sense && sense.Pictures.Any(p => p.Id == Id("picture " + meaning))) withPicture.Add(sense);
            }
            Expect("second picture " + meaning, withPicture.Count < 2);
            Expect("picture " + meaning, withPicture.Count > 0 || meant.Contains(Id("picture " + meaning)));
            Expect("example " + meaning, meant.Contains(Id("example " + meaning))
                || (await end.Get<ExampleSentence>(Id("example " + meaning)) is { DeletedAt: null } example && await end.IsLive(example.SenseId)));
            if (meant.Contains(Id(meaning))) continue;
            var now = await end.Get<Sense>(await end.Follow(Id(meaning)));
            Expect("meaning " + meaning, now is { DeletedAt: null } && await end.IsLive(now.EntryId));
            Expect("comment " + meaning, (await end.Get<CommentThread>(Id("comment " + meaning)))?.SubjectId == now?.Id);
            Expect("link to " + meaning, variants.Any(v => v.MainSenseId == now?.Id && v.MainEntryId == now?.EntryId));
        }
        return [.. lost];

        void Expect(string what, bool isThere)
        {
            if (!isThere) lost.Add(what);
        }
    }

    /// <summary>What somebody who sees this writes. Null if they can't</summary>
    private async Task<Step?> Write(Model seen, string merge)
    {
        if (merge[0] == '-')
        {
            if (await seen.Get<IMergeable>(Id(merge[1..])) is not { Merged: { } merged } o) return null;
            if (o is Sense) return new(merge, new UndoMergeChange<Sense>(o.Id, merged.IntoId));
            List<IChange> changes = [new UndoMergeChange<Entry>(o.Id, merged.IntoId)];
            foreach (var id in Senses.Select(Id))
            {
                if (await seen.Get<Sense>(id) is { Merged: { } sense } && sense.CommitId == merged.CommitId) changes.Add(new UndoMergeChange<Sense>(id, sense.IntoId));
            }
            return new(merge, [.. changes]);
        }

        var (from, into) = (Id(merge[..1]), Id(merge[^1..]));
        if (!await seen.IsLive(from) || !await seen.IsLive(into)) return null;
        if (char.IsLower(merge[0])) return new(merge, new MergeChange<Sense>(from, into, included: [.. await seen.MergedHere(from), .. await seen.MergedHere(into)]));
        Dictionary<Guid, Guid> combine = [];
        if (merge.Contains(">>"))
        {
            if (await SensesOf(seen, into) is not [var target, ..]) return null;
            foreach (var sense in await SensesOf(seen, from)) combine[sense] = target;
            if (combine.Count == 0) return null;
        }
        List<Guid> included = [];
        foreach (var id in new[] { from, into }.Concat(combine.Keys).Concat(combine.Values.Distinct())) included.AddRange(await seen.MergedHere(id));
        return new(merge, EntryMerge.MergeEntries(from, into, combine, [.. included]));
    }

    private async Task<Guid[]> SensesOf(Model model, Guid entryId) =>
        [.. (await model.Referencing<Sense>(entryId)).Select(s => s.Id).OrderBy(id => _ids.First(n => n.Value == id).Key)];

    /// <summary>An entry or sense, and all that was in it or was merged into it</summary>
    private async Task<HashSet<Guid>> WithContents(Model model, Guid deletedId)
    {
        HashSet<Guid> all = [];
        await Add(deletedId);
        return all;

        async Task Add(Guid id)
        {
            if (!all.Add(id)) return;
            foreach (var merged in await model.MergedHere(id)) await Add(merged);
            foreach (var sense in await SensesOf(model, id)) await Add(sense);
            foreach (var example in await model.Referencing<ExampleSentence>(id)) all.Add(example.Id);
            if (await model.Get<IObjectWithId>(id) is Sense { Pictures: var pictures }) all.UnionWith(pictures.Select(p => p.Id));
        }
    }

    private static IEnumerable<T[]> Interleave<T>(T[] a, T[] b)
    {
        if (a.Length == 0 || b.Length == 0) return [[.. a, .. b]];
        return [.. Interleave(a[1..], b).Select(rest => (T[])[a[0], .. rest]), .. Interleave(a, b[1..]).Select(rest => (T[])[b[0], .. rest])];
    }

    private record Step(string Name, params IChange[] Changes);

    /// <summary>What a device that has some commits shows. Harmony replays them in memory, which it only does for itself, so that thousands of histories take seconds</summary>
    private class Model(HarmonyConfig config, object view, DateTimeOffset time)
    {
        /// <summary>A view of Harmony with nothing in it</summary>
        private class Nothing : DispatchProxy
        {
            protected override object? Invoke(MethodInfo? method, object?[]? args) => method!.ReturnType switch
            {
                var type when type == typeof(ValueTask<ObjectSnapshot?>) => ValueTask.FromResult<ObjectSnapshot?>(null),
                var type when type == typeof(IAsyncEnumerable<ObjectSnapshot>) => AsyncEnumerable.Empty<ObjectSnapshot>(),
                _ => Task.CompletedTask
            };
        }

        private const BindingFlags Any = BindingFlags.Static | BindingFlags.Instance | BindingFlags.NonPublic;
        private static readonly ConstructorInfo Open = typeof(ModelAtCommit).GetConstructors(Any).Single();
        private static readonly MethodInfo Replay = typeof(DataModel).Assembly.GetType("SIL.Harmony.SnapshotWorker", throwOnError: true)!.GetMethod("ReplayCommits", Any)!;
        private static readonly IComparer<Commit> Order = Comparer<Commit>.Create((a, b) => a.CompareKey.CompareTo(b.CompareKey));

        private readonly ModelAtCommit _model = (ModelAtCommit)Open.Invoke([null, view, null, config]);

        public static Model Empty(HarmonyConfig config) => new(config, DispatchProxy.Create(Replay.GetParameters()[0].ParameterType, typeof(Nothing)), DateTimeOffset.UnixEpoch);

        public async Task<Model> With(Step[] steps)
        {
            var commits = steps.Select((step, i) => SyncedCommit.Create(time.AddMinutes(i + 1), step.Changes)).ToArray();
            if (commits.Length == 0) return this;
            foreach (var change in commits.SelectMany(c => c.ChangeEntities)) change.AuthoredModelVersion = config.ModelVersionBuilder.Versions[^1].Number;
            var replay = (Task)Replay.Invoke(null, [view, new SortedSet<Commit>(commits, Order), config, NullLogger.Instance])!;
            await replay;
            return new Model(config, replay.GetType().GetProperty("Result")!.GetValue(replay)!, commits[^1].DateTime);
        }

        public async Task<T?> Get<T>(Guid id) where T : class => (await _model.GetSnapshot(id))?.Entity.DbObject as T;

        public async Task<bool> IsLive(Guid id) => await Get<IObjectWithId>(id) is { DeletedAt: null };

        /// <summary>Directly or through others</summary>
        public async Task<Guid[]> MergedHere(Guid id)
        {
            HashSet<Guid> all = [];
            await Add(id);
            return [.. all];

            async Task Add(Guid intoId)
            {
                foreach (var merged in (await Get<IMergeable>(intoId))?.MergedHere ?? []) if (all.Add(merged)) await Add(merged);
            }
        }

        public async Task<T[]> Referencing<T>(Guid id) => await _model.WhereReferences(id).Select(s => s.Entity.DbObject).OfType<T>().ToArrayAsync();

        public async Task<Guid> Follow(Guid id)
        {
            while (await Get<IMergeable>(id) is { DeletedAt: not null, Merged.IntoId: var into }) id = into;
            return id;
        }
    }
}
