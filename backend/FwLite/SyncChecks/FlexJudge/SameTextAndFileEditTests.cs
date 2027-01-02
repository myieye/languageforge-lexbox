using MiniLcm;
using MiniLcm.Media;
using MiniLcm.Models;
using SIL.LCModel;
using SIL.LCModel.Core.KernelInterfaces;
using SyncChecks.Footprint;
using SyncChecks.GeneratedProjects;
using SyncChecks.Projects;
using SyncChecks.RawFwData;
using Xunit.Abstractions;

namespace SyncChecks.FlexJudge;

/// <summary>Files, and texts with more than letters in them</summary>
public class SameTextAndFileEditTests(ITestOutputHelper output) : SameEditComparison(output)
{
    /// <summary>
    /// MoveOrCopyFilesController copies a file under its own name, next to those of its kind.
    /// Two files of one name are different on purpose: FLEx asks whether to overwrite the first, FwLite gives the second a free name.
    /// In a synced project FwHeadless stores the files.
    /// </summary>
    [Fact]
    [Compares(nameof(IMiniLcmApi.SaveFile), nameof(IMiniLcmApi.CreatePicture))]
    public Task Files_Saved() => Check(SyncedProject.Untidy, (flex, files) =>
    {
        const string photo = "new photo.jpg", recording = "caf\u00e9.wav";
        var vernacular = files.Vernacular[0];
        var entries = files.PlainEntries()[..2];
        // the second one picks the file that is there now
        foreach (var entry in entries)
        {
            var path = SaveInFlex("Pictures", photo);
            var picture = flex.Create<ICmPicture>(flex.Get<ILexEntry>(entry.Id).SensesOS[0], "Pictures");
            picture.UpdatePicture(path, flex.Text("caption", vernacular), CmFolderTags.DefaultPictureFolder, flex.Ws(vernacular));
        }
        SaveInFlex("AudioVisual", recording);
        flex.Set(flex.Get<ILexEntry>(entries[0].Id).LexemeFormOA, "Form", (Audio, recording));
        var pictureIds = entries.Select(e => flex.Get<ILexEntry>(e.Id).SensesOS[0].PicturesOS[^1].Guid).ToArray();
        return async api =>
        {
            foreach (var (entry, id) in entries.Zip(pictureIds))
            {
                await api.CreatePicture(entry.Guid, files.Senses(entry)[0].Guid, new()
                {
                    Id = id,
                    MediaUri = await Save(api, photo, "image/jpeg"),
                    Caption = { [vernacular] = new RichString("caption", vernacular) },
                });
            }
            var uri = await Save(api, recording, "audio/wav");
            await SetLexemeForm(api, entries[0].Guid, Audio, uri.ToString());
        };

        string SaveInFlex(string folder, string name)
        {
            var path = Path.Combine(flex.Cache.LangProject.LinkedFilesRootDir, folder, name);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, name);
            return path;
        }

        static async Task<MediaUri> Save(IMiniLcmApi api, string name, string mimeType)
        {
            var saved = await api.SaveFile(new MemoryStream(System.Text.Encoding.UTF8.GetBytes(name)), new(name, mimeType));
            return saved.MediaUri ?? throw new InvalidOperationException($"{saved.Result} {saved.ErrorMessage}");
        }
    }, first: flex =>
    {
        PictureTests.AddMissingFile(flex);
        AddAudio(flex);
    }, onlyInFieldWorksProject: true);

    /// <summary>
    /// A picture with a file of its own. One that shares its file is different on purpose:
    /// FLEx then changes the file of all of them, FwLite only that of the edited one.
    /// </summary>
    [Fact]
    [Compares(nameof(IMiniLcmApi.UpdatePicture))]
    public Task PictureFile_Replaced()
    {
        Guid[] ids = [];
        return Check(SyncedProject.Untidy, (flex, files) =>
        {
            var pictures = ids.Select(id => flex.Get<ILexEntry>($"{id}").SensesOS[0].PicturesOS[0]).ToArray();
            pictures[0].UpdatePicture(pictures[1].PictureFileRA.AbsoluteInternalPath, null, CmFolderTags.LocalPictures, 0);
            return async api =>
            {
                var other = (await api.GetEntry(ids[1]))!.Senses[0].Pictures[0];
                var sense = (await api.GetEntry(ids[0]))!.Senses[0];
                var after = sense.Pictures[0].Copy();
                after.MediaUri = other.MediaUri;
                await api.UpdatePicture(ids[0], sense.Id, sense.Pictures[0], after);
            };
        }, first: flex =>
        {
            PictureTests.AddMissingFile(flex);
            var entries = flex.Cache.LangProject.LexDbOA.Entries.Where(e => e.SensesOS.Count > 0 && e.SensesOS[0].PicturesOS.Count == 0).OrderBy(e => e.Guid).Take(2).ToArray();
            ids = [.. entries.Select(e => e.Guid)];
            foreach (var (entry, name) in entries.Zip(["old.jpg", "new.jpg"]))
            {
                var path = Path.Combine(flex.Cache.LangProject.LinkedFilesRootDir, "Pictures", name);
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                File.WriteAllText(path, name);
                flex.Create<ICmPicture>(entry.SensesOS[0], "Pictures").UpdatePicture(path, null, CmFolderTags.LocalPictures, 0);
            }
        });
    }

    /// <summary>
    /// Typed into the empty field of a word without one, FLEx makes a root (SetMorphTypeToRoot).
    /// Markers typed into a field of the edit screen stay in the text. Only the dialog for a new word reads them, and so does that of FwLite (morph-type-markers.ts).
    /// </summary>
    [Fact]
    [Compares(nameof(IMiniLcmApi.UpdateEntry))]
    public Task LexemeForm_Typed()
    {
        Guid[] ids = [];
        return Check(SyncedProject.Untidy, (flex, files) =>
        {
            var vernacular = files.Vernacular[0];
            string[] typed = ["first", "-ness", "-ness"];
            foreach (var (id, text) in ids.Zip(typed))
            {
                var entry = flex.Get<ILexEntry>($"{id}");
                if (entry.LexemeFormOA is null) flex.Create<IMoStemAllomorph>(entry, "LexemeForm").MorphTypeRA = flex.Get<IMoMorphType>($"{MoMorphTypeTags.kguidMorphRoot}");
                flex.Set(entry.LexemeFormOA!, "Form", (vernacular, text));
            }
            return async api =>
            {
                foreach (var (id, text) in ids.Zip(typed)) await SetLexemeForm(api, id, vernacular, text);
            };
        }, first: flex =>
        {
            var entries = flex.Cache.LangProject.LexDbOA.Entries.Where(e => e.LexemeFormOA?.MorphTypeRA?.Guid == MoMorphTypeTags.kguidMorphStem
                && e.AlternateFormsOS.Count == 0 && e.EntryRefsOS.Count == 0 && !e.ReferringObjects.OfType<ILexEntryRef>().Any()).OrderBy(e => e.Guid).Take(3).ToArray();
            ids = [.. entries.Select(e => e.Guid)];
            entries[0].LexemeFormOA = null;
            entries[1].LexemeFormOA = null;
        });
    }

    /// <summary>Text typed into, before and after formatting that is there, which FLEx's screens can make and FwLite keeps</summary>
    [Fact]
    [Compares(nameof(IMiniLcmApi.UpdateEntry), nameof(IMiniLcmApi.UpdateSense))]
    public Task FormattedTexts_Edited()
    {
        Guid[] ids = [];
        return Check(SyncedProject.Untidy, (flex, files) =>
        {
            var (vernacular, analysis) = (files.Vernacular[0], files.Analysis[0]);
            var entry = flex.Get<ILexEntry>($"{ids[0]}");
            var note = entry.Comment.get_String(flex.Ws(analysis)).GetBldr();
            note.Replace(0, 0, "new ", note.get_Properties(0));
            note.Replace(note.Length, note.Length, " end", note.get_Properties(note.RunCount - 1));
            entry.Comment.set_String(flex.Ws(analysis), note.GetString());
            var definition = entry.SensesOS[0].Definition.get_String(flex.Ws(analysis)).GetBldr();
            // the word in another language is deleted
            definition.Replace(6, 11, "", null);
            entry.SensesOS[0].Definition.set_String(flex.Ws(analysis), definition.GetString());
            // a line break and a tab, as pasted
            flex.Set(entry, "LiteralMeaning", (analysis, "one\u2028two\tthree"));
            return async api =>
            {
                await api.EditEntry(ids[0], e =>
                {
                    var spans = e.Note[analysis].Spans;
                    spans[0] = spans[0] with { Text = "new " + spans[0].Text };
                    spans[^1] = spans[^1] with { Text = spans[^1].Text + " end" };
                    e.LiteralMeaning[analysis] = new RichString("one\u2028two\tthree", analysis);
                });
                var before = (await api.GetEntry(ids[0]))!.Senses[0];
                var after = before.Copy();
                after.Definition[analysis].Spans.RemoveAll(s => s.Ws == vernacular);
                await api.UpdateSense(ids[0], before, after);
            };
        }, first: flex =>
        {
            var (vernacular, analysis) = (flex.Cache.DefaultVernWs, flex.Cache.DefaultAnalWs);
            var entry = flex.Cache.LangProject.LexDbOA.Entries.Where(e => e.SensesOS.Count > 0).MinBy(e => e.Guid)!;
            ids = [entry.Guid];
            var note = SIL.LCModel.Core.Text.TsStringUtils.MakeString("bold link coloured", analysis).GetBldr();
            note.SetIntPropValues(0, 4, (int)FwTextPropType.ktptBold, (int)FwTextPropVar.ktpvEnum, (int)FwTextToggleVal.kttvForceOn);
            note.SetStrPropValue(5, 9, (int)FwTextPropType.ktptObjData, $"{(char)FwObjDataTypes.kodtExternalPathName}https://example.org");
            note.SetStrPropValue(5, 9, (int)FwTextPropType.ktptNamedStyle, "Hyperlink");
            note.SetIntPropValues(10, 18, (int)FwTextPropType.ktptForeColor, (int)FwTextPropVar.ktpvDefault, 0x0000FF);
            entry.Comment.set_String(analysis, note.GetString());
            var definition = SIL.LCModel.Core.Text.TsStringUtils.MakeString("about other word", analysis).GetBldr();
            definition.SetIntPropValues(6, 11, (int)FwTextPropType.ktptWs, 0, vernacular);
            entry.SensesOS[0].Definition.set_String(analysis, definition.GetString());
        });
    }

    /// <summary>Without the check of EditEntry: the word can get a morph type too, and a file name is stored decomposed.</summary>
    private static async Task SetLexemeForm(IMiniLcmApi api, Guid id, string ws, string text)
    {
        var before = (await api.GetEntry(id))!;
        var after = before.Copy();
        after.LexemeForm[ws] = text;
        await api.UpdateEntry(before, after);
    }

    private const string Audio = "en-Zxxx-x-audio";

    /// <summary>The button for a voice in FLEx's writing system dialog</summary>
    private static void AddAudio(ProjectEditor flex)
    {
        var container = flex.Cache.ServiceLocator.WritingSystems;
        flex.Cache.ServiceLocator.WritingSystemManager.GetOrSet(Audio, out var audio);
        container.VernacularWritingSystems.Add(audio);
        container.CurrentVernacularWritingSystems.Add(audio);
    }
}
