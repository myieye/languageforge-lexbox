using FwLiteProjectSync.Tests.Fixtures;
using LcmCrdt.Changes;
using LexCore.Sync;
using Microsoft.Extensions.DependencyInjection;
using MiniLcm;
using MiniLcm.Models;
using MiniLcm.SyncHelpers;
using SIL.Harmony;
using SIL.LCModel;
using SIL.LCModel.Infrastructure;
using SystemTextJsonPatch;
using Xunit.Abstractions;

namespace FwLiteProjectSync.Tests;

/// <summary>
/// Random edits in FW Lite and FieldWorks between syncs. After one sync both have the same homograph numbers, liblcm finds nothing to
/// correct in them, words keep the order they had in FieldWorks, those that were added in FW Lite the one they had there, and the next sync changes nothing. HOMOGRAPH_SEEDS (a number) runs more histories, from HOMOGRAPH_FIRST_SEED on. Each depends on those before it.
/// </summary>
public class RandomHomographSyncTests(SyncFixture fixture, ITestOutputHelper output) : IClassFixture<SyncFixture>, IAsyncLifetime
{
    private static readonly int Seeds = int.Parse(Environment.GetEnvironmentVariable("HOMOGRAPH_SEEDS") ?? "2");
    private const int Syncs = 6;
    private static readonly MorphTypeKind[] MorphTypes = [MorphTypeKind.Stem, MorphTypeKind.Root, MorphTypeKind.Suffix];

    /// <summary>Ids come from the seed too, so that a failure comes back</summary>
    private Random _ids = new(0);

    private ILexEntryRepository LexEntries => fixture.FwDataApi.Cache.ServiceLocator.GetInstance<ILexEntryRepository>();

    public async Task InitializeAsync()
    {
        fixture.DeleteSyncSnapshot();
        await fixture.SyncService.Import(fixture.CrdtApi, fixture.FwDataApi);
    }

    /// <summary>A word without a morph type leaves numbers behind that liblcm itself would correct</summary>
    public async Task DisposeAsync()
    {
        foreach (var entry in await fixture.FwDataApi.GetAllEntries().ToArrayAsync()) await fixture.FwDataApi.DeleteEntry(entry.Id);
        foreach (var entry in await fixture.CrdtApi.GetAllEntries().ToArrayAsync()) await fixture.CrdtApi.DeleteEntry(entry.Id);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    [InlineData(false, true)]
    [Trait("Category", "Integration")]
    public async Task OneSyncIsEnough(bool withMerges, bool someWithoutMorphType = false)
    {
        for (var seed = int.Parse(Environment.GetEnvironmentVariable("HOMOGRAPH_FIRST_SEED") ?? "1"); seed <= Seeds; seed++)
        {
            var random = new Random(seed);
            // The variants share a project, so each needs its own ids
            _ids = new Random(seed * 4 + (withMerges ? 1 : 0) + (someWithoutMorphType ? 2 : 0));
            List<string> log = [$"seed {seed}"];
            for (var i = 0; i < Syncs; i++)
            {
                var snapshot = await fixture.RegenerateAndGetSnapshot();
                List<Dictionary<Guid, string>> headwordsInLite = [];
                for (var edit = random.Next(6); edit > 0; edit--)
                {
                    log.Add("Lite " + await Edit(fixture.CrdtApi, random, withMerges));
                    headwordsInLite.Add(await HeadwordsInLite());
                }
                if (random.Next(3) == 0) log.Add("Lite restores " + await Restore(random));
                for (var edit = random.Next(6); edit > 0; edit--) log.Add("FieldWorks " + (random.Next(5) == 0 ? Reorder(random) : someWithoutMorphType && random.Next(4) == 0 ? RemoveMorphType(random) : await Edit(fixture.FwDataApi, random, withMerges)));
                if (random.Next(3) == 0)
                {
                    log.Add($"a sync stops after {await StopASyncHalfWay(snapshot, random)} writes");
                    if (random.Next(2) == 0) log.Add("Lite " + await Edit(fixture.CrdtApi, random, withMerges));
                }
                var order = LexEntries.AllInstances().OrderBy(e => e.HomographNumber).Select(e => (e.Guid, Group: Group(e))).ToArray();
                headwordsInLite.Add(await HeadwordsInLite());
                var addedInLite = await fixture.CrdtApi.GetAllEntries().Where(e => !LexEntries.TryGetObject(e.Id, out _)).OrderBy(e => e.HomographNumber).Select(e => e.Id).ToArrayAsync();
                log.Add($"synced: {await Show(snapshot.Entries.ToAsyncEnumerable())}\nLite: {await Show(fixture.CrdtApi.GetAllEntries())}\nFieldWorks: {await Show(fixture.FwDataApi.GetAllEntries())}");
                await fixture.SyncService.Sync(fixture.CrdtApi, fixture.FwDataApi, snapshot);
                log.Add($"after the sync: {await Show(fixture.CrdtApi.GetAllEntries())}");
                var because = string.Join('\n', log);

                var numbers = LexEntries.AllInstances().ToDictionary(e => e.Guid, e => e.HomographNumber);
                (await fixture.CrdtApi.GetAllEntries().ToDictionaryAsync(e => e.Id, e => e.HomographNumber)).Should().BeEquivalentTo(numbers, "{0}", because);
                // With such words, liblcm finds something to correct in its own numbers, and that can change their order. The CRDT only has to follow
                if (!someWithoutMorphType) AssertOrderIsKept();

                snapshot = await fixture.RegenerateAndGetSnapshot();
                (await fixture.SyncService.Sync(fixture.CrdtApi, fixture.FwDataApi, snapshot)).Should().Be(new SyncResult(0, 0), "{0}", because);

                void AssertOrderIsKept()
                {
                    AssertLibLcmCorrectsNothing(numbers, because);
                    // One that Lite renamed goes behind the others, also when Lite or the sync gives it its headword back
                    foreach (var group in order.Where(e => headwordsInLite.All(h => h.GetValueOrDefault(e.Guid, e.Group.Form) == e.Group.Form) && LexEntries.TryGetObject(e.Guid, out var entry) && Group(entry) == e.Group && e.Group.Form != "???").GroupBy(e => e.Group))
                        group.Select(e => numbers[e.Guid]).Should().BeInAscendingOrder("{0}", because);

                    foreach (var group in addedInLite.Where(numbers.ContainsKey).Select(id => LexEntries.GetObject(id)).Where(e => Group(e).Form != "???").GroupBy(Group))
                        group.Select(e => numbers[e.Guid]).Should().BeInAscendingOrder("{0}", because);
                }
            }
        }
        output.WriteLine($"{LexEntries.Count} entries, {LexEntries.AllInstances().Count(e => e.HomographNumber > 0)} homographs");
    }

    private async Task<Dictionary<Guid, string>> HeadwordsInLite() => await fixture.CrdtApi.GetAllEntries()
        .ToDictionaryAsync(e => e.Id, e => string.IsNullOrEmpty(e.CitationForm["en"]) ? e.LexemeForm["en"] : e.CitationForm["en"]);

    private async Task<string> Restore(Random random)
    {
        var entries = await fixture.CrdtApi.GetAllEntries().Select(e => e.Id).ToHashSetAsync();
        var dataModel = fixture.Services.GetRequiredService<DataModel>();
        // FieldWorks gets a word without a morph type as a stem, and only the next sync tells the CRDT
        var deleted = await dataModel.GetLatestSnapshots().Where(s => s.EntityIsDeleted && s.Entity.DbObject is Entry { Merged: null, MorphType: not MorphTypeKind.Unknown } && !entries.Contains(s.EntityId))
            .Select(s => s.EntityId).Order().ToArrayAsync();
        if (deleted.Length == 0) return "nothing";
        var id = deleted[random.Next(deleted.Length)];
        await dataModel.AddChange(Guid.NewGuid(), new JsonPatchChange<Entry>(id, new JsonPatchDocument<Entry>().Replace(e => e.DeletedAt, null)));
        return id.ToString()[..4];
    }

    /// <summary>As a server that is stopped: the CRDT has a part of what FieldWorks changed. FieldWorks is only saved at the end</summary>
    private async Task<int> StopASyncHalfWay(ProjectSnapshot snapshot, Random random)
    {
        var writes = random.Next(8);
        var crdt = LinkHistoriesTests.StoppingApi.Create(fixture.CrdtApi, writes);
        var fwData = await fixture.FwDataApi.GetAllEntries().ToArrayAsync();
        try
        {
            await EntrySync.SyncFull(HomographSync.WithoutNumbers(snapshot.Entries), HomographSync.WithoutNumbers(fwData), crdt);
            await HomographSync.ToCrdt(snapshot.Entries, fwData, await fixture.CrdtApi.GetAllEntries().ToArrayAsync(), fixture.FwDataApi.HomographWritingSystem, crdt);
        }
        catch (Exception e) when (e.GetBaseException() is LinkHistoriesTests.StoppingApi.StoppedException) { }
        return writes;
    }

    private static async Task<string> Show(IAsyncEnumerable<Entry> entries) => string.Join(' ', await entries
        .GroupBy(e => (string.IsNullOrEmpty(e.CitationForm["en"]) ? e.LexemeForm["en"] : e.CitationForm["en"], e.MorphType is MorphTypeKind.Suffix))
        .OrderBy(g => g.Key).Select(g => $"{g.Key.Item1}[{string.Join(' ', g.OrderBy(e => e.HomographNumber).Select(e => $"{e.Id.ToString()[..4]}={e.HomographNumber}"))}]").ToArrayAsync());

    private (string Form, int Order) Group(ILexEntry entry) =>
        (entry.HomographFormKey, LexEntries.HomographMorphOrder(fixture.FwDataApi.Cache, entry.PrimaryMorphType));

    private void AssertLibLcmCorrectsNothing(Dictionary<Guid, int> numbers, string because)
    {
        NonUndoableUnitOfWorkHelper.Do(fixture.FwDataApi.Cache.ActionHandlerAccessor, () =>
        {
            foreach (var entry in LexEntries.AllInstances().ToArray()) LexEntries.CorrectHomographNumbers(entry);
        });
        LexEntries.AllInstances().ToDictionary(e => e.Guid, e => e.HomographNumber).Should().BeEquivalentTo(numbers, "{0}", because);
    }

    /// <summary>As a user of FieldWorks can: only the order changes</summary>
    private string Reorder(Random random)
    {
        var groups = LexEntries.AllInstances().Where(e => e.HomographNumber > 0).GroupBy(Group).OrderBy(g => g.Key).ToArray();
        if (groups.Length == 0) return "reorders nothing";
        var group = groups[random.Next(groups.Length)].OrderBy(e => e.HomographNumber).ToArray();
        random.Shuffle(group);
        NonUndoableUnitOfWorkHelper.Do(fixture.FwDataApi.Cache.ActionHandlerAccessor, () =>
        {
            foreach (var (i, entry) in group.Index()) entry.HomographNumber = i + 1;
        });
        return $"reorders {string.Join(' ', group.Select(Name))}";
        static string Name(ILexEntry entry) => entry.Guid.ToString()[..4];
    }

    /// <summary>Collect Words makes such words. liblcm sometimes counts one in every group and sometimes as a stem</summary>
    private string RemoveMorphType(Random random)
    {
        var entries = LexEntries.AllInstances().Where(e => e.LexemeFormOA is IMoStemAllomorph { MorphTypeRA: not null }).OrderBy(e => e.Guid).ToArray();
        if (entries.Length == 0) return "removes no morph type";
        var entry = entries[random.Next(entries.Length)];
        NonUndoableUnitOfWorkHelper.Do(fixture.FwDataApi.Cache.ActionHandlerAccessor, () => entry.LexemeFormOA.MorphTypeRA = null);
        return $"removes the morph type of {entry.Guid.ToString()[..4]}";
    }

    private async Task<string> Edit(IMiniLcmApi api, Random random, bool withMerges)
    {
        var entries = await api.GetAllEntries().OrderBy(e => e.Id).ToArrayAsync();
        if (entries.Length < 4 || random.Next(4) == 0)
        {
            var id = new byte[16];
            _ids.NextBytes(id);
            var created = await api.CreateEntry(new Entry
            {
                Id = new Guid(id),
                LexemeForm = { ["en"] = Form() },
                CitationForm = random.Next(4) == 0 ? new() { ["en"] = Form() } : new(),
                MorphType = MorphTypes[random.Next(MorphTypes.Length)]
            });
            return $"creates {Show(created)}";
        }
        var before = entries[random.Next(entries.Length)];
        var after = before.Copy();
        switch (random.Next(withMerges ? 7 : 5))
        {
            case 0 or 1:
                after.LexemeForm["en"] = Form();
                break;
            case 2:
                if (string.IsNullOrEmpty(before.CitationForm["en"])) after.CitationForm["en"] = Form();
                else after.CitationForm.Remove("en");
                break;
            case 3 or 4:
                await api.DeleteEntry(before.Id);
                return $"deletes {Show(before)}";
            default:
                var target = entries.FirstOrDefault(e => e.Id != before.Id && e.MorphType == before.MorphType);
                if (target is null) return "merges nothing";
                await api.MergeEntries(before, target, target, new Dictionary<Guid, Guid>());
                return $"merges {Show(before)} into {Show(target)}";
        }
        await api.UpdateEntry(before, after);
        return $"changes {Show(before)} to {Show(after)}";

        string Form() => new[] { "a", "b", "c" }[random.Next(3)];
        static string Show(Entry e) => $"{e.Id.ToString()[..4]} {e.LexemeForm["en"]}/{e.CitationForm["en"]}/{e.MorphType}/{e.HomographNumber}";
    }
}
