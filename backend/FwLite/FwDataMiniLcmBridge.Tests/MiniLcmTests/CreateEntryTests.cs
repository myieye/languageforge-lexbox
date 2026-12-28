using FwDataMiniLcmBridge.Api;
using FwDataMiniLcmBridge.Tests.Fixtures;
using MiniLcm.Models;
using SIL.LCModel;
using SIL.LCModel.Core.Text;
using SIL.LCModel.DomainServices;
using SIL.LCModel.Infrastructure;

namespace FwDataMiniLcmBridge.Tests.MiniLcmTests;

[Collection(ProjectLoaderFixture.Name)]
public class CreateEntryTests(ProjectLoaderFixture fixture) : CreateEntryTestsBase
{
    protected override Task<IMiniLcmApi> NewApi()
    {
        return Task.FromResult<IMiniLcmApi>(fixture.NewProjectApi("create-entry-test", "en", "en"));
    }

    [Fact]
    public async Task CreateEntry_SetsMorphType()
    {
        var entry = await Api.CreateEntry(new Entry() { LexemeForm = { ["en"] = "test" } });
        var fwDataApi = (FwDataMiniLcmApi)BaseApi;
        var lexEntry = fwDataApi.EntriesRepository.GetObject(entry.Id);
        lexEntry.Should().NotBeNull();
        lexEntry.LexemeFormOA.MorphTypeRA.Should().NotBeNull();
        lexEntry.LexemeFormOA.MorphTypeRA.Guid.Should().Be(MoMorphTypeTags.kguidMorphStem);
        lexEntry.LexemeFormOA.MorphTypeRA.Name.UiString.Should().Be("stem");

        lexEntry.PrimaryMorphType.Should().NotBeNull();
        lexEntry.PrimaryMorphType.Guid.Should().Be(MoMorphTypeTags.kguidMorphStem);
        lexEntry.PrimaryMorphType.Name.UiString.Should().Be("stem");
    }

    private LcmCache Cache => ((FwDataMiniLcmApi)BaseApi).Cache;
    private ILcmOwningSequence<IPhEnvironment> Environments => Cache.LangProject.PhonologicalDataOA.EnvironmentsOS;

    private async Task<IMoAffixAllomorph> CreateAffix(MorphTypeKind morphType, Guid id = default)
    {
        var entry = await Api.CreateEntry(new Entry { Id = id, LexemeForm = { ["en"] = "um" }, MorphType = morphType });
        return (IMoAffixAllomorph)((FwDataMiniLcmApi)BaseApi).EntriesRepository.GetObject(entry.Id).LexemeFormOA;
    }

    private IPhEnvironment AddEnvironment(string? representation)
    {
        var environment = Cache.ServiceLocator.GetInstance<IPhEnvironmentFactory>().Create();
        UndoableUnitOfWorkHelper.DoUsingNewOrCurrentUOW("test", "undo test", Cache.ActionHandlerAccessor, () =>
        {
            Environments.Add(environment);
            if (representation is not null) environment.StringRepresentation = TsStringUtils.MakeString(representation, Cache.DefaultVernWs);
        });
        return environment;
    }

    /// <summary>What FLEx creates, compared with liblcm's own factory</summary>
    [Theory]
    [InlineData(MorphTypeKind.Infix)]
    [InlineData(MorphTypeKind.InfixingInterfix)]
    public async Task CreateEntry_GivesAnInfixThePositionThatFLExDoes(MorphTypeKind morphType)
    {
        var environment = (await CreateAffix(morphType)).PositionRS.Should().ContainSingle().Subject;
        var (form, name, description) = (environment.StringRepresentation, environment.Name.AnalysisDefaultWritingSystem, environment.Description.AnalysisDefaultWritingSystem);
        Environments.Should().Equal(environment);

        ILexEntry inFLEx = null!;
        UndoableUnitOfWorkHelper.DoUsingNewOrCurrentUOW("test", "undo test", Cache.ActionHandlerAccessor, () =>
        {
            environment.Delete();
            inFLEx = Cache.ServiceLocator.GetInstance<ILexEntryFactory>().Create(
                Cache.ServiceLocator.GetInstance<IMoMorphTypeRepository>().GetObject(LcmHelpers.ToLcmMorphTypeId(morphType)!.Value),
                TsStringUtils.MakeString("in", Cache.DefaultVernWs), "gloss", new SandboxGenericMSA { MsaType = MsaType.kUnclassified });
        });
        var expected = ((IMoAffixAllomorph)inFLEx.LexemeFormOA).PositionRS.Single();
        form.Equals(expected.StringRepresentation).Should().BeTrue();
        name.Equals(expected.Name.AnalysisDefaultWritingSystem).Should().BeTrue();
        description.Equals(expected.Description.AnalysisDefaultWritingSystem).Should().BeTrue();
    }

    [Fact]
    public async Task CreateEntry_ReusesThePositionOfInfixes()
    {
        // liblcm throws for one without text
        AddEnvironment(null);
        AddEnvironment("/ [C]_");
        var existing = AddEnvironment("/ # [C] _ ");

        var first = Guid.NewGuid();
        (await CreateAffix(MorphTypeKind.Infix, first)).PositionRS.Should().Equal(existing);
        (await CreateAffix(MorphTypeKind.InfixingInterfix)).PositionRS.Should().Equal(existing);
        await Api.DeleteEntry(first);
        (await CreateAffix(MorphTypeKind.Infix, first)).PositionRS.Should().Equal(existing);

        Environments.Should().HaveCount(3);
    }

    [Theory]
    [InlineData(MorphTypeKind.Prefix)]
    [InlineData(MorphTypeKind.Suffix)]
    [InlineData(MorphTypeKind.Circumfix)]
    public async Task CreateEntry_GivesOtherAffixesNoPosition(MorphTypeKind morphType)
    {
        (await CreateAffix(morphType)).PositionRS.Should().BeEmpty();
        Environments.Should().BeEmpty();
    }
}
