using FwDataMiniLcmBridge;
using FwDataMiniLcmBridge.Api;
using FwDataMiniLcmBridge.Media;
using FwLiteProjectSync.Tests.Fixtures;
using LcmCrdt;
using Microsoft.Extensions.DependencyInjection;
using LexCore.Sync;
using MiniLcm;
using MiniLcm.Media;
using MiniLcm.Models;
using MiniLcm.SyncHelpers;
using SIL.Harmony;
using SIL.Harmony.Resource;
using SIL.LCModel;
using SIL.LCModel.Core.Cellar;
using SIL.LCModel.Core.KernelInterfaces;
using SIL.LCModel.Core.Text;
using SIL.LCModel.DomainServices;
using SIL.LCModel.Infrastructure;

namespace FwLiteProjectSync.Tests;

/// <summary>
/// Recordings and pictures from FW Lite that the server can't map to a file yet. FieldWorks doesn't get them,
/// and that must not look as if somebody had deleted them there.
/// </summary>
public class UnresolvedMediaSyncTests : IAsyncLifetime
{
    private const string AudioWs = "en-Zxxx-x-audio";
    private readonly ServerFiles _files = new();
    private readonly SyncFixture _fixture;
    private FwDataMiniLcmApi FwData => _fixture.FwDataApi;
    private CrdtMiniLcmApi Crdt => _fixture.CrdtApi;

    private readonly Entry _entry = new()
    {
        Id = Guid.NewGuid(), LexemeForm = { ["en"] = "word" },
        Senses =
        [
            new Sense
            {
                Id = Guid.NewGuid(), Gloss = { ["en"] = "gloss" }, Pictures = [new Picture { Id = Guid.NewGuid(), MediaUri = MediaUri.NotFound }],
                ExampleSentences = [new ExampleSentence { Id = Guid.NewGuid(), Translations = [new Translation { Id = Guid.NewGuid(), Text = { ["en"] = new RichString("translation", "en") } }] }]
            }
        ]
    };

    public UnresolvedMediaSyncTests()
    {
        _fixture = SyncFixture.Create("unresolved-media-" + Guid.NewGuid().ToString("N")[..8], nameof(UnresolvedMediaSyncTests),
            configureServices: services => services.AddSingleton<IMediaAdapter>(_files));
    }

    /// <summary>Like the server's: what has a row in the Files table has a path, whether the file is there or not</summary>
    private class ServerFiles : IMediaAdapter
    {
        private readonly Dictionary<Guid, string> _paths = [];

        public MediaUri New() => new(Guid.NewGuid(), "lexbox.test");
        public void Add(MediaUri uri) => _paths[uri.FileId] = $"{uri.FileId:N}.wav";
        public void Remove(MediaUri uri) => _paths.Remove(uri.FileId);

        /// <summary>These arrive as soon as somebody has asked for them</summary>
        public HashSet<MediaUri> OnTheirWay { get; } = [];

        public MediaUri MediaUriFromPath(string path, LcmCache cache) =>
            _paths.FirstOrDefault(p => p.Value == Path.GetFileName(path)).Key is var id && id == default ? MediaUri.NotFound : new MediaUri(id, "lexbox.test");

        public string? PathFromMediaUri(MediaUri mediaUri, LcmCache cache)
        {
            if (OnTheirWay.Remove(mediaUri))
            {
                Add(mediaUri);
                return null;
            }
            return _paths.TryGetValue(mediaUri.FileId, out var name) ? Path.Join(cache.LangProject.LinkedFilesRootDir, FwDataMiniLcmApi.AudioVisualFolder, name) : null;
        }
    }

    public async Task InitializeAsync()
    {
        await _fixture.InitializeAsync();
        await FwData.CreateWritingSystem(new WritingSystem { Id = Guid.NewGuid(), WsId = AudioWs, Name = "audio", Abbreviation = "audio", Font = "Arial", Type = WritingSystemType.Vernacular });
        await FwData.CreateEntry(_entry.Copy());
        await _fixture.SyncService.Import(Crdt, FwData);
        await _fixture.RegenerateAndGetSnapshot();
    }

    public Task DisposeAsync() => _fixture.DisposeAsync();

    private async Task<SyncResult> Sync(Action? beforeSnapshot = null)
    {
        // The server opens it for every sync
        var (project, readCustomFieldValues) = (FwData.Project, FwData.ReadCustomFieldValues);
        FwData.Dispose();
        _fixture.FwDataApi = _fixture.Services.GetRequiredService<FwDataFactory>().GetFwDataMiniLcmApi(project, false);
        FwData.ReadCustomFieldValues = readCustomFieldValues;
        var snapshots = _fixture.Services.GetRequiredService<ProjectSnapshotService>();
        var snapshot = await snapshots.GetProjectSnapshot(FwData.Project);
        // as PendingMergeService does
        return await _fixture.SyncService.Sync(Crdt, FwData, snapshot!, beforeSave: lexemeForms =>
        {
            beforeSnapshot?.Invoke();
            return snapshots.WriteProjectSnapshot(Crdt, ProjectSnapshotService.SnapshotPath(FwData.Project), FwData, lexemeForms);
        });
    }

    private async Task SyncShouldDoNothing()
    {
        var result = await Sync();
        (result.CrdtChanges, result.FwdataChanges).Should().Be((0, 0));
    }

    private static RichString? Rich(MediaUri? uri) => uri is null ? null : new RichString(uri.Value.ToString(), AudioWs);

    /// <summary>In every place that can have a recording, and the picture</summary>
    private async Task SetMedia(IMiniLcmApi api, MediaUri? uri)
    {
        var before = (await api.GetEntry(_entry.Id))!;
        var after = before.Copy();
        var sense = after.Senses[0];
        var example = sense.ExampleSentences[0];
        foreach (var texts in new[] { after.LexemeForm, after.CitationForm, sense.Gloss })
        {
            if (uri is null) texts.Remove(AudioWs);
            else texts[AudioWs] = uri.Value.ToString();
        }
        foreach (var texts in new[] { after.LiteralMeaning, after.Note, sense.Definition, sense.Pictures[0].Caption, example.Sentence, example.Translations[0].Text })
        {
            if (uri is null) texts.Remove(AudioWs);
            else texts[AudioWs] = Rich(uri)!;
        }
        sense.Pictures[0].MediaUri = uri ?? MediaUri.NotFound;
        await api.UpdateEntry(before, after);
    }

    private static string[] Media(Entry entry)
    {
        var sense = entry.Senses[0];
        var example = sense.ExampleSentences[0];
        var picture = sense.Pictures.FirstOrDefault();
        string Text(MultiString texts) => texts.Values.TryGetValue(AudioWs, out var text) ? text : "";
        string RichText(RichMultiString texts) => texts.TryGetValue(AudioWs, out var text) ? text.GetPlainText() : "";
        return
        [
            Text(entry.LexemeForm), Text(entry.CitationForm), Text(sense.Gloss),
            RichText(entry.LiteralMeaning), RichText(entry.Note), RichText(sense.Definition), RichText(picture?.Caption ?? []), RichText(example.Sentence), RichText(example.Translations[0].Text),
            picture is null || picture.MediaUri == MediaUri.NotFound ? "" : picture.MediaUri.ToString()
        ];
    }

    private async Task ShouldHave(IMiniLcmApi api, MediaUri? uri, string because = "")
    {
        Media((await api.GetEntry(_entry.Id))!).Should().Equal(Enumerable.Repeat(uri?.ToString() ?? "", 10), because);
    }

    /// <summary>As the page for adding words makes them: people who can't write only say or photograph a word</summary>
    [Theory, InlineData(false), InlineData(true)]
    public async Task WordsWithoutText_StayTheSame(bool filesArriveLater)
    {
        var (recording, photo) = (_files.New(), _files.New());
        Entry[] words =
        [
            new() { Id = Guid.NewGuid(), LexemeForm = { [AudioWs] = recording.ToString() } },
            new() { Id = Guid.NewGuid(), Senses = [new Sense { Id = Guid.NewGuid(), Pictures = [new Picture { Id = Guid.NewGuid(), MediaUri = photo }] }] }
        ];
        foreach (var word in words) await Crdt.CreateEntry(word.Copy(), CreateEntryOptions.WithMainPublication);
        if (filesArriveLater) await Sync();
        _files.Add(recording);
        _files.Add(photo);
        await Sync();
        await SyncShouldDoNothing();
        await SyncShouldDoNothing();

        foreach (var api in new IMiniLcmApi[] { Crdt, FwData })
        {
            var spoken = (await api.GetEntry(words[0].Id))!;
            spoken.LexemeForm[AudioWs].Should().Be(recording.ToString());
            spoken.LexemeForm.Values.Should().HaveCount(1);
            spoken.Senses.Should().BeEmpty();
            var photographed = (await api.GetEntry(words[1].Id))!;
            photographed.LexemeForm.Values.Should().BeEmpty();
            photographed.Senses.Should().ContainSingle().Which.Pictures.Should().ContainSingle().Which.MediaUri.Should().Be(photo);
        }
    }

    [Theory, InlineData(false), InlineData(true)]
    public async Task AFileThatArrivesLater_IsSyncedThen(bool replacesAnother)
    {
        MediaUri? old = null;
        if (replacesAnother)
        {
            _files.Add((old = _files.New()).Value);
            await SetMedia(FwData, old);
            await Sync();
            await ShouldHave(Crdt, old);
        }
        var recording = _files.New();
        await SetMedia(Crdt, recording);

        for (var i = 0; i < 3; i++)
        {
            await SyncShouldDoNothing();
            await ShouldHave(Crdt, recording, "nobody deleted it");
            await ShouldHave(FwData, old, "it can't have the new one yet");
        }

        _files.Add(recording);
        (await Sync()).CrdtChanges.Should().Be(0);
        await ShouldHave(Crdt, recording);
        await ShouldHave(FwData, recording);
        await SyncShouldDoNothing();
    }

    /// <summary>The usual case: the server reserves a path as soon as it knows the name of the file, see ADR 0001</summary>
    [Fact]
    public async Task AFileWithAReservedPath_IsSyncedAtOnce()
    {
        var recording = _files.New();
        _files.Add(recording);
        await SetMedia(Crdt, recording);

        await Sync();

        await ShouldHave(FwData, recording);
        await SyncShouldDoNothing();
        await ShouldHave(Crdt, recording);
    }

    [Theory, InlineData(false), InlineData(true)]
    public async Task ARecordingDeletedInFwLiteBeforeItsFileArrives_StaysDeleted(bool arrives)
    {
        var recording = _files.New();
        await SetMedia(Crdt, recording);
        await Sync();
        await SetMedia(Crdt, null);
        if (arrives) _files.Add(recording);

        await SyncShouldDoNothing();

        await ShouldHave(Crdt, null);
        await ShouldHave(FwData, null);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task ADeletionInFieldWorks_IsSynced(bool waitedForItsFile, bool theFileIsGoneToo)
    {
        var recording = _files.New();
        if (!waitedForItsFile) _files.Add(recording);
        await SetMedia(Crdt, recording);
        await Sync();
        _files.Add(recording);
        await Sync();
        await ShouldHave(FwData, recording);
        await SetMedia(FwData, null);
        if (theFileIsGoneToo) _files.Remove(recording);

        await Sync();

        // FieldWorks can't take the file away from a picture
        Media((await Crdt.GetEntry(_entry.Id))!)[..9].Should().OnlyContain(text => text == "");
        await SyncShouldDoNothing();
    }

    [Theory, InlineData(false), InlineData(true)]
    public async Task WhatFieldWorksRecordsMeanwhile_Wins(bool inTheSameSync)
    {
        await SetMedia(Crdt, _files.New());
        if (!inTheSameSync) await Sync();
        var fieldWorks = _files.New();
        _files.Add(fieldWorks);
        await SetMedia(FwData, fieldWorks);

        await Sync();

        await ShouldHave(Crdt, fieldWorks);
        await ShouldHave(FwData, fieldWorks);
        await SyncShouldDoNothing();
    }

    [Fact]
    public async Task ANewWordWithARecordingAndAPicture_KeepsThem()
    {
        var recording = _files.New();
        var word = new Entry
        {
            Id = Guid.NewGuid(), LexemeForm = { ["en"] = "new", [AudioWs] = recording.ToString() },
            Senses = [new Sense { Id = Guid.NewGuid(), Gloss = { ["en"] = "new" }, Pictures = [new Picture { Id = Guid.NewGuid(), MediaUri = recording }] }]
        };
        await Crdt.CreateEntry(word);
        (await Sync()).FwdataChanges.Should().Be(1);
        await SyncShouldDoNothing();
        (await FwData.GetEntry(word.Id))!.LexemeForm.Values.Should().NotContainKey(AudioWs);

        _files.Add(recording);
        await Sync();

        foreach (var api in new IMiniLcmApi[] { Crdt, FwData })
        {
            var entry = (await api.GetEntry(word.Id))!;
            entry.LexemeForm[AudioWs].Should().Be(recording.ToString());
            entry.Senses[0].Pictures[0].MediaUri.Should().Be(recording);
        }
        await SyncShouldDoNothing();
    }

    /// <summary>FieldWorks has nothing to compare the new word with. The next one still has to be looked at</summary>
    [Fact]
    public async Task ARecordingInAWord_AfterOneThatIsNew_IsntCountedAsAChange()
    {
        await Crdt.CreateEntry(new Entry { Id = Guid.NewGuid(), LexemeForm = { ["en"] = "a new one" } });
        var recording = _files.New();
        await SetMedia(Crdt, recording);

        (await Sync()).FwdataChanges.Should().Be(1, "only the word is new to FieldWorks");
        await SyncShouldDoNothing();
        await ShouldHave(Crdt, recording);
    }

    /// <summary>FieldWorks' merge gives the remaining word the old recording. That stays there until it can have the new one</summary>
    [Fact]
    public async Task ARecordingThatWasChosenInAMerge_ReplacesTheOldOneWhenItsFileArrives()
    {
        var (old, chosen) = (_files.New(), _files.New());
        _files.Add(old);
        var other = await FwData.CreateEntry(new Entry { Id = Guid.NewGuid(), LexemeForm = { ["en"] = "other" }, Note = { [AudioWs] = Rich(old)! } });
        await Sync();
        var target = (await Crdt.GetEntry(_entry.Id))!;
        var result = target.Copy();
        result.Note[AudioWs] = Rich(chosen)!;
        await Crdt.MergeEntries((await Crdt.GetEntry(other.Id))!, target, result, new Dictionary<Guid, Guid>());

        for (var i = 0; i < 2; i++)
        {
            await Sync();
            (await NoteOf(FwData)).Should().Be(old.ToString());
            (await NoteOf(Crdt)).Should().Be(chosen.ToString());
        }

        _files.Add(chosen);
        await Sync();
        (await NoteOf(FwData)).Should().Be(chosen.ToString());
        await SyncShouldDoNothing();

        async Task<string> NoteOf(IMiniLcmApi api) => (await api.GetEntry(_entry.Id))!.Note[AudioWs].GetPlainText();
    }

    /// <summary>With formatting it isn't the name of a file, and reading that as one would stop the sync. Only FieldWorks can write this. Nor is an empty text one</summary>
    [Fact]
    public async Task AFormattedTextInTheAudioWritingSystem_IsLeftAlone()
    {
        NonUndoableUnitOfWorkHelper.Do(FwData.Cache.ActionHandlerAccessor, () =>
        {
            var ws = FwData.Cache.ServiceLocator.WritingSystemManager.Get(AudioWs).Handle;
            var text = TsStringUtils.MakeString("recorded yesterday", ws).GetBldr();
            text.SetIntPropValues(0, 8, (int)FwTextPropType.ktptBold, (int)FwTextPropVar.ktpvEnum, (int)FwTextToggleVal.kttvForceOn);
            FwData.EntriesRepository.GetObject(_entry.Id).Comment.set_String(ws, text.GetString());
        });
        await Crdt.UpdateEntry(_entry.Id, new UpdateObjectInput<Entry>().Set(e => e.LexemeForm[AudioWs], ""));

        await Sync();

        await SyncShouldDoNothing();
        foreach (var api in new IMiniLcmApi[] { Crdt, FwData })
            (await api.GetEntry(_entry.Id))!.Note[AudioWs].GetPlainText().Should().Be("recorded yesterday");
    }

    [Fact]
    public async Task APictureWithoutAnyRecording_IsKeptToo()
    {
        var picture = _files.New();
        await Crdt.UpdatePicture(_entry.Id, _entry.Senses[0].Id, _entry.Senses[0].Pictures[0].Id, new UpdateObjectInput<Picture>().Set(p => p.MediaUri, picture));

        for (var i = 0; i < 3; i++) await SyncShouldDoNothing();

        (await Crdt.GetEntry(_entry.Id))!.Senses[0].Pictures[0].MediaUri.Should().Be(picture);
    }

    [Fact]
    public async Task ASenseThatIsMovedInTheSameSync_KeepsItsRecordings()
    {
        var other = await Crdt.CreateEntry(new Entry { Id = Guid.NewGuid(), LexemeForm = { ["en"] = "other" } });
        await Sync();
        var recording = _files.New();
        await SetMedia(Crdt, recording);
        await Crdt.MoveSense(other.Id, _entry.Senses[0].Id, new BetweenPosition(null, null), MoveKind.Reparent);

        (await Sync()).FwdataChanges.Should().Be(1, "only the move is new to FieldWorks");
        await SyncShouldDoNothing();

        (await Crdt.GetEntry(other.Id))!.Senses.Single().Gloss[AudioWs].Should().Be(recording.ToString());
    }

    /// <summary>In a single text, a recording replaces the text in another language</summary>
    [Theory]
    [InlineData(CellarPropertyType.String, false)]
    [InlineData(CellarPropertyType.MultiString, false)]
    [InlineData(CellarPropertyType.MultiString, true)]
    public async Task ARecordingInACustomField_IsSyncedWhenItsFileArrives(CellarPropertyType type, bool snapshotOnlyKnowsFwLite)
    {
        var isSingle = type == CellarPropertyType.String;
        CreateCustomFields(type);
        await SetCustomTexts(FwData, type, "en", new RichString("text", "en"));
        await Sync();
        var recording = await NewUnsentRecording();
        if (!isSingle) await SetCustomTexts(Crdt, type, "en", null);
        await SetCustomTexts(Crdt, type, AudioWs, Rich(recording));

        (await Sync()).FwdataChanges.Should().Be(isSingle ? 0 : 3, "clearing the text doesn't have to wait");
        if (snapshotOnlyKnowsFwLite) await _fixture.RegenerateAndGetSnapshot();
        for (var i = 0; i < 2; i++) await SyncShouldDoNothing();
        (await CustomTexts(Crdt)).Should().Equal(Enumerable.Repeat($"{AudioWs}: {recording}", 3));
        (await CustomTexts(FwData)).Should().Equal(isSingle ? Enumerable.Repeat("en: text", 3) : []);

        _files.Add(recording);
        await Sync();
        (await CustomTexts(FwData)).Should().Equal(Enumerable.Repeat($"{AudioWs}: {recording}", 3));
        await SetCustomTexts(FwData, type, AudioWs, null);
        await Sync();
        (await CustomTexts(Crdt)).Should().BeEmpty("it was deleted in FieldWorks");
        await SyncShouldDoNothing();
    }

    /// <summary>In a word without a picture or another recording, which would be enough to have it looked at</summary>
    [Theory]
    [InlineData(CellarPropertyType.String, false, false)]
    [InlineData(CellarPropertyType.String, false, true)]
    [InlineData(CellarPropertyType.MultiString, false, false)]
    [InlineData(CellarPropertyType.MultiString, true, false)]
    [InlineData(CellarPropertyType.MultiString, true, true)]
    public async Task ARecordingInACustomField_OfAWordWithoutAnyOther_IsKept(CellarPropertyType type, bool besideAText, bool snapshotOnlyKnowsFwLite)
    {
        CreateCustomFields(type);
        await Crdt.DeletePicture(_entry.Id, _entry.Senses[0].Id, _entry.Senses[0].Pictures[0].Id);
        if (besideAText) await SetCustomTexts(FwData, type, "en", new RichString("text", "en"));
        await Sync();
        var recording = snapshotOnlyKnowsFwLite ? await NewUnsentRecording() : _files.New();
        await SetCustomTexts(Crdt, type, AudioWs, Rich(recording));
        string[] text = besideAText ? ["en: text"] : [], both = [.. text, $"{AudioWs}: {recording}"];

        (await Sync()).FwdataChanges.Should().Be(0);
        if (snapshotOnlyKnowsFwLite) await _fixture.RegenerateAndGetSnapshot();
        for (var i = 0; i < 2; i++) await SyncShouldDoNothing();
        (await CustomTexts(Crdt)).Should().BeEquivalentTo([.. both, .. both, .. both]);
        (await CustomTexts(FwData)).Should().Equal([.. text, .. text, .. text]);

        _files.Add(recording);
        await Sync();
        (await CustomTexts(FwData)).Should().BeEquivalentTo([.. both, .. both, .. both]);
        await SyncShouldDoNothing();
    }

    /// <summary>There is room for one, and with such a snapshot nobody knows which one is newer</summary>
    [Fact]
    public async Task ASnapshotThatOnlyKnowsFwLite_KeepsTheTextThatFieldWorksHasInACustomField()
    {
        const CellarPropertyType type = CellarPropertyType.String;
        CreateCustomFields(type);
        await SetCustomTexts(FwData, type, "en", new RichString("text", "en"));
        await Sync();
        await SetCustomTexts(Crdt, type, AudioWs, Rich(await NewUnsentRecording()));
        await Sync();
        await _fixture.RegenerateAndGetSnapshot();

        await Sync();

        foreach (var api in new IMiniLcmApi[] { Crdt, FwData }) (await CustomTexts(api)).Should().Equal(Enumerable.Repeat("en: text", 3));
        await SyncShouldDoNothing();
    }

    private void CreateCustomFields(CellarPropertyType type)
    {
        foreach (var classId in new[] { LexEntryTags.kClassId, LexSenseTags.kClassId, LexExampleSentenceTags.kClassId })
        {
            var field = new FieldDescription(FwData.Cache) { Class = classId, Name = "Field", Userlabel = "Field", HelpString = "", Type = type, WsSelector = WritingSystemServices.kwsAnal };
            NonUndoableUnitOfWorkHelper.Do(FwData.Cache.ActionHandlerAccessor, field.UpdateCustomField);
        }
        FwData.ReadCustomFieldValues = true;
    }

    private async Task SetCustomTexts(IMiniLcmApi api, CellarPropertyType type, string ws, RichString? text)
    {
        CustomFieldText[] Texts(string @class) => [new(CustomFieldDefinition.MakeId(@class, type.ToString(), "Field"), ws, text?.Copy())];
        await api.SetCustomFieldTexts<Entry>(_entry.Id, _entry.Id, Texts(CustomFieldClass.Entry));
        await api.SetCustomFieldTexts<Sense>(_entry.Id, _entry.Senses[0].Id, Texts(CustomFieldClass.Sense));
        await api.SetCustomFieldTexts<ExampleSentence>(_entry.Id, _entry.Senses[0].ExampleSentences[0].Id, Texts(CustomFieldClass.ExampleSentence));
    }

    private async Task<string[]> CustomTexts(IMiniLcmApi api)
    {
        var entry = (await api.GetEntry(_entry.Id))!;
        return [.. new[] { entry.CustomFields, entry.Senses[0].CustomFields, entry.Senses[0].ExampleSentences[0].CustomFields }
            .SelectMany(c => c!.Texts.Values).SelectMany(t => t).Select(t => $"{t.Key}: {t.Value.GetPlainText()}")];
    }

    /// <summary>What else changes in the same word still goes both ways</summary>
    [Fact]
    public async Task OtherEditsOfTheSameWord_AreSynced()
    {
        var recording = _files.New();
        await SetMedia(Crdt, recording);
        await Crdt.UpdateEntry(_entry.Id, new UpdateObjectInput<Entry>().Set(e => e.CitationForm["en"], "lite"));
        await FwData.UpdateSense(_entry.Id, _entry.Senses[0].Id, new UpdateObjectInput<Sense>().Set(s => s.Gloss["en"], "fieldworks"));

        await Sync();

        foreach (var api in new IMiniLcmApi[] { Crdt, FwData })
        {
            var entry = (await api.GetEntry(_entry.Id))!;
            entry.CitationForm["en"].Should().Be("lite");
            entry.Senses[0].Gloss["en"].Should().Be("fieldworks");
        }
        await ShouldHave(Crdt, recording);
        await SyncShouldDoNothing();
    }

    /// <summary>Uploads don't wait for a sync</summary>
    [Fact]
    public async Task AFileThatArrivesDuringASync_IsSyncedByTheNext()
    {
        var recording = _files.New();
        await SetMedia(Crdt, recording);
        await Sync(beforeSnapshot: () => _files.Add(recording));
        await ShouldHave(FwData, null);

        await Sync();

        await ShouldHave(Crdt, recording);
        await ShouldHave(FwData, recording);
        await SyncShouldDoNothing();
    }

    /// <summary>Whenever it arrives, the snapshot may not say that FieldWorks has something that wasn't written</summary>
    [Fact]
    public async Task FilesThatArriveJustAfterTheServerWasAsked_AreSyncedByTheNext()
    {
        var words = await CreateWordsWithOneMediaEach(isNew: false);
        words.AddRange(await CreateWordsWithOneMediaEach(isNew: true));
        _files.OnTheirWay.UnionWith(words.Select(w => w.Media));
        await Sync();
        _files.OnTheirWay.Should().BeEmpty("the sync should have asked for all of them");
        foreach (var word in words) (await MediaOf(FwData, word.Id)).Should().BeEmpty(word.Place);

        await Sync();

        foreach (var word in words)
        {
            (await MediaOf(Crdt, word.Id)).Should().Equal([word.Media.ToString()], word.Place);
            (await MediaOf(FwData, word.Id)).Should().Equal([word.Media.ToString()], word.Place);
        }
        await SyncShouldDoNothing();
    }

    /// <summary>Each place is the only one in its word: otherwise another one would be enough to have the word looked at</summary>
    [Fact]
    public async Task AWordWithARecordingInOnlyOnePlace_KeepsIt()
    {
        var words = await CreateWordsWithOneMediaEach(isNew: false);

        for (var i = 0; i < 2; i++) await SyncShouldDoNothing();
        foreach (var word in words)
        {
            (await MediaOf(Crdt, word.Id)).Should().Equal([word.Media.ToString()], word.Place);
            (await MediaOf(FwData, word.Id)).Should().BeEmpty(word.Place);
            _files.Add(word.Media);
        }

        (await Sync()).CrdtChanges.Should().Be(0);
        foreach (var word in words) (await MediaOf(FwData, word.Id)).Should().Equal([word.Media.ToString()], word.Place);
        await SyncShouldDoNothing();
    }

    private record WordWithMedia(Guid Id, string Place, MediaUri Media);

    /// <summary>A picture without a file would be enough to have its word looked at</summary>
    private readonly MediaUri _imageWithFile = new(Guid.NewGuid(), "lexbox.test");

    /// <param name="isNew">to FieldWorks. Otherwise, only the recording is.</param>
    private async Task<List<WordWithMedia>> CreateWordsWithOneMediaEach(bool isNew)
    {
        var places = new Dictionary<string, Action<Entry, MediaUri>>
        {
            ["lexeme form"] = (e, uri) => e.LexemeForm[AudioWs] = uri.ToString(),
            ["citation form"] = (e, uri) => e.CitationForm[AudioWs] = uri.ToString(),
            ["gloss"] = (e, uri) => e.Senses[0].Gloss[AudioWs] = uri.ToString(),
            ["literal meaning"] = (e, uri) => e.LiteralMeaning[AudioWs] = Rich(uri)!,
            ["note"] = (e, uri) => e.Note[AudioWs] = Rich(uri)!,
            ["definition"] = (e, uri) => e.Senses[0].Definition[AudioWs] = Rich(uri)!,
            ["caption"] = (e, uri) => e.Senses[0].Pictures[0].Caption[AudioWs] = Rich(uri)!,
            ["example"] = (e, uri) => e.Senses[0].ExampleSentences[0].Sentence[AudioWs] = Rich(uri)!,
            ["translation"] = (e, uri) => e.Senses[0].ExampleSentences[0].Translations[0].Text[AudioWs] = Rich(uri)!,
            ["picture"] = (e, uri) => e.Senses[0].Pictures[0].MediaUri = uri,
        };
        _files.Add(_imageWithFile);
        var words = new List<WordWithMedia>();
        foreach (var (place, setMedia) in places)
        {
            var entry = _entry.Copy();
            entry.Id = Guid.NewGuid();
            entry.LexemeForm["en"] = place;
            var sense = entry.Senses[0];
            sense.Id = Guid.NewGuid();
            sense.EntryId = entry.Id;
            sense.Pictures[0].Id = Guid.NewGuid();
            sense.Pictures[0].MediaUri = _imageWithFile;
            if (place is not ("caption" or "picture")) sense.Pictures.Clear();
            sense.ExampleSentences[0].Id = Guid.NewGuid();
            sense.ExampleSentences[0].SenseId = sense.Id;
            sense.ExampleSentences[0].Translations[0].Id = Guid.NewGuid();
            var word = new WordWithMedia(entry.Id, place, _files.New());
            if (isNew) setMedia(entry, word.Media);
            await Crdt.CreateEntry(entry);
            words.Add(word);
        }
        if (isNew) return words;

        await Sync();
        foreach (var word in words)
        {
            var before = (await Crdt.GetEntry(word.Id))!;
            var after = before.Copy();
            places[word.Place](after, word.Media);
            await Crdt.UpdateEntry(before, after);
        }
        return words;
    }

    private async Task<string[]> MediaOf(IMiniLcmApi api, Guid entryId) =>
        [.. Media((await api.GetEntry(entryId))!).Where(uri => uri != "" && uri != _imageWithFile.ToString())];

    /// <summary>As the app does. Without a usable name the server can't reserve a path for the file.</summary>
    private async Task<MediaUri> NewUnsentRecording()
    {
        var recording = _files.New();
        await _fixture.Services.GetRequiredService<DataModel>().AddChange(Crdt.ProjectData.ClientId, new CreateRemoteResourcePendingUploadChange<LcmFileMetadata>(recording.FileId, null));
        return recording;
    }

    /// <summary>A snapshot from before this was taken care of, or one that an admin had made again, says that FieldWorks has the recording</summary>
    [Theory, InlineData(false), InlineData(true)]
    public async Task ASnapshotThatOnlyKnowsFwLite_DoesNotRemoveAnUnsentRecording(bool arrives)
    {
        var recording = await NewUnsentRecording();
        await SetMedia(Crdt, recording);
        await Sync();
        await _fixture.RegenerateAndGetSnapshot();

        await SyncShouldDoNothing();
        await ShouldHave(Crdt, recording);
        if (arrives) _files.Add(recording);
        await Sync();

        await ShouldHave(Crdt, recording);
        await ShouldHave(FwData, arrives ? recording : null);
        await SyncShouldDoNothing();
    }

    /// <summary>With such a snapshot nobody knows which one is newer, but FieldWorks' recordings are never overwritten</summary>
    [Fact]
    public async Task ASnapshotThatOnlyKnowsFwLite_KeepsWhatFieldWorksHas()
    {
        await SetMedia(Crdt, await NewUnsentRecording());
        await Sync();
        await _fixture.RegenerateAndGetSnapshot();
        var fieldWorks = _files.New();
        _files.Add(fieldWorks);
        await SetMedia(FwData, fieldWorks);

        await Sync();

        await ShouldHave(Crdt, fieldWorks);
        await ShouldHave(FwData, fieldWorks);
        await SyncShouldDoNothing();
    }

    /// <summary>A recording that was uploaded has been in FieldWorks, even if its file is gone now</summary>
    [Fact]
    public async Task ASnapshotThatOnlyKnowsFwLite_StillSyncsADeletionInFieldWorks()
    {
        await NewUnsentRecording();
        var recording = _files.New();
        await _fixture.Services.GetRequiredService<DataModel>().AddChange(Crdt.ProjectData.ClientId, new CreateRemoteResourceChange<LcmFileMetadata>(recording.FileId, recording.FileId.ToString("N")));
        _files.Add(recording);
        await SetMedia(Crdt, recording);
        await Sync();
        await _fixture.RegenerateAndGetSnapshot();
        await SetMedia(FwData, null);
        _files.Remove(recording);

        await Sync();

        Media((await Crdt.GetEntry(_entry.Id))!)[..9].Should().OnlyContain(text => text == "");
        await SyncShouldDoNothing();
    }

    [Theory, InlineData(1), InlineData(2), InlineData(3)]
    public async Task RandomEdits(int seed)
    {
        var random = new Random(seed);
        var known = new HashSet<MediaUri>();
        var waiting = new List<MediaUri>();
        MediaUri? lite = null, fieldWorks = null, fieldWorksAtLastSync = null;
        var log = new List<string>();
        for (var i = 0; i < 40; i++)
        {
            var step = random.Next(8);
            log.Add(step.ToString());
            switch (step)
            {
                case 0 or 1:
                    waiting.Add((lite = _files.New()).Value);
                    await SetMedia(Crdt, lite);
                    continue;
                case 2:
                    lite = null;
                    await SetMedia(Crdt, null);
                    continue;
                case 3:
                    known.Add((fieldWorks = _files.New()).Value);
                    _files.Add(fieldWorks.Value);
                    await SetMedia(FwData, fieldWorks);
                    continue;
                case 4 when waiting.Count > 0:
                    Arrive();
                    continue;
            }
            var arrivesMeanwhile = step == 5 && waiting.Count > 0;
            if (fieldWorks != fieldWorksAtLastSync) lite = fieldWorks;
            else if (lite is null || known.Contains(lite.Value)) fieldWorks = lite;
            fieldWorksAtLastSync = fieldWorks;

            await Sync(arrivesMeanwhile ? Arrive : null);

            await ShouldHaveRecording(Crdt, lite);
            await ShouldHaveRecording(FwData, fieldWorks);
        }

        void Arrive()
        {
            var recording = waiting[random.Next(waiting.Count)];
            waiting.Remove(recording);
            _files.Add(recording);
            known.Add(recording);
        }

        // FwData can't take the file away from a picture
        async Task ShouldHaveRecording(IMiniLcmApi api, MediaUri? uri) =>
            Media((await api.GetEntry(_entry.Id))!)[..9].Should().Equal(Enumerable.Repeat(uri?.ToString() ?? "", 9), string.Join(" ", log));
    }
}
