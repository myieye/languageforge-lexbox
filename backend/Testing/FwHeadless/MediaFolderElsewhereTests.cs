using System.Reflection;
using System.Text;
using FluentAssertions;
using FwDataMiniLcmBridge;
using FwDataMiniLcmBridge.Api;
using FwDataMiniLcmBridge.Media;
using FwDataMiniLcmBridge.Tests.Fixtures;
using FwHeadless;
using FwHeadless.Media;
using FwHeadless.Services;
using FwLiteProjectSync;
using LcmCrdt;
using LcmCrdt.MediaServer;
using LexCore.Entities;
using LexData;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using MiniLcm;
using MiniLcm.Media;
using MiniLcm.Models;
using Moq;
using SIL.LCModel;
using SIL.LCModel.Core.Cellar;
using SIL.LCModel.Core.KernelInterfaces;
using SIL.LCModel.Core.Text;
using SIL.LCModel.DomainServices;
using SIL.LCModel.Infrastructure;
using Testing.Fixtures;
using MediaFile = LexCore.Entities.MediaFile;

namespace Testing.FwHeadless;

/// <summary>
/// A FieldWorks user chooses another folder for the linked files. Send/Receive brings the setting, but the folder is on their computer.
/// Real are the FieldWorks project, the databases and the merge. There is no Send/Receive: FieldWorks edits the server's project.
/// </summary>
[Collection(nameof(TestingServicesFixture))]
[Trait("Category", "RequiresDb")]
public class MediaFolderElsewhereTests(TestingServicesFixture testing) : IAsyncLifetime
{
    private const string AudioWs = "en-Zxxx-x-audio";
    private const string UserFolder = "/media/of/this/computer";

    private readonly Guid _projectId = Guid.NewGuid();
    private readonly string _folder = Path.GetFullPath(Path.Combine(".", $"MediaFolderElsewhere-{Guid.NewGuid():N}"));
    private ServiceProvider _services = null!;
    private AsyncServiceScope _scope;
    private FwDataProject _fwDataProject = null!;
    private FwDataMiniLcmApi _fwData = null!;
    private IMiniLcmApi _fwLite = null!;

    private T Get<T>() where T : notnull => _scope.ServiceProvider.GetRequiredService<T>();
    private LcmCache Cache => _fwData.Cache;
    private int AudioWsHandle => Cache.ServiceLocator.WritingSystemManager.Get(AudioWs).Handle;
    private string LinkedFiles => Path.Combine(_fwDataProject.ProjectFolder, "LinkedFiles");

    public async Task InitializeAsync()
    {
        _services = testing.ConfigureServices(s =>
        {
            s.AddFwHeadless().AddTestFwDataBridge().Configure<FwHeadlessConfig>(config =>
            {
                config.LexboxUrl = "http://localhost/";
                config.LexboxUsername = "admin";
                config.LexboxPassword = "pass";
                config.ProjectStorageRoot = _folder;
                config.MediaFileAuthority = "localhost";
            });
            s.RemoveAll<IMediaAdapter>();
            s.AddScoped<IMediaAdapter, LexboxFwDataMediaAdapter>();
            s.RemoveAll<ISendReceiveService>();
            s.AddSingleton(Mock.Of<ISendReceiveService>());
            s.Configure<LcmCrdtConfig>(c => c.EnableProjectDataFileCache = false);
        });
        _scope = _services.CreateAsyncScope();
        var code = "mf-" + _projectId.ToString("N")[..10];
        var db = Get<LexBoxDbContext>();
        db.Projects.Add(new Project
        {
            Id = _projectId, Name = "Media folder", Code = code, Type = ProjectType.FLEx,
            RetentionPolicy = RetentionPolicy.Test, IsConfidential = false, LastCommit = null, Organizations = [], Users = []
        });
        await db.SaveChangesAsync();

        _fwDataProject = Get<IOptions<FwHeadlessConfig>>().Value.GetFwDataProject(code, _projectId);
        _services.GetRequiredService<MockFwProjectLoader>().NewProject(_fwDataProject, "en", "en");
        _fwData = Get<FwDataFactory>().GetFwDataMiniLcmApi(_fwDataProject, false);
        Directory.CreateDirectory(Path.Combine(LinkedFiles, "Pictures"));
        Directory.CreateDirectory(Path.Combine(LinkedFiles, "AudioVisual"));
        await _fwData.CreateWritingSystem(new WritingSystem { Id = Guid.NewGuid(), WsId = AudioWs, Name = "audio", Abbreviation = "audio", Font = "Arial", Type = WritingSystemType.Vernacular });
        var crdtProject = await Get<CrdtProjectsService>().CreateProject(new("Media folder", "server", Id: _projectId, Path: _folder, FwProjectId: _fwData.ProjectId));
        _fwLite = await _scope.ServiceProvider.OpenCrdtProject(crdtProject);
    }

    public async Task DisposeAsync()
    {
        await Get<LexBoxDbContext>().Files.Where(f => f.ProjectId == _projectId).ExecuteDeleteAsync();
        await Get<LexBoxDbContext>().Projects.Where(p => p.Id == _projectId).ExecuteDeleteAsync();
        await _scope.DisposeAsync();
        await _services.DisposeAsync();
        try { Directory.Delete(_folder, true); } catch (IOException) { /* best effort */ }
    }

    /// <summary>What SyncWorker does, without the Send/Receive</summary>
    private async Task Sync()
    {
        Get<LexBoxDbContext>().ChangeTracker.Clear(); // each sync has its own
        var snapshots = Get<ProjectSnapshotService>();
        await Get<MediaFileService>().SyncMediaFiles(Cache);
        var lastSync = await snapshots.GetProjectSnapshot(_fwDataProject);
        await Get<MediaFileService>().SyncMediaFiles(_projectId, Get<LcmMediaService>(), new MediaInUse(_fwLite, _fwData, () => Task.FromResult(lastSync)));
        var syncService = Get<CrdtFwdataProjectSyncService>();
        if (await snapshots.GetProjectSnapshot(_fwDataProject) is { } lastMerge) await syncService.Sync(_fwLite, _fwData, lastMerge);
        else await syncService.Import(_fwLite, _fwData);
        await snapshots.RegenerateProjectSnapshot(_fwLite, _fwDataProject, keepBackup: false);
    }

    private void EditInFieldWorks(Action edit) => UndoableUnitOfWorkHelper.Do("Edit", "Undo", Cache.ActionHandlerAccessor, edit);
    private void ChooseFolder(string folder) => EditInFieldWorks(() => Cache.LangProject.LinkedFilesRootDir = folder);

    /// <summary>A word with a recording and a picture, made in FieldWorks</summary>
    private Guid AddWordInFieldWorks(string name)
    {
        File.WriteAllText(Path.Combine(LinkedFiles, "AudioVisual", $"{name}.wav"), name);
        File.WriteAllText(Path.Combine(LinkedFiles, "Pictures", $"{name}.png"), name);
        ILexEntry entry = null!;
        EditInFieldWorks(() =>
        {
            var services = Cache.ServiceLocator;
            entry = services.GetInstance<ILexEntryFactory>().Create();
            entry.LexemeFormOA = services.GetInstance<IMoStemAllomorphFactory>().Create();
            entry.LexemeFormOA.MorphTypeRA = services.GetInstance<IMoMorphTypeRepository>().GetObject(MoMorphTypeTags.kguidMorphStem);
            entry.LexemeFormOA.Form.set_String(Cache.DefaultVernWs, name);
            entry.CitationForm.set_String(AudioWsHandle, $"{name}.wav");
            var sense = services.GetInstance<ILexSenseFactory>().Create();
            entry.SensesOS.Add(sense);
            sense.Gloss.set_String(Cache.DefaultAnalWs, name);
            var picture = services.GetInstance<ICmPictureFactory>().Create();
            sense.PicturesOS.Add(picture);
            picture.UpdatePicture(Path.Combine(LinkedFiles, "Pictures", $"{name}.png"), null, CmFolderTags.LocalPictures, 0);
        });
        return entry.Guid;
    }

    private ICmPicture FieldWorksPicture(Guid word) => Cache.ServiceLocator.GetInstance<ILexEntryRepository>().GetObject(word).SensesOS[0].PicturesOS.Single();

    /// <summary>On Linux liblcm can't store every Windows path, but it reads them</summary>
    private void SetPathLikeWindows(Guid word, string path)
    {
        var file = FieldWorksPicture(word).PictureFileRA;
        file.GetType().GetField("m_InternalPath", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(file, path);
    }

    private void RemoveMediaInFieldWorks(Guid word)
    {
        EditInFieldWorks(() =>
        {
            var entry = Cache.ServiceLocator.GetInstance<ILexEntryRepository>().GetObject(word);
            entry.CitationForm.set_String(AudioWsHandle, (string?)null);
            entry.SensesOS[0].PicturesOS.Clear();
        });
    }

    private static async Task<(string? Recording, string? Picture)> MediaOf(IMiniLcmReadApi api, Guid word)
    {
        var entry = await api.GetEntry(word);
        return (entry!.CitationForm.Values.TryGetValue(AudioWs, out var recording) ? recording : null, entry.Senses[0].Pictures.SingleOrDefault()?.MediaUri.ToString());
    }

    private Task<MediaFile[]> Rows() => Get<LexBoxDbContext>().Files.AsNoTracking().Where(f => f.ProjectId == _projectId).ToArrayAsync();
    private async Task<Guid[]> Resources() => (await Get<LcmMediaService>().AllResources()).Select(r => r.Id).ToArray();

    private async Task<(string Recording, string Picture)> SyncedMediaOf(Guid word)
    {
        var (recording, picture) = await MediaOf(_fwLite, word);
        recording.Should().NotBeNull().And.NotBe(MediaUri.NotFoundString);
        picture.Should().NotBeNull().And.NotBe(MediaUri.NotFoundString);
        return (recording!, picture!);
    }

    /// <summary>A file from FW Lite, uploaded to the server</summary>
    private async Task<MediaUri> Upload(string subfolder, string name)
    {
        var id = Guid.NewGuid();
        Get<LexBoxDbContext>().ChangeTracker.Clear();
        var row = new MediaFile { Id = id, ProjectId = _projectId, Filename = MediaFilePath.ForUpload(subfolder, id, name), Revision = 0 };
        await Get<MediaFileService>().SaveMediaFile(row, new MemoryStream([1, 2, 3]));
        return new MediaUri(id, "localhost");
    }

    [Theory]
    [InlineData(UserFolder)]
    [InlineData(@"C:\Users\somebody\Media")]
    [InlineData(@"D:\Media")]
    [InlineData(@"\\office\media")]
    [InlineData("%MyDocuments%/Media")]
    [InlineData("%proj%/Media")]
    [InlineData("%proj%/linkedfiles/")]
    [InlineData("")]
    public async Task LinksStay_WhereverTheUserKeepsTheFiles(string folder)
    {
        var word = AddWordInFieldWorks("word");
        await Sync();
        var media = await SyncedMediaOf(word);
        var rows = (await Rows()).Select(r => r.Id).ToArray();

        ChooseFolder(folder);
        await Sync();
        await Sync();

        (await MediaOf(_fwLite, word)).Should().Be(media);
        (await MediaOf(_fwData, word)).Should().Be(media);
        (await Rows()).Select(r => r.Id).Should().BeEquivalentTo(rows);
        (await Rows()).Should().OnlyContain(r => r.Revision == 1);
        (await Resources()).Should().BeEquivalentTo(rows);
    }

    [Theory]
    [InlineData(UserFolder)]
    [InlineData(@"C:\Users\somebody\Media")]
    [InlineData(@"D:\Media")]
    [InlineData(@"\\office\media")]
    public async Task ARecordingAndAPictureFromFwLite_ReachFieldWorksAndStay(string folder)
    {
        var word = AddWordInFieldWorks("word");
        ChooseFolder(folder);
        await Sync();
        var setting = Cache.LangProject.LinkedFilesRootDir;

        var recording = await Upload("AudioVisual", "new.wav");
        var picture = await Upload("Pictures", "nü.png");
        var entry = (await _fwLite.GetEntry(word))!;
        var changed = entry.Copy();
        changed.CitationForm[AudioWs] = recording.ToString();
        await _fwLite.UpdateEntry(entry, changed);
        await _fwLite.DeletePicture(word, entry.Senses[0].Id, entry.Senses[0].Pictures[0].Id);
        await _fwLite.CreatePicture(word, entry.Senses[0].Id, new Picture { Id = Guid.NewGuid(), MediaUri = picture });
        for (var i = 0; i < 2; i++)
        {
            await Sync();
            (await MediaOf(_fwLite, word)).Should().Be((recording.ToString(), picture.ToString()));
            (await MediaOf(_fwData, word)).Should().Be((recording.ToString(), picture.ToString()));
        }

        // relative to the folder, so that FieldWorks finds them wherever it is
        var lexEntry = Cache.ServiceLocator.GetInstance<ILexEntryRepository>().GetObject(word);
        lexEntry.CitationForm.get_String(AudioWsHandle).Text.Should().Be($"{recording.FileId}/new.wav");
        lexEntry.SensesOS[0].PicturesOS.Single().PictureFileRA.InternalPath.Normalize().Should().Be($"Pictures/{picture.FileId}/nü.png");
        Cache.LangProject.LinkedFilesRootDir.Should().Be(setting, "it is the user's setting");
    }

    [Fact]
    public async Task TwoPicturesOfOneFile_ShareItsObjectInFieldWorks()
    {
        var word = AddWordInFieldWorks("word");
        ChooseFolder(UserFolder);
        await Sync();
        var (_, picture) = await SyncedMediaOf(word);
        var entry = (await _fwLite.GetEntry(word))!;

        await _fwLite.CreatePicture(word, entry.Senses[0].Id, new Picture { Id = Guid.NewGuid(), MediaUri = new MediaUri(picture) });
        await Sync();

        var pictures = Cache.ServiceLocator.GetInstance<ILexEntryRepository>().GetObject(word).SensesOS[0].PicturesOS;
        pictures.Should().HaveCount(2);
        pictures[1].PictureFileRA.Should().BeSameAs(pictures[0].PictureFileRA, "FieldWorks deletes a file with its object's last picture");
    }

    [Fact]
    public async Task WhatIsRemovedInFieldWorks_IsRemovedInFwLite()
    {
        var word = AddWordInFieldWorks("word");
        ChooseFolder(UserFolder);
        await Sync();
        await SyncedMediaOf(word);

        RemoveMediaInFieldWorks(word);
        await Sync();

        (await MediaOf(_fwLite, word)).Should().Be((null, null));
    }

    /// <summary>What the server did to projects before it ignored the setting</summary>
    [Fact]
    public async Task LostLinks_ComeBackWithTheNextSync()
    {
        var word = AddWordInFieldWorks("word");
        await Sync();
        ChooseFolder(UserFolder);
        var entry = (await _fwLite.GetEntry(word))!;
        var broken = entry.Copy();
        broken.CitationForm[AudioWs] = MediaUri.NotFoundString;
        await _fwLite.UpdateEntry(entry, broken);
        var picture = entry.Senses[0].Pictures[0];
        await _fwLite.UpdatePicture(word, entry.Senses[0].Id, picture, new Picture { Id = picture.Id, Order = picture.Order, MediaUri = MediaUri.NotFound });
        await Get<LexBoxDbContext>().Files.Where(f => f.ProjectId == _projectId).ExecuteDeleteAsync();
        foreach (var resource in await Resources()) await Get<LcmMediaService>().DeleteResource(resource);
        await Get<ProjectSnapshotService>().RegenerateProjectSnapshot(_fwLite, _fwDataProject, keepBackup: false);

        await Sync();

        var media = await SyncedMediaOf(word);
        (await MediaOf(_fwData, word)).Should().Be(media);
        (await Resources()).Should().HaveCount(2);
    }

    [Theory, InlineData(false), InlineData(true)]
    public async Task FilesThatVanishWithTheirLinksLeft_KeepThem(bool folderElsewhere)
    {
        // FieldWorks offers to move the files to the new folder. Then Send/Receive deletes them in the repository.
        var word = AddWordInFieldWorks("wörd"); // FieldWorks stores links as NFD
        await Sync();
        var media = await SyncedMediaOf(word);
        if (folderElsewhere) ChooseFolder(UserFolder);

        Directory.Move(LinkedFiles, LinkedFiles + "-moved");
        await Sync();
        (await MediaOf(_fwLite, word)).Should().Be(media);

        // from now on the folder isn't empty
        await Upload("AudioVisual", "new.wav");
        await Sync();
        (await MediaOf(_fwLite, word)).Should().Be(media);
        (await MediaOf(_fwData, word)).Should().Be(media);
        (await Resources()).Should().Contain([new MediaUri(media.Recording).FileId, new MediaUri(media.Picture).FileId]);

        // the files come back
        foreach (var folder in new[] { "AudioVisual", "Pictures" })
        foreach (var file in Directory.GetFiles(Path.Combine(LinkedFiles + "-moved", folder)))
        {
            Directory.CreateDirectory(Path.Combine(LinkedFiles, folder));
            File.Move(file, Path.Combine(LinkedFiles, folder, Path.GetFileName(file)));
        }
        await Sync();
        // as new files, because a device may have uploaded the old ones meanwhile
        var back = await SyncedMediaOf(word);
        (await MediaOf(_fwData, word)).Should().Be(back);
        (await Rows()).Where(r => back.Recording.EndsWith($"{r.Id}") || back.Picture.EndsWith($"{r.Id}")).Should().HaveCount(2).And.OnlyContain(r => r.Revision == 1);
    }

    /// <summary>FieldWorks asks what to do with the files. When they stay where they are, pictures get the full path of that computer.</summary>
    [Theory]
    [InlineData(@"C:\ProgramData\SIL\FieldWorks\Projects\Our words\LinkedFiles\Pictures\word.png")]
    [InlineData(@"D:\words\linkedfiles\Pictures\word.png")]
    [InlineData(@"\\office\projects\words\LinkedFiles\Pictures\word.png")]
    [InlineData("/home/somebody/words/LinkedFiles/Pictures/word.png")]
    public async Task APictureThatStaysInTheProjectsFolder_KeepsItsLink(string fullPath)
    {
        var word = AddWordInFieldWorks("word");
        await Sync();
        var media = await SyncedMediaOf(word);

        ChooseFolder(@"E:\Media");
        SetPathLikeWindows(word, fullPath);
        await Sync();
        var entry = (await _fwLite.GetEntry(word))!;
        var captioned = entry.Senses[0].Pictures[0].Copy();
        captioned.Caption["en"] = new RichString("from FW Lite", "en");
        await _fwLite.UpdatePicture(word, entry.Senses[0].Id, entry.Senses[0].Pictures[0], captioned);
        await Sync();

        (await MediaOf(_fwLite, word)).Should().Be(media);
        (await MediaOf(_fwData, word)).Should().Be(media);
        FieldWorksPicture(word).Caption.get_String(Cache.DefaultAnalWs).Text.Should().Be("from FW Lite");
        FieldWorksPicture(word).PictureFileRA.InternalPath.Should().Be(fullPath.Replace('\\', '/'), "FieldWorks needs it");

        // the folder is the usual one again, the file vanishes, and the picture stays
        ChooseFolder(LinkedFiles);
        File.Delete(Path.Combine(LinkedFiles, "Pictures", "word.png"));
        await Sync();
        (await MediaOf(_fwLite, word)).Should().Be(media);
    }

    [Fact]
    public async Task APictureFromAnyOtherFolder_HasNoFile()
    {
        var word = AddWordInFieldWorks("word");
        SetPathLikeWindows(word, @"C:\Users\somebody\Pictures\word.png");

        await Sync();

        (await MediaOf(_fwLite, word)).Picture.Should().Be(MediaUri.NotFoundString);
    }

    /// <summary>What the server did with a Windows path before it ignored the setting: it deleted the files, and then the merge failed</summary>
    [Fact]
    public async Task DeletedFilesWhoseLinksAreLeft_ComeBackWithTheNextSync()
    {
        var word = AddWordInFieldWorks("word");
        await Sync();
        var before = await SyncedMediaOf(word);
        ChooseFolder(@"C:\Users\somebody\Media");
        await Get<LexBoxDbContext>().Files.Where(f => f.ProjectId == _projectId).ExecuteDeleteAsync();
        foreach (var resource in await Resources()) await Get<LcmMediaService>().DeleteResource(resource);

        await Sync();

        var media = await SyncedMediaOf(word);
        media.Should().NotBe(before);
        (await MediaOf(_fwData, word)).Should().Be(media);
        (await Resources()).Should().BeEquivalentTo([new MediaUri(media.Recording).FileId, new MediaUri(media.Picture).FileId]);
    }

    /// <summary>Everywhere that FW Lite shows recordings</summary>
    [Theory]
    [InlineData("lexeme form")]
    [InlineData("gloss")]
    [InlineData("definition")]
    [InlineData("example")]
    [InlineData("translation")]
    [InlineData("caption")]
    [InlineData("part of speech")]
    public async Task AVanishedRecording_KeepsItsLink(string field)
    {
        var word = AddWordInFieldWorks("word");
        var recording = Path.Combine(LinkedFiles, "AudioVisual", "other.wav");
        File.WriteAllText(recording, "other");
        EditInFieldWorks(() =>
        {
            var services = Cache.ServiceLocator;
            var entry = services.GetInstance<ILexEntryRepository>().GetObject(word);
            var sense = entry.SensesOS[0];
            var example = services.GetInstance<ILexExampleSentenceFactory>().Create();
            sense.ExamplesOS.Add(example);
            var translation = services.GetInstance<ICmTranslationFactory>().Create(example, services.GetInstance<ICmPossibilityRepository>().GetObject(CmPossibilityTags.kguidTranFreeTranslation));
            var partOfSpeech = services.GetInstance<IPartOfSpeechFactory>().Create();
            Cache.LangProject.PartsOfSpeechOA.PossibilitiesOS.Add(partOfSpeech);
            partOfSpeech.Name.set_String(Cache.DefaultAnalWs, "noun");
            IMultiAccessorBase text = field switch
            {
                "lexeme form" => entry.LexemeFormOA.Form,
                "gloss" => sense.Gloss,
                "definition" => sense.Definition,
                "example" => example.Example,
                "translation" => translation.Translation,
                "caption" => sense.PicturesOS[0].Caption,
                _ => partOfSpeech.Name
            };
            text.set_String(AudioWsHandle, "other.wav");
        });
        await Sync();
        var row = (await Rows()).Single(r => r.Filename.EndsWith("other.wav"));

        File.Delete(recording);
        await Sync();

        (await Rows()).Select(r => r.Id).Should().Contain(row.Id);
        (await Resources()).Should().Contain(row.Id);
    }

    [Fact]
    public async Task FilesThatVanishWithTheirLinksLeft_KeepThem_InCategoriesPronunciationsAndCustomFields()
    {
        foreach (var name in new[] { "noun.wav", "said.wav", "custom.wav", "unused.wav" })
            await File.WriteAllTextAsync(Path.Combine(LinkedFiles, "AudioVisual", name), name);
        var word = AddWordInFieldWorks("word");
        var noun = Guid.NewGuid();
        var customField = new FieldDescription(Cache) { Class = LexSenseTags.kClassId, Name = "recorded", Type = CellarPropertyType.MultiUnicode, WsSelector = WritingSystemServices.kwsVernAnals };
        EditInFieldWorks(() =>
        {
            customField.UpdateCustomField();
            var services = Cache.ServiceLocator;
            services.GetInstance<IPartOfSpeechFactory>().Create(noun, Cache.LangProject.PartsOfSpeechOA).Name.set_String(AudioWsHandle, "noun.wav");
            var entry = services.GetInstance<ILexEntryRepository>().GetObject(word);
            Cache.DomainDataByFlid.SetMultiStringAlt(entry.SensesOS[0].Hvo, customField.Id, AudioWsHandle, TsStringUtils.MakeString("custom.wav", AudioWsHandle));
            var pronunciation = services.GetInstance<ILexPronunciationFactory>().Create();
            entry.PronunciationsOS.Add(pronunciation);
            var media = services.GetInstance<ICmMediaFactory>().Create();
            pronunciation.MediaFilesOS.Add(media);
            var folder = DomainObjectServices.FindOrCreateFolder(Cache, LangProjectTags.kflidMedia, CmFolderTags.LocalMedia);
            media.MediaFileRA = DomainObjectServices.FindOrCreateFile(folder, Path.Combine(LinkedFiles, "AudioVisual", "said.wav"));
        });
        await Sync();
        var recording = (await _fwLite.GetPartOfSpeech(noun))!.Name[AudioWs];
        recording.Should().NotBe(MediaUri.NotFoundString);

        Directory.Delete(Path.Combine(LinkedFiles, "AudioVisual"), true);
        await Sync();

        (await _fwLite.GetPartOfSpeech(noun))!.Name[AudioWs].Should().Be(recording);
        // not said.wav: FW Lite has no recordings of pronunciations, so no device can have it, and no link is lost
        (await Rows()).Select(r => Path.GetFileName(r.Filename)).Should()
            .BeEquivalentTo("word.png", "word.wav", "noun.wav", "custom.wav");
    }

    /// <summary>FieldWorks stores every link as NFD, and finds the file under either spelling</summary>
    [Theory]
    [InlineData(NormalizationForm.FormD, NormalizationForm.FormC, false)]
    [InlineData(NormalizationForm.FormD, NormalizationForm.FormC, true)]
    [InlineData(NormalizationForm.FormC, NormalizationForm.FormD, false)]
    [InlineData(NormalizationForm.FormC, NormalizationForm.FormD, true)]
    public async Task AFileThatComesBackInAnotherSpelling_IsTheSameFile(NormalizationForm before, NormalizationForm after, bool wasAway)
    {
        var word = AddWordInFieldWorks("wörd".Normalize(before));
        await Sync();
        var media = await SyncedMediaOf(word);

        var files = Directory.GetFiles(LinkedFiles, "*", SearchOption.AllDirectories);
        files.Should().HaveCount(2);
        foreach (var file in files) File.Move(file, file + ".away");
        if (wasAway) await Sync();
        foreach (var file in files) File.Move(file + ".away", Path.Combine(Path.GetDirectoryName(file)!, Path.GetFileName(file).Normalize(after)));
        foreach (var away in (await Rows()).Where(r => r.Filename.EndsWith(".away"))) await Get<LexBoxDbContext>().Files.Where(f => f.Id == away.Id).ExecuteDeleteAsync();
        await Sync();

        var back = await SyncedMediaOf(word);
        if (!wasAway) back.Should().Be(media);
        // one that was away comes back as a new file, because a device may have uploaded the old one meanwhile
        var rows = (await Rows()).Where(r => back.Recording.EndsWith($"{r.Id}") || back.Picture.EndsWith($"{r.Id}")).ToArray();
        rows.Should().HaveCount(2).And.OnlyContain(r => r.Revision == 1);
        rows.Should().OnlyContain(r => File.Exists(Get<MediaFileService>().FilePath(r)));
    }

    /// <summary>Two files whose names differ only in their spelling</summary>
    [Fact]
    public async Task WhenOneOfTwoSpellingsIsDeleted_TheLinkTakesTheOther()
    {
        var word = AddWordInFieldWorks("wörd".Normalize(NormalizationForm.FormD));
        foreach (var file in Directory.GetFiles(LinkedFiles, "*", SearchOption.AllDirectories))
            File.Copy(file, Path.Combine(Path.GetDirectoryName(file)!, Path.GetFileName(file).Normalize(NormalizationForm.FormC)));
        await Sync();
        (await Rows()).Should().HaveCount(4);

        foreach (var file in Directory.GetFiles(LinkedFiles, "*", SearchOption.AllDirectories).Where(f => !Path.GetFileName(f).IsNormalized(NormalizationForm.FormC)))
            File.Delete(file);
        await Sync();

        var (recording, picture) = await SyncedMediaOf(word);
        var rows = await Rows();
        rows.Select(r => new MediaUri(r.Id, "localhost").ToString()).Should().BeEquivalentTo(recording, picture);
        rows.Should().OnlyContain(r => File.Exists(Get<MediaFileService>().FilePath(r)));
    }

    [Theory, InlineData(false), InlineData(true)]
    public async Task FilesThatAreDeletedInFieldWorks_AreGone(bool theOnlyOnes)
    {
        var word = AddWordInFieldWorks("word");
        ChooseFolder(@"%proj%\LinkedFiles"); // the usual one, as Windows writes it
        var other = theOnlyOnes ? (Guid?)null : AddWordInFieldWorks("other");
        await Sync();
        await SyncedMediaOf(word);

        RemoveMediaInFieldWorks(word);
        File.Delete(Path.Combine(LinkedFiles, "AudioVisual", "word.wav"));
        File.Delete(Path.Combine(LinkedFiles, "Pictures", "word.png"));
        if (theOnlyOnes) Directory.Delete(LinkedFiles, true); // Mercurial keeps no empty folders
        await Sync();

        (await MediaOf(_fwLite, word)).Should().Be((null, null));
        (await Rows()).Should().HaveCount(theOnlyOnes ? 0 : 2);
        (await Resources()).Should().HaveCount(theOnlyOnes ? 0 : 2);
        if (other is not null) await SyncedMediaOf(other.Value);
    }
}
