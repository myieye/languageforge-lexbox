using MiniLcm.Models;
using SIL.LCModel;
using SyncChecks.GeneratedProjects;
using SyncChecks.Projects;
using SyncChecks.RawFwData;
using Xunit.Abstractions;

namespace SyncChecks.Footprint;

public class PictureTests(ITestOutputHelper output) : FootprintTests(output)
{
    private const string Vernacular = "qaa-x-alpha";

    [Fact]
    public Task Caption_EditedInFwLite() => Check(SyncedProject.Untidy, files =>
    {
        var entry = files.Entry("pictures with gaps");
        var picture = files.Owned(files.Senses(entry)[0], "Pictures")[1];
        return new()
        {
            InFwLite = api => api.EditEntry(entry, e => e.Senses[0].Pictures.Single(p => p.Id == picture.Guid).Caption[Vernacular] = new RichString("edited", Vernacular)),
            Edited = new(picture.Id, $"Picture.Caption[{Vernacular}]", "edited"),
            Expected = [new(picture.Id, $"CmPicture.Caption[{Vernacular}]", "edited")],
        };
    });

    [Fact]
    public Task Picture_MovedToAnotherSenseInFlex() => Check(SyncedProject.Untidy, files =>
    {
        var from = files.Senses(files.Entry("pictures with gaps"))[0];
        var to = files.Senses(files.Entry("translations"))[0];
        var pictures = from.References("Pictures");
        return new()
        {
            InFlex = flex => flex.Get<ILexSense>(to.Id).PicturesOS.Add(flex.Get<ICmPicture>(pictures[1])),
            Edited = new(pictures[1], "CmPicture.(owner)", to.Id),
            Expected =
            [
                new(pictures[1], "Picture.(owner)", to.Id),
                new(from.Id, "Sense.Pictures", pictures[0]),
                new(to.Id, "Sense.Pictures", pictures[1]),
            ],
            StoredChanges = new Dictionary<string, int> { ["CreateSensePictureChange"] = 1, ["RemoveSensePictureChange"] = 1 },
        };
    });

    [Fact]
    public Task Caption_EditedInFlex() => Check(SyncedProject.Untidy, files =>
    {
        var picture = files.Senses(files.Entry("pictures with gaps"))[0].References("Pictures")[1];
        return new()
        {
            InFlex = flex => flex.Set(flex.Get<ICmPicture>(picture), "Caption", (Vernacular, "edited")),
            Edited = new(picture, $"CmPicture.Caption[{Vernacular}]", "edited"),
            Expected = [new(picture, $"Picture.Caption[{Vernacular}]", "edited")],
            StoredChanges = new Dictionary<string, int> { ["UpdateSensePictureChange"] = 1 },
        };
    });

    /// <summary>The first picture has no file yet, so it gets the one of the second.</summary>
    [Fact]
    public Task File_ChosenInFwLite() => Check(SyncedProject.Untidy, files =>
    {
        var entry = files.Entry("pictures with gaps");
        var pictures = files.Owned(files.Senses(entry)[0], "Pictures");
        var file = pictures[1].References("PictureFile")[0];
        return new()
        {
            FirstInFlex = AddMissingFile,
            InFwLite = api => api.EditEntry(entry, e => e.Senses[0].Pictures[0].MediaUri = e.Senses[0].Pictures[1].MediaUri),
            Edited = new(pictures[0].Id, "Picture.MediaUri", FwLiteFile(files, file)),
            Expected = [new(pictures[0].Id, "CmPicture.PictureFile", file)],
        };
    });

    [Fact]
    public Task File_ChosenInFlex() => Check(SyncedProject.Untidy, files =>
    {
        var pictures = files.Owned(files.Senses(files.Entry("pictures with gaps"))[0], "Pictures");
        var file = pictures[1].References("PictureFile")[0];
        return new()
        {
            InFlex = flex => flex.Get<ICmPicture>(pictures[0].Id).PictureFileRA = flex.Get<ICmFile>(file),
            Edited = new(pictures[0].Id, "CmPicture.PictureFile", file),
            Expected = [new(pictures[0].Id, "Picture.MediaUri", FwLiteFile(files, file))],
            StoredChanges = new Dictionary<string, int> { ["UpdateSensePictureChange"] = 1 },
        };
    });

    [Fact]
    public Task Picture_CreatedInFwLite() => Check(SyncedProject.Untidy, files =>
    {
        var (entry, sense) = (files.Entry("translations"), files.Senses(files.Entry("translations"))[0]);
        var source = files.Entry("pictures with gaps");
        var file = files.Owned(files.Senses(source)[0], "Pictures")[1].References("PictureFile")[0];
        var id = Guid.NewGuid();
        return new()
        {
            ChosenIds = [id],
            FirstInFlex = AddMissingFile,
            InFwLite = async api => await api.CreatePicture(entry.Guid, sense.Guid, new()
            {
                Id = id,
                MediaUri = (await api.GetEntry(source.Guid))!.Senses[0].Pictures[1].MediaUri,
                Caption = { [Vernacular] = new RichString("new", Vernacular) },
            }),
            Edited = new($"{id}", "Picture.(created)", sense.Id),
            Expected =
            [
                new(sense.Id, "LexSense.Pictures", $"{id}"),
                new($"{id}", "CmPicture.(created)", sense.Id),
                new($"{id}", $"CmPicture.Caption[{Vernacular}]", "new"),
                new($"{id}", "CmPicture.PictureFile", file),
            ],
        };
    });

    [Fact]
    public Task Picture_CreatedInFlex() => Check(SyncedProject.Untidy, files =>
    {
        var sense = files.Senses(files.Entry("translations"))[0].Id;
        var file = files.Owned(files.Senses(files.Entry("pictures with gaps"))[0], "Pictures")[1].References("PictureFile")[0];
        return new()
        {
            InFlex = flex =>
            {
                var picture = flex.Create<ICmPicture>(flex.Get<ILexSense>(sense), "Pictures");
                flex.Set(picture, "Caption", (Vernacular, "new"));
                picture.PictureFileRA = flex.Get<ICmFile>(file);
            },
            Edited = new("new CmPicture", "CmPicture.(created)", sense),
            Expected =
            [
                new(sense, "Sense.Pictures", "new Picture"),
                new("new Picture", "Picture.(created)", sense),
                new("new Picture", $"Picture.Caption[{Vernacular}]", "new"),
                new("new Picture", "Picture.MediaUri", FwLiteFile(files, file)),
            ],
            StoredChanges = new Dictionary<string, int> { ["CreateSensePictureChange"] = 1 },
        };
    });

    [Fact]
    public Task Picture_DeletedInFwLite() => Check(SyncedProject.Untidy, files =>
    {
        var entry = files.Entry("pictures with gaps");
        var sense = files.Senses(entry)[0];
        var pictures = sense.References("Pictures");
        return new()
        {
            InFwLite = api => api.DeletePicture(entry.Guid, sense.Guid, Guid.Parse(pictures[0])),
            Edited = new(pictures[0], "Picture.(deleted)", sense.Id),
            Expected = [new(pictures[0], "CmPicture.(deleted)", sense.Id), new(sense.Id, "LexSense.Pictures", pictures[1])],
        };
    });

    [Fact]
    public Task Picture_DeletedInFlex() => Check(SyncedProject.Untidy, files =>
    {
        var sense = files.Senses(files.Entry("pictures with gaps"))[0];
        var pictures = sense.References("Pictures");
        return new()
        {
            InFlex = flex => flex.Get<ICmPicture>(pictures[0]).Delete(),
            Edited = new(pictures[0], "CmPicture.(deleted)", sense.Id),
            Expected = [new(pictures[0], "Picture.(deleted)", sense.Id), new(sense.Id, "Sense.Pictures", pictures[1])],
            StoredChanges = new Dictionary<string, int> { ["RemoveSensePictureChange"] = 1 },
        };
    });

    [Fact]
    public Task Pictures_ReorderedInFwLite() => Check(SyncedProject.Untidy, files =>
    {
        var entry = files.Entry("pictures with gaps");
        var sense = files.Senses(entry)[0];
        var pictures = sense.References("Pictures");
        return new()
        {
            InFwLite = api => api.MovePicture(entry.Guid, sense.Guid, Guid.Parse(pictures[1]), new(null, Guid.Parse(pictures[0]))),
            Edited = new(sense.Id, "Sense.Pictures", $"{pictures[1]} {pictures[0]}"),
            Expected = [new(sense.Id, "LexSense.Pictures", $"{pictures[1]} {pictures[0]}")],
        };
    });

    [Fact]
    public Task Pictures_ReorderedInFlex() => Check(SyncedProject.Untidy, files =>
    {
        var sense = files.Senses(files.Entry("pictures with gaps"))[0];
        var pictures = sense.References("Pictures");
        return new()
        {
            InFlex = flex => flex.Get<ILexSense>(sense.Id).PicturesOS.Insert(0, flex.Get<ICmPicture>(pictures[1])),
            Edited = new(sense.Id, "LexSense.Pictures", $"{pictures[1]} {pictures[0]}"),
            Expected = [new(sense.Id, "Sense.Pictures", $"{pictures[1]} {pictures[0]}")],
            StoredChanges = new Dictionary<string, int> { ["ReorderSensePictureChange"] = 1 },
        };
    });

    // liblcm reuses a file only if it is in the folder that FLEx keeps pictures in, and exists on disk
    internal static void AddMissingFile(ProjectEditor flex)
    {
        var folder = flex.Cache.LangProject.PicturesOC.First();
        flex.Set(folder, "Name", ("en", CmFolderTags.LocalPictures));
        var path = folder.FilesOC.First().AbsoluteInternalPath;
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, "picture");
    }

    private static string FwLiteFile(RawProject files, string file) => ReferencedMediaAdapter.UriOf(files.Objects[file].Value("InternalPath")).ToString();
}
