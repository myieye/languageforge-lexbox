using FwDataMiniLcmBridge.Api;
using FwDataMiniLcmBridge.Media;
using FwDataMiniLcmBridge.Tests.MiniLcmTests;
using FwLiteProjectSync.Tests.Fixtures;
using Microsoft.Extensions.DependencyInjection;
using MiniLcm;
using MiniLcm.Media;
using MiniLcm.Models;
using SIL.LCModel;
using SIL.LCModel.Core.Cellar;
using SIL.LCModel.Core.KernelInterfaces;
using SIL.LCModel.Core.Text;
using SIL.LCModel.Infrastructure;

namespace FwLiteProjectSync.Tests;

/// <summary>Somebody records a word on one side while it is merged on the other. Recordings are mostly in the headword, whose text isn't carried over</summary>
[Trait("Category", "Integration")]
public class MergeRecordingTests(SyncFixture fixture) : MergeSyncTestsBase(fixture)
{
    private const string AudioWs = "en-Zxxx-x-audio";

    public override async Task InitializeAsync()
    {
        await base.InitializeAsync();
        if (await FwData.GetWritingSystem(AudioWs, WritingSystemType.Vernacular) is null)
        {
            await FwData.CreateWritingSystem(new()
            {
                Id = Guid.NewGuid(),
                WsId = AudioWs,
                Name = "English Audio",
                Abbreviation = "EN (A)",
                Font = "Arial",
                Type = WritingSystemType.Vernacular
            });
        }
        await CreateEntry(FwData, "A", Sense("a1", "ea"));
        await CreateEntry(FwData, "B", Sense("b1", "eb"));
        await Import();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ANewRecordingOfTheMergedWord_IsKept(bool isMergedInLite)
    {
        var (lexeme, citation) = (await Recording("lexeme.wav"), await Recording("citation.wav"));
        await Merge(isMergedInLite);
        await Edit(isMergedInLite ? FwData : Crdt, "A", e => (e.LexemeForm[AudioWs], e.CitationForm[AudioWs]) = (lexeme, citation));

        await SyncTwice();

        var b = await Entry(FwData, "B");
        b.LexemeForm[AudioWs].Should().Be(lexeme);
        b.CitationForm[AudioWs].Should().Be(citation);
        b.LexemeForm["en"].Should().Be("B");
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task TheRecordingOfTheRemainingWord_Stays(bool isMergedInLite)
    {
        var (own, other) = (await Recording("own.wav"), await Recording("other.wav"));
        await Edit(FwData, "B", e => e.CitationForm[AudioWs] = own);
        await Sync();
        await Merge(isMergedInLite);
        await Edit(isMergedInLite ? FwData : Crdt, "A", e => e.CitationForm[AudioWs] = other);

        await SyncTwice();

        (await Entry(FwData, "B")).CitationForm[AudioWs].Should().Be(own);
    }

    /// <summary>A custom field with room for one: a text goes before a recording, whose file is still there without it. Whatever FieldWorks changed meanwhile</summary>
    [Theory]
    [InlineData("nothing", "one")]
    [InlineData("the text", "uno")]
    [InlineData("the recording", "one")]
    [InlineData("a new text", "uno")]
    public async Task ATextReplacesARecording_WhereThereIsRoomForOne(string changedInFieldWorks, string expected)
    {
        CreateCustomFields(CellarPropertyType.String);
        var recording = await Recording("own.wav");
        await SetSingleText("B", recording, AudioWs);
        if (changedInFieldWorks != "a new text") await SetSingleText("A", "one");
        await Sync();

        await Merge(inLite: true);
        if (expected == "uno") await SetSingleText("A", "uno");
        if (changedInFieldWorks == "the recording") await SetSingleText("B", await Recording("other.wav"), AudioWs);
        await SyncTwice();
        (await SingleTextOf("B")).Should().Be("en: " + expected);

        // Undo only knows the merge
        if (changedInFieldWorks != "nothing") return;
        await Crdt.UndoMergeEntries(Id("A"));
        await SyncTwice();
        ((await SingleTextOf("A")), (await SingleTextOf("B"))).Should().Be(("en: one", $"{AudioWs}: {recording}"));
    }

    [Theory]
    [InlineData(false, true, false), InlineData(false, false, true), InlineData(false, true, true)]
    [InlineData(true, true, false), InlineData(true, false, true), InlineData(true, true, true)]
    public async Task TheFirstTextsOfBoth_WhereThereIsRoomForOne(bool isMergedInLite, bool isARecorded, bool isBRecorded)
    {
        CreateCustomFields(CellarPropertyType.String);
        await Sync();
        var own = await Recording("own.wav");
        await Merge(isMergedInLite);
        var side = isMergedInLite ? FwData : (IMiniLcmApi)Crdt;
        await (isARecorded ? SetSingleText("A", await Recording("other.wav"), AudioWs, side) : SetSingleText("A", "one", api: side));
        await (isBRecorded ? SetSingleText("B", own, AudioWs, side) : SetSingleText("B", "two", api: side));

        await SyncTwice();

        (await SingleTextOf("B")).Should().Be(!isBRecorded ? "en: two" : isARecorded ? $"{AudioWs}: {own}" : "en: one");
    }

    /// <summary>One side merged, which gave B the recording of A. On the other side somebody wrote the first text of B</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task TheFirstText_ReplacesTheRecordingOfTheMergedWord_WhereThereIsRoomForOne(bool isMergedInLite)
    {
        CreateCustomFields(CellarPropertyType.String);
        await SetSingleText("A", await Recording("own.wav"), AudioWs);
        await Sync();
        await Merge(isMergedInLite);
        await SetSingleText("B", "one", api: isMergedInLite ? FwData : Crdt);

        await SyncTwice();

        (await SingleTextOf("B")).Should().Be("en: one");
    }

    private Task SetSingleText(string name, string text, string ws = "en", IMiniLcmApi? api = null) =>
        (api ?? FwData).SetCustomFieldTexts<Entry>(Id(name), Id(name), [new(Field(CellarPropertyType.String, false), ws, new RichString(text, ws))]);

    private async Task<string> SingleTextOf(string name)
    {
        var (ws, text) = (await Entry(FwData, name)).CustomFields!.Texts[Field(CellarPropertyType.String, false)].Single();
        return $"{ws.Code}: {text.GetPlainText()}";
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task WhenBothWordsWereRecorded_TheRemainingWordKeepsItsOwn(bool isMergedInLite)
    {
        var (own, other) = (await Recording("own.wav"), await Recording("other.wav"));
        await Merge(isMergedInLite);
        var side = isMergedInLite ? FwData : (IMiniLcmApi)Crdt;
        await Edit(side, "A", e => e.CitationForm[AudioWs] = other);
        await Edit(side, "B", e => e.CitationForm[AudioWs] = own);

        await SyncTwice();

        (await Entry(FwData, "B")).CitationForm[AudioWs].Should().Be(own);
    }

    [Fact]
    public async Task RecordingsWithoutAFileHere_ArentJoined_InCustomFieldsToo()
    {
        CreateCustomFields(CellarPropertyType.MultiUnicode, CellarPropertyType.String);
        var (cache, data) = (FwData.Cache, FwData.Cache.DomainDataByFlid);
        var audio = cache.WritingSystemFactory.GetWsFromStr(AudioWs);
        var metaData = cache.ServiceLocator.GetInstance<IFwMetaDataCacheManaged>();
        int CustomField(CellarPropertyType type) => metaData.GetFields(LexEntryTags.kClassId, true, (int)CellarPropertyTypeFilter.All)
            .Single(f => metaData.IsCustom(f) && metaData.GetFieldType(f) == (int)type);
        SetAll("A", "missing-other.wav");
        SetAll("B", "missing-own.wav");
        var (a, b) = (await Entry(FwData, "A"), await Entry(FwData, "B"));

        await FwData.MergeEntries(a, b, b.Copy(), new Dictionary<Guid, Guid> { [Id("a1")] = Id("b1") }, true);

        var entry = LexEntry("B");
        new[]
        {
            entry.CitationForm.get_String(audio), entry.LexemeFormOA.Form.get_String(audio), LexSense("b1").Definition.get_String(audio),
            data.get_MultiStringAlt(entry.Hvo, CustomField(CellarPropertyType.MultiUnicode), audio),
            data.get_StringProp(entry.Hvo, CustomField(CellarPropertyType.String))
        }.Select(t => t.Text).Should().AllBe("missing-own.wav");

        void SetAll(string name, string fileName) => NonUndoableUnitOfWorkHelper.Do(cache.ActionHandlerAccessor, () =>
        {
            var (lexEntry, text) = (LexEntry(name), TsStringUtils.MakeString(fileName, audio));
            lexEntry.CitationForm.set_String(audio, text);
            lexEntry.LexemeFormOA.Form.set_String(audio, text);
            lexEntry.SensesOS[0].Definition.set_String(audio, text);
            data.SetMultiStringAlt(lexEntry.Hvo, CustomField(CellarPropertyType.MultiUnicode), audio, text);
            data.SetString(lexEntry.Hvo, CustomField(CellarPropertyType.String), text);
        });
    }

    /// <summary>Other tests leave files with the usual names</summary>
    /// <param name="homographs">Then FieldWorks merges the two headwords as well</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task RecordingsWithoutAFileHere_ArentJoined(bool homographs)
    {
        if (homographs) await Edit(FwData, "A", e => e.LexemeForm["en"] = "B");
        SetRecordings("A", "missing-other.wav");
        SetRecordings("B", "missing-own.wav");
        var (a, b) = (await Entry(FwData, "A"), await Entry(FwData, "B"));

        await FwData.MergeEntries(a, b, b.Copy(), new Dictionary<Guid, Guid> { [Id("a1")] = Id("b1") });

        RecordingsOfB().Should().AllBe("missing-own.wav");
        LexEntry("B").AlternateFormsOS.Should().HaveCount(homographs ? 0 : 1);
    }

    /// <summary>Both words have the same allomorph</summary>
    [Fact]
    public async Task RecordingsOfARepeatedAllomorph_ArentJoined()
    {
        var audio = FwData.Cache.WritingSystemFactory.GetWsFromStr(AudioWs);
        FwData.Do(() =>
        {
            foreach (var name in new[] { "A", "B" })
            {
                var allomorph = Create<IMoStemAllomorphFactory>().Create();
                LexEntry(name).AlternateFormsOS.Add(allomorph);
                allomorph.MorphTypeRA = LexEntry(name).LexemeFormOA.MorphTypeRA;
                allomorph.Form.SetVernacularDefaultWritingSystem("same");
                allomorph.Form.set_String(audio, TsStringUtils.MakeString($"missing-{name}.wav", audio));
            }
        });
        var (a, b) = (await Entry(FwData, "A"), await Entry(FwData, "B"));

        await FwData.MergeEntries(a, b, b.Copy());

        LexEntry("B").AlternateFormsOS.Where(f => f.Form.VernacularDefaultWritingSystem.Text == "same")
            .Select(f => f.Form.get_String(audio).Text).Should().Equal("missing-B.wav");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ARecordingThatWasChosen_IsKept_AlsoWithoutItsFileHere(bool homographs)
    {
        if (homographs) await Edit(FwData, "A", e => e.LexemeForm["en"] = "B");
        await Recording("own.wav");
        SetRecordings("A", "missing-other.wav");
        SetRecordings("B", "own.wav");
        var (a, b) = (await Entry(FwData, "A"), await Entry(FwData, "B"));
        var result = b.Copy();
        (result.CitationForm[AudioWs], result.LexemeForm[AudioWs]) = (a.CitationForm[AudioWs], a.LexemeForm[AudioWs]);
        result.Senses[0].Definition[AudioWs] = a.Senses[0].Definition[AudioWs];

        await FwData.MergeEntries(a, b, result, new Dictionary<Guid, Guid> { [Id("a1")] = Id("b1") });

        RecordingsOfB().Should().AllBe("missing-other.wav");
    }

    private string[] RecordingsOfB()
    {
        var audio = FwData.Cache.WritingSystemFactory.GetWsFromStr(AudioWs);
        var entry = LexEntry("B");
        return [entry.CitationForm.get_String(audio).Text, entry.LexemeFormOA.Form.get_String(audio).Text, LexSense("b1").Definition.get_String(audio).Text];
    }

    private void SetRecordings(string name, string fileName) => NonUndoableUnitOfWorkHelper.Do(FwData.Cache.ActionHandlerAccessor, () =>
    {
        var audio = FwData.Cache.WritingSystemFactory.GetWsFromStr(AudioWs);
        var (lexEntry, text) = (LexEntry(name), TsStringUtils.MakeString(fileName, audio));
        lexEntry.CitationForm.set_String(audio, text);
        lexEntry.LexemeFormOA.Form.set_String(audio, text);
        lexEntry.SensesOS[0].Definition.set_String(audio, text);
    });

    private async Task Merge(bool inLite)
    {
        if (inLite) await MergeInLite("A", "B");
        else MergeInFieldWorks("A", "B");
    }

    private async Task<string> Recording(string fileName)
    {
        var path = Path.Combine(FwData.Cache.LangProject.LinkedFilesRootDir, FwDataMiniLcmApi.AudioVisualFolder, fileName);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        await File.WriteAllTextAsync(path, fileName);
        return Fixture.Services.GetRequiredService<IMediaAdapter>().MediaUriFromPath(path, FwData.Cache).ToString();
    }
}

/// <summary>The same while merges of FieldWorks are synced as moves and a delete, as they are until somebody turns the setting on</summary>
[Trait("Category", "Integration")]
public class MergeRecordingAsMovesTests(SyncFixture fixture) : MergeRecordingTests(fixture)
{
    public override async Task InitializeAsync()
    {
        await base.InitializeAsync();
        Fixture.SyncConfig.RepeatFieldWorksMergesInCrdt = false;
    }
}
