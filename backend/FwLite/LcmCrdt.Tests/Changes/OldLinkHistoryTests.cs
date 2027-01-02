using LcmCrdt.Changes;
using LcmCrdt.Changes.Entries;
using LcmCrdt.Tests.Utils;
using MiniLcm.Validators;
using SIL.Harmony;
using SIL.Harmony.Changes;

namespace LcmCrdt.Tests.Changes;

/// <summary>
/// Histories written by apps from before links followed their sense. People went on working with what those apps showed,
/// so replaying them must keep every link that was live there.
/// </summary>
/// <remarks>
/// Set <c>OLD_LINK_HISTORY_SEEDS</c> to <c>first-last</c> for a long run. Six of the first 600 histories differ, each for one of two reasons.
/// A link is kept that the old app lost: it was added under an entry that its sense had already left, and that entry was deleted. That is better,
/// the sense is still there. Or another link is refused for closing a loop: somebody added a second link to a sense that had moved, the sense moved back,
/// and meanwhile a link was refused for closing a loop with the first one only. A replay has one link there, so it accepts that one, and then refuses the
/// link that the sync adds.
/// </remarks>
public class OldLinkHistoryTests(MiniLcmApiFixture fixture) : IClassFixture<MiniLcmApiFixture>
{
    private const int OldVersion = LcmCrdtKernel.LinksModelVersion - 1;
    private static readonly Dictionary<int, string> KnownDifferences = new()
    {
        [188] = KeepsOne, [328] = RefusesAnother, [395] = KeepsOne, [430] = KeepsOne, [525] = RefusesAnother, [549] = KeepsOne,
    };
    private const string KeepsOne = "keeps a link whose sense had left the deleted entry", RefusesAnother = "refuses another link for a loop";
    private DateTimeOffset _nextHistory = DateTimeOffset.UtcNow.AddYears(-1);

    [Fact]
    public async Task NoLiveLinkIsLostAndNoDeadOneComesBack()
    {
        var seeds = (Environment.GetEnvironmentVariable("OLD_LINK_HISTORY_SEEDS") ?? "1-60").Split('-').Select(int.Parse).ToArray();
        var live = 0;
        var differences = new List<string>();
        for (var seed = seeds[0]; seed <= seeds[^1]; seed++)
        {
            var random = new Random(seed);
            var oldApp = new OldApp([.. Enumerable.Range(0, 5).Select(_ => Guid.NewGuid())], [.. Enumerable.Range(0, 5).Select(_ => Guid.NewGuid())]);
            while (oldApp.History.Count < 60) oldApp.DoSomething(random);

            await Receive(oldApp.History);

            var links = (await fixture.Api.GetEntriesByIds(oldApp.Entries)).SelectMany(e => e.Components)
                .Select(c => (c.ComplexFormEntryId, c.ComponentSenseId ?? c.ComponentEntryId)).ToArray();
            links.Should().OnlyHaveUniqueItems();
            var (lost, broughtBack) = (oldApp.LiveLinks.Except(links).ToArray(), links.Except(oldApp.LiveLinks).ToArray());
            if (lost.Length + broughtBack.Length > 0)
            {
                var keeps = lost.Length == 0 && broughtBack.All(oldApp.LostWithAnEntryThatTheSenseHadLeft.Contains);
                var refuses = lost.Length > 0 && broughtBack.Length > 0 && broughtBack.All(oldApp.RefusedForALoop.Contains)
                    && await lost.ToAsyncEnumerable().AllAsync(async (link, _) => await oldApp.WouldCloseALoop(link, links));
                differences.Add($"{seed} {(keeps ? KeepsOne : refuses ? RefusesAnother : $"loses {lost.Length} links and brings back {broughtBack.Length}, which would be added to FieldWorks")}");
            }
            live += oldApp.LiveLinks.Length;
        }
        differences.Should().Equal(KnownDifferences.Where(known => known.Key >= seeds[0] && known.Key <= seeds[^1]).Select(known => $"{known.Key} {known.Value}"));
        live.Should().BeGreaterThan(seeds[^1] - seeds[0], "otherwise nothing was tested");
    }

    /// <summary>The old app sees the first link under the entry that the sense has left, so there is no loop yet</summary>
    [Fact]
    public async Task ALinkThatWouldOnlyCloseALoopWithALinkThatFollowed_IsKept()
    {
        Guid a = Guid.NewGuid(), b = Guid.NewGuid(), c = Guid.NewGuid(), sense = Guid.NewGuid();
        await Receive(
        [
            OldApp.CreateEntry(a), OldApp.CreateEntry(b), OldApp.CreateEntry(c),
            new CreateSenseChange(new Sense { Id = sense }, b),
            new AddEntryComponentChange(Guid.NewGuid(), 1, a, b, sense),
            new MoveSenseToEntryChange(sense, c, 1),
            new AddEntryComponentChange(Guid.NewGuid(), 1, c, a),
        ]);

        (await fixture.Api.GetEntry(a))!.Components.Should().ContainSingle().Which.ComponentEntryId.Should().Be(c);
        (await fixture.Api.GetEntry(c))!.Components.Should().ContainSingle().Which.ComponentEntryId.Should().Be(a);
    }

    /// <summary>The old app dropped it. Now it has nothing to do with the entry it names, but it must not come alive and go to FieldWorks</summary>
    [Fact]
    public async Task ALinkThatNamesADeletedEntry_StaysDeadWhenItsSenseLivesElsewhere()
    {
        Guid a = Guid.NewGuid(), b = Guid.NewGuid(), c = Guid.NewGuid(), sense = Guid.NewGuid();
        await Receive(
        [
            OldApp.CreateEntry(a), OldApp.CreateEntry(b), OldApp.CreateEntry(c),
            new CreateSenseChange(new Sense { Id = sense }, b),
            new MoveSenseToEntryChange(sense, c, 1),
            new DeleteChange<Entry>(b),
            new AddEntryComponentChange(Guid.NewGuid(), 1, a, b, sense),
        ]);

        (await fixture.Api.GetEntry(a))!.Components.Should().BeEmpty();
        (await fixture.Api.GetEntry(c))!.Senses.Should().ContainSingle();
    }

    private async Task Receive(IEnumerable<IChange> history)
    {
        // After the history before it, which would be replayed otherwise
        var time = _nextHistory;
        var commits = history.Select((change, i) =>
        {
            var commit = SyncedCommit.Create(time.AddMinutes(i), change);
            commit.ChangeEntities.Single().AuthoredModelVersion = OldVersion;
            return commit;
        }).ToArray();
        _nextHistory = time.AddMinutes(commits.Length);
        await ((ISyncable)fixture.DataModel).AddRangeFromSync(commits);
    }

    /// <summary>What an app at model version 3 does with links, reduced to their ends. It writes the history as it goes</summary>
    private sealed class OldApp
    {
        private sealed record Link(Guid Id, Guid ComplexForm, Guid Entry, Guid? Sense);

        private readonly Dictionary<Guid, Guid> _senses = [];
        private readonly HashSet<Guid> _entries;
        private readonly List<Link> _links = [];

        public HashSet<(Guid, Guid)> LostWithAnEntryThatTheSenseHadLeft { get; } = [];
        public HashSet<(Guid, Guid)> RefusedForALoop { get; } = [];
        public List<IChange> History { get; }
        public Guid[] Entries { get; }
        /// <summary>Not those to a sense of the complex form itself: FieldWorks refuses them, and the next sync deletes them</summary>
        public (Guid, Guid)[] LiveLinks => [.. _links.Where(l => l.Sense is null || _senses[l.Sense.Value] != l.ComplexForm).Select(l => (l.ComplexForm, l.Sense ?? l.Entry)).Distinct()];

        public OldApp(Guid[] entries, Guid[] senses)
        {
            Entries = entries;
            _entries = [.. entries];
            History = [.. entries.Select(CreateEntry)];
            for (var i = 0; i < senses.Length; i++)
            {
                _senses.Add(senses[i], entries[i]);
                History.Add(new CreateSenseChange(new Sense { Id = senses[i] }, entries[i]));
            }
        }

        public static IChange CreateEntry(Guid id) => new CreateEntryChange(new Entry { Id = id, LexemeForm = { ["en"] = "word" } });

        public void DoSomething(Random random)
        {
            switch (random.Next(20))
            {
                case < 4 when _senses.Count > 0:
                    var sense = Pick(_senses.Keys);
                    var target = Pick(_entries);
                    History.Add(new MoveSenseToEntryChange(sense, target, 1));
                    _senses[sense] = target;
                    // not every move is synced with FieldWorks before the next edit
                    if (random.Next(2) == 0) SyncWithFieldWorks();
                    break;
                case < 6:
                    SyncWithFieldWorks();
                    break;
                case 6 or 7 when _links.Count > 0:
                    var deleted = Pick(_links);
                    // both rows are the same link for whoever deletes it
                    foreach (var link in _links.Where(l => l.ComplexForm == deleted.ComplexForm && l.Sense == deleted.Sense && (l.Sense is not null || l.Entry == deleted.Entry)).ToArray()) Delete(link);
                    break;
                case 8 when _entries.Count > 3 && random.Next(3) == 0:
                    DeleteEntry(Pick(_entries));
                    break;
                case < 13 when _senses.Count > 0:
                    var linked = Pick(_senses.Keys);
                    // now and then by someone who didn't know that the sense moved
                    Add(Pick(_entries), random.Next(6) == 0 ? Pick(_entries) : _senses[linked], linked);
                    break;
                default:
                    Add(Pick(_entries), Pick(_entries), null);
                    break;
            }

            T Pick<T>(IEnumerable<T> items) => items.ElementAt(random.Next(items.Count()));

            // FieldWorks has each link under its sense's entry. The sync adds that one and deletes the one with the old entry
            void SyncWithFieldWorks()
            {
                foreach (var stale in _links.Where(l => l.Sense is { } s && _senses[s] != l.Entry).ToArray())
                {
                    if (random.Next(2) == 0)
                    {
                        Add(stale.ComplexForm, _senses[stale.Sense!.Value], stale.Sense);
                        Delete(stale);
                    }
                    else
                    {
                        Delete(stale);
                        Add(stale.ComplexForm, _senses[stale.Sense!.Value], stale.Sense);
                    }
                }
            }
        }

        private void Add(Guid complexForm, Guid entry, Guid? sense)
        {
            var id = Guid.NewGuid();
            History.Add(new AddEntryComponentChange(id, 1, complexForm, entry, sense));
            if (_links.Any(l => (l.ComplexForm, l.Entry, l.Sense) == (complexForm, entry, sense))) return;
            if (LinkGraph.WouldCreateLoop(new(complexForm, entry, sense is not null),
                    from => _links.Where(l => l.ComplexForm == from).Select(l => new LinkGraph.Link(from, l.Entry, l.Sense is not null)).ToAsyncEnumerable(),
                    throughSenses: true).AsTask().Result)
            {
                RefusedForALoop.Add((complexForm, sense ?? entry));
                return;
            }
            _links.Add(new Link(id, complexForm, entry, sense));
        }

        public ValueTask<bool> WouldCloseALoop((Guid ComplexForm, Guid Component) link, (Guid ComplexForm, Guid Component)[] others)
        {
            return LinkGraph.WouldCreateLoop(Of(link), from => others.Where(l => l.ComplexForm == from).Select(Of).ToAsyncEnumerable(), throughSenses: true);

            LinkGraph.Link Of((Guid ComplexForm, Guid Component) l) => new(l.ComplexForm, _senses.GetValueOrDefault(l.Component, l.Component), _senses.ContainsKey(l.Component));
        }

        private void Delete(Link link)
        {
            History.Add(new DeleteChange<ComplexFormComponent>(link.Id));
            _links.Remove(link);
        }

        private void DeleteEntry(Guid entry)
        {
            History.Add(new DeleteChange<Entry>(entry));
            _entries.Remove(entry);
            foreach (var sense in _senses.Where(s => s.Value == entry).Select(s => s.Key).ToArray()) _senses.Remove(sense);
            LostWithAnEntryThatTheSenseHadLeft.UnionWith(_links.Where(l => l.Entry == entry && l.Sense is { } s && _senses.ContainsKey(s)).Select(l => (l.ComplexForm, l.Sense!.Value)));
            _links.RemoveAll(l => l.ComplexForm == entry || l.Entry == entry || (l.Sense is { } s && !_senses.ContainsKey(s)));
        }
    }
}
