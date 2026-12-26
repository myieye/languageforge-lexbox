using System.Text.Json;
using System.Xml.Linq;
using FwDataMiniLcmBridge;
using FwDataMiniLcmBridge.Api;
using FwLiteProjectSync.Tests.Fixtures;
using LcmCrdt;
using Microsoft.Extensions.DependencyInjection;
using MiniLcm;
using MiniLcm.Models;
using SIL.LCModel;
using SIL.LCModel.Core.Text;
using SIL.LCModel.Core.WritingSystems;
using SIL.LCModel.Infrastructure;
using SIL.WritingSystems;

namespace FwLiteProjectSync.Tests;

/// <summary>
/// Audio that is turned on in FW Lite must look in FieldWorks' files as if FieldWorks had added it.
/// FieldWorks' dialog isn't available here, so <see cref="AddAudioLikeFieldWorks"/> repeats its steps on a copy of the project.
/// </summary>
public class FieldWorksAudioParityTests : IAsyncLifetime
{
    private readonly SyncFixture _fixture = SyncFixture.Create("ws-parity-" + Guid.NewGuid().ToString("N")[..8], mockFwProjectLoader: false);
    private readonly Guid _entryId = Guid.NewGuid();
    private FwDataFactory Factory => _fixture.Services.GetRequiredService<FwDataFactory>();
    private FwDataProject Project => _fixture.FwDataApi.Project;

    public Task InitializeAsync() => _fixture.InitializeAsync();
    public Task DisposeAsync() => _fixture.DisposeAsync();

    // Languages that no other test uses: liblcm shares writing systems between projects, through a folder of the user
    public static IEnumerable<object[]> Texts =>
    [
        ["gaa", "gaa-Zxxx-x-audio"],
        ["gaa-Arab", "gaa-Zxxx-x-audio"],
        ["gaa-GH", "gaa-Zxxx-GH-x-audio"],
        ["gaa-x-north", "gaa-Zxxx-x-north-audio"],
        ["gaa-fonipa-x-etic", "gaa-Zxxx-x-audio"],
        ["qaa-x-parity", "qaa-Zxxx-x-parity-audio"],
        ["gaa-Qaaa-x-Kala", "gaa-Zxxx-x-audio"],
    ];

    [Theory]
    [MemberData(nameof(Texts))]
    public async Task AudioFromFwLite_IsTheSameAsAudioFromFieldWorks(string text, string audioId)
    {
        await AddText(text);
        await Reopen();
        await _fixture.SyncService.Import(_fixture.CrdtApi, _fixture.FwDataApi);
        await _fixture.RegenerateAndGetSnapshot();
        _fixture.FwDataApi.Save();
        await Factory.CloseProjectAsync(Project);
        var copy = CopyProject();
        var before = Read(Project);

        // FieldWorks
        using (var fieldWorks = Factory.GetFwDataMiniLcmApi(copy, false))
        {
            AddAudioLikeFieldWorks(fieldWorks.Cache, text).Should().Be(audioId);
            fieldWorks.Save();
        }
        await Factory.CloseProjectAsync(copy);

        // FW Lite
        _fixture.FwDataApi = Factory.GetFwDataMiniLcmApi(Project, false);
        (await _fixture.CrdtApi.TurnOnAudio(audioId)).WsId.Code.Should().Be(audioId);
        (await Sync()).Should().Be((0, 1));
        await Reopen();
        (await Sync()).Should().Be((0, 0));
        await Factory.CloseProjectAsync(Project);

        var expected = Read(copy);
        var actual = Read(Project);
        actual.Keys.Should().BeEquivalentTo(expected.Keys);
        foreach (var (file, content) in expected) actual[file].Should().Be(content, file);
        // It did change something, and nothing but this
        expected.Keys.Except(before.Keys).Should().Equal(Path.Combine("WritingSystemStore", audioId + ".ldml"));
        expected[Path.GetFileName(Project.FilePath)].Should().Contain($"en {text} {audioId}");
        before.Keys.Where(file => expected[file] != before[file]).Should().OnlyContain(file => !file.EndsWith(".ldml"));
    }

    [Fact]
    public async Task TurningOnAudio_LeavesTheSameWritingSystemOfOtherProjectsAlone()
    {
        const string audioId = "gaa-Zxxx-x-audio";
        await AddText("gaa");
        await Reopen();
        _fixture.FwDataApi.Save();
        await Factory.CloseProjectAsync(Project);
        var other = CopyProject();
        using (var fieldWorks = Factory.GetFwDataMiniLcmApi(other, false))
        {
            AddAudioLikeFieldWorks(fieldWorks.Cache, "gaa");
            SetDetails(fieldWorks.Cache.ServiceLocator.WritingSystemManager.Get(audioId));
            fieldWorks.Save();
        }
        await Factory.CloseProjectAsync(other);
        var before = Read(other);
        _fixture.FwDataApi = Factory.GetFwDataMiniLcmApi(Project, false);

        await _fixture.FwDataApi.TurnOnAudio(audioId);
        await Reopen();

        // Nor does it take over the details of the other project
        _fixture.FwDataApi.Cache.ServiceLocator.WritingSystemManager.Get(audioId).DefaultFontName.Should().Be("Andika");
        using (var fieldWorks = Factory.GetFwDataMiniLcmApi(other, false))
        {
            await fieldWorks.GetWritingSystems();
            fieldWorks.Save();
        }
        await Factory.CloseProjectAsync(other);
        Read(other).Should().BeEquivalentTo(before);
    }

    [Theory]
    [InlineData(true)] // hidden in the vernacular list
    [InlineData(false)] // only in the analysis list
    public async Task TurningOnAudio_KeepsTheDefinitionThatTheProjectAlreadyHas(bool hidden)
    {
        const string audioId = "gaa-Zxxx-x-audio";
        await AddText("gaa");
        AddAudioLikeFieldWorks(_fixture.FwDataApi.Cache, "gaa");
        NonUndoableUnitOfWorkHelper.Do(_fixture.FwDataApi.Cache.ActionHandlerAccessor, () =>
        {
            var container = _fixture.FwDataApi.Cache.ServiceLocator.WritingSystems;
            var audio = container.VernacularWritingSystems.Single(ws => ws.Id == audioId);
            SetDetails(audio);
            container.CurrentVernacularWritingSystems.Remove(audio);
            if (hidden) return;
            container.VernacularWritingSystems.Remove(audio);
            container.AddToCurrentAnalysisWritingSystems(audio);
        });
        await Reopen();
        await _fixture.SyncService.Import(_fixture.CrdtApi, _fixture.FwDataApi);
        await _fixture.RegenerateAndGetSnapshot();
        var before = WritingSystemFiles();

        await _fixture.CrdtApi.TurnOnAudio(audioId);
        (await Sync()).FwData.Should().Be(1);
        await Reopen();
        await Sync();
        await Reopen();
        (await Sync()).Should().Be((0, 0));

        (await _fixture.FwDataApi.GetWritingSystems()).Vernacular.Should().Contain(ws => ws.WsId == audioId);
        WritingSystemFiles().Should().BeEquivalentTo(before);

        Dictionary<string, string> WritingSystemFiles() =>
            Read(Project).Where(file => !file.Key.EndsWith(".fwdata")).ToDictionary(file => file.Key, file => file.Value);
    }

    private static void SetDetails(CoreWritingSystemDefinition ws)
    {
        ws.Abbreviation = "Theirs";
        ws.DefaultFont = new FontDefinition("Awami Nastaliq");
        ws.Keyboard = "en-US_Theirs";
        ws.SpellCheckingId = "their_spelling";
        ws.DefaultCollation = new IcuRulesCollationDefinition("standard") { IcuRules = "&z < a" };
    }

    [Fact]
    public async Task AudioFromFieldWorks_ArrivesInFwLiteAsIfTurnedOnThere()
    {
        await AddText("gaa");
        await Reopen();
        await _fixture.SyncService.Import(_fixture.CrdtApi, _fixture.FwDataApi);
        await _fixture.RegenerateAndGetSnapshot();
        var expected = AudioWritingSystems.FindMissing(await _fixture.CrdtApi.GetWritingSystems()).Single(ws => ws.WsId == "gaa-Zxxx-x-audio");
        AddAudioLikeFieldWorks(_fixture.FwDataApi.Cache, "gaa");
        await Reopen();
        var file = Read(Project);

        (await Sync()).Should().Be((1, 0));
        await Reopen();
        (await Sync()).Should().Be((0, 0));

        var vernacular = (await _fixture.CrdtApi.GetWritingSystems()).Vernacular;
        vernacular.Select(ws => ws.WsId.Code).Should().Equal("en", "gaa", "gaa-Zxxx-x-audio");
        vernacular[2].Should().BeEquivalentTo(expected, options => options
            .Excluding(ws => ws.Id).Excluding(ws => ws.MaybeId).Excluding(ws => ws.Order).Excluding(ws => ws.Exemplars)
            // Comes along when FieldWorks adds it, but is never used
            .Excluding(ws => ws.IcuCollationRules).Excluding(ws => ws.SystemCollationLocale));
        Read(Project).Should().BeEquivalentTo(file);
    }

    /// <summary>
    /// FwWritingSystemSetupModel in FieldWorks: AddAudioHandler, then the parts of Save that apply to a new writing system.
    /// https://github.com/sillsdev/FieldWorks/blob/develop/Src/FwCoreDlgs/FwWritingSystemSetupModel.cs
    /// </summary>
    private static string AddAudioLikeFieldWorks(LcmCache cache, string text)
    {
        var manager = cache.ServiceLocator.WritingSystemManager;
        var container = cache.ServiceLocator.WritingSystems;
        var selected = new CoreWritingSystemDefinition(manager.Get(text), true);
        var audio = new CoreWritingSystemDefinition(selected) { IsVoice = true };
        audio.Language = new LanguageSubtag(audio.Language, selected.LanguageName);
        NonUndoableUnitOfWorkHelper.Do(cache.ActionHandlerAccessor, () =>
        {
            manager.Replace(audio);
            Insert(container.VernacularWritingSystems);
            Insert(container.CurrentVernacularWritingSystems);
            manager.Save();
        });
        return audio.Id;

        void Insert(ICollection<CoreWritingSystemDefinition> list)
        {
            var all = list.ToList();
            all.Insert(all.FindIndex(ws => ws.Id == text) + 1, audio);
            list.Clear();
            foreach (var ws in all) list.Add(ws);
        }
    }

    /// <summary>A text that uses everything a FieldWorks user can set for a writing system</summary>
    private async Task AddText(string text)
    {
        var api = _fixture.FwDataApi;
        NonUndoableUnitOfWorkHelper.Do(api.Cache.ActionHandlerAccessor, () =>
        {
            // A new definition, because liblcm could find one that another test left in the shared folder
            var ws = new CoreWritingSystemDefinition(text) { Abbreviation = "Our" };
            api.Cache.ServiceLocator.WritingSystemManager.Replace(ws);
            api.Cache.ServiceLocator.WritingSystems.AddToCurrentVernacularWritingSystems(ws);
            ws.Language = new LanguageSubtag(ws.Language, "Our language");
            ws.DefaultFont = new FontDefinition("Andika") { Features = "litr=1", RelativeSize = 1.5f };
            ws.Fonts.Add(new FontDefinition("Awami Nastaliq"));
            ws.RightToLeftScript = true;
            ws.Keyboard = "en-US_Our";
            ws.IsGraphiteEnabled = true;
            ws.SpellCheckingId = "our_spelling";
            ws.LegacyMapping = "our-converter";
            ws.WindowsLcid = "0x0409";
            ws.DefaultRegion = "MZ";
            ws.NumberingSystem = new NumberingSystemDefinition("arab");
            ws.MatchedPairs.Add(new MatchedPair("[", "]", true));
            ws.PunctuationPatterns.Add(new PunctuationPattern("!", PunctuationPatternContext.Final));
            ws.QuotationMarks.Add(new QuotationMark("«", "»", "»", 1, QuotationMarkingSystemType.Normal));
            var letters = new CharacterSetDefinition("main");
            foreach (var letter in new[] { "a", "ç", "ch" }) letters.Characters.Add(letter);
            ws.CharacterSets.Add(letters);
            var index = new CharacterSetDefinition("index");
            foreach (var letter in new[] { "A", "Ç" }) index.Characters.Add(letter);
            ws.CharacterSets.Add(index);
            ws.DefaultCollation = new IcuRulesCollationDefinition("standard") { IcuRules = "&c < ch" };
        });
        await api.CreateEntry(new() { Id = _entryId, LexemeForm = { ["en"] = "apple", [text] = "maçã" } });
    }

    private async Task Reopen()
    {
        var project = Project;
        _fixture.FwDataApi.Save();
        await Factory.CloseProjectAsync(project);
        _fixture.FwDataApi = Factory.GetFwDataMiniLcmApi(project, false);
    }

    private async Task<(int Crdt, int FwData)> Sync()
    {
        var snapshot = await _fixture.Services.GetRequiredService<ProjectSnapshotService>().GetProjectSnapshot(Project);
        var result = await _fixture.SyncService.Sync(_fixture.CrdtApi, _fixture.FwDataApi, snapshot!);
        await _fixture.RegenerateAndGetSnapshot();
        _fixture.FwDataApi.Save();
        return (result.CrdtChanges, result.FwdataChanges);
    }

    private FwDataProject CopyProject()
    {
        var copy = new FwDataProject(Project.Name + "-copy", Project.ProjectsPath);
        var from = Path.GetDirectoryName(Project.FilePath)!;
        var to = Path.GetDirectoryName(copy.FilePath)!;
        foreach (var file in Directory.GetFiles(from, "*", SearchOption.AllDirectories))
        {
            var target = Path.Combine(to, Path.GetRelativePath(from, file).Replace(Path.GetFileName(Project.FilePath), Path.GetFileName(copy.FilePath)));
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(file, target);
        }
        return copy;
    }

    /// <summary>All of FieldWorks' own files, without the times of saving</summary>
    private Dictionary<string, string> Read(FwDataProject project)
    {
        var folder = Path.GetDirectoryName(project.FilePath)!;
        return Directory.GetFiles(folder, "*", SearchOption.AllDirectories)
            .Where(file => Path.GetExtension(file) is ".fwdata" or ".ldml" or ".plsx" or ".ulsx")
            .ToDictionary(file => Path.GetRelativePath(folder, file).Replace(project.Name + ".fwdata", Project.Name + ".fwdata"), file =>
            {
                var xml = XDocument.Load(file);
                foreach (var time in xml.Descendants("DateModified").ToArray()) time.Remove();
                foreach (var generation in xml.Descendants("generation").ToArray()) generation.Remove();
                return xml.ToString();
            });
    }
}
