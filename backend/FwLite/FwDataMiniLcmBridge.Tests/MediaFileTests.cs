using System.Text;
using FwDataMiniLcmBridge.Api;
using FwDataMiniLcmBridge.Media;
using FwDataMiniLcmBridge.Tests.Fixtures;
using Microsoft.Extensions.DependencyInjection;
using MiniLcm.Media;
using MiniLcm.Models;
using SIL.LCModel;
using SIL.LCModel.Core.Cellar;
using SIL.LCModel.Core.Text;
using SIL.LCModel.Infrastructure;

namespace FwDataMiniLcmBridge.Tests;

[Collection(ProjectLoaderFixture.Name)]
public class MediaFileTests : IAsyncLifetime
{
    private readonly FwDataMiniLcmApi _api;
    private readonly WritingSystemId _audioWs = "en-Zxxx-x-audio";
    // ü as one code point, and as u + combining diaeresis
    private const string Nfc = "\u00fc";
    private const string Nfd = "u\u0308";
    private IMediaAdapter _mediaAdapter;

    public MediaFileTests(ProjectLoaderFixture fixture)
    {
        _mediaAdapter = fixture.Services.GetRequiredService<IMediaAdapter>();
        _api = fixture.NewProjectApi("media-file-test", "en", "en");
    }

    public async Task InitializeAsync()
    {
        Directory.CreateDirectory(Path.Combine(_api.Cache.LangProject.LinkedFilesRootDir,
            FwDataMiniLcmApi.AudioVisualFolder));
        await _api.CreateWritingSystem(new WritingSystem
        {
            Id = Guid.NewGuid(),
            WsId = _audioWs,
            Name = "English Audio",
            Abbreviation = "EN (A)",
            Font = "Arial",
            Type = WritingSystemType.Vernacular
        });
    }

    public Task DisposeAsync()
    {
        var projectFolder = _api.Cache.ProjectId.ProjectFolder;
        _api.Dispose();
        if (Directory.Exists(projectFolder)) Directory.Delete(projectFolder, true);
        return Task.CompletedTask;
    }

    private async Task<Guid> AddFileDirectly(string fileName, string? contents, bool storeFile = true)
    {
        if (storeFile)
            await StoreFileContentsAsync(fileName, contents);

        var entry = await _api.CreateEntry(new Entry() { LexemeForm = { ["en"] = "test" } });
        var lexEntry = _api.EntriesRepository.GetObject(entry.Id);
        UndoableUnitOfWorkHelper.DoUsingNewOrCurrentUOW("Set CitationForm audio",
            "Undo setting CitationForm audio",
            _api.Cache.ServiceLocator.ActionHandler,
            () =>
            {
                lexEntry.CitationForm.set_String(_api.GetWritingSystemHandle(_audioWs, WritingSystemType.Vernacular),
                    fileName);
            });
        return entry.Id;
    }

    private async Task<Guid> StoreFileContentsAsync(string fileName, string? contents)
    {
        var filePath = Path.Combine(_api.Cache.LangProject.LinkedFilesRootDir, FwDataMiniLcmApi.AudioVisualFolder, fileName);
        await File.WriteAllTextAsync(filePath, contents);
        //using media adapter to ensure it's cache is updated with the new file
        return _mediaAdapter.MediaUriFromPath(filePath, _api.Cache).FileId;
    }

    private string GetFwAudioValue(Guid id)
    {
        var filePath = _api.EntriesRepository.GetObject(id).CitationForm
            .get_String(_api.GetWritingSystemHandle(_audioWs, WritingSystemType.Vernacular))
            .Text;
        return filePath;
    }

    [Fact]
    public async Task GetEntry_MapsFilePathsFromAudioWs()
    {
        var fileName = "MapsAFileReferenceIntoAMediaUri.txt";
        var fileGuid = LocalMediaAdapter.NewGuidV5(Path.Combine(_api.Cache.LangProject.LinkedFilesRootDir, FwDataMiniLcmApi.AudioVisualFolder, fileName));
        var entryId = await AddFileDirectly(fileName, "test");

        var entry = await _api.GetEntry(entryId);

        entry.Should().NotBeNull();
        entry.CitationForm[_audioWs].Should().Be(new MediaUri(fileGuid, "localhost").ToString());
        GetFwAudioValue(entryId).Should().Be(fileName);
    }

    [Fact]
    public async Task UsesTheFolderThatTheUserChose()
    {
        var linkedFiles = Path.Combine(_api.Cache.ProjectId.ProjectFolder, "chosen", "Media");
        foreach (var folder in new[] { FwDataMiniLcmApi.AudioVisualFolder, FwDataMiniLcmApi.PicturesFolder })
            Directory.CreateDirectory(Path.Combine(linkedFiles, folder));
        UndoableUnitOfWorkHelper.DoUsingNewOrCurrentUOW("Choose folder", "Undo", _api.Cache.ServiceLocator.ActionHandler,
            () => _api.Cache.LangProject.LinkedFilesRootDir = linkedFiles);

        var recording = await _api.SaveFile(new MemoryStream([1]), new LcmFileMetadata("chosen.wav", "audio/wav"));
        var picture = await _api.SaveFile(new MemoryStream([2]), new LcmFileMetadata("chosen.png", "image/png"));
        var entry = await _api.CreateEntry(new Entry
        {
            LexemeForm = { ["en"] = "test" },
            CitationForm = { [_audioWs] = recording.MediaUri!.Value.ToString() },
            Senses = [new Sense { Pictures = [new Picture { Id = Guid.NewGuid(), MediaUri = picture.MediaUri!.Value }] }]
        });

        File.Exists(Path.Combine(linkedFiles, FwDataMiniLcmApi.AudioVisualFolder, "chosen.wav")).Should().BeTrue();
        File.Exists(Path.Combine(linkedFiles, FwDataMiniLcmApi.PicturesFolder, "chosen.png")).Should().BeTrue();
        GetFwAudioValue(entry.Id).Should().Be("chosen.wav");
        var lcmPicture = _api.EntriesRepository.GetObject(entry.Id).SensesOS[0].PicturesOS.Single();
        lcmPicture.PictureFileRA.InternalPath.Should().Be(Path.Combine(FwDataMiniLcmApi.PicturesFolder, "chosen.png"));
        entry.CitationForm[_audioWs].Should().Be(recording.MediaUri.ToString());
        entry.Senses[0].Pictures[0].MediaUri.Should().Be(picture.MediaUri.Value);
        (await _api.GetFileStream(picture.MediaUri.Value)).Stream.Should().NotBeNull();
    }

    private async Task<Guid> AddPictureDirectly(string path)
    {
        var entry = await _api.CreateEntry(new Entry { LexemeForm = { ["en"] = "test" }, Senses = [new Sense()] });
        var lexSense = _api.EntriesRepository.GetObject(entry.Id).SensesOS[0];
        UndoableUnitOfWorkHelper.DoUsingNewOrCurrentUOW("Add picture",
            "Remove picture",
            _api.Cache.ServiceLocator.ActionHandler,
            () =>
            {
                var picture = _api.Cache.ServiceLocator.GetInstance<ICmPictureFactory>().Create();
                lexSense.PicturesOS.Add(picture);
                picture.UpdatePicture(path, null, CmFolderTags.LocalPictures, 0);
            });
        return entry.Id;
    }

    [Fact]
    public async Task CanOpenAPictureOutsideLinkedFiles()
    {
        var outsidePath = Path.Combine(_api.Cache.ProjectId.ProjectFolder, "outside-linked-files.jpg");
        await File.WriteAllTextAsync(outsidePath, "outside contents");
        var entryId = await AddPictureDirectly(outsidePath);

        var entry = await _api.GetEntry(entryId);

        (await ReadFile(entry!.Senses[0].Pictures[0].MediaUri)).Should().Be("outside contents");
    }

    private async Task<ICmPicture> AddPictureOf(MediaUri mediaUri)
    {
        var entry = await _api.CreateEntry(new Entry { LexemeForm = { ["en"] = "test" }, Senses = [new Sense { Pictures = [new Picture { MediaUri = mediaUri }] }] });
        return _api.EntriesRepository.GetObject(entry.Id).SensesOS[0].PicturesOS[0];
    }

    private async Task<MediaUri> SavePicture(string fileName) =>
        (await _api.SaveFile(new MemoryStream(Encoding.UTF8.GetBytes(fileName)), new LcmFileMetadata(fileName, "image/png"))).MediaUri!.Value;

    private async Task ReplaceFile(ICmPicture picture, MediaUri mediaUri)
    {
        var sense = (ILexSense)picture.Owner;
        await _api.UpdatePicture(sense.Entry.Guid, sense.Guid, picture.Guid, new UpdateObjectInput<Picture>().Set(p => p.MediaUri, mediaUri));
    }

    private void EditFieldWorks(Action action) =>
        UndoableUnitOfWorkHelper.DoUsingNewOrCurrentUOW("Edit", "Undo edit", _api.Cache.ServiceLocator.ActionHandler, action);

    [Fact]
    public async Task ReplacingASharedPictureFile_LeavesTheFileAndItsCopyrightToTheOtherPicture()
    {
        var oldUri = await SavePicture("shared.png");
        var newUri = await SavePicture("replacement.png");
        var replaced = await AddPictureOf(oldUri);
        var other = await AddPictureOf(oldUri);
        var sharedFile = other.PictureFileRA;
        replaced.PictureFileRA.Should().Be(sharedFile, "otherwise this tests nothing");
        var oldPath = sharedFile.InternalPath;
        EditFieldWorks(() => sharedFile.Copyright.SetAnalysisDefaultWritingSystem("a photographer"));

        await ReplaceFile(replaced, newUri);

        other.PictureFileRA.Should().Be(sharedFile);
        sharedFile.InternalPath.Should().Be(oldPath);
        sharedFile.Copyright.AnalysisDefaultWritingSystem.Text.Should().Be("a photographer");
        replaced.PictureFileRA.InternalPath.Should().EndWith("replacement.png");
        replaced.PictureFileRA.Copyright.AnalysisDefaultWritingSystem.Text.Should().BeNull("it is about the other photo");
        (await ReadFile(oldUri)).Should().Be("shared.png");
    }

    [Fact]
    public async Task ReplacingAPictureFileThatFieldWorksMediaUse_LeavesItToThem()
    {
        var picture = await AddPictureOf(await SavePicture("shared.png"));
        var newUri = await SavePicture("replacement.png");
        var file = picture.PictureFileRA;
        var oldPath = file.InternalPath;
        EditFieldWorks(() =>
        {
            var pronunciation = _api.Cache.ServiceLocator.GetInstance<ILexPronunciationFactory>().Create();
            ((ILexSense)picture.Owner).Entry.PronunciationsOS.Add(pronunciation);
            var media = _api.Cache.ServiceLocator.GetInstance<ICmMediaFactory>().Create();
            pronunciation.MediaFilesOS.Add(media);
            media.MediaFileRA = file;
        });

        await ReplaceFile(picture, newUri);

        file.InternalPath.Should().Be(oldPath);
        picture.PictureFileRA.InternalPath.Should().EndWith("replacement.png");
    }

    [Fact]
    public async Task ReplacingAPictureFileThatNothingElseUses_ChangesItInPlaceLikeFieldWorks()
    {
        var picture = await AddPictureOf(await SavePicture("single.png"));
        var newUri = await SavePicture("replacement.png");
        var file = picture.PictureFileRA;

        await ReplaceFile(picture, newUri);

        picture.PictureFileRA.Should().Be(file);
        file.InternalPath.Should().EndWith("replacement.png");
    }

    [Fact]
    public async Task ReplacingASharedPictureFile_IsRolledBackWhenTheRestOfTheUpdateFails()
    {
        var replaced = await AddPictureOf(await SavePicture("shared.png"));
        var other = await AddPictureOf(await SavePicture("shared.png"));
        var newUri = await SavePicture("replacement.png");
        var sharedFile = other.PictureFileRA;
        var sense = (ILexSense)replaced.Owner;

        var failing = new UpdateObjectInput<Picture>().Set(p => p.MediaUri, newUri).Set(p => p.Id, Guid.NewGuid());
        var update = () => _api.UpdatePicture(sense.Entry.Guid, sense.Guid, replaced.Guid, failing);
        (await update.Should().ThrowAsync<Exception>()).Which.ToString().Should().Contain(nameof(NotImplementedException));

        replaced.PictureFileRA.Should().Be(sharedFile);
        sharedFile.ReferringObjects.Should().BeEquivalentTo([replaced, other]);
        await ReplaceFile(replaced, newUri);
        replaced.PictureFileRA.InternalPath.Should().EndWith("replacement.png");
        other.PictureFileRA.InternalPath.Should().EndWith("shared.png");
    }

    [Fact]
    public async Task ReplacingASharedPictureFile_CanBeUndone()
    {
        var replaced = await AddPictureOf(await SavePicture("shared.png"));
        var other = await AddPictureOf(await SavePicture("shared.png"));
        await ReplaceFile(replaced, await SavePicture("replacement.png"));

        _api.Cache.ServiceLocator.ActionHandler.Undo();
        replaced.PictureFileRA.Should().Be(other.PictureFileRA);
        other.PictureFileRA.InternalPath.Should().EndWith("shared.png");

        _api.Cache.ServiceLocator.ActionHandler.Redo();
        replaced.PictureFileRA.InternalPath.Should().EndWith("replacement.png");
        other.PictureFileRA.InternalPath.Should().EndWith("shared.png");
    }

    [Fact]
    public async Task GetEntry_MissingPictureOutsideLinkedFilesWorks()
    {
        var entryId = await AddPictureDirectly(Path.Combine(Path.GetTempPath(), "lexbox-out-of-tree-media", "missing.jpg"));

        var entry = await _api.GetEntry(entryId);

        entry!.Senses[0].Pictures[0].MediaUri.Should().Be(MediaUri.NotFound);
    }

    [Fact]
    public async Task CanOpenAnInTreePictureLinkedWithDotSegments()
    {
        var picturesDir = Path.Combine(_api.Cache.LangProject.LinkedFilesRootDir, "Pictures");
        Directory.CreateDirectory(picturesDir);
        await File.WriteAllTextAsync(Path.Combine(picturesDir, "picture.jpg"), "picture contents");
        // The LinkedFiles scan never produces this spelling, so its FileId only resolves if reading the entry maps it.
        var entryId = await AddPictureDirectly(Path.Combine(picturesDir, "..", "Pictures", "picture.jpg"));

        var entry = await _api.GetEntry(entryId);

        (await ReadFile(entry!.Senses[0].Pictures[0].MediaUri)).Should().Be("picture contents");
    }

    private async Task<string> ReadFile(MediaUri mediaUri)
    {
        var file = await _api.GetFileStream(mediaUri);
        await using var stream = file.Stream;
        stream.Should().NotBeNull();
        using var streamReader = new StreamReader(stream);
        return await streamReader.ReadToEndAsync();
    }

    [Fact]
    public async Task CreateEntry_MapsMediaUrisForAudioWs()
    {
        var fileName = "CreateEntry_MapsMediaUrisForAudioWs.txt";
        var fileId = await StoreFileContentsAsync(fileName, "test");
        var mediaUri = new MediaUri(fileId, "localhost");
        var entry = await _api.CreateEntry(new Entry()
        {
            LexemeForm = { ["en"] = "test" }, CitationForm = { [_audioWs] = mediaUri.ToString() }
        });

        var fwAudioValue = GetFwAudioValue(entry.Id);
        fwAudioValue.Should().Be(fileName);
        entry.CitationForm[_audioWs].Should().Be(mediaUri.ToString());
    }

    [Fact]
    public async Task ALinkToAWordWithOnlyARecordedLexemeForm_DoesntShowItsFile()
    {
        var fileId = await StoreFileContentsAsync("link-lexeme-form.txt", "test");
        var component = await _api.CreateEntry(new Entry { LexemeForm = { [_audioWs] = new MediaUri(fileId, "localhost").ToString() } });
        var complexForm = await _api.CreateEntry(new Entry { LexemeForm = { ["en"] = "complex form" } });

        var link = await _api.CreateComplexFormComponent(ComplexFormComponent.FromEntries(complexForm, component));

        link.ComponentHeadword.Should().Be(Entry.UnknownHeadword);
    }

    /// <summary>LibLCM takes the first language that has something, and that can be the one of the recordings</summary>
    [Fact]
    public async Task ALinkShowsTheTypedForm_WhenRecordingsComeFirst()
    {
        await _api.MoveWritingSystem(_audioWs, WritingSystemType.Vernacular, new(null, "en"));
        var fileId = await StoreFileContentsAsync("link-first.txt", "test");
        var component = await _api.CreateEntry(new Entry
        {
            CitationForm = { ["en"] = "typed", [_audioWs] = new MediaUri(fileId, "localhost").ToString() },
            LexemeForm = { ["en"] = "lexeme form" },
        });
        var complexForm = await _api.CreateEntry(new Entry { LexemeForm = { ["en"] = "complex form" } });

        var link = await _api.CreateComplexFormComponent(ComplexFormComponent.FromEntries(complexForm, component));

        link.ComponentHeadword.Should().Be("typed");
    }

    [Theory]
    [InlineData("test", "test")]
    [InlineData(null, Entry.UnknownHeadword)]
    public async Task ALinkNeverShowsTheFileOfARecording(string? typedLexemeForm, string expectedHeadword)
    {
        var fileId = await StoreFileContentsAsync($"link-{typedLexemeForm}.txt", "test");
        var recorded = await _api.CreateEntry(new Entry { CitationForm = { [_audioWs] = new MediaUri(fileId, "localhost").ToString() } });
        if (typedLexemeForm is not null)
        {
            var typed = recorded.Copy();
            typed.LexemeForm["en"] = typedLexemeForm;
            recorded = await _api.UpdateEntry(recorded, typed);
        }
        var complexForm = await _api.CreateEntry(new Entry { LexemeForm = { ["en"] = "complex form" } });

        var link = await _api.CreateComplexFormComponent(ComplexFormComponent.FromEntries(complexForm, recorded));

        link.ComponentHeadword.Should().Be(expectedHeadword);
    }

    [Fact]
    public async Task UpdateEntry_MapsMediaUrisForAudioWs()
    {
        var fileName = "UpdateEntry_MapsMediaUrisForAudioWs.txt";
        var fileId = await StoreFileContentsAsync(fileName, "test");
        var mediaUri = new MediaUri(fileId, "localhost");
        var entry = await _api.CreateEntry(new Entry() { LexemeForm = { ["en"] = "test" } });
        entry.Should().NotBeNull();

        var after = entry.Copy();
        after.CitationForm[_audioWs] = mediaUri.ToString();
        await _api.UpdateEntry(entry, after);

        entry = await _api.GetEntry(entry.Id);

        entry.Should().NotBeNull();
        entry.CitationForm[_audioWs].Should().Be(mediaUri.ToString());
        var fwAudioValue = GetFwAudioValue(entry.Id);
        fwAudioValue.Should().Be(fileName);
    }

    [Fact]
    public async Task AudioWsValuesAreStoredAsNfdByLcm()
    {
        // LocalMediaAdapter.BuildPathsDictionary prefers NFD when collapsing twins;
        // this test proves LCM also only ever serves audio refs as NFD, so the two align.
        const string nfc = "süülda.wav";
        const string nfd = "süülda.wav";
        nfc.Should().Be(nfc.Normalize(NormalizationForm.FormC));
        nfd.Should().Be(nfd.Normalize(NormalizationForm.FormD));
        nfc.Should().NotBe(nfd, "test is vacuous if the two literals are equal");

        var entryId = await AddFileDirectly(nfc, contents: "test");

        // Set via LCM with the NFC form; LCM serves back the NFD form.
        GetFwAudioValue(entryId).Should().Be(nfd);
    }

    [Fact]
    public async Task GetEntry_FindsAudioSavedUnderAnNfcNameLikeFlexDoes()
    {
        var entryId = await AddFileDirectly($"638000000000000000{Nfc}.wav", "audio");

        var entry = await _api.GetEntry(entryId);

        entry!.CitationForm[_audioWs].Should().NotBe(MediaUri.NotFound.ToString());
    }

    [Fact]
    public async Task SaveFile_StoresTheFileUnderItsNfcName()
    {
        var upload = await _api.SaveFile(new MemoryStream("audio"u8.ToArray()), new LcmFileMetadata($"{Nfd}.wav", "audio/wav"));

        var path = _mediaAdapter.PathFromMediaUri(upload.MediaUri!.Value, _api.Cache);

        Path.GetFileName(path).Should().Be($"{Nfc}.wav");
    }

    [Fact]
    public async Task GetEntry_FindsAnNfcPictureAfterLcmStoresItsReferenceAsNfd()
    {
        var upload = await _api.SaveFile(new MemoryStream("picture"u8.ToArray()), new LcmFileMetadata($"{Nfc}.jpg", "image/jpeg"));
        var mediaUri = upload.MediaUri!.Value;
        var created = await _api.CreateEntry(new Entry
        {
            LexemeForm = { ["en"] = "test" },
            Senses = [new Sense { Pictures = [new Picture { MediaUri = mediaUri }] }]
        });

        var entry = await _api.GetEntry(created.Id);

        entry!.Senses[0].Pictures[0].MediaUri.Should().Be(mediaUri);
    }

    [Fact]
    public async Task GetEntry_FindsNfcAudioAfterLcmStoresItsReferenceAsNfd()
    {
        var upload = await _api.SaveFile(new MemoryStream("audio"u8.ToArray()), new LcmFileMetadata($"{Nfc}.wav", "audio/wav"));
        var mediaUri = upload.MediaUri!.Value;
        var created = await _api.CreateEntry(new Entry { LexemeForm = { ["en"] = "test" } });
        var after = created.Copy();
        after.CitationForm[_audioWs] = mediaUri.ToString();
        await _api.UpdateEntry(created, after);

        var entry = await _api.GetEntry(created.Id);

        entry!.CitationForm[_audioWs].Should().Be(mediaUri.ToString());
    }

    [Fact]
    public async Task SaveFile_ReusesAnNfdFileWithTheSameContent()
    {
        var olderId = await StoreFileContentsAsync($"{Nfd}.wav", "same upload");

        var upload = await _api.SaveFile(new MemoryStream("same upload"u8.ToArray()), new LcmFileMetadata($"{Nfc}.wav", "audio/wav"));

        upload.Result.Should().Be(UploadFileResult.AlreadyExists);
        upload.MediaUri!.Value.FileId.Should().Be(olderId);
        File.Exists(Path.Combine(_api.Cache.LangProject.LinkedFilesRootDir, FwDataMiniLcmApi.AudioVisualFolder, $"{Nfc}-1.wav")).Should().BeFalse();
    }

    [Fact]
    public async Task SaveFile_TreatsAnNfdFileAsTakingTheName()
    {
        var olderId = await StoreFileContentsAsync($"{Nfd}.wav", "older upload");

        var upload = await _api.SaveFile(new MemoryStream("new upload"u8.ToArray()), new LcmFileMetadata($"{Nfc}.wav", "audio/wav"));

        Path.GetFileName(_mediaAdapter.PathFromMediaUri(upload.MediaUri!.Value, _api.Cache)).Should().Be($"{Nfc}-1.wav");
        (await ReadFile(upload.MediaUri!.Value)).Should().Be("new upload");
        (await ReadFile(new MediaUri(olderId, "localhost"))).Should().Be("older upload");
    }

    [Theory]
    [InlineData("missing.wav", "missing.wav")]
    [InlineData(Nfd + ".wav", Nfc + ".wav")]
    public async Task SaveFile_DoesNotTakeTheNameOfAMissingRecording(string missingName, string newName)
    {
        var entryId = await AddFileDirectly(missingName, null, storeFile: false);

        var upload = await _api.SaveFile(new MemoryStream("new"u8.ToArray()), new LcmFileMetadata(newName, "audio/wav"));

        (await ReadFile(upload.MediaUri!.Value)).Should().Be("new");
        var entry = await _api.GetEntry(entryId);
        entry!.CitationForm[_audioWs].Should().Be(MediaUri.NotFound.ToString());
    }

    [Fact]
    public async Task SaveFile_DoesNotTakeTheNameOfAMissingRecordingInAnyField()
    {
        string[] names = ["lexeme.wav", "note.wav", "gloss.wav", "definition.wav", "example.wav", "translation.wav", "caption.wav"];
        async Task<string> Save(string name, string content) => (await _api.SaveFile(
            new MemoryStream(Encoding.UTF8.GetBytes(content)), new LcmFileMetadata(name, "audio/wav"))).MediaUri!.Value.ToString();
        string[] Recordings(Entry e) =>
        [
            e.LexemeForm[_audioWs], e.Note[_audioWs].GetPlainText(), e.Senses[0].Gloss[_audioWs], e.Senses[0].Definition[_audioWs].GetPlainText(),
            e.Senses[0].ExampleSentences[0].Sentence[_audioWs].GetPlainText(),
            e.Senses[0].ExampleSentences[0].Translations[0].Text[_audioWs].GetPlainText(),
            e.Senses[0].Pictures[0].Caption[_audioWs].GetPlainText(),
        ];
        await _api.CreateWritingSystem(new WritingSystem
        {
            Id = Guid.NewGuid(), WsId = _audioWs, Name = "English Audio", Abbreviation = "EN (A)", Font = "Arial", Type = WritingSystemType.Analysis
        });
        var uris = new List<string>();
        foreach (var name in names) uris.Add(await Save(name, "old " + name));
        var picture = (await _api.SaveFile(new MemoryStream("picture"u8.ToArray()), new LcmFileMetadata("picture.jpg", "image/jpeg"))).MediaUri!.Value;
        RichString Rich(int i) => new(uris[i], _audioWs);
        var id = (await _api.CreateEntry(new Entry
        {
            LexemeForm = { ["en"] = "test", [_audioWs] = uris[0] },
            Note = { [_audioWs] = Rich(1) },
            Senses =
            [
                new Sense
                {
                    Gloss = { [_audioWs] = uris[2] },
                    Definition = { [_audioWs] = Rich(3) },
                    ExampleSentences = [new ExampleSentence { Sentence = { [_audioWs] = Rich(4) }, Translations = [new Translation { Text = { [_audioWs] = Rich(5) } }] }],
                    Pictures = [new Picture { MediaUri = picture, Caption = { [_audioWs] = Rich(6) } }],
                }
            ]
        })).Id;
        Recordings((await _api.GetEntry(id))!).Should().Equal(uris);
        foreach (var name in names)
            File.Delete(Path.Combine(_api.Cache.LangProject.LinkedFilesRootDir, FwDataMiniLcmApi.AudioVisualFolder, name));

        foreach (var name in names) await Save(name, "new " + name);

        Recordings((await _api.GetEntry(id))!).Should().AllBe(MediaUri.NotFound.ToString());
    }

    [Theory]
    [InlineData("missing.jpg", "missing.jpg")]
    [InlineData(Nfd + ".jpg", Nfc + ".jpg")]
    public async Task SaveFile_DoesNotTakeTheNameOfAMissingPicture(string missingName, string newName)
    {
        var entryId = await AddPictureDirectly(Path.Combine(_api.Cache.LangProject.LinkedFilesRootDir, FwDataMiniLcmApi.PicturesFolder, missingName));

        var upload = await _api.SaveFile(new MemoryStream("new"u8.ToArray()), new LcmFileMetadata(newName, "image/jpeg"));

        (await ReadFile(upload.MediaUri!.Value)).Should().Be("new");
        var entry = await _api.GetEntry(entryId);
        entry!.Senses[0].Pictures[0].MediaUri.Should().Be(MediaUri.NotFound);
    }

    [Fact]
    public async Task SaveFile_StoresTheSameNewFileOnce_IfItsNameBelongsToAMissingOne()
    {
        await AddFileDirectly("missing.wav", null, storeFile: false);
        var metadata = new LcmFileMetadata("missing.wav", "audio/wav");
        var first = await _api.SaveFile(new MemoryStream("new"u8.ToArray()), metadata);

        var second = await _api.SaveFile(new MemoryStream("new"u8.ToArray()), metadata);

        second.Result.Should().Be(UploadFileResult.AlreadyExists);
        second.MediaUri.Should().Be(first.MediaUri);
    }

    [Fact]
    public async Task SaveFile_DoesNotTakeTheNameOfAMissingRecordingInACustomField()
    {
        var entry = await _api.CreateEntry(new Entry { LexemeForm = { ["en"] = "test" } });
        var cache = _api.Cache;
        var field = cache.ServiceLocator.GetInstance<IFwMetaDataCacheManaged>()
            .AddCustomField("LexEntry", "Recording", CellarPropertyType.MultiUnicode, 0);
        UndoableUnitOfWorkHelper.DoUsingNewOrCurrentUOW("Set recording", "Unset recording", cache.ServiceLocator.ActionHandler, () =>
            cache.DomainDataByFlid.SetMultiStringAlt(_api.EntriesRepository.GetObject(entry.Id).Hvo, field,
                _api.GetWritingSystemHandle(_audioWs, WritingSystemType.Vernacular),
                TsStringUtils.MakeString("missing.wav", _api.GetWritingSystemHandle(_audioWs, WritingSystemType.Vernacular))));

        var upload = await _api.SaveFile(new MemoryStream("new"u8.ToArray()), new LcmFileMetadata("missing.wav", "audio/wav"));

        await ShouldBeStoredAs(upload, "missing-1.wav");
    }

    private async Task ShouldBeStoredAs(UploadFileResponse upload, string fileName)
    {
        var stored = await _api.GetFileStream(upload.MediaUri!.Value);
        await using var _ = stored.Stream!;
        stored.FileName.Should().Be(fileName);
    }

    [Fact]
    public async Task SaveFile_DoesNotTakeTheNameOfAMissingRecordingInAnotherAudioWritingSystemOrTheCommentOfAVariant()
    {
        await AddFileDirectly("word.wav", null, storeFile: false);
        WritingSystemId secondAudioWs = "fr-Zxxx-x-audio";
        await _api.CreateWritingSystem(new WritingSystem
        {
            Id = Guid.NewGuid(), WsId = secondAudioWs, Name = "French Audio", Abbreviation = "FR (A)", Font = "Arial", Type = WritingSystemType.Analysis
        });
        var entry = await _api.CreateEntry(new Entry { LexemeForm = { ["en"] = "variant" } });
        var lexEntry = _api.EntriesRepository.GetObject(entry.Id);
        UndoableUnitOfWorkHelper.DoUsingNewOrCurrentUOW("Add variant", "Remove variant", _api.Cache.ServiceLocator.ActionHandler, () =>
        {
            var variant = _api.Cache.ServiceLocator.GetInstance<ILexEntryRefFactory>().Create();
            lexEntry.EntryRefsOS.Add(variant);
            variant.Summary.set_String(_api.GetWritingSystemHandle(secondAudioWs, WritingSystemType.Analysis), "comment.wav");
        });

        foreach (var name in new[] { "word", "comment" })
        {
            var upload = await _api.SaveFile(new MemoryStream("new"u8.ToArray()), new LcmFileMetadata($"{name}.wav", "audio/wav"));
            await ShouldBeStoredAs(upload, $"{name}-1.wav");
        }
    }

    [Fact]
    public async Task CanOpenAFile()
    {
        var fileName = "CanOpenAFile.txt";
        var entryId = await AddFileDirectly(fileName, "test");

        var entry = await _api.GetEntry(entryId);

        entry.Should().NotBeNull();
        var file = await _api.GetFileStream(new MediaUri(entry.CitationForm[_audioWs]));
        await using var stream = file.Stream;
        stream.Should().NotBeNull();
        using var streamReader = new StreamReader(stream);
        var contents = await streamReader.ReadToEndAsync();
        contents.Should().Be("test");
    }

    [Fact]
    public async Task GetEntry_MissingFileWorks()
    {
        var fileName = "GetEntry_MissingFileWorks.txt";
        var entryId = await AddFileDirectly(fileName, "test", storeFile: false);
        File.Exists(Path.Combine(_api.Cache.LangProject.LinkedFilesRootDir,
            FwDataMiniLcmApi.AudioVisualFolder,
            fileName)).Should().BeFalse();

        var entry = await _api.GetEntry(entryId);

        entry.Should().NotBeNull();
        entry.CitationForm[_audioWs].Should().Be(MediaUri.NotFound.ToString());
        GetFwAudioValue(entryId).Should().Be(fileName);
    }

    [Fact]
    public async Task UpdateEntry_MissingFileDoesNotOverwriteFwData()
    {
        var fileName = "UpdateEntry_MissingFileDoesNotOverwriteFwData.txt";
        var entryId = await AddFileDirectly(fileName, "test", storeFile: false);
        File.Exists(Path.Combine(_api.Cache.LangProject.LinkedFilesRootDir,
            FwDataMiniLcmApi.AudioVisualFolder,
            fileName)).Should().BeFalse();

        var entry = await _api.GetEntry(entryId);
        entry.Should().NotBeNull();
        await _api.UpdateEntry(entryId,
            new UpdateObjectInput<Entry>().Set(e => e.CitationForm[_audioWs], MediaUri.NotFound.ToString()));

        var fwAudioValue = GetFwAudioValue(entry.Id);
        fwAudioValue.Should().Be(fileName);
    }

    [Fact]
    public async Task GetEntry_RootedPathUnderLinkedFilesResolvesNormally()
    {
        var fileName = "GetEntry_RootedPathUnderLinkedFiles.txt";
        var fileId = await StoreFileContentsAsync(fileName, "test");
        var rootedPathUnderTree = Path.Combine(_api.Cache.LangProject.LinkedFilesRootDir,
            FwDataMiniLcmApi.AudioVisualFolder, fileName);
        Path.IsPathRooted(rootedPathUnderTree).Should().BeTrue("the stored FwData value must be a rooted path");
        var entryId = await AddFileDirectly(rootedPathUnderTree, contents: null, storeFile: false);
        // guard: FwData really holds the rooted absolute path, not a relative one
        GetFwAudioValue(entryId).Should().Be(rootedPathUnderTree);

        var entry = await _api.GetEntry(entryId);

        entry.Should().NotBeNull();
        entry.CitationForm[_audioWs].Should().Be(new MediaUri(fileId, "localhost").ToString(),
            "a rooted path under LinkedFilesRootDir/AudioVisual is relativized and resolved to its managed MediaUri");
    }

    [Fact]
    public async Task GetEntry_OutOfTreeRootedPathMapsToNotFoundSentinel()
    {
        var outOfTreeRootedPath = Path.Combine(Path.GetTempPath(),
            "lexbox-out-of-tree-media", "GetEntry_OutOfTreeRootedPath.wav");
        Path.IsPathRooted(outOfTreeRootedPath).Should().BeTrue("the test is vacuous unless the stored FwData value is a rooted path");
        outOfTreeRootedPath.Should().NotStartWith(_api.Cache.LangProject.LinkedFilesRootDir,
            "the rooted path must be outside LinkedFilesRootDir");
        var entryId = await AddFileDirectly(outOfTreeRootedPath, contents: null, storeFile: false);
        // guard: FwData really holds the rooted out-of-tree path
        GetFwAudioValue(entryId).Should().Be(outOfTreeRootedPath);

        // read path: out-of-tree rooted path -> not-found sentinel, no throw
        var entry = await _api.GetEntry(entryId);
        entry.Should().NotBeNull();
        entry.CitationForm[_audioWs].Should().Be(MediaUri.NotFound.ToString(),
            "a genuinely out-of-tree rooted path maps to the not-found sentinel on read");

        // write path: the sentinel resolves to null on write, so the audio field is skipped and FwData keeps
        // its original out-of-tree reference
        await _api.UpdateEntry(entryId,
            new UpdateObjectInput<Entry>().Set(e => e.CitationForm[_audioWs], MediaUri.NotFound.ToString()));
        GetFwAudioValue(entryId).Should().Be(outOfTreeRootedPath,
            "writing the not-found sentinel must skip the audio field and leave FwData's original reference untouched");
    }

    [Fact]
    public async Task GetEntry_RootedPathWhoseFilenameStartsWithDotsResolves()
    {
        // Regression: the out-of-tree check must match a parent-directory ".." SEGMENT, not a raw ".." prefix.
        // A managed file whose name merely begins with ".." (e.g. "..name.wav") must still resolve.
        var fileName = "..leadingdots.wav";
        var fileId = await StoreFileContentsAsync(fileName, "test");
        var rootedPathUnderTree = Path.Combine(_api.Cache.LangProject.LinkedFilesRootDir,
            FwDataMiniLcmApi.AudioVisualFolder, fileName);
        var entryId = await AddFileDirectly(rootedPathUnderTree, contents: null, storeFile: false);
        GetFwAudioValue(entryId).Should().Be(rootedPathUnderTree);

        var entry = await _api.GetEntry(entryId);

        entry.Should().NotBeNull();
        entry.CitationForm[_audioWs].Should().Be(new MediaUri(fileId, "localhost").ToString(),
            "a managed file whose name starts with '..' must resolve, not map to the not-found sentinel");
    }

    [Fact]
    public async Task UpdateEntry_ClearAudioViaRemove_ClearsFwData()
    {
        var fileName = "ClearAudioViaRemove.wav";
        var fileId = await StoreFileContentsAsync(fileName, "test");
        var mediaUri = new MediaUri(fileId, "localhost");
        var entry = await _api.CreateEntry(new Entry
        {
            LexemeForm = { ["en"] = "test" },
            CitationForm = { [_audioWs] = mediaUri.ToString() }
        });
        GetFwAudioValue(entry.Id).Should().Be(fileName);

        var before = (await _api.GetEntry(entry.Id))!;
        var after = before.Copy();
        after.CitationForm.Remove(_audioWs);
        await _api.UpdateEntry(before, after);

        var cleared = await _api.GetEntry(entry.Id);
        cleared!.CitationForm.Values.Should().NotContainKey(_audioWs, "removing the audio WS must clear it in FwData");
    }

    [Fact]
    public async Task UpdateEntry_ClearAudioViaEmptyString_ClearsFwData()
    {
        var fileName = "ClearAudioViaEmpty.wav";
        var fileId = await StoreFileContentsAsync(fileName, "test");
        var mediaUri = new MediaUri(fileId, "localhost");
        var entry = await _api.CreateEntry(new Entry
        {
            LexemeForm = { ["en"] = "test" },
            CitationForm = { [_audioWs] = mediaUri.ToString() }
        });
        GetFwAudioValue(entry.Id).Should().Be(fileName);

        await _api.UpdateEntry(entry.Id,
            new UpdateObjectInput<Entry>().Set(e => e.CitationForm[_audioWs], ""));

        var cleared = await _api.GetEntry(entry.Id);
        cleared!.CitationForm.Values.Should().NotContainKey(_audioWs, "setting the audio WS to empty must clear it in FwData");
    }

    [Fact]
    public async Task SearchEntries_DoesNotMatchAudioWritingSystemValues()
    {
        // The audio writing system's value is a media-file reference, not searchable text.
        _audioWs.IsAudio.Should().BeTrue("the whole test is vacuous unless this is an audio writing system");
        var fileName = "audioonlysearchtoken.wav";
        var entryId = await AddFileDirectly(fileName, "test");

        // guard against a vacuous test: the entry is findable via its real (non-audio) lexeme form
        (await _api.SearchEntries("test").ToArrayAsync()).Should().Contain(e => e.Id == entryId);

        // the token only appears in the audio media reference, so it must not match a text search
        (await _api.SearchEntries("audioonlysearchtoken").ToArrayAsync()).Should().NotContain(e => e.Id == entryId);
    }

    [Fact]
    public async Task GetStreamForNotFoundIsNull()
    {
        var fileStream = await _api.GetFileStream(MediaUri.NotFound);
        fileStream.Stream.Should().BeNull();
        fileStream.Result.Should().Be(ReadFileResult.NotFound);
    }
}
