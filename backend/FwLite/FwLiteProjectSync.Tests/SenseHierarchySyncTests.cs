using FwDataMiniLcmBridge.Api;
using FwLiteProjectSync.Tests.Fixtures;
using LcmCrdt;
using LexCore.Sync;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using MiniLcm;
using MiniLcm.Models;
using MiniLcm.SyncHelpers;
using SIL.Harmony;
using SIL.Harmony.Changes;
using SIL.LCModel;
using SIL.LCModel.Infrastructure;
using Xunit.Abstractions;

namespace FwLiteProjectSync.Tests;

/// <summary>Experiment: the sync of senses that store their parent. Trees are written like 1(2(3)) 4.</summary>
public class SenseHierarchySyncTests(ITestOutputHelper output) : IAsyncLifetime
{
    private readonly SyncFixture _fixture = new();
    private FwDataMiniLcmApi FwDataApi => _fixture.FwDataApi;
    private CrdtMiniLcmApi CrdtApi => _fixture.CrdtApi;
    private static readonly BetweenPosition Last = new(null, null);

    public Task InitializeAsync() => _fixture.InitializeAsync();
    public Task DisposeAsync() => _fixture.DisposeAsync();

    // a sense inside itself makes liblcm loop forever without ever awaiting, so xunit's own timeout wouldn't fire
    private Task<SyncResult> Sync(ProjectSnapshot snapshot) =>
        Task.Run(() => _fixture.SyncService.Sync(CrdtApi, FwDataApi, snapshot)).WaitAsync(TimeSpan.FromMinutes(3));

    private async Task<ProjectSnapshot> SyncOnce(ProjectSnapshot snapshot, string because = "")
    {
        await Sync(snapshot);
        snapshot = await _fixture.RegenerateAndGetSnapshot();
        (await Sync(snapshot)).Should().Be(new SyncResult(0, 0), $"a second sync has nothing to do {because}");
        return snapshot;
    }

    private async Task<ProjectSnapshot> Import()
    {
        await _fixture.SyncService.Import(CrdtApi, FwDataApi);
        return await _fixture.RegenerateAndGetSnapshot();
    }

    #region single cases
    private async Task<(Guid Entry, Dictionary<string, Guid> Ids)> CreateTree(params (string Name, string? Parent)[] senses)
    {
        var ids = senses.ToDictionary(s => s.Name, _ => Guid.NewGuid());
        var entry = await FwDataApi.CreateEntry(new Entry
        {
            LexemeForm = { { "en", "word" } },
            Senses = [.. senses.Select(s => new Sense { Id = ids[s.Name], ParentSenseId = s.Parent is null ? null : ids[s.Parent], Gloss = { { "en", s.Name } } })]
        });
        return (entry.Id, ids);
    }

    private async Task ShouldBeOnBothSides(Guid entry, string expected)
    {
        Show(await CrdtApi.GetEntry(entry)).Should().Be(expected, "CRDT");
        ShowFieldWorks(entry).Should().Be(expected, "FieldWorks");
    }

    [Fact]
    [Trait("Category", "Integration")]
    public async Task ParentAndChildSwappedInFieldWorks()
    {
        var (entry, ids) = await CreateTree(("1", null), ("2", "1"), ("3", "2"), ("4", null));
        var snapshot = await Import();
        await ShouldBeOnBothSides(entry, "1(2(3)) 4");

        await FwDataApi.SubmitMoveSenseInTree(entry, ids["2"], null, new(ids["1"], ids["4"]));
        await FwDataApi.SubmitMoveSenseInTree(entry, ids["1"], ids["2"], Last);
        await SyncOnce(snapshot);

        await ShouldBeOnBothSides(entry, "2(3 1) 4");
    }

    [Fact]
    [Trait("Category", "Integration")]
    public async Task ParentAndChildSwappedInFwLite()
    {
        var (entry, ids) = await CreateTree(("1", null), ("2", "1"), ("3", "2"), ("4", null));
        var snapshot = await Import();

        await CrdtApi.SubmitMoveSenseInTree(entry, ids["2"], null, new(ids["1"], ids["4"]));
        await CrdtApi.SubmitMoveSenseInTree(entry, ids["1"], ids["2"], Last);
        await SyncOnce(snapshot);

        await ShouldBeOnBothSides(entry, "2(3 1) 4");
    }

    /// <summary>The case that #118 handles in the bridge.</summary>
    [Fact]
    [Trait("Category", "Integration")]
    public async Task ParentDeletedInFwLite_KeepsItsSubsenses()
    {
        var (entry, ids) = await CreateTree(("1", null), ("2", "1"), ("3", "2"), ("4", null));
        var snapshot = await Import();
        await CrdtApi.DeleteSense(entry, ids["2"]);
        snapshot = await SyncOnce(snapshot);
        await ShouldBeOnBothSides(entry, "1(3) 4");

        await OldDelete(ids["1"]);
        await SyncOnce(snapshot);
        await ShouldBeOnBothSides(entry, "3 4");
    }

    [Fact]
    [Trait("Category", "Integration")]
    public async Task ParentDeletedInFieldWorks_KeepsWhatFwLiteAddedBelowIt()
    {
        var (entry, ids) = await CreateTree(("1", null), ("2", "1"), ("3", "2"), ("4", null));
        var snapshot = await Import();
        await CrdtApi.SubmitCreateSenseInTree(entry, new Sense { ParentSenseId = ids["2"], Gloss = { { "en", "5" } } });
        await FwDataApi.DeleteSense(entry, ids["2"]);
        await SyncOnce(snapshot);
        await ShouldBeOnBothSides(entry, "1(5) 4");
    }

    /// <summary>FieldWorks only reordered: that must not undo the nesting, or the move to another entry, made in FW Lite.</summary>
    [Theory]
    [Trait("Category", "Integration")]
    [InlineData(false, "1(4) 5", "")]
    [InlineData(true, "1 5", "4")]
    public async Task ReorderedInFieldWorks_MovedInFwLite(bool toOtherEntry, string expected, string expectedOther)
    {
        var (entry, ids) = await CreateTree(("1", null), ("4", null), ("5", null));
        var (other, _) = await CreateTree();
        var snapshot = await Import();
        await FwDataApi.SubmitMoveSenseInTree(entry, ids["4"], null, new(null, ids["1"]));
        if (toOtherEntry) await CrdtApi.SubmitMoveSenseInTree(other, ids["4"], null, Last);
        else await CrdtApi.SubmitMoveSenseInTree(entry, ids["4"], ids["1"], Last);
        await SyncOnce(snapshot);
        await ShouldBeOnBothSides(entry, expected);
        await ShouldBeOnBothSides(other, expectedOther);
    }

    /// <summary>A new entry takes over a sense that has a new subsense, and the old app's flat move leaves the subsenses behind (#189).</summary>
    [Theory]
    [Trait("Category", "Integration")]
    [InlineData(false, "4", "9(1(2(3) 5))")]
    [InlineData(true, "2(3) 4", "9 1(5)")]
    public async Task NewEntryTakesOverASense(bool oldApp, string expectedOld, string expectedNew)
    {
        var (entry, ids) = await CreateTree(("1", null), ("2", "1"), ("3", "2"), ("4", null));
        var snapshot = await Import();
        var top = Guid.NewGuid();
        var created = await CrdtApi.CreateEntry(new Entry { LexemeForm = { { "en", "new" } }, Senses = [new Sense { Id = top, Gloss = { { "en", "9" } } }] });
        if (oldApp) await CrdtApi.MoveSense(created.Id, ids["1"], new(top, null), MoveKind.Reparent);
        else await CrdtApi.SubmitMoveSenseInTree(created.Id, ids["1"], top, Last);
        await CrdtApi.SubmitCreateSenseInTree(created.Id, new Sense { ParentSenseId = ids["1"], Gloss = { { "en", "5" } } });

        await SyncOnce(snapshot);

        await ShouldBeOnBothSides(entry, expectedOld);
        await ShouldBeOnBothSides(created.Id, expectedNew);
    }

    /// <summary>The deleted subsense goes along in FieldWorks, so it isn't where FW Lite deleted it.</summary>
    [Fact]
    [Trait("Category", "Integration")]
    public async Task ParentMovedToAnotherEntry_SubsenseDeleted()
    {
        var (entry, ids) = await CreateTree(("1", null), ("2", "1"), ("3", "2"), ("4", null));
        var (other, _) = await CreateTree();
        var snapshot = await Import();
        await CrdtApi.DeleteSense(entry, ids["2"]);
        await CrdtApi.SubmitMoveSenseInTree(other, ids["1"], null, Last);
        await SyncOnce(snapshot);
        await ShouldBeOnBothSides(entry, "4");
        await ShouldBeOnBothSides(other, "1(3)");
    }

    [Fact]
    [Trait("Category", "Integration")]
    public async Task OldAppDragsASubsenseAway_TheSyncTidiesTheOrders()
    {
        var (entry, ids) = await CreateTree(("1", null), ("2", "1"), ("3", "1"), ("4", null));
        var snapshot = await Import();
        await CrdtApi.MoveSense(entry, ids["2"], new(ids["4"], null));
        await SyncOnce(snapshot);
        await ShouldBeOnBothSides(entry, "1(3 2) 4");
        await using var db = await _fixture.Services.GetRequiredService<IDbContextFactory<LcmCrdtDbContext>>().CreateDbContextAsync();
        (await db.Senses.Where(s => s.EntryId == entry).OrderBy(s => s.Order).ToListAsync()).Select(s => s.Gloss["en"]).Should().Equal("1", "3", "2", "4");
    }
    #endregion

    /// <summary>A project from before: neither the stored senses nor the last snapshot have parents.</summary>
    [Theory]
    [Trait("Category", "Integration")]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ProjectWithoutParents_FillsItselfWithoutWritingToFieldWorks(bool withFwLiteEdit)
    {
        var random = new Random(1);
        var entries = Enumerable.Range(0, 60).Select(_ => CreateRandomTree(random)).ToArray();
        var snapshot = await Import();
        await using (var db = await _fixture.Services.GetRequiredService<IDbContextFactory<LcmCrdtDbContext>>().CreateDbContextAsync())
        {
            var nested = await db.Senses.Where(s => s.ParentSenseId != null).Select(s => s.Id).ToListAsync();
            await AddOldChanges(nested.Select(id => new LcmCrdt.Changes.SetParentChange<Sense>(id, null)));
        }
        foreach (var sense in snapshot.Entries.SelectMany(e => e.Senses)) sense.ParentSenseId = null;
        if (withFwLiteEdit)
        {
            var first = (await CrdtApi.GetEntry(entries[0]))!;
            await CrdtApi.CreateSense(first.Id, new Sense { Gloss = { { "en", "new" } } }, new(first.Senses[0].Id, first.Senses.ElementAtOrDefault(1)?.Id));
        }
        var before = entries.ToDictionary(id => id, id => ShowFieldWorks(id, ids: true));
        var commitsBefore = await ChangeTypes();
        var nestedCount = entries.Sum(id => FwDataApi.EntriesRepository.GetObject(id).AllSenses.Count(s => s.Owner is ILexSense));

        var result = await Sync(snapshot);

        result.FwdataChanges.Should().Be(withFwLiteEdit ? 1 : 0);
        var written = (await ChangeTypes()).Skip(commitsBefore.Count).ToArray();
        written.Where(c => c is LcmCrdt.Changes.SetParentChange<Sense>).Should().HaveCount(nestedCount);
        if (!withFwLiteEdit) written.Should().HaveCount(nestedCount, "one change for each nested sense and nothing else");
        output.WriteLine($"{nestedCount} nested senses, {written.Length} changes written");
        foreach (var id in withFwLiteEdit ? entries[1..] : entries)
        {
            ShowFieldWorks(id, ids: true).Should().Be(before[id]);
            Show(await CrdtApi.GetEntry(id), ids: true).Should().Be(before[id]);
        }
        (await Sync(await _fixture.RegenerateAndGetSnapshot())).Should().Be(new SyncResult(0, 0));
    }

    private async Task<List<IChange>> ChangeTypes()
    {
        await using var db = await _fixture.Services.GetRequiredService<IDbContextFactory<LcmCrdtDbContext>>().CreateDbContextAsync();
        var commits = await db.Set<Commit>().Include(c => c.ChangeEntities).AsNoTracking().ToListAsync();
        return [.. commits.OrderBy(c => c.HybridDateTime.DateTime).ThenBy(c => c.HybridDateTime.Counter).ThenBy(c => c.Id)
            .SelectMany(c => c.ChangeEntities.OrderBy(e => e.Index)).Select(c => c.Change)];
    }

    #region random
    /// <summary>Pairs of entries, edited in FieldWorks, in FW Lite, by an old app (flat list only), or on several sides at once.</summary>
    [Theory]
    [Trait("Category", "Integration")]
    [InlineData(1)]
    [InlineData(2)]
    public async Task RandomEditsOnBothSides_AreTheSameTreeAfterEachSync(int seed)
    {
        // e.g. HIERARCHY_PAIRS=300 HIERARCHY_SEED=10 for a longer run
        var pairs = int.TryParse(Environment.GetEnvironmentVariable("HIERARCHY_PAIRS"), out var more) ? more : 40;
        if (int.TryParse(Environment.GetEnvironmentVariable("HIERARCHY_SEED"), out var offset)) seed += offset;
        const int rounds = 4;
        var random = new Random(seed);
        var entries = Enumerable.Range(0, pairs).Select(_ => new[] { CreateRandomTree(random), CreateRandomTree(random) }).ToArray();
        var snapshot = await Import();
        int onlyFieldWorks = 0, onlyFwLite = 0, both = 0, edits = 0;
        for (var round = 0; round < rounds; round++)
        {
            var expected = new Dictionary<Guid, string>();
            var deleted = new HashSet<Guid>();
            var senses = AllSensesInFieldWorks();
            foreach (var pair in entries)
            {
                // an entry that is gone gets a successor, in FW Lite
                for (var i = 0; i < pair.Length; i++)
                {
                    if (FwDataApi.EntriesRepository.TryGetObject(pair[i], out _)) continue;
                    pair[i] = (await CrdtApi.CreateEntry(new Entry { LexemeForm = { { "en", "again" } } })).Id;
                }
                var side = random.Next(5);
                var (fieldWorks, fwLite) = (side is 0 or 1 or 2, side is not 0);
                if (fieldWorks && fwLite) both++; else if (fieldWorks) onlyFieldWorks++; else onlyFwLite++;
                for (var i = random.Next(1, 4); fieldWorks && i > 0; i--, edits++) EditFieldWorks(random, pair, deleted, senses);
                var oldApp = random.Next(3) == 0;
                for (var i = random.Next(1, 4); fwLite && i > 0; i--, edits++) await EditFwLite(random, pair, deleted, senses, oldApp);
                if (fieldWorks && fwLite) continue;
                // nobody else edited these: the result is exactly what this side has
                foreach (var id in pair)
                {
                    if (!fwLite && FwDataApi.EntriesRepository.TryGetObject(id, out _)) expected[id] = ShowFieldWorks(id, ids: true);
                    else if (fwLite && await CrdtApi.GetEntry(id) is { } entry) expected[id] = Show(entry, ids: true);
                }
            }

            snapshot = await SyncOnce(snapshot, $"(round {round})");

            var after = AllSensesInFieldWorks();
            foreach (var pair in entries)
            {
                foreach (var id in pair)
                {
                    var crdtEntry = await CrdtApi.GetEntry(id);
                    if (crdtEntry is null)
                    {
                        FwDataApi.EntriesRepository.TryGetObject(id, out _).Should().BeFalse();
                        continue;
                    }
                    var inFieldWorks = ShowFieldWorks(id, ids: true);
                    Show(crdtEntry, ids: true).Should().Be(inFieldWorks, $"round {round}");
                    if (expected.TryGetValue(id, out var e)) inFieldWorks.Should().Be(e, $"round {round}, only edited on one side");
                }
            }
            senses.Except(deleted).Except(after).Should().BeEmpty($"no sense is lost in round {round}");
        }
        output.WriteLine($"{pairs} pairs of entries, {rounds} rounds, {edits} edits. Edited only in FieldWorks {onlyFieldWorks}, only in FW Lite {onlyFwLite}, in both {both}.");

        HashSet<Guid> AllSensesInFieldWorks() => [.. entries.SelectMany(p => p).Where(id => FwDataApi.EntriesRepository.TryGetObject(id, out _))
            .SelectMany(id => FwDataApi.EntriesRepository.GetObject(id).AllSenses).Select(s => s.Guid)];
    }

    private async Task EditFwLite(Random random, Guid[] pair, HashSet<Guid> deleted, HashSet<Guid> known, bool oldApp)
    {
        var trees = new List<(Guid Id, List<Sense> Senses)>();
        foreach (var id in pair) if (await CrdtApi.GetEntry(id) is { } e) trees.Add((id, e.Senses));
        if (trees.Count == 0) return;
        var target = trees[random.Next(trees.Count)];
        var all = trees.SelectMany(t => t.Senses.Select(s => (Entry: t.Id, Sense: s))).ToArray();
        var edit = all.Length == 0 ? 0 : random.Next(10);
        var (entry, sense) = all.Length == 0 ? default : all[random.Next(all.Length)];
        if (edit == 9)
        {
            if (oldApp) await OldDelete(sense.Id);
            else await CrdtApi.DeleteSense(entry, sense.Id);
            deleted.Add(sense.Id);
            return;
        }
        if (edit == 8)
        {
            await CrdtApi.UpdateSense(entry, sense.Id, new UpdateObjectInput<Sense>().Set(s => s.Gloss["en"], $"edited {random.Next()}"));
            return;
        }
        var isNew = edit < 3;
        if (oldApp)
        {
            var place = Position(random, [.. target.Senses.Where(s => isNew || s.Id != sense.Id)]);
            if (isNew) await CrdtApi.CreateSense(target.Id, new Sense { Gloss = { { "en", "old new" } } }, place);
            else await CrdtApi.MoveSense(target.Id, sense.Id, place, entry == target.Id ? MoveKind.Reorder : MoveKind.Reparent);
            return;
        }
        var below = isNew ? [] : Below(trees.Single(t => t.Id == entry).Senses, sense.Id).ToHashSet();
        Guid?[] parents = [null, null, .. target.Senses.Select(s => (Guid?)s.Id).Where(id => !below.Contains(id!.Value))];
        var parent = parents[random.Next(parents.Length)];
        var siblings = Position(random, [.. target.Senses.Where(s => s.ParentSenseId == parent && (isNew || s.Id != sense.Id))]);
        if (isNew) await CrdtApi.SubmitCreateSenseInTree(target.Id, new Sense { ParentSenseId = parent, Gloss = { { "en", "new" } } }, siblings);
        else await CrdtApi.SubmitMoveSenseInTree(target.Id, sense.Id, parent, siblings);
    }

    private static IEnumerable<Guid> Below(List<Sense> senses, Guid id) =>
        senses.Where(s => s.ParentSenseId == id).SelectMany(s => Below(senses, s.Id)).Prepend(id);

    private static BetweenPosition Position(Random random, List<Sense> senses)
    {
        var index = random.Next(senses.Count + 1);
        return new BetweenPosition(senses.ElementAtOrDefault(index - 1)?.Id, senses.ElementAtOrDefault(index)?.Id);
    }

    private void EditFieldWorks(Random random, Guid[] pair, HashSet<Guid> deleted, HashSet<Guid> known)
    {
        var entries = pair.Where(id => FwDataApi.EntriesRepository.TryGetObject(id, out _)).Select(FwDataApi.EntriesRepository.GetObject).ToArray();
        if (entries.Length == 0) return;
        var senses = entries.SelectMany(e => e.AllSenses).ToArray();
        var edit = senses.Length == 0 ? 0 : random.Next(10);
        var sense = senses.Length == 0 ? null : senses[random.Next(senses.Length)];
        UndoableUnitOfWorkHelper.DoUsingNewOrCurrentUOW("Edit", "Undo edit", FwDataApi.Cache.ServiceLocator.ActionHandler, () =>
        {
            if (edit == 9)
            {
                // FieldWorks deletes the subsenses too
                deleted.UnionWith(sense!.AllSenses.Select(s => s.Guid));
                sense.Delete();
                return;
            }
            ILcmOwningSequence<ILexSense>[] places = [.. entries.Select(e => e.SensesOS), .. senses.Except(edit < 3 ? [] : sense!.AllSenses).Select(s => s.SensesOS)];
            var place = places[random.Next(places.Length)];
            var moved = edit < 3 ? FwDataApi.Cache.ServiceLocator.GetInstance<ILexSenseFactory>().Create(Guid.NewGuid()) : sense!;
            place.Insert(random.Next(place.Count + 1), moved);
        });
    }

    private Guid CreateRandomTree(Random random)
    {
        var entryId = FwDataApi.CreateEntry(new Entry { LexemeForm = { { "en", $"word {random.Next()}" } } }).GetAwaiter().GetResult().Id;
        UndoableUnitOfWorkHelper.DoUsingNewOrCurrentUOW("Create senses", "Remove senses", FwDataApi.Cache.ServiceLocator.ActionHandler, () =>
        {
            var entry = FwDataApi.EntriesRepository.GetObject(entryId);
            for (var i = random.Next(1, 7); i > 0; i--)
            {
                var all = entry.AllSenses;
                var owner = all.Count == 0 || random.Next(5) < 2 ? entry.SensesOS : all[random.Next(all.Count)].SensesOS;
                owner.Insert(random.Next(owner.Count + 1), FwDataApi.Cache.ServiceLocator.GetInstance<ILexSenseFactory>().Create(Guid.NewGuid()));
            }
        });
        return entryId;
    }
    #endregion

    /// <summary>Prints size and speed for 10,000 senses. Doesn't assert numbers.</summary>
    [Theory]
    [Trait("Category", "Integration")]
    [InlineData("flat")]
    [InlineData("half nested")]
    [InlineData("half nested, filled later")]
    [InlineData("half nested, filled 100 in a commit later")]
    public async Task MeasureSizeAndSpeed(string kind)
    {
        const int entryCount = 2500;
        var random = new Random(1);
        for (var i = 0; i < entryCount; i++)
        {
            var senses = Enumerable.Range(0, 4).Select(n => new Sense
            {
                Id = Guid.NewGuid(), Gloss = { { "en", $"gloss {random.Next()}" } }, Definition = { { "en", new RichString($"some definition {random.Next()}", "en") } }
            }).ToList();
            if (kind != "flat")
            {
                senses[1].ParentSenseId = senses[0].Id;
                senses[2].ParentSenseId = senses[random.Next(2)].Id;
            }
            await FwDataApi.CreateEntry(new Entry { LexemeForm = { { "en", $"word {random.Next()}" } }, Senses = senses });
        }
        var fill = kind.EndsWith("later");
        var batched = kind.Contains("100");
        ProjectSnapshot snapshot;
        if (fill)
        {
            snapshot = await Import();
            await using (var db = await _fixture.Services.GetRequiredService<IDbContextFactory<LcmCrdtDbContext>>().CreateDbContextAsync())
            {
                await AddOldChanges((await db.Senses.Where(s => s.ParentSenseId != null).Select(s => s.Id).ToListAsync()).Select(id => new LcmCrdt.Changes.SetParentChange<Sense>(id, null)));
            }
            foreach (var sense in snapshot.Entries.SelectMany(e => e.Senses)) sense.ParentSenseId = null;
            var before = await Size();
            var parents = (await FwDataApi.GetAllEntries().ToArrayAsync()).SelectMany(e => e.Senses).Where(s => s.ParentSenseId is not null)
                .Select(s => new LcmCrdt.Changes.SetParentChange<Sense>(s.Id, s.ParentSenseId)).ToArray();
            await Time("fill the parents", () => batched ? AddOldChanges(parents) : Sync(snapshot));
            output.WriteLine($"{kind}: the fill of {parents.Length} added {(await Size() - before) / 1024} KB to the database");
            await using var after = await _fixture.Services.GetRequiredService<IDbContextFactory<LcmCrdtDbContext>>().CreateDbContextAsync();
            var last = (await after.Set<Commit>().Include(c => c.ChangeEntities).AsNoTracking().ToListAsync()).MaxBy(c => c.HybridDateTime.DateTime)!;
            var json = System.Text.Json.JsonSerializer.Serialize(last, _fixture.Services.GetRequiredService<System.Text.Json.JsonSerializerOptions>());
            output.WriteLine($"{kind}: the last commit is {json.Length} bytes for {last.ChangeEntities.Count} changes when sent");
            return;
        }
        await Time("import", async () => snapshot = await Import());
        snapshot = await _fixture.RegenerateAndGetSnapshot();
        for (var i = 0; i < 3; i++) await Time("read all entries", async () => await CrdtApi.GetAllEntries().ToArrayAsync());
        await Time("sync without changes", () => Sync(snapshot));
        await Time("rebuild all snapshots", () => _fixture.Services.GetRequiredService<DataModel>().RegenerateSnapshots());
        await Time("check all orders", () => CrdtApi.TidySenseOrders());
        var some = snapshot.Entries.Take(100).ToArray();
        await Time("100 moves by an old app", async () => { foreach (var e in some) await CrdtApi.MoveSense(e.Id, e.Senses[3].Id, new(null, e.Senses[0].Id)); });
        await Time("100 moves below another sense", async () => { foreach (var e in some) await CrdtApi.SubmitMoveSenseInTree(e.Id, e.Senses[3].Id, e.Senses[2].Id, Last); });
        await Time("100 deletes", async () => { foreach (var e in some) await CrdtApi.DeleteSense(e.Id, e.Senses[0].Id); });
        var changes = (await ChangeTypes()).OfType<LcmCrdt.Changes.SetParentChange<Sense>>().ToArray();
        output.WriteLine($"{kind}: database {await Size() / 1024} KB, last sync snapshot {new FileInfo(ProjectSnapshotService.SnapshotPath(FwDataApi.Project)).Length / 1024} KB, {changes.Length} parent changes");

        async Task Time(string what, Func<Task> action)
        {
            var watch = System.Diagnostics.Stopwatch.StartNew();
            await action();
            output.WriteLine($"{kind}: {what} {watch.ElapsedMilliseconds} ms");
        }

        // without the free pages
        async Task<long> Size()
        {
            await using var db = await _fixture.Services.GetRequiredService<IDbContextFactory<LcmCrdtDbContext>>().CreateDbContextAsync();
            await db.Database.ExecuteSqlRawAsync("VACUUM");
            return (await db.Database.SqlQueryRaw<long>("SELECT page_count * page_size AS Value FROM pragma_page_count(), pragma_page_size()").ToListAsync()).Single();
        }
    }

    private Task OldDelete(Guid sense) => AddOldChanges([new DeleteChange<Sense>(sense)]);

    private async Task AddOldChanges(IEnumerable<IChange> changes) =>
        await _fixture.Services.GetRequiredService<DataModel>().AddManyChanges(CrdtApi.ProjectData.ClientId, changes, () => null);

    private static string Show(Entry? entry, bool ids = false)
    {
        var senses = entry?.Senses ?? [];
        return Children(null);
        string Children(Guid? id) => string.Join(" ", senses.Where(s => s.ParentSenseId == id)
            .Select(s => (ids ? s.Id.ToString() : s.Gloss["en"]) + (Children(s.Id) is { Length: > 0 } children ? $"({children})" : "")));
    }

    private string ShowFieldWorks(Guid entry) => ShowFieldWorks(entry, false);
    private string ShowFieldWorks(Guid entry, bool ids) => Children(FwDataApi.EntriesRepository.GetObject(entry).SensesOS, ids);
    private static string Children(IEnumerable<ILexSense> senses, bool ids) => string.Join(" ", senses.Select(s =>
        (ids ? s.Guid.ToString() : s.Gloss.AnalysisDefaultWritingSystem.Text) + (s.SensesOS.Count == 0 ? "" : $"({Children(s.SensesOS, ids)})")));
}
