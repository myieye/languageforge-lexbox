using FwDataMiniLcmBridge.Api;
using FwDataMiniLcmBridge.Media;
using FwLiteProjectSync.Tests.Fixtures;
using Microsoft.Extensions.DependencyInjection;
using MiniLcm;
using MiniLcm.Media;
using MiniLcm.Models;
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
    public async Task RecordingsWithoutAFileHere_ArentJoined()
    {
        var cache = FwData.Cache;
        var audio = cache.WritingSystemFactory.GetWsFromStr(AudioWs);
        SetRecordings("A", "other.wav");
        SetRecordings("B", "own.wav");
        var (a, b) = (await Entry(FwData, "A"), await Entry(FwData, "B"));

        await FwData.MergeEntries(a, b, b.Copy(), new Dictionary<Guid, Guid> { [Id("a1")] = Id("b1") });

        var entry = LexEntry("B");
        new[]
        {
            entry.CitationForm.get_String(audio), entry.LexemeFormOA.Form.get_String(audio), LexSense("b1").Definition.get_String(audio)
        }.Select(t => t.Text).Should().AllBe("own.wav");

        void SetRecordings(string name, string fileName) => NonUndoableUnitOfWorkHelper.Do(cache.ActionHandlerAccessor, () =>
        {
            var (lexEntry, text) = (LexEntry(name), TsStringUtils.MakeString(fileName, audio));
            lexEntry.CitationForm.set_String(audio, text);
            lexEntry.LexemeFormOA.Form.set_String(audio, text);
            lexEntry.SensesOS[0].Definition.set_String(audio, text);
        });
    }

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
