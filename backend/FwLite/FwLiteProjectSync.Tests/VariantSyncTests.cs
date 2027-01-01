using System.Reflection;
using System.Text.Json.Nodes;
using System.Xml.Linq;
using FwDataMiniLcmBridge.Api;
using FwLiteProjectSync.Tests.Fixtures;
using LcmCrdt;
using LcmCrdt.Changes.Entries;
using LexCore.Sync;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using MiniLcm;
using MiniLcm.Models;
using MiniLcm.SyncHelpers;
using SIL.Harmony;
using SIL.LCModel;
using SIL.LCModel.Infrastructure;

namespace FwLiteProjectSync.Tests;

[Trait("Category", "Integration")]
public class VariantSyncTests(SyncFixture fixture) : IClassFixture<SyncFixture>, IAsyncLifetime
{
    private static readonly Guid Free = LexEntryTypeTags.kguidLexTypFreeVar;
    private static readonly Guid Dialectal = LexEntryTypeTags.kguidLexTypDialectalVar;
    private static readonly Guid Spelling = LexEntryTypeTags.kguidLexTypSpellingVar;
    private static readonly Guid Plural = LexEntryTypeTags.kguidLexTypPluralVar;

    private FwDataMiniLcmApi FwData => fixture.FwDataApi;
    private CrdtMiniLcmApi Crdt => fixture.CrdtApi;
    private Entry _main = null!;
    private Entry _variant = null!;
    private Guid SenseId => _main.Senses[0].Id;
    private Guid OtherSenseId => _main.Senses[1].Id;

    public async Task InitializeAsync()
    {
        fixture.DeleteSyncSnapshot();
        _main = await CreateEntry("main");
        // FLEx's "Insert Variant" makes entries without senses
        _variant = await FwData.CreateEntry(new() { LexemeForm = { { "en", "variant" } } });
    }

    public async Task DisposeAsync()
    {
        foreach (var entry in await FwData.GetAllEntries().ToArrayAsync()) await FwData.DeleteEntry(entry.Id);
        foreach (var entry in await Crdt.GetAllEntries().ToArrayAsync()) await Crdt.DeleteEntry(entry.Id);
        fixture.DeleteSyncSnapshot();
    }

    private Task<Entry> CreateEntry(string headword) => FwData.CreateEntry(new()
    {
        LexemeForm = { { "en", headword } },
        Senses = [new Sense { Gloss = { { "en", headword + " 1" } } }, new Sense { Gloss = { { "en", headword + " 2" } } }]
    });

    private Variant Link(Guid? senseId = null, params Guid[] types) => Variant.FromEntries(_variant, _main, senseId) with
    {
        Types = [.. types.Select(t => new VariantTypeRef { Id = t })]
    };

    private Variant LinkWithEverything(Guid? senseId = null) => Link(senseId, Free, Dialectal) with
    {
        HideMinorEntry = true,
        Comment = new() { { "en", new RichString("a comment", "en") } }
    };

    private async Task Import()
    {
        await fixture.SyncService.Import(Crdt, FwData);
        await fixture.RegenerateAndGetSnapshot();
    }

    private async Task<ProjectSnapshot> SavedSnapshot() =>
        await fixture.Services.GetRequiredService<ProjectSnapshotService>().GetProjectSnapshot(FwData.Project)
        ?? throw new InvalidOperationException("no snapshot");

    private async Task<SyncResult> Sync()
    {
        var result = await fixture.SyncService.Sync(Crdt, FwData, await SavedSnapshot());
        await fixture.RegenerateAndGetSnapshot();
        return result;
    }

    private async Task ShouldBeInSync()
    {
        SyncTests.AssertSnapshotsAreEquivalent(await FwData.TakeProjectSnapshot(), await Crdt.TakeProjectSnapshot());
        await SyncShouldChangeNothing();
    }

    private async Task SyncShouldChangeNothing()
    {
        var dryRun = await fixture.SyncService.SyncDryRun(Crdt, FwData, await SavedSnapshot());
        dryRun.CrdtDryRunRecords.Should().BeEmpty();
        dryRun.FwDataDryRunRecords.Should().BeEmpty();
        (await Sync()).Should().Be(new SyncResult(0, 0));
    }

    private static async Task<List<Variant>> VariantOf(IMiniLcmApi api, Entry entry) => (await api.GetEntry(entry.Id))!.VariantOf;
    private static async Task<Guid[]> TypesOf(IMiniLcmApi api, Entry entry) => [.. (await VariantOf(api, entry)).Single().Types.Select(t => t.Id)];

    private ILexEntry LexVariant => FwData.EntriesRepository.GetObject(_variant.Id);

    private void InFwData(Action action) =>
        UndoableUnitOfWorkHelper.DoUsingNewOrCurrentUOW("Do", "Undo", FwData.Cache.ActionHandlerAccessor, action);

    private ILexEntryRef AddRef(Guid[] types, params Guid[] targets)
    {
        var entryRef = null as ILexEntryRef;
        InFwData(() =>
        {
            entryRef = FwData.Cache.ServiceLocator.GetInstance<ILexEntryRefFactory>().Create();
            LexVariant.EntryRefsOS.Add(entryRef);
            entryRef.RefType = LexEntryRefTags.krtVariant;
            foreach (var type in types) entryRef.VariantEntryTypesRS.Add((ILexEntryType)FwData.Cache.ServiceLocator.GetObject(type));
            foreach (var target in targets) entryRef.ComponentLexemesRS.Add(FwData.Cache.ServiceLocator.GetObject(target));
        });
        return entryRef!;
    }

    public enum Side { FwData, Crdt }
    private IMiniLcmApi Api(Side side) => side == Side.FwData ? FwData : Crdt;
    private static Side Other(Side side) => side == Side.FwData ? Side.Crdt : Side.FwData;

    [Fact]
    public async Task Import_BringsTypesAndLinks()
    {
        await FwData.CreateVariant(LinkWithEverything());
        await FwData.CreateVariant(Link(SenseId));

        await Import();

        (await Crdt.GetVariantTypes().CountAsync()).Should().BeGreaterThanOrEqualTo(7);
        (await VariantOf(Crdt, _variant)).Should().HaveCount(2);
        await ShouldBeInSync();
    }

    [Theory]
    [InlineData(Side.FwData, false)]
    [InlineData(Side.FwData, true)]
    [InlineData(Side.Crdt, false)]
    [InlineData(Side.Crdt, true)]
    public async Task ANewLink_Syncs(Side side, bool toNewSense)
    {
        await Import();
        var sense = toNewSense ? await Api(side).CreateSense(_main.Id, new Sense { Gloss = { { "en", "new" } } }) : null;
        await Api(side).CreateVariant(LinkWithEverything(sense?.Id));

        await Sync();

        var synced = (await VariantOf(Api(Other(side)), _variant)).Should().ContainSingle().Subject;
        synced.Types.Select(t => t.Id).Should().Equal(Free, Dialectal);
        synced.HideMinorEntry.Should().BeTrue();
        synced.Comment["en"].GetPlainText().Should().Be("a comment");
        synced.MainSenseId.Should().Be(sense?.Id);
        await ShouldBeInSync();
    }

    [Fact]
    public async Task ANewEntryWithALinkToANewEntry_Syncs()
    {
        await Import();
        var main = await Crdt.CreateEntry(new() { LexemeForm = { { "en", "new main" } } });
        var variant = await Crdt.CreateEntry(new() { LexemeForm = { { "en", "new variant" } } });
        await Crdt.CreateVariant(Variant.FromEntries(variant, main));
        var fwMain = await CreateEntry("fw main");
        var fwVariant = await CreateEntry("fw variant");
        await FwData.CreateVariant(Variant.FromEntries(fwVariant, fwMain));

        await Sync();

        (await VariantOf(FwData, variant)).Should().ContainSingle();
        (await VariantOf(Crdt, fwVariant)).Should().ContainSingle();
        await ShouldBeInSync();
    }

    [Fact]
    public async Task NewTypes_SyncBothWays()
    {
        await Import();
        var fwType = await FwData.CreateVariantType(new() { Id = Guid.NewGuid(), Name = new() { { "en", "from FieldWorks" } } });
        var crdtType = await Crdt.CreateVariantType(new() { Id = Guid.NewGuid(), Name = new() { { "en", "from Lite" } } });
        var nameless = await FwData.CreateVariantType(new() { Id = Guid.NewGuid(), Name = new() });

        await Sync();

        foreach (var type in new[] { fwType, crdtType, nameless })
        {
            (await Crdt.GetVariantType(type.Id)).Should().BeEquivalentTo(type);
            (await FwData.GetVariantType(type.Id)).Should().BeEquivalentTo(type);
        }
        await ShouldBeInSync();
    }

    [Fact]
    public async Task EditsOfOneLinkOnBothSides_Merge()
    {
        await FwData.CreateVariant(Link(null, Free));
        await Import();
        var fwLink = (await VariantOf(FwData, _variant)).Single();
        await FwData.AddVariantType(fwLink, Dialectal);
        await FwData.RemoveVariantType(fwLink, Free);
        var crdtLink = (await VariantOf(Crdt, _variant)).Single();
        await Crdt.UpdateVariant(crdtLink, crdtLink with { HideMinorEntry = true, Comment = new() { { "en", new RichString("prefer the main entry", "en") } } });

        await Sync();

        var merged = (await VariantOf(FwData, _variant)).Should().ContainSingle().Subject;
        merged.Types.Should().ContainSingle(t => t.Id == Dialectal);
        merged.HideMinorEntry.Should().BeTrue();
        merged.Comment["en"].GetPlainText().Should().Be("prefer the main entry");
        await ShouldBeInSync();
    }

    private ILexEntryRef ReorderInFwData(params Guid[] types)
    {
        var entryRef = LexVariant.VariantEntryRefs.Single();
        InFwData(() =>
        {
            entryRef.VariantEntryTypesRS.Clear();
            foreach (var type in types) entryRef.VariantEntryTypesRS.Add((ILexEntryType)FwData.Cache.ServiceLocator.GetObject(type));
        });
        return entryRef;
    }

    /// <summary>FwHeadless doesn't do this yet: it refuses a project that Lite uploaded</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AProjectThatJoinsFieldWorks_TakesItsTypes(bool usedBefore)
    {
        var joining = SyncFixture.Create("variant-join-" + Guid.NewGuid().ToString("N")[..8], "VariantSyncTestsJoin");
        await joining.InitializeAsync();
        try
        {
            var (fwData, crdt) = (joining.FwDataApi, joining.CrdtApi);
            await SetFieldWorksId(null);
            if (usedBefore) await crdt.UpdateVariantType(Free, new UpdateObjectInput<VariantType>().Set(t => t.Name["en"], "named in Lite"));
            (await crdt.GetVariantTypes().CountAsync()).Should().Be(7);
            await fwData.UpdateVariantType(Free, new UpdateObjectInput<VariantType>().Set(t => t.Name["en"], "named in FieldWorks"));
            UndoableUnitOfWorkHelper.DoUsingNewOrCurrentUOW("Do", "Undo", fwData.Cache.ActionHandlerAccessor,
                () => ((ILexEntryType)fwData.Cache.ServiceLocator.GetObject(Dialectal)).IsProtected = false);
            await fwData.DeleteVariantType(Dialectal);
            await SetFieldWorksId(fwData.ProjectId);

            await joining.SyncService.Import(crdt, fwData);
            var snapshot = await joining.RegenerateAndGetSnapshot();
            await joining.SyncService.Sync(crdt, fwData, snapshot);

            foreach (var api in new IMiniLcmApi[] { fwData, crdt })
            {
                var types = (await api.GetVariantTypes().ToArrayAsync()).ToDictionary(t => t.Id, t => t.Name["en"]);
                types.Should().HaveCount(6).And.NotContainKey(Dialectal);
                types[Free].Should().Be("named in FieldWorks");
            }

            async Task SetFieldWorksId(Guid? id)
            {
                await using var dbContext = await joining.Services.GetRequiredService<IDbContextFactory<LcmCrdtDbContext>>().CreateDbContextAsync();
                await dbContext.ProjectData.ExecuteUpdateAsync(p => p.SetProperty(d => d.FwProjectId, id));
                await joining.Services.GetRequiredService<CurrentProjectService>().RefreshProjectData();
            }
        }
        finally
        {
            await joining.DisposeAsync();
        }
    }

    /// <summary>In Lite the types are a set. FieldWorks keeps an order, which users can change there</summary>
    [Fact]
    public async Task TheOrderOfTypesInFieldWorks_IsNeverChanged()
    {
        await FwData.CreateVariant(Link(null, Free, Dialectal, Spelling));
        await Import();
        ReorderInFwData(Spelling, Free, Dialectal);
        await ShouldBeInSync();
        (await TypesOf(FwData, _variant)).Should().Equal(Spelling, Free, Dialectal);
        (await TypesOf(Crdt, _variant)).Should().Equal(Free, Dialectal, Spelling);

        var link = (await VariantOf(Crdt, _variant)).Single();
        await Crdt.UpdateVariant(link, link with { Types = [new() { Id = Plural }, .. link.Types.Where(t => t.Id != Free)] });
        await Sync();
        (await TypesOf(FwData, _variant)).Should().Equal(Spelling, Dialectal, Plural);

        // Removed and added again between two syncs: nothing to sync, so it keeps its place
        await Crdt.RemoveVariantType(link, Spelling);
        await Crdt.AddVariantType(link, Spelling);
        (await TypesOf(Crdt, _variant)).Should().Equal(Dialectal, Plural, Spelling);
        await ShouldBeInSync();
        (await TypesOf(FwData, _variant)).Should().Equal(Spelling, Dialectal, Plural);
    }

    /// <summary>The others read FieldWorks through liblcm. This one reads the saved project file</summary>
    [Fact]
    public async Task TheSavedProjectFile_KeepsTheOrderOfTypes()
    {
        var files = SyncFixture.Create("variant-file-" + Guid.NewGuid().ToString("N")[..8], "VariantSyncTestsFiles", mockFwProjectLoader: false);
        await files.InitializeAsync();
        try
        {
            var (fwData, crdt) = (files.FwDataApi, files.CrdtApi);
            var main = await fwData.CreateEntry(new() { LexemeForm = { { "en", "main" } }, Senses = [new Sense { Gloss = { { "en", "main" } } }] });
            var variant = await fwData.CreateEntry(new() { LexemeForm = { { "en", "variant" } } });
            // In an order of its own, not by id or in the list
            await fwData.CreateVariant(Variant.FromEntries(variant, main) with { Types = Refs(Spelling, Free, Dialectal) });
            await fwData.CreateVariant(Variant.FromEntries(variant, main, main.Senses[0].Id) with { Types = Refs(Plural, Dialectal, Free) });
            await files.SyncService.Import(crdt, fwData);
            await files.RegenerateAndGetSnapshot();
            fwData.Save();
            var imported = RefsInFile();
            imported.Should().HaveCount(2);

            var links = (await VariantOf(crdt, variant)).ToDictionary(v => v.MainSenseId is null ? "entry" : "sense");
            // The same set in another order, and a comment
            await crdt.UpdateVariant(links["entry"], links["entry"] with
            {
                Types = Refs(Dialectal, Free, Spelling),
                Comment = new() { { "en", new RichString("a comment", "en") } }
            });
            await Sync();
            TypesInFile(imported[0]).Should().Equal(Spelling, Free, Dialectal);
            RefsInFile()[0].ToString().Should().Contain("a comment");
            RefsInFile()[1].ToString().Should().Be(imported[1].ToString(), "nobody edited it");

            // Lite removes one and adds one, FieldWorks turns the other two around
            await crdt.RemoveVariantType(links["sense"], Dialectal);
            await crdt.AddVariantType(links["sense"], Spelling);
            UndoableUnitOfWorkHelper.DoUsingNewOrCurrentUOW("Do", "Undo", fwData.Cache.ActionHandlerAccessor, () =>
            {
                var types = fwData.EntriesRepository.GetObject(variant.Id).VariantEntryRefs.Last().VariantEntryTypesRS;
                var plural = types[0];
                types.RemoveAt(0);
                types.Add(plural);
            });
            await Sync();
            TypesInFile(imported[1]).Should().Equal(Free, Plural, Spelling);

            var synced = string.Join('\n', RefsInFile().Select(r => r.ToString()));
            (await Sync()).Should().Be(new SyncResult(0, 0));
            string.Join('\n', RefsInFile().Select(r => r.ToString())).Should().Be(synced);

            async Task<SyncResult> Sync()
            {
                var snapshots = files.Services.GetRequiredService<ProjectSnapshotService>();
                var result = await files.SyncService.Sync(crdt, fwData, (await snapshots.GetProjectSnapshot(fwData.Project))!);
                await files.RegenerateAndGetSnapshot();
                return result;
            }

            // The link to the entry first
            XElement[] RefsInFile()
            {
                // liblcm writes the file in the background
                var storage = fwData.Cache.ServiceLocator.DataSetup;
                storage.GetType().GetMethod("CompleteAllCommits", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)!.Invoke(storage, []);
                return [.. XDocument.Load(fwData.Project.FilePath).Descendants("rt")
                    .Where(e => e.Attribute("class")!.Value == "LexEntryRef")
                    .OrderBy(e => e.Element("ComponentLexemes")!.Element("objsur")!.Attribute("guid")!.Value != main.Id.ToString())];
            }

            Guid[] TypesInFile(XElement entryRef) => [.. RefsInFile()
                .Single(e => e.Attribute("guid")!.Value == entryRef.Attribute("guid")!.Value)
                .Element("VariantEntryTypes")!.Elements("objsur").Select(t => Guid.Parse(t.Attribute("guid")!.Value))];

            static List<VariantTypeRef> Refs(params Guid[] types) => [.. types.Select(t => new VariantTypeRef { Id = t })];
        }
        finally
        {
            await files.DisposeAsync();
        }
    }

    [Fact]
    public async Task ALinkThatGetsARefOfItsOwn_KeepsTheOrderOfTypesInFieldWorks()
    {
        var sharedRef = AddRef([Free, Dialectal], _main.Id, SenseId);
        await Import();
        ReorderInFwData(Dialectal, Free);

        await Crdt.AddVariantType((await VariantOf(Crdt, _variant)).Single(v => v.MainSenseId == SenseId), Spelling);
        await Sync();

        sharedRef.VariantEntryTypesRS.Select(t => t.Guid).Should().Equal(Dialectal, Free);
        LexVariant.VariantEntryRefs.Single(r => r != sharedRef).VariantEntryTypesRS.Select(t => t.Guid).Should().Equal(Dialectal, Free, Spelling);
        await ShouldBeInSync();
    }

    /// <summary>Another main entry is another link, so FieldWorks gets a new ref, with the order Lite knows</summary>
    [Fact]
    public async Task ALinkMovedToAnotherMainEntryInLite_TakesItsTypesAlong()
    {
        var other = await CreateEntry("other");
        await FwData.CreateVariant(Link(null, Spelling, Free, Dialectal));
        await Import();

        var link = (await VariantOf(Crdt, _variant)).Single();
        await Crdt.DeleteVariant(link);
        await Crdt.CreateVariant(link with { MainEntryId = other.Id });
        await Sync();

        (await VariantOf(FwData, _variant)).Single().MainEntryId.Should().Be(other.Id);
        (await TypesOf(FwData, _variant)).Should().Equal(Spelling, Free, Dialectal);
        await ShouldBeInSync();
    }

    [Theory]
    [InlineData(Side.FwData)]
    [InlineData(Side.Crdt)]
    public async Task ATypeRemovedOnOneSide_WhileTheOtherAddsOne_BothHappen(Side removingSide)
    {
        await FwData.CreateVariant(Link(null, Free, Dialectal));
        await Import();
        await Api(removingSide).RemoveVariantType((await VariantOf(Api(removingSide), _variant)).Single(), Free);
        var other = Api(Other(removingSide));
        var link = (await VariantOf(other, _variant)).Single();
        await other.AddVariantType(link, Spelling);
        // To the other side nothing changed, so it is still removed
        await other.RemoveVariantType(link, Free);
        await other.AddVariantType(link, Free);

        await Sync();

        (await TypesOf(FwData, _variant)).Should().Equal(Dialectal, Spelling);
        (await TypesOf(Crdt, _variant)).Should().BeEquivalentTo([Dialectal, Spelling]);
        await ShouldBeInSync();
    }

    [Fact]
    public async Task TheSameTypeAddedOnBothSides_IsThereOnce()
    {
        await FwData.CreateVariant(Link(null, Free));
        await Import();
        foreach (var api in new IMiniLcmApi[] { FwData, Crdt }) await api.AddVariantType((await VariantOf(api, _variant)).Single(), Spelling);

        await Sync();

        LexVariant.VariantEntryRefs.Single().VariantEntryTypesRS.Select(t => t.Guid).Should().Equal(Free, Spelling);
        (await TypesOf(Crdt, _variant)).Should().Equal(Free, Spelling);
        await ShouldBeInSync();
    }

    /// <summary>FLEx makes a link without a type "unspecified", and so does Lite when somebody adds one</summary>
    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public async Task TheSameLinkFromBothSides_IsNotUnspecifiedBesideARealType(bool unspecifiedInLite, bool unspecifiedInFieldWorks)
    {
        await Import();
        await Crdt.CreateVariant(Link(null, unspecifiedInLite ? VariantTypeRef.UnspecifiedId : Free));
        await FwData.CreateVariant(Link(null, unspecifiedInFieldWorks ? VariantTypeRef.UnspecifiedId : Free));

        await Sync();

        var expected = unspecifiedInLite && unspecifiedInFieldWorks ? VariantTypeRef.UnspecifiedId : Free;
        (await TypesOf(Crdt, _variant)).Should().Equal(expected);
        (await TypesOf(FwData, _variant)).Should().Equal(expected);
        await ShouldBeInSync();
    }

    [Theory]
    [InlineData(Side.FwData, "main")]
    [InlineData(Side.FwData, "variant")]
    [InlineData(Side.FwData, "sense")]
    [InlineData(Side.FwData, "link")]
    [InlineData(Side.Crdt, "main")]
    [InlineData(Side.Crdt, "variant")]
    [InlineData(Side.Crdt, "sense")]
    [InlineData(Side.Crdt, "link")]
    public async Task ADeletedEnd_TakesOnlyItsLinks(Side side, string deleted)
    {
        await FwData.CreateVariant(LinkWithEverything(SenseId));
        await FwData.CreateVariant(Link(OtherSenseId, Spelling));
        await Import();
        var typesAndComments = TypesAndComments();

        if (deleted == "main") await Api(side).DeleteEntry(_main.Id);
        if (deleted == "variant") await Api(side).DeleteEntry(_variant.Id);
        if (deleted == "sense") await Api(side).DeleteSense(_main.Id, SenseId);
        if (deleted == "link") await Api(side).DeleteVariant(Link(SenseId));
        await Sync();

        foreach (var api in new IMiniLcmApi[] { FwData, Crdt })
        {
            var (main, variant) = (await api.GetEntry(_main.Id), await api.GetEntry(_variant.Id));
            if (deleted == "main") main.Should().BeNull();
            else main!.Variants.Should().HaveCount(deleted == "variant" ? 0 : 1);
            if (deleted == "variant") variant.Should().BeNull();
            else variant!.VariantOf.Should().HaveCount(deleted == "main" ? 0 : 1);
        }
        // Like FLEx, it keeps the types and comment of a link whose main entry or sense is gone
        if (deleted != "variant") TypesAndComments().Should().Equal(deleted == "link" ? typesAndComments[1..] : typesAndComments);
        await ShouldBeInSync();

        string[] TypesAndComments() => [.. LexVariant.EntryRefsOS.Select(r =>
            $"{string.Join(" ", r.VariantEntryTypesRS.Select(t => t.Guid))} {r.Summary.AnalysisDefaultWritingSystem.Text} {r.HideMinorEntry}")];
    }

    [Theory]
    [InlineData(Side.FwData)]
    [InlineData(Side.Crdt)]
    public async Task ALinkAddedWhileTheOtherSideDeletesTheMainEntry_IsGone(Side deletingSide)
    {
        await Import();
        await Api(Other(deletingSide)).CreateVariant(Link(SenseId, Free));
        await Api(deletingSide).DeleteEntry(_main.Id);

        await Sync();

        (await VariantOf(Crdt, _variant)).Should().BeEmpty();
        // The link made in FieldWorks keeps its type there, the one made in Lite never gets there
        LexVariant.EntryRefsOS.Should().HaveCount(deletingSide == Side.Crdt ? 1 : 0)
            .And.OnlyContain(r => r.ComponentLexemesRS.Count == 0 && r.VariantEntryTypesRS.Single().Guid == Free);
        await ShouldBeInSync();
    }

    [Theory]
    [InlineData(Side.FwData)]
    [InlineData(Side.Crdt)]
    public async Task ALinkEditedOnOneSideAndDeletedOnTheOther_IsGone(Side deletingSide)
    {
        await FwData.CreateVariant(LinkWithEverything());
        await Import();
        var editing = Api(Other(deletingSide));
        var link = (await VariantOf(editing, _variant)).Single();
        await editing.UpdateVariant(link, link with { HideMinorEntry = false, Types = [new() { Id = Spelling }] });
        await Api(deletingSide).DeleteVariant(link);

        await Sync();

        (await VariantOf(Crdt, _variant)).Should().BeEmpty();
        (await VariantOf(FwData, _variant)).Should().BeEmpty();
        await ShouldBeInSync();
    }

    [Theory]
    [InlineData(Side.FwData)]
    [InlineData(Side.Crdt)]
    public async Task ALinkToASenseThatMoved_KeepsItsTypesAndComment(Side side)
    {
        await FwData.CreateVariant(LinkWithEverything(SenseId));
        var newOwner = await CreateEntry("new owner");
        await Import();
        await Api(side).MoveSense(newOwner.Id, SenseId, new BetweenPosition(null, null), MoveKind.Reparent);

        await Sync();
        await Sync();

        foreach (var api in new IMiniLcmApi[] { FwData, Crdt })
        {
            var link = (await VariantOf(api, _variant)).Should().ContainSingle().Subject;
            link.Key().Should().Be((_variant.Id, newOwner.Id, SenseId));
            link.Types.Select(t => t.Id).Should().Equal(Free, Dialectal);
            link.HideMinorEntry.Should().BeTrue();
            link.Comment["en"].GetPlainText().Should().Be("a comment");
        }
        await ShouldBeInSync();
    }

    [Fact]
    public async Task ALinkDeletedInTheCrdtAfterItsSenseMoved_StaysDeleted()
    {
        await FwData.CreateVariant(LinkWithEverything(SenseId));
        var newOwner = await CreateEntry("new owner");
        await Import();
        await Crdt.MoveSense(newOwner.Id, SenseId, new BetweenPosition(null, null), MoveKind.Reparent);
        await Crdt.DeleteVariant((await VariantOf(Crdt, _variant)).Single());

        await Sync();
        await Sync();

        (await VariantOf(FwData, _variant)).Should().BeEmpty();
        (await VariantOf(Crdt, _variant)).Should().BeEmpty();
        await ShouldBeInSync();
    }

    /// <summary>
    /// The sync replaces a link that has the wrong entry. If a move of its sense that is older than the link arrives after that,
    /// the replaced link gets the right entry too, so the new one would be dropped as a duplicate if it was added first.
    /// </summary>
    [Fact]
    public async Task ARepairedLink_SurvivesAnOlderSenseMoveThatArrivesLater()
    {
        var newOwner = await CreateEntry("new owner");
        await Import();
        var dataModel = fixture.Services.GetRequiredService<DataModel>();
        await using var device = LcmCrdt.Tests.MiniLcmApiFixture.Create(seedWs: false);
        await device.InitializeAsync();
        await device.DataModel.SyncWith(dataModel);
        await device.Api.MoveSense(newOwner.Id, SenseId, new BetweenPosition(null, null), MoveKind.Reparent);

        await Crdt.CreateVariant(LinkWithEverything(SenseId));
        await Sync();
        await FwData.MoveSense(newOwner.Id, SenseId, new BetweenPosition(null, null), MoveKind.Reparent);
        await Sync();
        await device.DataModel.SyncWith(dataModel);
        await Sync();

        foreach (var api in new IMiniLcmApi[] { FwData, Crdt })
        {
            var link = (await VariantOf(api, _variant)).Should().ContainSingle().Subject;
            link.Key().Should().Be((_variant.Id, newOwner.Id, SenseId));
            link.Types.Should().HaveCount(2);
        }
        await ShouldBeInSync();
    }

    /// <summary>The first sync of a project from before variants must never write to FieldWorks</summary>
    [Fact]
    public async Task ASnapshotFromBeforeVariants_BringsFieldWorksVariantsWithoutChangingFieldWorks()
    {
        await Import();
        await MakeSnapshotOld();
        await FwData.CreateVariant(LinkWithEverything());
        await FwData.CreateVariant(Link(SenseId));
        var type = await FwData.CreateVariantType(new() { Id = Guid.NewGuid(), Name = new() { { "en", "custom" } } });

        var result = await Sync();

        result.FwdataChanges.Should().Be(0);
        (await VariantOf(Crdt, _variant)).Should().HaveCount(2);
        (await Crdt.GetVariantType(type.Id)).Should().NotBeNull();
        await ShouldBeInSync();
    }

    /// <summary>FieldWorks wins, and nothing that only one side has is lost</summary>
    [Theory]
    [InlineData("new link")]
    [InlineData("old snapshot")]
    [InlineData("added offline before the synced one")]
    public async Task TheSameLinkFromBothSides_KeepsTheTypesAndCommentsOfBoth(string how)
    {
        var lite = Link(null, Free, Spelling) with { Comment = new() { { "en", new RichString("Lite", "en") }, { "fr", new RichString("only Lite", "fr") } } };
        await Import();
        if (how == "added offline before the synced one")
        {
            var dataModel = fixture.Services.GetRequiredService<DataModel>();
            await using var device = LcmCrdt.Tests.MiniLcmApiFixture.Create(seedWs: false);
            await device.InitializeAsync();
            await device.DataModel.SyncWith(dataModel);
            await device.Api.CreateVariant(lite);
            await FwData.CreateVariant(LinkWithEverything());
            await Sync();
            await device.DataModel.SyncWith(dataModel);
        }
        else
        {
            await FwData.CreateVariant(LinkWithEverything());
            await Crdt.CreateVariant(lite);
            if (how == "old snapshot") await MakeSnapshotOld();
        }

        await Sync();

        var merged = (await VariantOf(FwData, _variant)).Should().ContainSingle().Subject;
        merged.Types.Select(t => t.Id).Should().BeEquivalentTo([Free, Dialectal, Spelling]);
        merged.HideMinorEntry.Should().BeTrue();
        merged.Comment["en"].GetPlainText().Should().Be("a comment");
        merged.Comment["fr"].GetPlainText().Should().Be("only Lite");
        await ShouldBeInSync();
    }

    [Fact]
    public async Task TheSameTypeFromBothSides_KeepsTheNamesOfBoth()
    {
        await Import();
        var id = Guid.NewGuid();
        await FwData.CreateVariantType(new() { Id = id, Name = new() { { "en", "FieldWorks" } } });
        await Crdt.CreateVariantType(new() { Id = id, Name = new() { { "en", "Lite" }, { "fr", "only Lite" } } });

        await Sync();

        (await FwData.GetVariantType(id))!.Name.Values.Values.Should().BeEquivalentTo("FieldWorks", "only Lite");
        await ShouldBeInSync();
    }

    [Theory]
    [InlineData(Side.FwData)]
    [InlineData(Side.Crdt)]
    public async Task ALinkWhoseSenseMovesIntoTheVariant_DoesntStopTheSync(Side side)
    {
        await FwData.CreateVariant(LinkWithEverything(SenseId));
        await Import();
        await Api(side).MoveSense(_variant.Id, SenseId, new BetweenPosition(null, null), MoveKind.Reparent);

        await Sync();
        await Sync();

        (await VariantOf(Crdt, _variant)).Should().BeEmpty();
        LexVariant.EntryRefsOS.Should().ContainSingle("FieldWorks keeps what only it can hold");
        await ShouldBeInSync();
    }

    [Fact]
    public async Task ASnapshotFromBeforeVariants_WithLiteLinks_KeepsBoth()
    {
        await FwData.CreateVariant(LinkWithEverything());
        await FwData.CreateVariant(Link(SenseId, Spelling));
        await Import();
        await Crdt.DeleteVariant(Link(SenseId));
        await Crdt.CreateVariant(Link(OtherSenseId));
        var type = await Crdt.CreateVariantType(new() { Id = Guid.NewGuid(), Name = new() { { "en", "made in Lite" } } });
        await MakeSnapshotOld();

        await Sync();

        var links = await VariantOf(FwData, _variant);
        links.Should().HaveCount(3);
        (await FwData.GetVariantType(type.Id)).Should().NotBeNull();
        await ShouldBeInSync();
    }

    private async Task MakeSnapshotOld()
    {
        var path = ProjectSnapshotService.SnapshotPath(FwData.Project);
        var json = JsonNode.Parse(await File.ReadAllTextAsync(path))!.AsObject();
        json.Remove(nameof(ProjectSnapshot.VariantTypes)).Should().BeTrue();
        foreach (var entry in json[nameof(ProjectSnapshot.Entries)]!.AsArray())
        {
            entry!.AsObject().Remove(nameof(Entry.VariantOf)).Should().BeTrue();
            entry.AsObject().Remove(nameof(Entry.Variants)).Should().BeTrue();
        }
        await File.WriteAllTextAsync(path, json.ToJsonString());
    }

    [Fact]
    public async Task ATypeNobodyKnows_StaysInTheCrdtAndDoesntReachFieldWorks()
    {
        await Import();
        var unknown = Guid.NewGuid();
        await fixture.Services.GetRequiredService<DataModel>().AddChange(Guid.NewGuid(),
            new AddVariantChange(Guid.NewGuid(), _variant.Id, _main.Id, types: [new() { Id = unknown }, new() { Id = Free }]));

        await Sync();

        (await TypesOf(FwData, _variant)).Should().Equal(Free);
        await SyncShouldChangeNothing();
        (await TypesOf(Crdt, _variant)).Should().Equal(unknown, Free);
    }

    [Theory]
    [InlineData(Side.FwData)]
    [InlineData(Side.Crdt)]
    public async Task ADeletedType_IsTakenOffLinksButItsSubTypesStay(Side side)
    {
        var parent = await FwData.CreateVariantType(new() { Id = Guid.NewGuid(), Name = new() { { "en", "parent" } } });
        var child = await FwData.CreateVariantType(new() { Id = Guid.NewGuid(), Name = new() { { "en", "child" } } });
        InFwData(() => ((ILexEntryType)FwData.Cache.ServiceLocator.GetObject(parent.Id)).SubPossibilitiesOS
            .Add((ILexEntryType)FwData.Cache.ServiceLocator.GetObject(child.Id)));
        await FwData.CreateVariant(Link(null, parent.Id, child.Id));
        await Import();

        await Api(side).DeleteVariantType(parent.Id);
        await Sync();

        foreach (var api in new IMiniLcmApi[] { FwData, Crdt })
        {
            (await api.GetVariantType(parent.Id)).Should().BeNull();
            (await api.GetVariantType(child.Id)).Should().NotBeNull();
            (await TypesOf(api, _variant)).Should().Equal(child.Id);
        }
        await ShouldBeInSync();
    }

    [Theory]
    [InlineData(Side.FwData)]
    [InlineData(Side.Crdt)]
    public async Task ATypeDeletedOnOneSide_WhileTheOtherRenamesAndUsesIt_IsGone(Side side)
    {
        var type = await FwData.CreateVariantType(new() { Id = Guid.NewGuid(), Name = new() { { "en", "type" } } });
        await FwData.CreateVariant(Link(null, type.Id, Free));
        await Import();

        await Api(side).DeleteVariantType(type.Id);
        await Api(Other(side)).UpdateVariantType(type, type with { Name = new() { { "en", "renamed" } } });
        await Api(Other(side)).CreateVariant(Link(SenseId, type.Id, Dialectal));
        await Sync();

        foreach (var api in new IMiniLcmApi[] { FwData, Crdt })
        {
            (await api.GetVariantType(type.Id)).Should().BeNull();
            (await VariantOf(api, _variant)).Select(v => (v.MainSenseId, v.Types.Single().Id)).Should()
                .BeEquivalentTo(new (Guid?, Guid)[] { (null, Free), (SenseId, Dialectal) });
        }
        await ShouldBeInSync();
    }

    [Theory]
    [InlineData(Side.FwData)]
    [InlineData(Side.Crdt)]
    public async Task ARenamedType_Syncs(Side side)
    {
        await Import();
        var type = (await Api(side).GetVariantType(Dialectal))!;
        await Api(side).UpdateVariantType(type, type with { Name = new() { { "en", "renamed" } } });

        await Sync();

        (await Api(Other(side)).GetVariantType(Dialectal))!.Name["en"].Should().Be("renamed");
        await ShouldBeInSync();
        // the types of the project are shared by all tests
        await FwData.UpdateVariantType((await FwData.GetVariantType(Dialectal))!, type);
        await Sync();
    }

    [Fact]
    public async Task AProtectedTypeDeletedInTheCrdt_ComesBackOnItsLinks()
    {
        await FwData.CreateVariant(Link(null, Free, Spelling, Dialectal));
        await Import();

        await Crdt.DeleteVariantType(Spelling);
        await Sync();
        (await TypesOf(FwData, _variant)).Should().Equal(Free, Spelling, Dialectal);
        await Sync();

        (await TypesOf(Crdt, _variant)).Should().Equal(Free, Dialectal, Spelling);
        await ShouldBeInSync();
    }

    [Theory]
    [InlineData(Side.FwData)]
    [InlineData(Side.Crdt)]
    public async Task OneOfTwoTargetsInOneRef_CanBeEdited(Side side)
    {
        var sharedRef = AddRef([Dialectal], _main.Id, SenseId);
        InFwData(() => sharedRef.HideMinorEntry = 2);
        await Import();
        await SyncShouldChangeNothing();

        await Api(side).AddVariantType((await VariantOf(Api(side), _variant)).Single(v => v.MainSenseId == SenseId), Spelling);
        await Sync();

        LexVariant.EntryRefsOS.Should().HaveCount(2);
        LexVariant.EntryRefsOS.Should().OnlyContain(r => r.HideMinorEntry == 2);
        var links = await VariantOf(Crdt, _variant);
        links.Single(v => v.MainSenseId is null).Types.Select(t => t.Id).Should().Equal(Dialectal);
        links.Single(v => v.MainSenseId == SenseId).Types.Select(t => t.Id).Should().Equal(Dialectal, Spelling);
        await ShouldBeInSync();
    }

    [Fact]
    public async Task SeveralRefsToOneTarget_Settle()
    {
        AddRef([Free], _main.Id, SenseId);
        AddRef([Dialectal], _main.Id);
        AddRef([Spelling], _main.Id);
        AddRef([]);
        await Import();
        await SyncShouldChangeNothing();
        var link = (await VariantOf(Crdt, _variant)).Single(v => v.MainSenseId is null);
        link.Types.Should().ContainSingle(t => t.Id == Free);

        await Crdt.UpdateVariant(link, link with { Types = [new() { Id = Dialectal }], HideMinorEntry = true });
        await Sync();

        LexVariant.EntryRefsOS.Should().HaveCount(5, "the link left the shared ref");
        await ShouldBeInSync();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ALoopThroughASense_StaysInFieldWorks(bool throughComponent)
    {
        var third = await CreateEntry("third");
        // the order liblcm accepts
        await FwData.CreateVariant(Link(SenseId, Free));
        if (throughComponent) await FwData.CreateComplexFormComponent(ComplexFormComponent.FromEntries(_main, third));
        else await FwData.CreateVariant(Variant.FromEntries(_main, third));
        await FwData.CreateVariant(Variant.FromEntries(third, _variant));

        await Import();
        await SyncShouldChangeNothing();
        await ShouldBeInSync();

        (await VariantOf(FwData, _variant)).Should().ContainSingle();
        (await VariantOf(FwData, third)).Should().ContainSingle();
        (await FwData.GetEntry(third.Id))!.Variants.Should().HaveCount(throughComponent ? 0 : 1);
        (await FwData.GetEntry(third.Id))!.ComplexForms.Should().HaveCount(throughComponent ? 1 : 0);
    }

    [Fact]
    public async Task ALinkLiblcmRefuses_IsRemovedFromTheCrdtByTheNextSync()
    {
        await FwData.CreateVariant(Link(SenseId, Free));
        await Import();
        await Crdt.CreateVariant(Variant.FromEntries(_main, _variant));

        await Sync();
        (await VariantOf(FwData, _main)).Should().BeEmpty();
        await Sync();

        (await VariantOf(Crdt, _main)).Should().BeEmpty();
        (await VariantOf(FwData, _variant)).Should().ContainSingle();
        await ShouldBeInSync();
    }

    /// <summary>Links are removed before any are added: the new link closes a loop until the old one is gone</summary>
    [Theory]
    [InlineData(Side.FwData, true)]
    [InlineData(Side.FwData, false)]
    [InlineData(Side.Crdt, true)]
    [InlineData(Side.Crdt, false)]
    public async Task ALinkTurnedAroundIntoTheOtherKind_Syncs(Side side, bool toComponent)
    {
        // one sorts before and one after the main entry, so it can't depend on the order of the entries
        Entry[] others = [await CreateEntry("a"), await CreateEntry("z")];
        foreach (var other in others)
        {
            if (toComponent) await FwData.CreateVariant(Variant.FromEntries(_main, other));
            else await FwData.CreateComplexFormComponent(ComplexFormComponent.FromEntries(_main, other));
        }
        await Import();

        foreach (var other in others)
        {
            if (toComponent)
            {
                await Api(side).DeleteVariant(Variant.FromEntries(_main, other));
                await Api(side).CreateComplexFormComponent(ComplexFormComponent.FromEntries(other, _main));
            }
            else
            {
                await Api(side).DeleteComplexFormComponent((await Api(side).GetEntry(_main.Id))!.Components.Single(c => c.ComponentEntryId == other.Id));
                await Api(side).CreateVariant(Variant.FromEntries(other, _main));
            }
        }
        await Sync();

        var main = (await FwData.GetEntry(_main.Id))!;
        (main.Components.Count + main.VariantOf.Count).Should().Be(0);
        main.ComplexForms.Should().HaveCount(toComponent ? 2 : 0);
        main.Variants.Should().HaveCount(toComponent ? 0 : 2);
        // liblcm gives a new complex form the type "Unspecified Complex Form", which this one brings to the CRDT
        await Sync();
        await ShouldBeInSync();
    }

    /// <summary>The CRDT must never drop a link that FieldWorks holds, in whatever order they are imported</summary>
    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public async Task RandomLinks_AllArriveInTheCrdt(int seed)
    {
        var random = new Random(seed);
        var entries = new List<Entry>();
        for (var i = 0; i < 8; i++) entries.Add(await CreateEntry("random"));
        for (var i = 0; i < 40; i++)
        {
            var (owner, target) = (entries[random.Next(8)], entries[random.Next(8)]);
            Guid? senseId = random.Next(2) == 0 ? target.Senses[random.Next(2)].Id : null;
            if (random.Next(2) == 0) await FwData.SubmitCreateVariant(Variant.FromEntries(owner, target, senseId) with { Types = [new() { Id = Free }] });
            else await FwData.SubmitCreateComplexFormComponent(ComplexFormComponent.FromEntries(owner, target, senseId));
        }
        (await FwData.GetAllEntries().SumAsync(e => e.VariantOf.Count)).Should().BeGreaterThan(5);

        await Import();
        await ShouldBeInSync();

        await MakeSnapshotOld();
        foreach (var link in await Crdt.GetAllEntries().SelectMany(e => e.VariantOf).ToArrayAsync()) await Crdt.DeleteVariant(link);
        (await Sync()).FwdataChanges.Should().Be(0);
        await ShouldBeInSync();
    }

    /// <summary>FieldWorks moved the sense and edited the link, Lite edited the link: nothing of either is lost</summary>
    [Fact]
    public async Task ALinkToASenseThatMovedInFieldWorks_KeepsTheEditsOfBothSides()
    {
        await FwData.CreateVariant(Link(SenseId, Free));
        var newOwner = await CreateEntry("new owner");
        await Import();
        var link = (await VariantOf(Crdt, _variant)).Single();
        await Crdt.AddVariantType(link, Spelling);
        await Crdt.UpdateVariant(link, link with { Comment = new() { { "en", new RichString("from Lite", "en") } } });
        await FwData.AddVariantType(link, Dialectal);
        await FwData.MoveSense(newOwner.Id, SenseId, new BetweenPosition(null, null), MoveKind.Reparent);

        await Sync();

        foreach (var api in new IMiniLcmApi[] { FwData, Crdt })
        {
            var synced = (await VariantOf(api, _variant)).Should().ContainSingle().Subject;
            synced.Key().Should().Be((_variant.Id, newOwner.Id, SenseId));
            synced.Types.Select(t => t.Id).Should().BeEquivalentTo([Free, Spelling, Dialectal]);
            synced.Comment["en"].GetPlainText().Should().Be("from Lite");
        }
        await ShouldBeInSync();
    }

    /// <summary>Lite moved the sense, FieldWorks deleted, edited or added links to it: they aren't under the same entry anymore</summary>
    [Fact]
    public async Task LinksChangedInFieldWorks_ToASenseThatMovedInLite_KeepTheChanges()
    {
        var newOwner = await CreateEntry("new owner");
        var third = await CreateEntry("third");
        await FwData.CreateVariant(LinkWithEverything(SenseId));
        await FwData.CreateVariant(Link(OtherSenseId, Free));
        var first = await FwData.CreateComplexFormComponent(ComplexFormComponent.FromEntries(third, _main, SenseId));
        var second = await FwData.CreateComplexFormComponent(ComplexFormComponent.FromEntries(third, _main, OtherSenseId));
        await Import();
        await Sync(); // FieldWorks gave the new complex form a type

        foreach (var senseId in new[] { SenseId, OtherSenseId })
            await Crdt.MoveSense(newOwner.Id, senseId, new BetweenPosition(null, null), MoveKind.Reparent);
        await FwData.DeleteVariant(Link(SenseId));
        var link = (await VariantOf(FwData, _variant)).Single();
        await FwData.UpdateVariant(link, link with
        {
            Types = [new() { Id = Dialectal }],
            Comment = new() { { "en", new RichString("from FieldWorks", "en") } },
        });
        await FwData.DeleteComplexFormComponent(first);
        await FwData.CreateVariant(Variant.FromEntries(third, _main, SenseId));

        await Sync();

        foreach (var api in new IMiniLcmApi[] { FwData, Crdt })
        {
            var synced = (await VariantOf(api, _variant)).Should().ContainSingle().Subject;
            synced.Key().Should().Be((_variant.Id, newOwner.Id, OtherSenseId));
            synced.Types.Select(t => t.Id).Should().Equal(Dialectal);
            synced.Comment["en"].GetPlainText().Should().Be("from FieldWorks");
            (await VariantOf(api, third)).Should().ContainSingle().Which.Key().Should().Be((third.Id, newOwner.Id, SenseId));
            (await api.GetEntry(third.Id))!.Components.Should().ContainSingle().Which.ComponentSenseId.Should().Be(second.ComponentSenseId);
        }
        await ShouldBeInSync();
    }

    /// <summary>What "Merge entries" does in FLEx: the senses move to the entry that stays, the other entry goes</summary>
    [Theory]
    [InlineData(Side.FwData, false)]
    [InlineData(Side.FwData, true)]
    [InlineData(Side.Crdt, false)]
    public async Task ASenseThatMovesOutOfAnEntryThatIsThenDeleted_KeepsItsLinks(Side side, bool mergeWithLiblcm)
    {
        await FwData.CreateVariant(LinkWithEverything(SenseId));
        var complexForm = await FwData.CreateEntry(new() { LexemeForm = { { "en", "complex form" } } });
        await FwData.CreateComplexFormComponent(ComplexFormComponent.FromEntries(complexForm, _main, OtherSenseId));
        var survivor = await CreateEntry("survivor");
        await Import();
        var refId = LexVariant.VariantEntryRefs.Single().Guid;

        if (mergeWithLiblcm)
        {
            InFwData(() => FwData.EntriesRepository.GetObject(survivor.Id).MergeObject(FwData.EntriesRepository.GetObject(_main.Id), true));
        }
        else
        {
            await Api(side).MoveSense(survivor.Id, SenseId, new BetweenPosition(null, null), MoveKind.Reparent);
            await Api(side).MoveSense(survivor.Id, OtherSenseId, new BetweenPosition(null, null), MoveKind.Reparent);
            await Api(side).DeleteEntry(_main.Id);
        }

        await Sync();

        foreach (var api in new IMiniLcmApi[] { FwData, Crdt })
        {
            (await api.GetEntry(_main.Id)).Should().BeNull();
            var link = (await VariantOf(api, _variant)).Should().ContainSingle().Subject;
            link.Key().Should().Be((_variant.Id, survivor.Id, SenseId));
            link.Types.Select(t => t.Id).Should().Equal(Free, Dialectal);
            link.Comment["en"].GetPlainText().Should().Be("a comment");
            var component = (await api.GetEntry(complexForm.Id))!.Components.Should().ContainSingle().Subject;
            (component.ComponentEntryId, component.ComponentSenseId).Should().Be((survivor.Id, OtherSenseId));
        }
        // the ref was never taken away, so what Lite doesn't know of it is still there
        LexVariant.VariantEntryRefs.Single().Guid.Should().Be(refId);
        await ShouldBeInSync();
    }

    /// <summary>The snapshot is saved last. When a sync stops before that, the next one starts from the old snapshot again</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ASyncThatStoppedHalfWay_CanRunAgain(bool fieldWorksWasSaved)
    {
        var newOwner = await CreateEntry("new owner");
        await FwData.CreateVariant(Link(SenseId, Free));
        await FwData.CreateVariant(Link(OtherSenseId, Free));
        await FwData.CreateVariant(Link(newOwner.Senses[0].Id));
        await Import();
        var snapshot = await SavedSnapshot();
        await FwData.MoveSense(newOwner.Id, SenseId, new BetweenPosition(null, null), MoveKind.Reparent);
        await FwData.DeleteVariant(Link(newOwner.Senses[0].Id) with { MainEntryId = newOwner.Id });
        await FwData.CreateVariant(LinkWithEverything());
        var liteLink = (await VariantOf(Crdt, _variant)).Single(v => v.MainSenseId == OtherSenseId);
        await Crdt.RemoveVariantType(liteLink, Free);
        await Crdt.AddVariantType(liteLink, Spelling);
        await Crdt.DeleteVariant((await VariantOf(Crdt, _variant)).Single(v => v.MainSenseId == SenseId));

        if (fieldWorksWasSaved) await fixture.SyncService.Sync(Crdt, FwData, snapshot);
        else await EntrySync.SyncFull(snapshot.Entries, await FwData.GetAllEntries().ToArrayAsync(), Crdt);
        await Sync();

        var links = await VariantOf(FwData, _variant);
        links.Select(l => (l.MainSenseId, string.Join(',', l.Types.Select(t => t.Id)))).Should().BeEquivalentTo(
            new (Guid?, string)[] { (null, $"{Free},{Dialectal}"), (OtherSenseId, $"{Spelling}") });
        await ShouldBeInSync();
    }

    /// <summary>FieldWorks leaves the survivor of a merge in the complex form twice</summary>
    [Fact]
    public async Task AComponentThatAMergeDoubled_CanBeRemovedInLite()
    {
        var merged = await CreateEntry("merged");
        await FwData.CreateComplexFormComponent(ComplexFormComponent.FromEntries(_variant, _main));
        await FwData.CreateComplexFormComponent(ComplexFormComponent.FromEntries(_variant, merged));
        InFwData(() => FwData.EntriesRepository.GetObject(_main.Id).MergeObject(FwData.EntriesRepository.GetObject(merged.Id), true));
        LexVariant.ComplexFormEntryRefs.SelectMany(r => r.ComponentLexemesRS).Should().HaveCount(2, "otherwise this tests nothing");
        await Import();
        await Sync();

        await Crdt.DeleteComplexFormComponent((await Crdt.GetEntry(_variant.Id))!.Components.Single());
        await Sync();
        await Sync();

        (await Crdt.GetEntry(_variant.Id))!.Components.Should().BeEmpty();
        await ShouldBeInSync();
    }

    /// <summary>Earlier versions could leave that in a project</summary>
    [Fact]
    public async Task AComplexFormTypeThatIsThereTwice_CanBeTakenOffInLite()
    {
        var type = await FwData.CreateComplexFormType(new() { Id = Guid.NewGuid(), Name = new() { { "en", "type" } } });
        await FwData.AddComplexFormType(_variant.Id, type.Id);
        var types = LexVariant.ComplexFormEntryRefs.Single().ComplexEntryTypesRS;
        InFwData(() => types.Add(types[0]));
        types.Should().HaveCount(2, "otherwise this tests nothing");
        await Import();
        await Sync();
        (await Crdt.GetEntry(_variant.Id))!.ComplexFormTypes.Should().ContainSingle();

        await Crdt.RemoveComplexFormType(_variant.Id, type.Id);
        await Sync();
        await Sync();

        types.Should().BeEmpty();
        (await Crdt.GetEntry(_variant.Id))!.ComplexFormTypes.Should().BeEmpty();
        await ShouldBeInSync();
    }

    /// <summary>The next sync takes the entry for a new one, although Lite has it already</summary>
    [Fact]
    public async Task LinksAddedToANewEntryAfterASyncThatStopped_Stay()
    {
        await Import();
        var entry = await Crdt.CreateEntry(new() { LexemeForm = { { "en", "new" } } });
        await fixture.SyncService.Sync(Crdt, FwData, await SavedSnapshot());
        await Crdt.CreateVariant(Variant.FromEntries(entry, _main, SenseId));
        await Crdt.CreateComplexFormComponent(ComplexFormComponent.FromEntries(entry, _main));

        await Sync();
        await Sync(); // FieldWorks gave the new complex form a type

        foreach (var api in new IMiniLcmApi[] { FwData, Crdt })
        {
            (await VariantOf(api, entry)).Should().ContainSingle();
            (await api.GetEntry(entry.Id))!.Components.Should().ContainSingle();
        }
        await ShouldBeInSync();
    }

    /// <summary>Lite has the new entry and its links from the sync that stopped, but the saved snapshot doesn't</summary>
    [Fact]
    public async Task LinksOfANewEntryChangedAfterASyncThatStopped_KeepTheChangesOfBothSides()
    {
        var other = await CreateEntry("other");
        await Import();
        var entry = await FwData.CreateEntry(new() { LexemeForm = { { "en", "new" } } });
        var link = await FwData.CreateVariant(Variant.FromEntries(entry, _main));
        await FwData.CreateComplexFormComponent(ComplexFormComponent.FromEntries(entry, _main));
        await FwData.CreateComplexFormComponent(ComplexFormComponent.FromEntries(entry, other));
        await fixture.SyncService.Sync(Crdt, FwData, await SavedSnapshot());
        await FwData.UpdateVariant(link, link with { Comment = new() { { "en", new RichString("a comment", "en") } } });
        await FwData.AddVariantType(link, Free);
        await Crdt.AddVariantType((await VariantOf(Crdt, entry)).Single(), Dialectal);

        await Sync();
        await Sync();

        foreach (var api in new IMiniLcmApi[] { FwData, Crdt })
        {
            var synced = (await VariantOf(api, entry)).Single();
            synced.Comment.Should().ContainKey("en");
            synced.Types.Select(t => t.Id).Should().BeEquivalentTo([Free, Dialectal]);
            (await api.GetEntry(entry.Id))!.Components.Select(c => c.ComponentEntryId).Should().Equal(_main.Id, other.Id);
        }
        await ShouldBeInSync();
    }

    /// <summary>
    /// An older app added a link again after its sense had moved. Its sync saved both, and FieldWorks has only one
    /// </summary>
    [Fact]
    public async Task ASnapshotWithTheSameLinkUnderTheOldEntry_ChangesNothing()
    {
        await FwData.CreateVariant(Link(SenseId, Free));
        await FwData.CreateComplexFormComponent(ComplexFormComponent.FromEntries(_variant, _main, SenseId));
        var oldOwner = await CreateEntry("old owner");
        await Import();
        await Sync(); // FieldWorks gave the new complex form a type
        var snapshot = await SavedSnapshot();
        var both = snapshot.Entries.Select(e => e.Id == _variant.Id
            ? e with
            {
                Components = [e.Components.Single() with { ComponentEntryId = oldOwner.Id }, .. e.Components],
            }
            : e).ToArray();

        var result = await fixture.SyncService.Sync(Crdt, FwData, snapshot with { Entries = both });

        result.Should().Be(new SyncResult(0, 0));
        foreach (var api in new IMiniLcmApi[] { FwData, Crdt })
        {
            (await VariantOf(api, _variant)).Should().ContainSingle();
            (await api.GetEntry(_variant.Id))!.Components.Should().ContainSingle();
        }
        await ShouldBeInSync();
    }

    /// <summary>The place and the types under the old entry are out of date. The CRDT keeps the link under the sense's entry</summary>
    [Fact]
    public async Task ASnapshotWithTheSameLinkUnderTheOldEntry_KeepsWhatFieldWorksChangedSince()
    {
        await FwData.CreateVariant(Link(SenseId, Free, Dialectal));
        var (oldOwner, other) = (await CreateEntry("old owner"), await CreateEntry("other"));
        var otherComponent = await FwData.CreateComplexFormComponent(ComplexFormComponent.FromEntries(_variant, other));
        var component = await FwData.CreateComplexFormComponent(ComplexFormComponent.FromEntries(_variant, _main, SenseId));
        await Import();
        await Sync();
        var snapshot = await SavedSnapshot();
        var both = snapshot.Entries.Select(e => e.Id == _variant.Id
            ? e with
            {
                Components = [e.Components.Single(c => c.ComponentSenseId == SenseId) with { ComponentEntryId = oldOwner.Id, Order = 0.5 }, .. e.Components],
            }
            : e).ToArray();
        await FwData.MoveComplexFormComponent(component, new BetweenPosition<ComplexFormComponent>(null, otherComponent));
        await FwData.RemoveVariantType(Link(SenseId), Free);

        await fixture.SyncService.Sync(Crdt, FwData, snapshot with { Entries = both });
        await fixture.RegenerateAndGetSnapshot();

        foreach (var api in new IMiniLcmApi[] { FwData, Crdt })
        {
            (await api.GetEntry(_variant.Id))!.Components.Select(c => c.ComponentEntryId).Should().Equal(_main.Id, other.Id);
            (await TypesOf(api, _variant)).Should().Equal(Dialectal);
        }
        await ShouldBeInSync();
    }

    /// <summary>The device that moved the sense didn't know the links, and the one that added them didn't know the move</summary>
    [Fact]
    public async Task LinksAddedWhileTheSenseMovedElsewhere_FollowItInTheNextSync()
    {
        var newOwner = await CreateEntry("new owner");
        await Import();
        var dataModel = fixture.Services.GetRequiredService<DataModel>();
        await using var device = LcmCrdt.Tests.MiniLcmApiFixture.Create(seedWs: false);
        await device.InitializeAsync();
        await device.DataModel.SyncWith(dataModel);
        await device.Api.CreateVariant(Link(SenseId, Dialectal));
        await device.Api.CreateComplexFormComponent(ComplexFormComponent.FromEntries(_variant, _main, OtherSenseId));
        await Crdt.MoveSense(newOwner.Id, SenseId, new BetweenPosition(null, null), MoveKind.Reparent);
        await Crdt.MoveSense(newOwner.Id, OtherSenseId, new BetweenPosition(null, null), MoveKind.Reparent);
        await device.DataModel.SyncWith(dataModel);
        (await VariantOf(Crdt, _variant)).Single().MainEntryId.Should().Be(newOwner.Id, "only the component waits for the sync");

        await Sync();
        await Sync(); // FieldWorks gave the new complex form a type
        await ShouldBeInSync();
        await Crdt.DeleteEntry(_main.Id);
        await Sync();

        foreach (var api in new IMiniLcmApi[] { FwData, Crdt })
        {
            (await VariantOf(api, _variant)).Should().ContainSingle().Which.Key().Should().Be((_variant.Id, newOwner.Id, SenseId));
            (await api.GetEntry(_variant.Id))!.Components.Should().ContainSingle().Which.ComponentEntryId.Should().Be(newOwner.Id);
        }
        await ShouldBeInSync();
    }

    /// <summary>Each side moves it to another entry</summary>
    [Fact]
    public async Task ASenseMovedOnBothSides_KeepsOneLink()
    {
        await FwData.CreateVariant(LinkWithEverything(SenseId));
        var (inFwData, inLite) = (await CreateEntry("moved in FieldWorks"), await CreateEntry("moved in Lite"));
        await Import();
        var refId = LexVariant.VariantEntryRefs.Single().Guid;
        await FwData.MoveSense(inFwData.Id, SenseId, new BetweenPosition(null, null), MoveKind.Reparent);
        await Crdt.MoveSense(inLite.Id, SenseId, new BetweenPosition(null, null), MoveKind.Reparent);

        await Sync();
        await Sync();

        foreach (var api in new IMiniLcmApi[] { FwData, Crdt })
        {
            var link = (await VariantOf(api, _variant)).Should().ContainSingle().Subject;
            link.MainSenseId.Should().Be(SenseId);
            link.MainEntryId.Should().Be((await api.GetSense(link.MainEntryId, SenseId))!.EntryId);
            link.Types.Should().HaveCount(2);
        }
        LexVariant.VariantEntryRefs.Single().Guid.Should().Be(refId);
        await ShouldBeInSync();
    }

    /// <summary>The link only arrives after the merge has deleted the entry that the sense was in</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ALinkMadeOfflineWhileFieldWorksMergesItsEntry_Survives(bool fieldWorksHasItToo)
    {
        var survivor = await CreateEntry("survivor");
        await Import();
        var dataModel = fixture.Services.GetRequiredService<DataModel>();
        await using var device = LcmCrdt.Tests.MiniLcmApiFixture.Create(seedWs: false);
        await device.InitializeAsync();
        await device.DataModel.SyncWith(dataModel);
        await device.Api.CreateVariant(LinkWithEverything(SenseId));
        if (fieldWorksHasItToo) await FwData.CreateVariant(Link(SenseId, Spelling));
        InFwData(() => FwData.EntriesRepository.GetObject(survivor.Id).MergeObject(FwData.EntriesRepository.GetObject(_main.Id), true));
        await Sync();
        await device.DataModel.SyncWith(dataModel);

        await Sync();
        await device.DataModel.SyncWith(dataModel);

        foreach (var api in new IMiniLcmApi[] { FwData, Crdt, device.Api })
        {
            var link = (await VariantOf(api, _variant)).Should().ContainSingle().Subject;
            link.Key().Should().Be((_variant.Id, survivor.Id, SenseId));
            link.Types.Select(t => t.Id).Should().Contain(fieldWorksHasItToo ? [Spelling] : [Free, Dialectal]);
        }
        await ShouldBeInSync();
    }

    /// <summary>FieldWorks and Lite show no link from an entry to its own sense, but both keep it</summary>
    [Theory]
    [InlineData(Side.FwData, Side.FwData)]
    [InlineData(Side.FwData, Side.Crdt)]
    [InlineData(Side.Crdt, Side.FwData)]
    [InlineData(Side.Crdt, Side.Crdt)]
    public async Task ASenseThatMovesIntoTheVariantAndOutAgain_KeepsTheLink(Side into, Side outOf)
    {
        await FwData.CreateVariant(LinkWithEverything(SenseId));
        await Import();
        var refId = LexVariant.VariantEntryRefs.Single().Guid;
        await Api(into).MoveSense(_variant.Id, SenseId, new BetweenPosition(null, null), MoveKind.Reparent);
        await Sync();
        await ShouldBeInSync();
        await Api(outOf).MoveSense(_main.Id, SenseId, new BetweenPosition(null, null), MoveKind.Reparent);

        await Sync();

        foreach (var api in new IMiniLcmApi[] { FwData, Crdt })
            (await VariantOf(api, _variant)).Should().ContainSingle().Which.Types.Should().HaveCount(2);
        LexVariant.VariantEntryRefs.Single().Guid.Should().Be(refId);
        await ShouldBeInSync();
    }

    /// <summary>The saved snapshot doesn't have a link that was hidden, so to the sync it looks new in FieldWorks</summary>
    [Fact]
    public async Task ALinkEditedInFieldWorksWhileLiteHidesIt_KeepsTheEdits()
    {
        await FwData.CreateVariant(LinkWithEverything(SenseId));
        await Import();
        await FwData.MoveSense(_variant.Id, SenseId, new BetweenPosition(null, null), MoveKind.Reparent);
        await Sync();

        await FwData.MoveSense(_main.Id, SenseId, new BetweenPosition(null, null), MoveKind.Reparent);
        var link = (await VariantOf(FwData, _variant)).Single();
        await FwData.UpdateVariant(link, link with
        {
            Types = [new() { Id = Dialectal }, new() { Id = Spelling }],
            HideMinorEntry = false,
            Comment = new() { { "en", new RichString("from FieldWorks", "en") } },
        });
        await Sync();

        foreach (var api in new IMiniLcmApi[] { FwData, Crdt })
        {
            var synced = (await VariantOf(api, _variant)).Should().ContainSingle().Subject;
            synced.Types.Select(t => t.Id).Should().Contain([Dialectal, Spelling]);
            synced.HideMinorEntry.Should().BeFalse();
            synced.Comment["en"].GetPlainText().Should().Be("from FieldWorks");
        }
        await ShouldBeInSync();
    }

    /// <summary>Two devices and FieldWorks edit links at random, with syncs in between. Links that nobody deleted must survive everywhere.</summary>
    [Theory]
    [InlineData(11)]
    [InlineData(12)]
    [InlineData(13)]
    [InlineData(14)]
    public async Task RandomHistoriesOnSeveralDevices_Converge(int seed)
    {
        var random = new Random(seed);
        var variants = new List<Entry>();
        var mains = new List<Entry>();
        for (var i = 0; i < 3; i++) variants.Add(await FwData.CreateEntry(new() { LexemeForm = { { "en", "v" + i } } }));
        for (var i = 0; i < 3; i++) mains.Add(await CreateEntry("m" + i));
        var senses = mains.SelectMany(m => m.Senses.Select(s => s.Id)).ToArray();
        Guid[] types = [Free, Dialectal, Spelling];
        await Import();
        var dataModel = fixture.Services.GetRequiredService<DataModel>();
        await using var device1 = LcmCrdt.Tests.MiniLcmApiFixture.Create(seedWs: false);
        await using var device2 = LcmCrdt.Tests.MiniLcmApiFixture.Create(seedWs: false);
        LcmCrdt.Tests.MiniLcmApiFixture[] devices = [device1, device2];
        foreach (var device in devices)
        {
            await device.InitializeAsync();
            await device.DataModel.SyncWith(dataModel);
        }
        // by variant entry and target (sense or entry): where the sense is doesn't matter
        var added = new HashSet<(Guid, Guid)>();
        var deleted = new HashSet<(Guid, Guid)>();

        for (var step = 0; step < 60; step++)
        {
            var api = random.Next(3) switch { 0 => (IMiniLcmApi)FwData, 1 => device1.Api, _ => device2.Api };
            var variant = variants[random.Next(variants.Count)];
            var current = (await api.GetEntry(variant.Id))!.VariantOf;
            switch (random.Next(8))
            {
                case 0 or 1:
                    Guid? senseId = random.Next(2) == 0 ? senses[random.Next(senses.Length)] : null;
                    var main = senseId is null
                        ? mains[random.Next(mains.Count)]
                        : await api.GetAllEntries().FirstAsync(e => e.Senses.Any(s => s.Id == senseId));
                    await api.SubmitCreateVariant(Variant.FromEntries(variant, main, senseId) with
                    {
                        Types = [new() { Id = types[random.Next(3)] }]
                    });
                    added.Add((variant.Id, senseId ?? main.Id));
                    break;
                case 2 when current.Count > 0:
                    await api.AddVariantType(current[random.Next(current.Count)], types[random.Next(3)]);
                    break;
                case 3 when current.Count > 0:
                    await api.RemoveVariantType(current[random.Next(current.Count)], types[random.Next(3)]);
                    break;
                case 4 when current.Count > 0:
                    var edited = current[random.Next(current.Count)];
                    await api.UpdateVariant(edited, edited with { Comment = new() { { "en", new RichString("step " + step, "en") } }, HideMinorEntry = !edited.HideMinorEntry });
                    break;
                case 5 when current.Count > 0 && random.Next(2) == 0:
                    var gone = current[random.Next(current.Count)];
                    await api.DeleteVariant(gone);
                    deleted.Add((variant.Id, gone.MainSenseId ?? gone.MainEntryId));
                    break;
                case 6:
                    var (newOwner, moved) = (mains[random.Next(mains.Count)].Id, senses[random.Next(senses.Length)]);
                    if ((await api.GetEntry(newOwner))!.Senses.Any(s => s.Id == moved)) break;
                    await api.MoveSense(newOwner, moved, new BetweenPosition(null, null), MoveKind.Reparent);
                    break;
                case 7:
                    if (random.Next(2) == 0) await devices[random.Next(2)].DataModel.SyncWith(dataModel);
                    else await Sync();
                    break;
            }
        }

        foreach (var device in devices) await device.DataModel.SyncWith(dataModel);
        await Sync();
        foreach (var device in devices) await device.DataModel.SyncWith(dataModel);
        await Sync();
        foreach (var device in devices) await device.DataModel.SyncWith(dataModel);

        var crdtLinks = await Crdt.GetAllEntries().SelectMany(e => e.VariantOf).ToArrayAsync();
        var fwDataLinks = await FwData.GetAllEntries().SelectMany(e => e.VariantOf).ToArrayAsync();
        fwDataLinks.Select(l => l.Key()).Should().BeEquivalentTo(crdtLinks.Select(l => l.Key()));
        fwDataLinks.Select(l => (l.VariantEntryId, l.MainSenseId ?? l.MainEntryId)).Should().Contain(added.Except(deleted));
        foreach (var device in devices)
        {
            var deviceLinks = await device.Api.GetAllEntries().SelectMany(e => e.VariantOf).ToArrayAsync();
            deviceLinks.Should().BeEquivalentTo(crdtLinks);
        }
        await SyncShouldChangeNothing();

        var before = await Crdt.TakeProjectSnapshot();
        await dataModel.RegenerateSnapshots();
        SyncTests.AssertSnapshotsAreEquivalent(before, await Crdt.TakeProjectSnapshot());
    }
}
