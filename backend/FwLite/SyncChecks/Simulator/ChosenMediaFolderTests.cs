using System.Reflection;
using System.Xml.Linq;
using LexCore.Entities;
using MiniLcm.Media;
using MiniLcm.Models;
using SIL.LCModel;
using SIL.LCModel.Core.KernelInterfaces;
using SIL.LCModel.Core.WritingSystems;

namespace SyncChecks.Simulator;

/// <summary>
/// A FLEx user chooses a folder on another drive for the linked files. FLEx asks whether to move the files there or to leave them,
/// and then gives the pictures a full path.
/// </summary>
public class ChosenMediaFolderTests : IAsyncLifetime
{
    private const string Audio = "seh-Zxxx-x-audio";
    private const string Chosen = @"D:\Media";
    private const int Word = 1;
    private const int OtherWord = 2;
    private Simulation _simulation = null!;
    private FwLiteUser _fwLite = null!;
    private FlexUser _flex = null!;
    private FlexUser _colleague = null!;

    public async Task InitializeAsync()
    {
        _simulation = await Simulation.Start();
        _fwLite = await _simulation.AddFwLiteUser("FwLite");
        _flex = await _simulation.AddFlexUser("x");
        _flex.Edit(cache =>
        {
            cache.ServiceLocator.WritingSystemManager.GetOrSet(Audio, out CoreWritingSystemDefinition audio);
            if (!cache.LangProject.VernacularWritingSystems.Contains(audio)) cache.LangProject.AddToCurrentVernacularWritingSystems(audio);
            AddMedia(cache, Word, "word");
        });
        await SyncAll();
        _colleague = await _simulation.AddFlexUser("colleague");
    }

    public async Task DisposeAsync() => await _simulation.DisposeAsync();

    [Theory, InlineData(false), InlineData(true)]
    public async Task LinksAndFilesSurvive_ThereAndBack(bool filesMove)
    {
        var before = await MediaOf(Word);
        before.Recording.Should().NotBeNull().And.NotBe(MediaUri.NotFoundString);
        before.Picture.Should().NotBeNull().And.NotBe(MediaUri.NotFoundString);
        var folder = "";
        _flex.Edit(cache =>
        {
            folder = Path.Combine(cache.ProjectId.ProjectFolder, "LinkedFiles");
            cache.LangProject.LinkedFilesRootDir = Chosen;
            if (!filesMove) Picture(cache, Word).Caption.set_String(Ws(cache, "en"), "left"); // so that the file is written again
            if (!filesMove) SetPath(Picture(cache, Word).PictureFileRA, @"C:\ProgramData\SIL\FieldWorks\Projects\Words\LinkedFiles\Pictures\word.png");
        });
        if (filesMove) Directory.Move(folder, folder + "-moved");
        await SyncAll();
        await SyncAll();
        (await MediaOf(Word)).Should().Be(before);

        // FwLite adds files meanwhile
        var recording = await Upload("AudioVisual", "new.wav");
        var picture = await Upload("Pictures", "new.png");
        await _fwLite.Edit(OtherWord, e => e.CitationForm[Audio] = recording.ToString());
        await _fwLite.Api.CreatePicture(SimulatedProject.EntryId(OtherWord), SimulatedProject.SenseId(OtherWord, 0), new Picture { Id = Guid.NewGuid(), MediaUri = picture });
        await SyncAll();
        await SyncAll();
        (await MediaOf(OtherWord)).Should().Be((recording.ToString(), picture.ToString()));
        (await MediaOf(Word)).Should().Be(before);

        // Everybody has them, in the project's folder, and the setting is still the user's
        await _colleague.SendReceive();
        _colleague.Edit(cache =>
        {
            cache.Entry(OtherWord).CitationForm.get_String(Ws(cache, Audio)).Text.Should().Be($"{recording.FileId}/new.wav");
            Picture(cache, OtherWord).PictureFileRA.InternalPath.Should().Be($"Pictures/{picture.FileId}/new.png");
            File.Exists(Path.Combine(cache.ProjectId.ProjectFolder, "LinkedFiles", "AudioVisual", $"{recording.FileId}", "new.wav")).Should().BeTrue();
            File.Exists(Path.Combine(cache.ProjectId.ProjectFolder, "LinkedFiles", "Pictures", $"{picture.FileId}", "new.png")).Should().BeTrue();
            cache.LangProject.LinkedFilesRootDir.Should().Be(Chosen.Replace('\\', '/'));
        });

        // And back
        _flex.Edit(cache =>
        {
            cache.LangProject.LinkedFilesRootDir = folder;
            if (!filesMove) SetPath(Picture(cache, Word).PictureFileRA, "Pictures/word.png");
            if (filesMove)
                foreach (var file in new[] { "AudioVisual/word.wav", "Pictures/word.png" })
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(Path.Combine(folder, file))!);
                    File.Move(Path.Combine(folder + "-moved", file), Path.Combine(folder, file));
                }
        });
        await SyncAll();
        await SyncAll();
        var after = await MediaOf(Word);
        foreach (var uri in new[] { after.Recording!, after.Picture!, recording.ToString(), picture.ToString() })
            (await _simulation.Server.HasFile(new MediaUri(uri).FileId)).Should().BeTrue(uri);
        (await MediaOf(OtherWord)).Should().Be((recording.ToString(), picture.ToString()));

        // What is deleted now goes
        _flex.Edit(cache =>
        {
            cache.Entry(Word).CitationForm.set_String(Ws(cache, Audio), (string?)null);
            cache.Sense(Word, 0).PicturesOS.Clear();
        });
        File.Delete(Path.Combine(folder, "AudioVisual", "word.wav"));
        File.Delete(Path.Combine(folder, "Pictures", "word.png"));
        await SyncAll();
        (await MediaOf(Word)).Should().Be((null, null));
        foreach (var uri in new[] { after.Recording!, after.Picture! })
            (await _simulation.Server.HasFile(new MediaUri(uri).FileId)).Should().BeFalse();
        (await MediaOf(OtherWord)).Should().Be((recording.ToString(), picture.ToString()));
    }

    private async Task SyncAll()
    {
        await _fwLite.Sync();
        await _flex.SendReceive();
        (await _simulation.Server.Merge()).Error.Should().BeNull();
        await _fwLite.Sync();
        await _flex.SendReceive();
    }

    private async Task<MediaUri> Upload(string folder, string name) => await _simulation.Server.Upload(folder, name);

    private static int Ws(LcmCache cache, string id) => cache.WritingSystemFactory.GetWsFromStr(id);

    private static ICmPicture Picture(LcmCache cache, int entry) => cache.Sense(entry, 0).PicturesOS.Single();

    private static void AddMedia(LcmCache cache, int entry, string name)
    {
        var folder = Path.Combine(cache.ProjectId.ProjectFolder, "LinkedFiles");
        Directory.CreateDirectory(Path.Combine(folder, "AudioVisual"));
        Directory.CreateDirectory(Path.Combine(folder, "Pictures"));
        File.WriteAllText(Path.Combine(folder, "AudioVisual", $"{name}.wav"), name);
        File.WriteAllText(Path.Combine(folder, "Pictures", $"{name}.png"), name);
        cache.Entry(entry).CitationForm.set_String(Ws(cache, Audio), $"{name}.wav");
        var picture = cache.ServiceLocator.GetInstance<ICmPictureFactory>().Create();
        cache.Sense(entry, 0).PicturesOS.Add(picture);
        picture.UpdatePicture(Path.Combine(folder, "Pictures", $"{name}.png"), null, CmFolderTags.LocalPictures, 0);
    }

    private static void SetPath(ICmFile file, string path) =>
        file.GetType().GetProperty("InternalPath_Generated", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(file, path);

    private async Task<(string? Recording, string? Picture)> MediaOf(int entry)
    {
        var word = (await _fwLite.Api.GetEntry(SimulatedProject.EntryId(entry)))!;
        return (word.CitationForm.Values.TryGetValue(Audio, out var recording) ? recording : null,
            word.Senses.Single(s => s.Id == SimulatedProject.SenseId(entry, 0)).Pictures.SingleOrDefault()?.MediaUri.ToString());
    }
}
