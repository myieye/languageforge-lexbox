using System.Reflection;
using FwDataMiniLcmBridge.Api;
using FwLiteProjectSync.Tests.Fixtures;
using LcmCrdt;
using LcmCrdt.MiniLcmImp;
using LexCore.Sync;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using MiniLcm;
using MiniLcm.Models;
using MiniLcm.SyncHelpers;
using SIL.Harmony;
using SIL.LCModel;
using SIL.LCModel.Infrastructure;
using LexiconLink = (string Kind, System.Guid From, System.Guid To);

namespace FwLiteProjectSync.Tests;

/// <summary>
/// Components and variants, while FieldWorks, this copy and another device add, delete and edit them at random, and move, merge and delete
/// what they link. After every sync the links must be exactly a three-way merge of both sides.
/// </summary>
[Trait("Category", "Integration")]
public class LinkHistoriesTests(SyncFixture fixture) : IClassFixture<SyncFixture>, IAsyncLifetime
{
    private FwDataMiniLcmApi FwData => fixture.FwDataApi;
    private CrdtMiniLcmApi Crdt => fixture.CrdtApi;

    public Task InitializeAsync()
    {
        fixture.DeleteSyncSnapshot();
        return Task.CompletedTask;
    }

    public async Task DisposeAsync()
    {
        foreach (var entry in await FwData.GetAllEntries().ToArrayAsync()) await FwData.DeleteEntry(entry.Id);
        foreach (var entry in await Crdt.GetAllEntries().ToArrayAsync()) await Crdt.DeleteEntry(entry.Id);
        fixture.DeleteSyncSnapshot();
    }

    private async Task<SyncResult> Sync()
    {
        var snapshot = await fixture.Services.GetRequiredService<ProjectSnapshotService>().GetProjectSnapshot(FwData.Project)
            ?? throw new InvalidOperationException("no snapshot");
        var result = await fixture.SyncService.Sync(Crdt, FwData, snapshot);
        await fixture.RegenerateAndGetSnapshot();
        return result;
    }

    private void InFwData(Action action) =>
        UndoableUnitOfWorkHelper.DoUsingNewOrCurrentUOW("Do", "Undo", FwData.Cache.ActionHandlerAccessor, action);

    /// <summary>Also those that neither api shows: a variant of a sense that is in the variant itself</summary>
    private HashSet<LexiconLink> FwDataLinks() =>
    [
        .. FwData.EntriesRepository.AllInstances().SelectMany(e =>
            e.EntryRefsOS.SelectMany(r => r.ComponentLexemesRS.Select(t => (r.RefType == LexEntryRefTags.krtVariant ? "variant" : "component", e.Guid, t.Guid))))
    ];

    private static async Task<HashSet<LexiconLink>> CrdtLinks(IServiceProvider services)
    {
        await using var db = await services.GetRequiredService<Microsoft.EntityFrameworkCore.IDbContextFactory<LcmCrdtDbContext>>().CreateDbContextAsync();
        return
        [
            .. (await EntityFrameworkQueryableExtensions.ToArrayAsync(db.ComplexFormComponents)).Select(c => ("component", c.ComplexFormEntryId, c.ComponentSenseId ?? c.ComponentEntryId)),
            .. (await EntityFrameworkQueryableExtensions.ToArrayAsync(db.Variants)).Select(v => ("variant", v.VariantEntryId, v.MainSenseId ?? v.MainEntryId)),
        ];
    }

    private Task<Entry> CreateEntry(string headword, int senses) => FwData.CreateEntry(new()
    {
        LexemeForm = { { "en", headword } },
        Senses = [.. Enumerable.Range(0, senses).Select(i => new Sense { Gloss = { { "en", headword + i } } })]
    });

    public static IEnumerable<object[]> Seeds()
    {
        var seeds = (Environment.GetEnvironmentVariable("LINK_HISTORY_SEEDS") ?? "1-6").Split('-').Select(int.Parse).ToArray();
        return Enumerable.Range(seeds[0], seeds[^1] - seeds[0] + 1).Select(s => new object[] { s });
    }

    [Theory]
    [MemberData(nameof(Seeds))]
    public async Task EverySyncIsAThreeWayMergeOfTheLinks(int seed)
    {
        var random = new Random(seed);
        // Only the first of them ever gets senses, so that no loops arise: FieldWorks refuses those
        List<Guid> linking = [];
        for (var i = 0; i < 3; i++) linking.Add((await CreateEntry("linking" + i, 0)).Id);
        for (var i = 0; i < 4; i++) await CreateEntry("linked" + i, 2);
        Guid[] types = [LexEntryTypeTags.kguidLexTypFreeVar, LexEntryTypeTags.kguidLexTypDialectalVar, LexEntryTypeTags.kguidLexTypSpellingVar];
        await fixture.SyncService.Import(Crdt, FwData);
        await fixture.RegenerateAndGetSnapshot();
        var dataModel = fixture.Services.GetRequiredService<DataModel>();
        await using var device = LcmCrdt.Tests.MiniLcmApiFixture.Create(seedWs: false);
        await device.InitializeAsync();
        await device.DataModel.SyncWith(dataModel);
        var deviceServices = device.GetService<IServiceProvider>();
        var log = new List<string>();
        var before = await CrdtLinks(fixture.Services);
        // Not in the saved snapshot, because no api shows them
        HashSet<LexiconLink> hiddenBefore = [];

        for (var step = 0; step < 50; step++)
        {
            switch (random.Next(12))
            {
                case 0:
                    await SyncDevice();
                    break;
                case 1:
                    await SyncAndCheck();
                    break;
                case 2 when random.Next(2) == 0:
                    await StopASyncHalfWay();
                    break;
                default:
                    await DoSomething(random.Next(5) switch { 0 or 1 => FwData, 2 or 3 => Crdt, _ => device.Api });
                    break;
            }
        }
        await SyncDevice();
        await SyncAndCheck();
        await SyncDevice();
        (await CrdtLinks(deviceServices)).Should().BeEquivalentTo(await CrdtLinks(fixture.Services), Because());
        var snapshot = await Crdt.TakeProjectSnapshot();
        await dataModel.RegenerateSnapshots();
        SyncTests.AssertSnapshotsAreEquivalent(snapshot, await Crdt.TakeProjectSnapshot());

        string Because() => $"seed {seed}: {string.Join("; ", log).Replace("{", "").Replace("}", "")}";

        async Task SyncDevice()
        {
            var (here, there) = (await CrdtLinks(fixture.Services), await CrdtLinks(deviceServices));
            await device.DataModel.SyncWith(dataModel);
            log.Add("device");
            var after = await CrdtLinks(fixture.Services);
            (here, there) = (await WhereMerged(here), await WhereMerged(there));
            after.Should().BeSubsetOf(here.Union(there), Because());
            var alive = await Alive();
            here.Intersect(there).Where(l => alive.Contains(l.From) && alive.Contains(l.To)).Should().BeSubsetOf(after, Because());
        }

        async Task SyncAndCheck()
        {
            var (fwData, lite) = (FwDataLinks(), await CrdtLinks(fixture.Services));
            var aliveInLite = await Alive();
            await Sync();
            log.Add("SYNC");
            // A merge that the sync recognized, or that a device already knew: what one side linked to the merged one is linked to the other
            (fwData, lite, before, hiddenBefore) = (await WhereMerged(fwData), await WhereMerged(lite), await WhereMerged(before), await WhereMerged(hiddenBefore));
            var alive = await Alive();
            // A sense that FwLite deleted with its entry stays if FieldWorks took it out of there, and keeps the links that FieldWorks has to it
            var rescued = fwData.Where(l => !aliveInLite.Contains(l.To) && alive.Contains(l.To)).ToHashSet();
            if (rescued.Count > 0) log.Add($"rescued {string.Join(", ", rescued.Select(l => $"{Name(l.From)}>{Name(l.To)}"))}");
            var expected = fwData.Union(lite).Where(l => (fwData.Contains(l) && lite.Contains(l)) || !before.Contains(l) || rescued.Contains(l))
                .Where(l => alive.Contains(l.From) && alive.Contains(l.To)).ToHashSet();
            // Deleting a link that was hidden at the last sync can look like adding it on the other side. Then it comes back
            var unclear = hiddenBefore.Where(l => !(fwData.Contains(l) && lite.Contains(l))).ToHashSet();
            await ShouldBothShowExpected();
            await Sync(); // FieldWorks gives a new complex form a type
            (await Sync()).Should().Be(new SyncResult(0, 0), Because());
            await ShouldBothShowExpected();
            // Only one side has a link that was new there when its sense moved into the linking entry on the other side. It is synced once the sense moves out
            var owners = await Owners();
            hiddenBefore = [.. FwDataLinks().Union(await CrdtLinks(fixture.Services)).Where(l => owners.GetValueOrDefault(l.To) == l.From)];
            before = [.. FwDataLinks().Intersect(await CrdtLinks(fixture.Services))];
            SyncTests.AssertSnapshotsAreEquivalent(await FwData.TakeProjectSnapshot(), await Crdt.TakeProjectSnapshot());

            async Task ShouldBothShowExpected()
            {
                var owners = await Owners();
                LexiconLink[] Shown(IEnumerable<LexiconLink> links) => [.. links.Where(l => owners.GetValueOrDefault(l.To) != l.From)];
                Shown(FwDataLinks()).Should().BeEquivalentTo(Shown(await CrdtLinks(fixture.Services)), Because());
                Shown(FwDataLinks().Except(unclear)).Should().BeEquivalentTo(Shown(expected.Except(unclear)), Because());
            }
        }

        // The saved snapshot stays the old one. FieldWorks has either all of the sync or nothing, because it is saved once, at the end
        async Task StopASyncHalfWay()
        {
            var snapshot = (await fixture.Services.GetRequiredService<ProjectSnapshotService>().GetProjectSnapshot(FwData.Project))!;
            if (random.Next(3) == 0)
            {
                await fixture.SyncService.Sync(Crdt, FwData, snapshot);
                log.Add("stopped after saving FieldWorks");
                return;
            }
            var writes = random.Next(12);
            try
            {
                await EntrySync.SyncFull(snapshot.Entries, await FwData.GetAllEntries().ToArrayAsync(), StoppingApi.Create(Crdt, writes));
            }
            catch (Exception e) when (e.GetBaseException() is StoppingApi.StoppedException) { }
            log.Add($"stopped after {writes} writes");
        }

        Task<Dictionary<Guid, Guid>> Owners() => Crdt.GetAllEntries().SelectMany(e => e.Senses).ToDictionaryAsync(s => s.Id, s => s.EntryId).AsTask();

        async Task<HashSet<LexiconLink>> WhereMerged(IEnumerable<LexiconLink> links)
        {
            var all = links.ToArray();
            var into = await fixture.Services.GetRequiredService<CrdtMergeApi>().GetMergedInto(all.SelectMany(l => new[] { l.From, l.To }).Distinct());
            return [.. all.Select(l => l with { From = into.GetValueOrDefault(l.From, l.From), To = into.GetValueOrDefault(l.To, l.To) }).Where(l => l.From != l.To)];
        }

        async Task<HashSet<Guid>> Alive() => [.. await Crdt.GetAllEntries().SelectMany(e => e.Senses.Select(s => s.Id).Prepend(e.Id)).ToArrayAsync()];

        async Task DoSomething(IMiniLcmApi api)
        {
            var side = api == FwData ? "fw" : api == Crdt ? "lite" : "device";
            var entries = await api.GetAllEntries().ToArrayAsync();
            var linked = entries.Where(e => !linking.Contains(e.Id)).ToArray();
            if (linked.Length == 0) return;
            var fromId = Pick(linking);
            var from = entries.Single(e => e.Id == fromId);
            var main = Pick(linked);
            var senses = linked.SelectMany(e => e.Senses).ToArray();
            switch (random.Next(14))
            {
                case 0 or 1 or 2:
                    var senseId = random.Next(3) == 0 || main.Senses.Count == 0 ? null : (Guid?)Pick(main.Senses).Id;
                    await api.SubmitCreateVariant(Variant.FromEntries(from, main, senseId) with { Types = [new() { Id = Pick(types) }] });
                    log.Add($"{side} variant {Name(from.Id)}>{Name(senseId ?? main.Id)}");
                    break;
                case 3 or 4 or 5:
                    var component = random.Next(3) == 0 || main.Senses.Count == 0 ? null : (Guid?)Pick(main.Senses).Id;
                    await api.SubmitCreateComplexFormComponent(ComplexFormComponent.FromEntries(from, main, component));
                    log.Add($"{side} component {Name(from.Id)}>{Name(component ?? main.Id)}");
                    break;
                case 6 when from.VariantOf.Count > 0:
                    var variant = Pick(from.VariantOf);
                    await api.DeleteVariant(variant);
                    log.Add($"{side} delete variant {Name(from.Id)}>{Name(variant.MainSenseId ?? variant.MainEntryId)}");
                    break;
                case 7 when from.Components.Count > 0:
                    var link = Pick(from.Components);
                    await api.DeleteComplexFormComponent(link);
                    log.Add($"{side} delete component {Name(from.Id)}>{Name(link.ComponentSenseId ?? link.ComponentEntryId)}");
                    break;
                case 8 or 9 when senses.Length > 0:
                    var moved = Pick(entries.SelectMany(e => e.Senses).ToArray());
                    var to = random.Next(5) == 0 ? linking[0] : main.Id;
                    if (moved.EntryId == to) break;
                    await api.MoveSense(to, moved.Id, new BetweenPosition(null, null), MoveKind.Reparent);
                    log.Add($"{side} move {Name(moved.Id)}>{Name(to)}");
                    break;
                case 10 when from.VariantOf.Count > 0:
                    var edited = Pick(from.VariantOf);
                    await api.UpdateVariant(edited, edited with { HideMinorEntry = !edited.HideMinorEntry, Types = [new() { Id = Pick(types) }] });
                    log.Add($"{side} edit variant {Name(from.Id)}>{Name(edited.MainSenseId ?? edited.MainEntryId)}");
                    break;
                case 11 when linked.Length > 2:
                    var other = Pick(linked);
                    if (other.Id == main.Id) break;
                    if (api == FwData)
                    {
                        InFwData(() => FwData.EntriesRepository.GetObject(main.Id).MergeObject(FwData.EntriesRepository.GetObject(other.Id), true));
                    }
                    else
                    {
                        foreach (var sense in other.Senses) await api.MoveSense(main.Id, sense.Id, new BetweenPosition(null, null), MoveKind.Reparent);
                        await api.DeleteEntry(other.Id);
                    }
                    log.Add($"{side} merge {Name(other.Id)} into {Name(main.Id)}");
                    break;
                case 12 when senses.Length > 3:
                    var gone = Pick(senses);
                    await api.DeleteSense(gone.EntryId, gone.Id);
                    log.Add($"{side} delete sense {Name(gone.Id)}");
                    break;
                case 13 when api == FwData && senses.Length > 3:
                    var (first, second) = (Pick(senses), Pick(senses));
                    if (first.Id == second.Id) break;
                    if (random.Next(2) == 0)
                    {
                        InFwData(() => FwData.SenseRepository.GetObject(first.Id).MergeObject(FwData.SenseRepository.GetObject(second.Id), true));
                        log.Add($"{side} merge sense {Name(second.Id)} into {Name(first.Id)}");
                        break;
                    }
                    InFwData(() =>
                    {
                        var entryRef = FwData.Cache.ServiceLocator.GetInstance<ILexEntryRefFactory>().Create();
                        FwData.EntriesRepository.GetObject(from.Id).EntryRefsOS.Add(entryRef);
                        entryRef.RefType = LexEntryRefTags.krtVariant;
                        entryRef.ComponentLexemesRS.Add(FwData.SenseRepository.GetObject(first.Id));
                        entryRef.ComponentLexemesRS.Add(FwData.SenseRepository.GetObject(second.Id));
                    });
                    log.Add($"{side} variant {Name(from.Id)}>{Name(first.Id)}+{Name(second.Id)}");
                    break;
            }
        }

        T Pick<T>(IReadOnlyList<T> items) => items[random.Next(items.Count)];
        string Name(Guid id) => id.ToString()[..4];
    }

    /// <summary>FieldWorks refuses to add such a link, but it keeps one when the sense moves there</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AComponentToASenseOfTheComplexFormItself_StaysInFieldWorks(bool beforeTheImport)
    {
        var complexForm = await CreateEntry("complex form", 1);
        var component = await CreateEntry("component", 2);
        if (!beforeTheImport)
        {
            await fixture.SyncService.Import(Crdt, FwData);
            await fixture.RegenerateAndGetSnapshot();
        }
        await FwData.CreateComplexFormComponent(ComplexFormComponent.FromEntries(complexForm, component, component.Senses[0].Id));
        await FwData.MoveSense(complexForm.Id, component.Senses[0].Id, new BetweenPosition(null, null), MoveKind.Reparent);
        var links = FwDataLinks();
        links.Should().ContainSingle();
        if (beforeTheImport)
        {
            await fixture.SyncService.Import(Crdt, FwData);
            await fixture.RegenerateAndGetSnapshot();
        }

        await Sync();
        FwDataLinks().Should().BeEquivalentTo(links);
        await Sync();
        FwDataLinks().Should().BeEquivalentTo(links);
        (await Sync()).Should().Be(new SyncResult(0, 0));

        await FwData.MoveSense(component.Id, component.Senses[0].Id, new BetweenPosition(null, null), MoveKind.Reparent);
        await Sync();
        FwDataLinks().Should().BeEquivalentTo(links);
        (await CrdtLinks(fixture.Services)).Should().BeEquivalentTo(links);
    }

    [Fact]
    public async Task LinksDeletedInFieldWorksWhileLiteHidesThem_StayDeleted()
    {
        var linking = await CreateEntry("linking", 0);
        var linked = await CreateEntry("linked", 2);
        await FwData.CreateComplexFormComponent(ComplexFormComponent.FromEntries(linking, linked, linked.Senses[0].Id));
        await FwData.CreateVariant(Variant.FromEntries(linking, linked, linked.Senses[0].Id));
        await fixture.SyncService.Import(Crdt, FwData);
        await fixture.RegenerateAndGetSnapshot();
        await Crdt.MoveSense(linking.Id, linked.Senses[0].Id, new BetweenPosition(null, null), MoveKind.Reparent);
        await FwData.DeleteComplexFormComponent(ComplexFormComponent.FromEntries(linking, linked, linked.Senses[0].Id));
        await FwData.DeleteVariant(Variant.FromEntries(linking, linked, linked.Senses[0].Id));

        await Sync();
        await Crdt.MoveSense(linked.Id, linked.Senses[0].Id, new BetweenPosition(null, null), MoveKind.Reparent);
        await Sync();

        FwDataLinks().Should().BeEmpty();
        (await CrdtLinks(fixture.Services)).Should().BeEmpty();
    }

    [Fact]
    public async Task ANewEntryWithAComponentToItsOwnSense_DoesntStopTheSync()
    {
        var component = await CreateEntry("component", 2);
        await fixture.SyncService.Import(Crdt, FwData);
        await fixture.RegenerateAndGetSnapshot();
        var complexForm = await CreateEntry("complex form", 1);
        await FwData.CreateComplexFormComponent(ComplexFormComponent.FromEntries(complexForm, component, component.Senses[0].Id));
        await FwData.MoveSense(complexForm.Id, component.Senses[0].Id, new BetweenPosition(null, null), MoveKind.Reparent);
        var links = FwDataLinks();

        await Sync();
        await Sync();

        FwDataLinks().Should().BeEquivalentTo(links);
        (await Sync()).Should().Be(new SyncResult(0, 0));
    }

    /// <summary>FieldWorks can say "a variant of A and B" in one ref. Lite has two links, and a sync leaves the ref as it is until one of them is edited</summary>
    [Fact]
    public async Task AVariantRefWithTwoComponents_IsTwoLinksAndStaysAsItIs()
    {
        var variant = await CreateEntry("variant", 0);
        var main = await CreateEntry("main", 1);
        var other = await CreateEntry("other", 1);
        InFwData(() =>
        {
            var entryRef = FwData.Cache.ServiceLocator.GetInstance<ILexEntryRefFactory>().Create();
            FwData.EntriesRepository.GetObject(variant.Id).EntryRefsOS.Add(entryRef);
            entryRef.RefType = LexEntryRefTags.krtVariant;
            entryRef.HideMinorEntry = 2;
            entryRef.LiftResidue = "<residue/>";
            entryRef.ComponentLexemesRS.Add(FwData.EntriesRepository.GetObject(other.Id));
            entryRef.ComponentLexemesRS.Add(FwData.SenseRepository.GetObject(main.Senses[0].Id));
        });
        var before = Ref();
        await fixture.SyncService.Import(Crdt, FwData);
        await fixture.RegenerateAndGetSnapshot();

        (await Crdt.GetEntry(variant.Id))!.VariantOf.Select(v => v.MainSenseId ?? v.MainEntryId).Should().BeEquivalentTo([other.Id, main.Senses[0].Id]);
        (await Sync()).Should().Be(new SyncResult(0, 0));
        Ref().Should().Be(before);

        // a move and an edit of the entry itself don't touch it either
        await Crdt.MoveSense(other.Id, main.Senses[0].Id, new BetweenPosition(null, null), MoveKind.Reparent);
        await Crdt.UpdateEntry(variant.Id, new UpdateObjectInput<Entry>().Set(e => e.CitationForm["en"], "edited"));
        await Sync();
        Ref().Should().Be(before);
        (await Sync()).Should().Be(new SyncResult(0, 0));

        string Ref()
        {
            var r = FwData.EntriesRepository.GetObject(variant.Id).EntryRefsOS.Single();
            return $"{r.Guid} {r.RefType} {r.HideMinorEntry} {r.LiftResidue} {string.Join(',', r.ComponentLexemesRS.Select(t => t.Guid))}";
        }
    }

    /// <summary>Lets so many writes through, and then fails, like a server that is stopped</summary>
    public class StoppingApi : DispatchProxy
    {
        public class StoppedException : Exception;

        private IMiniLcmApi _api = null!;
        private int _writesLeft;

        public static IMiniLcmApi Create(IMiniLcmApi api, int writes)
        {
            var proxy = Create<IMiniLcmApi, StoppingApi>();
            var stopping = (StoppingApi)(object)proxy;
            (stopping._api, stopping._writesLeft) = (api, writes);
            return proxy;
        }

        protected override object? Invoke(MethodInfo? method, object?[]? args)
        {
            if (!method!.Name.StartsWith("Get") && _writesLeft-- <= 0) throw new StoppedException();
            return method.Invoke(_api, args);
        }
    }
}
