using FwDataMiniLcmBridge.Api;
using FwLiteProjectSync.Tests.Fixtures;
using LcmCrdt;
using LexCore.Sync;
using Microsoft.Extensions.DependencyInjection;
using MiniLcm.Models;
using SIL.LCModel;
using SIL.LCModel.Core.WritingSystems;
using SIL.LCModel.Infrastructure;
using SIL.WritingSystems;

namespace FwLiteProjectSync.Tests;

/// <summary>FLEx lets users save list items and writing systems without a name. That must not stop an import or a sync.</summary>
public class EmptyNameSyncTests : IAsyncLifetime
{
    private const string PrivateCode = "qaa-x-kal";
    private SyncFixture _fixture = null!;
    private FwDataMiniLcmApi FwData => _fixture.FwDataApi;
    private CrdtMiniLcmApi Crdt => _fixture.CrdtApi;
    private ILcmServiceLocator FwServices => FwData.Cache.ServiceLocator;
    private int AnalysisWs => FwData.Cache.DefaultAnalWs;
    private ProjectSnapshotService Snapshots => _fixture.Services.GetRequiredService<ProjectSnapshotService>();

    public async Task InitializeAsync()
    {
        _fixture = SyncFixture.Create(Guid.NewGuid().ToString("N"), nameof(EmptyNameSyncTests));
        await _fixture.InitializeAsync();
    }

    public async Task DisposeAsync()
    {
        await _fixture.DisposeAsync();
    }

    public enum Item
    {
        WritingSystem,
        WritingSystemWithoutAbbreviation,
        ComplexFormType,
        SemanticDomainWithoutName,
        SemanticDomainWithoutAbbreviation,
        MorphTypeWithoutName,
        MorphTypeWithoutAbbreviation,
        PartOfSpeech,
        Publication
    }

    public static TheoryData<Item, bool> Cases()
    {
        var data = new TheoryData<Item, bool>();
        foreach (var item in Enum.GetValues<Item>())
        {
            data.Add(item, true);
            data.Add(item, false);
        }
        return data;
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public async Task ItemWithoutAName_Syncs(Item item, bool beforeImport)
    {
        if (!beforeImport) await Import();
        ChangeFwData(() => AddToFwData(item));
        if (beforeImport) await Import();
        else await Sync();

        await AssertSidesAgree(item);
        (await Sync()).Should().Be(new SyncResult(0, 0));
    }

    [Fact]
    public async Task NewEntry_CanUseItemsWithoutAName()
    {
        ICmSemanticDomain domain = null!;
        ILexEntryType type = null!;
        ChangeFwData(() =>
        {
            domain = AddSemanticDomain();
            type = AddComplexFormType();
        });
        await Import();
        var entryId = Guid.NewGuid();
        var senseId = Guid.NewGuid();
        await FwData.CreateEntry(new Entry { Id = entryId, LexemeForm = { { "en", "word" } }, Senses = [new Sense { Id = senseId }] });
        await FwData.AddComplexFormType(entryId, type.Guid);
        ChangeFwData(() => FwServices.GetInstance<ILexSenseRepository>().GetObject(senseId).SemanticDomainsRC.Add(domain));

        await Sync();

        var entry = (await Crdt.GetEntry(entryId))!;
        entry.ComplexFormTypes.Should().ContainSingle().Which.Id.Should().Be(type.Guid);
        entry.Senses.Single().SemanticDomains.Should().ContainSingle().Which.Id.Should().Be(domain.Guid);
        (await Sync()).Should().Be(new SyncResult(0, 0));
    }

    [Fact]
    public async Task NameGivenLater_Arrives_AndCanBeRemovedAgain()
    {
        ILexEntryType type = null!;
        ChangeFwData(() => type = AddComplexFormType());
        await Import();

        ChangeFwData(() => type.Name.set_String(AnalysisWs, "Idiom"));
        (await Sync()).Should().Be(new SyncResult(1, 0));
        (await Crdt.GetComplexFormType(type.Guid))!.Name["en"].Should().Be("Idiom");

        ChangeFwData(() => type.Name.set_String(AnalysisWs, ""));
        (await Sync()).Should().Be(new SyncResult(1, 0));
        (await Crdt.GetComplexFormType(type.Guid))!.Name.Values.Should().BeEmpty();
        (await Sync()).Should().Be(new SyncResult(0, 0));
    }

    [Fact]
    public async Task WritingSystemWithoutAName_ShowsItsCodeAndStaysNamelessInFwData()
    {
        ChangeFwData(() => AddToFwData(Item.WritingSystem));
        await Import();
        await Sync();

        (await Crdt.GetWritingSystem(PrivateCode, WritingSystemType.Vernacular))!.Name.Should().Be(PrivateCode);
        FwServices.WritingSystemManager.Get(PrivateCode).LanguageName.Should().BeNullOrEmpty();
    }

    private void AddToFwData(Item item)
    {
        switch (item)
        {
            case Item.WritingSystem or Item.WritingSystemWithoutAbbreviation:
                FwServices.WritingSystemManager.GetOrSet(PrivateCode, out CoreWritingSystemDefinition added);
                if (item is Item.WritingSystem) added.Language = new LanguageSubtag(added.Language, "");
                else added.Abbreviation = "";
                FwServices.WritingSystems.AddToCurrentVernacularWritingSystems(added);
                break;
            case Item.ComplexFormType:
                AddComplexFormType();
                break;
            case Item.SemanticDomainWithoutName:
                AddSemanticDomain().Abbreviation.set_String(AnalysisWs, "99");
                break;
            case Item.SemanticDomainWithoutAbbreviation:
                AddSemanticDomain().Name.set_String(AnalysisWs, "custom");
                break;
            case Item.MorphTypeWithoutName or Item.MorphTypeWithoutAbbreviation:
                var morphType = FwServices.GetInstance<IMoMorphTypeRepository>().GetObject(MoMorphTypeTags.kguidMorphStem);
                var text = item is Item.MorphTypeWithoutName ? morphType.Name : morphType.Abbreviation;
                foreach (var ws in text.AvailableWritingSystemIds) text.set_String(ws, "");
                break;
            case Item.PartOfSpeech:
                FwServices.GetInstance<IPartOfSpeechFactory>().Create(Guid.NewGuid(), FwData.Cache.LangProject.PartsOfSpeechOA);
                break;
            case Item.Publication:
                FwData.Cache.LangProject.LexDbOA.PublicationTypesOA.PossibilitiesOS.Add(FwServices.GetInstance<ICmPossibilityFactory>().Create());
                break;
        }
    }

    private ICmSemanticDomain AddSemanticDomain()
    {
        return FwServices.GetInstance<ICmSemanticDomainFactory>().Create(Guid.NewGuid(), FwData.Cache.LangProject.SemanticDomainListOA);
    }

    private ILexEntryType AddComplexFormType()
    {
        var type = FwServices.GetInstance<ILexEntryTypeFactory>().Create(Guid.NewGuid());
        FwData.Cache.LangProject.LexDbOA.ComplexEntryTypesOA.PossibilitiesOS.Add(type);
        return type;
    }

    private async Task AssertSidesAgree(Item item)
    {
        switch (item)
        {
            case Item.WritingSystem or Item.WritingSystemWithoutAbbreviation:
                (await Crdt.GetWritingSystem(PrivateCode, WritingSystemType.Vernacular)).Should()
                    .BeEquivalentTo(await FwData.GetWritingSystem(PrivateCode, WritingSystemType.Vernacular), o => o.Excluding(ws => ws!.Id).Excluding(ws => ws!.MaybeId).Excluding(ws => ws!.Order));
                break;
            case Item.ComplexFormType:
                var types = await FwData.GetComplexFormTypes().ToArrayAsync();
                types.Should().Contain(t => t.Name.Values.Count == 0);
                (await Crdt.GetComplexFormTypes().ToArrayAsync()).Should().BeEquivalentTo(types);
                break;
            case Item.SemanticDomainWithoutName or Item.SemanticDomainWithoutAbbreviation:
                var domains = await FwData.GetSemanticDomains().ToArrayAsync();
                domains.Should().Contain(d => d.Name.Values.Count == 0 || d.Abbreviation.Values.Count == 0);
                (await Crdt.GetSemanticDomains().ToArrayAsync()).Should().BeEquivalentTo(domains);
                break;
            case Item.MorphTypeWithoutName or Item.MorphTypeWithoutAbbreviation:
                var morphTypes = await FwData.GetMorphTypes().ToArrayAsync();
                morphTypes.Should().ContainSingle(m => m.Name.Values.Count == 0 || m.Abbreviation.Values.Count == 0);
                (await Crdt.GetMorphTypes().ToArrayAsync()).Should().BeEquivalentTo(morphTypes);
                break;
            case Item.PartOfSpeech:
                var partsOfSpeech = await FwData.GetPartsOfSpeech().ToArrayAsync();
                partsOfSpeech.Should().Contain(p => p.Name.Values.Count == 0);
                (await Crdt.GetPartsOfSpeech().ToArrayAsync()).Should().BeEquivalentTo(partsOfSpeech);
                break;
            case Item.Publication:
                var publications = await FwData.GetPublications().ToArrayAsync();
                publications.Should().Contain(p => p.Name.Values.Count == 0);
                (await Crdt.GetPublications().ToArrayAsync()).Should().BeEquivalentTo(publications);
                break;
        }
    }

    private void ChangeFwData(Action change)
    {
        UndoableUnitOfWorkHelper.DoUsingNewOrCurrentUOW("change", "undo", FwData.Cache.ActionHandlerAccessor, change);
    }

    private async Task Import()
    {
        await _fixture.SyncService.Import(Crdt, FwData);
        await SaveSnapshot();
    }

    private Task SaveSnapshot()
    {
        return Snapshots.RegenerateProjectSnapshot(Crdt, FwData.Project, keepBackup: false);
    }

    private async Task<SyncResult> Sync()
    {
        var result = await _fixture.SyncService.Sync(Crdt, FwData, (await Snapshots.GetProjectSnapshot(FwData.Project))!);
        await SaveSnapshot();
        return result;
    }
}
