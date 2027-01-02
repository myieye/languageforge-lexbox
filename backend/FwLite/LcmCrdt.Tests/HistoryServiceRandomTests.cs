using System.Diagnostics.CodeAnalysis;
using LcmCrdt.Changes;
using LcmCrdt.Changes.Entries;
using LcmCrdt.Utils;
using SIL.Harmony;
using SIL.Harmony.Changes;
using SIL.Harmony.Core;
using SystemTextJsonPatch;

namespace LcmCrdt.Tests;

/// <summary>Generated histories, compared with a history worked out in memory from the commits themselves.</summary>
public class HistoryServiceRandomTests : HistoryServiceActivityTestsBase
{
    private static readonly DateTimeOffset Start = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

    private readonly List<Guid> _entries = [];
    private readonly List<Guid> _senses = [];
    private readonly Dictionary<Guid, AddEntryComponentChange> _links = [];
    // A change can't be earlier than the objects it names
    private readonly Dictionary<Guid, int> _createdAt = [];
    private readonly List<Commit> _commits = [];

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public async Task HistoryAndActivity_MatchTheCommits(int seed)
    {
        var random = new Random(seed);
        for (var sync = 0; sync < 6; sync++)
        {
            var batch = Enumerable.Range(0, 15).Select(_ => NewCommit(random)).ToArray();
            _commits.AddRange(batch);
            await ((ISyncable)DataModel).AddRangeFromSync(batch);
        }
        if (seed % 2 == 0) await DataModel.RegenerateSnapshots();

        var ordered = _commits.OrderBy(c => c.HybridDateTime.DateTime).ThenBy(c => c.HybridDateTime.Counter).ThenBy(c => c.Id).ToArray();
        // A link to a sense follows it to another entry. The states in between aren't all stored, so its history only has to name the entries it has now
        Dictionary<Guid, (HashSet<Guid> Now, HashSet<Guid> Ever)> linkedEntries = [];
        foreach (var linkId in _links.Keys)
        {
            HashSet<Guid> ever = [];
            foreach (var commit in ordered.Where(c => c.ChangeEntities.Any(ce => ce.EntityId == linkId || ce.Change is MoveSenseToEntryChange)))
            {
                await using var model = await DataModel.OpenAtCommit(commit.Id);
                if (await model.Get<ComplexFormComponent>(linkId) is { } then) ever.UnionWith([then.ComplexFormEntryId, then.ComponentEntryId]);
            }
            var now = (await DataModel.GetLatest<ComplexFormComponent>(linkId))!;
            linkedEntries[linkId] = ([now.ComplexFormEntryId, now.ComponentEntryId], ever);
        }
        foreach (var id in _entries.Concat(_senses).Concat(_links.Keys))
        {
            var history = await Service.GetHistory(id);
            var links = history.Select(h => h.EntityId).Where(_links.ContainsKey).ToHashSet();
            _links.Keys.Where(l => linkedEntries[l].Now.Contains(id)).Except(links).Should().BeEmpty();
            links.Except([id]).Should().OnlyContain(l => linkedEntries[l].Ever.Contains(id));
            var expected =
                from commit in ordered
                from change in commit.ChangeEntities.OrderBy(c => c.Index)
                where change.EntityId == id || links.Contains(change.EntityId)
                select (commit.Id, change.Index, change.EntityId);
            history.Select(h => (h.CommitId, h.changeIndex, h.EntityId)).Should().Equal(expected);
            history.Should().OnlyContain(h => h.Entity == null || h.Entity.Id == h.EntityId);
            history.Should().OnlyContain(h => !_links.ContainsKey(h.EntityId) || h.Info.Entry!.Id == _links[h.EntityId].ComplexFormEntryId);
        }

        foreach (var (commitId, index) in _links.Values.Select(l => l.EntityId).SelectMany(id => ordered
                     .SelectMany(c => c.ChangeEntities).Where(c => c.EntityId == id).Select(c => (c.CommitId, c.Index))))
        {
            var context = await Service.LoadChangeContext(commitId, index);
            var link = _links[ordered.Single(c => c.Id == commitId).ChangeEntities.Single(c => c.Index == index).EntityId];
            context.AffectedEntries.Select(e => e.Id).Should().BeEquivalentTo(linkedEntries[link.EntityId].Now);
        }

        await CheckActivity(random, ordered);
    }

    private async Task CheckActivity(Random random, Commit[] ordered)
    {
        Dictionary<string, Type> types = new()
        {
            ["CreateEntryChange"] = typeof(CreateEntryChange),
            ["AddEntryComponentChange"] = typeof(AddEntryComponentChange),
            ["delete:ComplexFormComponent"] = typeof(DeleteChange<ComplexFormComponent>),
            ["jsonPatch:Sense"] = typeof(JsonPatchChange<Sense>),
        };
        foreach (var sort in Enum.GetValues<ActivitySort>())
        {
            var typeKeys = types.Keys.Where(_ => random.Next(2) == 0).Append("not a type any more").ToArray();
            string[]? authors = random.Next(2) == 0 ? null : ["a1", ActivityFilterKeys.UnknownAuthor];
            var query = new ActivityQuery(authors, typeKeys, sort);
            var expected = ordered.Where(c =>
                (authors is null || c.Metadata.AuthorId is null or "a1")
                && c.ChangeEntities.Any(ce => typeKeys.Any(k => types.GetValueOrDefault(k) == ce.Change.GetType())));
            expected = sort switch
            {
                ActivitySort.OldestFirst => expected,
                ActivitySort.NewestFirst => expected.Reverse(),
                ActivitySort.SyncedOldestFirst => expected.OrderBy(c => c.SyncDate() is null).ThenBy(c => c.SyncDate()),
                // Not synced yet counts as newest
                _ => expected.Reverse().OrderByDescending(c => c.SyncDate() is null).ThenByDescending(c => c.SyncDate()),
            };
            var pageSize = random.Next(1, 9);
            List<Guid> paged = [];
            for (var skip = 0; skip == paged.Count; skip += pageSize)
                paged.AddRange((await Service.ProjectActivity(skip, pageSize, query)).Select(a => a.CommitId));
            paged.Should().Equal(expected.Select(c => c.Id), "sorted by {0}, page size {1}", sort, pageSize);
        }
    }

    private Commit NewCommit(Random random)
    {
        var changes = new List<IChange>();
        var minute = random.Next(200);
        for (var i = random.Next(1, 5); i > 0; i--)
        {
            var change = NewChange(random);
            foreach (var id in NamedObjects(change))
                if (_createdAt.TryGetValue(id, out var created)) minute = Math.Max(minute, created + 1);
            changes.Add(change);
        }
        foreach (var change in changes) _createdAt.TryAdd(change.EntityId, minute);
        var commitId = Guid.NewGuid();
        var commit = new SyncedCommit(commitId, new HybridDateTime(Start.AddMinutes(minute), random.Next(2)))
        {
            ClientId = Guid.NewGuid(),
            Metadata = random.Next(3) is var author and > 0 ? new() { AuthorId = $"a{author}", AuthorName = $"A{author}" } : new(),
            ChangeEntities = [.. changes.Select((c, index) => new ChangeEntity<IChange> { Change = c, CommitId = commitId, EntityId = c.EntityId, Index = index })],
        };
        if (random.Next(3) > 0) commit.SetSyncDate(Start.AddDays(random.Next(5)));
        return commit;
    }

    private static Guid[] NamedObjects(IChange change) => change switch
    {
        CreateSenseChange c => [c.EntityId, c.EntryId],
        MoveSenseToEntryChange c => [c.EntityId, c.EntryId],
        AddEntryComponentChange c => [c.EntityId, c.ComplexFormEntryId, c.ComponentEntryId, c.ComponentSenseId ?? Guid.Empty],
        _ => [change.EntityId],
    };

    private IChange NewChange(Random random)
    {
        T Pick<T>(IEnumerable<T> from) => from.ElementAt(random.Next(from.Count()));

        switch (_entries.Count < 3 ? 0 : random.Next(12))
        {
            case 0 or 1:
                var entry = new Entry { Id = Guid.NewGuid(), LexemeForm = { ["en"] = $"word {_entries.Count}" } };
                _entries.Add(entry.Id);
                return new CreateEntryChange(entry);
            case 2:
                return new JsonPatchChange<Entry>(Pick(_entries), new JsonPatchDocument<Entry>().Replace(e => e.LexemeForm["en"], $"edit {random.Next()}"));
            case 3:
                return new DeleteChange<Entry>(Pick(_entries));
            case 4:
                var sense = new Sense { Id = Guid.NewGuid(), Gloss = { ["en"] = $"meaning {_senses.Count}" } };
                _senses.Add(sense.Id);
                return new CreateSenseChange(sense, Pick(_entries));
            case 5 when _senses.Count > 0:
                return new JsonPatchChange<Sense>(Pick(_senses), new JsonPatchDocument<Sense>().Replace(s => s.Gloss["en"], $"edit {random.Next()}"));
            case 6 when _senses.Count > 0:
                return new MoveSenseToEntryChange(Pick(_senses), Pick(_entries), 1);
            case 7 when _senses.Count > 0:
                return new DeleteChange<Sense>(Pick(_senses));
            case 8 when _links.Count > 0:
                return new DeleteChange<ComplexFormComponent>(Pick(_links.Keys));
            case 9 when _links.Count > 0:
                return new LcmCrdt.Changes.SetOrderChange<ComplexFormComponent>(Pick(_links.Keys), random.Next(9));
            default:
                var link = new AddEntryComponentChange(Guid.NewGuid(), 1, Pick(_entries), Pick(_entries),
                    _senses.Count > 0 && random.Next(2) == 0 ? Pick(_senses) : null);
                _links.Add(link.EntityId, link);
                return link;
        }
    }

    private class SyncedCommit : Commit
    {
        [SetsRequiredMembers]
        public SyncedCommit(Guid id, HybridDateTime hybridDateTime) : base(id, hybridDateTime)
        {
            HybridDateTime = hybridDateTime;
        }
    }
}
