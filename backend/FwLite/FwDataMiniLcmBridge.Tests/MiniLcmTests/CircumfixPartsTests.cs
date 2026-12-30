using FwDataMiniLcmBridge.Api;
using FwDataMiniLcmBridge.Tests.Fixtures;
using MiniLcm.Media;
using MiniLcm.Models;
using SIL.LCModel;
using SIL.LCModel.Core.Text;
using SIL.LCModel.DomainServices;
using SIL.LCModel.Infrastructure;

namespace FwDataMiniLcmBridge.Tests.MiniLcmTests;

[Collection(ProjectLoaderFixture.Name)]
public class CircumfixPartsTests(ProjectLoaderFixture fixture) : MiniLcmTestBase
{
    private const string Audio = "fr-Zxxx-x-audio";

    protected override Task<IMiniLcmApi> NewApi()
    {
        return Task.FromResult<IMiniLcmApi>(fixture.NewProjectApi("circumfix-parts-test", "en", "fr"));
    }

    private LcmCache Cache => ((FwDataMiniLcmApi)BaseApi).Cache;

    private async Task<ILexEntry> CreateEntry(MultiString lexemeForm, MorphTypeKind morphType = MorphTypeKind.Circumfix, params Sense[] senses)
    {
        var entry = await Api.CreateEntry(new Entry { LexemeForm = lexemeForm, MorphType = morphType, Senses = [.. senses] });
        return ((FwDataMiniLcmApi)BaseApi).EntriesRepository.GetObject(entry.Id);
    }

    private static string Describe(IMoForm form) => string.Join(" | ", form.Form.AvailableWritingSystemIds.Order()
        .Select(ws => form.Form.get_String(ws).Text).Prepend(form.MorphTypeRA.Guid.ToString()).Append($"abstract: {form.IsAbstract}")
        .Concat(((IMoAffixAllomorph)form).PositionRS.Select(p => p.Guid.ToString())));

    private static string[] Describe(ILexEntry entry) => [Describe(entry.LexemeFormOA), .. entry.AlternateFormsOS.Select(Describe)];

    /// <summary>What FLEx creates, compared with liblcm's own factory</summary>
    [Theory]
    [InlineData("a- -b")]
    [InlineData("a-.-b")]
    [InlineData("a b")]
    [InlineData("a-  ...  -b")]
    [InlineData("a- x -b")]
    [InlineData("-a- -b-")]
    [InlineData("-a- -b")]
    [InlineData("=a= *b")]
    [InlineData("a- -")]
    [InlineData("- -")]
    [InlineData("a- b -c")]
    [InlineData("k\u00e9- -\u1ebf")]
    public async Task CreateEntry_GivesACircumfixThePartsThatFLExDoes(string text)
    {
        var ours = Describe(await CreateEntry(new() { ["fr"] = text }, senses: new Sense { Gloss = { ["en"] = "gloss" } }));

        ILexEntry inFLEx = null!;
        UndoableUnitOfWorkHelper.DoUsingNewOrCurrentUOW("test", "undo test", Cache.ActionHandlerAccessor, () =>
            inFLEx = Cache.ServiceLocator.GetInstance<ILexEntryFactory>().Create(
                Cache.ServiceLocator.GetInstance<IMoMorphTypeRepository>().GetObject(MoMorphTypeTags.kguidMorphCircumfix),
                TsStringUtils.MakeString(text, Cache.DefaultVernWs), "gloss", new SandboxGenericMSA { MsaType = MsaType.kUnclassified }));

        ours.Should().HaveCount(3).And.Equal(Describe(inFLEx));
    }

    [Fact]
    public async Task CreateEntry_GivesThePartsTheTextOfEachLanguage()
    {
        await Api.CreateWritingSystem(NewVernacular("es"));
        await Api.CreateWritingSystem(NewVernacular("pt"));

        var entry = await CreateEntry(new() { ["es"] = "c- -d", ["pt"] = "whole" });

        var es = Cache.GetWritingSystemHandle("es");
        entry.AlternateFormsOS.Select(f => f.Form.get_String(es).Text).Should().Equal("c", "d");
        entry.AlternateFormsOS.Should().AllSatisfy(f => f.Form.AvailableWritingSystemIds.Should().Equal(es));
    }

    [Fact]
    public async Task CreateEntry_DoesNotSplitARecording()
    {
        await Api.CreateWritingSystem(NewVernacular(Audio));
        var file = await Api.SaveFile(new MemoryStream("sound"u8.ToArray()), new LcmFileMetadata("a.wav", "audio/wav"));

        var entry = await CreateEntry(new() { ["fr"] = "a- -b", [Audio] = file.MediaUri!.Value.ToString() });

        var audio = Cache.GetWritingSystemHandle(Audio);
        entry.LexemeFormOA.Form.get_String(audio).Text.Should().Be("a.wav");
        entry.AlternateFormsOS.Should().HaveCount(2).And.AllSatisfy(f => f.Form.get_String(audio).Text.Should().BeNull());
    }

    /// <summary>FLEx doesn't let anyone create these</summary>
    [Theory]
    [InlineData("whole")]
    [InlineData("a- ~b")]
    [InlineData("a- .")]
    [InlineData(". -b")]
    [InlineData("  ")]
    public async Task CreateEntry_GivesATextWithoutTwoPartsNone(string text)
    {
        var entry = await CreateEntry(new() { ["fr"] = text });

        entry.AlternateFormsOS.Should().BeEmpty();
        Cache.LangProject.PhonologicalDataOA.EnvironmentsOS.Should().BeEmpty();
    }

    [Fact]
    public async Task CreateEntry_KeepsSpacesAroundTheWholeText()
    {
        var entry = await CreateEntry(new() { ["fr"] = " a- -b " });

        entry.LexemeFormOA.Form.VernacularDefaultWritingSystem.Text.Should().Be(" a- -b ");
        entry.AlternateFormsOS.Select(f => f.Form.VernacularDefaultWritingSystem.Text).Should().Equal("a", "b");
    }

    [Theory]
    [InlineData(MorphTypeKind.Suffix)]
    [InlineData(MorphTypeKind.Phrase)]
    public async Task CreateEntry_GivesOtherWordsNoParts(MorphTypeKind morphType)
    {
        var entry = await CreateEntry(new() { ["fr"] = "a- -b" }, morphType);

        entry.AlternateFormsOS.Should().BeEmpty();
        entry.LexemeFormOA.IsAbstract.Should().BeFalse();
    }

    private static WritingSystem NewVernacular(string wsId) => new()
    {
        Id = Guid.NewGuid(), WsId = wsId, Type = WritingSystemType.Vernacular, Name = wsId, Abbreviation = wsId, Font = "Arial"
    };
}
