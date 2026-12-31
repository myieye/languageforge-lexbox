using MiniLcm;
using MiniLcm.Models;
using MiniLcm.SyncHelpers;
using SIL.LCModel;
using SIL.LCModel.Core.KernelInterfaces;
using SIL.LCModel.Core.Text;
using SyncChecks.Checks;
using SyncChecks.GeneratedProjects;
using SyncChecks.Projects;
using SyncChecks.RawFwData;
using Xunit.Abstractions;

namespace SyncChecks.Footprint;

/// <summary>Undoing in FwLite what FLEx already has</summary>
public class WholeProjectUndoTests(ITestOutputHelper output) : WholeProjectTests(output)
{
    /// <summary>What FwLite doesn't know of a deleted word is gone for good. The restored one must not take anything from other words.</summary>
    [Theory]
    [InlineData("stem")]
    [InlineData("complex form")]
    [InlineData("variant")]
    public Task Word_RestoredAfterItsDeletionWasSynced(string kind) => Check(files =>
    {
        var word = kind switch
        {
            "complex form" => HiddenData.ComplexForm(files),
            "variant" => HiddenData.Variant(files),
            _ => HiddenData.Stems(files)[0],
        };
        return new()
        {
            About = [word.Id],
            FirstInFwLite = api => api.DeleteEntry(word.Guid),
            InFwLiteProject = fwLite => fwLite.RestoreEntry(word.Guid),
            Edited = null,
            Expected = null,
            Differences = _ => files.Senses(word).SelectMany(s => ReversalsOf(files, s)).Select(r => InSync(r, "Senses", "new LexSense", RestoredReversal)),
        };
    }, $"{nameof(Word_RestoredAfterItsDeletionWasSynced)}({kind})");

    [Fact]
    public Task CombinedMeanings_UndoneBeforeTheSync() => Check(files =>
    {
        var words = HiddenData.Stems(files)[..2];
        return Edit([], async api =>
        {
            await Combine(api, words);
            await api.UndoMergeEntries(words[0].Guid);
        });
    });

    [Fact]
    public Task CombinedMeanings_UndoneAfterTheSync() => Check(files =>
    {
        var words = HiddenData.Stems(files)[..2];
        return Edit(words, api => api.UndoMergeEntries(words[0].Guid)) with
        {
            FirstInFwLite = api => Combine(api, words),
            Differences = merged =>
            [
                .. WholeProjectWordTests.TakenApart(files, merged, words[0], words[1], files.Senses(words[0])[1..]),
                .. ReversalsOf(files, files.Senses(words[0])[0]).Select(r => InSync(r, "Senses", "new LexSense", RestoredReversal)),
            ],
        };
    });

    /// <summary>
    /// A limit, not a wish: FLEx joined the two meanings, and only it knows which words in texts belonged to which of them.
    /// So those of the meaning that comes back stay with the other one.
    /// </summary>
    [Fact]
    public async Task CombinedMeanings_UndoneAfterTheSync_LeaveTheWordsInTextsBehind()
    {
        await using var workspace = new Workspace();
        var (fwLite, flex) = await SyncedProject.Sena3WithHiddenData.CopyTo(workspace);
        var files = flex.ReadFiles();
        var words = HiddenData.Stems(files)[..2];
        var (back, other) = (files.Senses(words[0])[0], files.Senses(words[1])[0]);
        var before = WordsWith(files, "Sense", back.Id).Select(w => w.Id).ToArray();
        before.Should().NotBeEmpty();
        await Combine(fwLite.UserApi, words);
        await SyncStep.Run(fwLite, flex);

        await fwLite.UserApi.UndoMergeEntries(words[0].Guid);
        await SyncStep.Run(fwLite, flex);

        var after = flex.ReadFiles();
        after.Senses(after.Objects[words[0].Id]).Select(s => s.Id).Should().Contain(back.Id);
        before.Select(id => after.Objects[id].References("Sense").Single()).Should().AllBe(other.Id);
        // Whatever they name fits together
        before.Select(id => after.Objects[id].References("Msa").Single()).Should().AllBe(after.Objects[other.Id].References("MorphoSyntaxAnalysis").Single());
    }

    private const string RestoredReversal = "FLEx unlinked the meaning, and the sync links it again to the reversal entries that FwLite kept for it";

    private static async Task Combine(IMiniLcmApi api, RawObject[] words)
    {
        var (source, target) = (await Read(api, words[0]), await Read(api, words[1]));
        await api.MergeEntries(source, target, target.Copy(), new Dictionary<Guid, Guid> { [source.Senses[0].Id] = target.Senses[0].Id });
    }
}

/// <summary>Items that other things in the project use</summary>
public class WholeProjectDeletedItemTests(ITestOutputHelper output) : WholeProjectTests(output)
{
    /// <summary>The project only has the main one, which nobody can delete. Some words, senses and examples aren't in the new one.</summary>
    [Fact]
    public Task Publication_Deleted() => Check(files =>
    {
        var words = HiddenData.Stems(files)[..2];
        var publication = Guid.NewGuid();
        return new()
        {
            About = [$"{publication}"],
            FirstInFlex = flex =>
            {
                var created = flex.Cache.ServiceLocator.GetInstance<ICmPossibilityFactory>().Create(publication, flex.Cache.LangProject.LexDbOA.PublicationTypesOA);
                flex.Set(created, "Name", (files.Analysis[0], "new"));
                foreach (var entry in words.Select(w => flex.Get<ILexEntry>(w.Id)))
                {
                    entry.DoNotPublishInRC.Add(created);
                    entry.DoNotShowMainEntryInRC.Add(created);
                    entry.SensesOS[0].DoNotPublishInRC.Add(created);
                    entry.SensesOS[0].ExamplesOS[0].DoNotPublishInRC.Add(created);
                }
            },
            InFwLite = api => api.DeletePublication(publication),
            Edited = null,
            Expected = null,
            ControlInFlex = flex => flex.Get<ICmPossibility>($"{publication}").Delete(),
        };
    });

    [Fact]
    public Task ComplexFormType_Deleted() => Check(files =>
    {
        var type = files.Objects[files.Owned(HiddenData.ComplexForm(files), "EntryRefs")[0].References("ComplexEntryTypes")[0]];
        return Edit([type], api => api.DeleteComplexFormType(type.Guid)) with { ControlInFlex = flex => flex.Get<ILexEntryType>(type.Id).Delete() };
    });

    /// <summary>FLEx protects all that it comes with, and then the type comes back, see VariantSyncTests</summary>
    [Fact]
    public Task VariantType_Deleted() => Check(files =>
    {
        var type = files.Objects[files.Owned(HiddenData.Variant(files), "EntryRefs")[0].References("VariantEntryTypes")[0]];
        return Edit([type], api => api.DeleteVariantType(type.Guid)) with
        {
            FirstInFlex = flex => flex.Get<ILexEntryType>(type.Id).IsProtected = false,
            ControlInFlex = flex => flex.Get<ILexEntryType>(type.Id).Delete(),
            Differences = _ => KeptItemsBelow(files, type, (RawObject.VariantClass, "VariantEntryTypes")),
        };
    });
}

public class WholeProjectWritingSystemTests(ITestOutputHelper output) : WholeProjectTests(output)
{
    [Theory]
    [InlineData(WritingSystemType.Vernacular)]
    [InlineData(WritingSystemType.Analysis)]
    public Task WritingSystem_EditedAndMoved(WritingSystemType type) => Check(files =>
    {
        var ids = type == WritingSystemType.Vernacular ? files.Vernacular : files.Analysis;
        return Edit([files.LangProject, .. files.All(RawProject.WritingSystemClass).Where(w => ids.Any(w.Id.Contains))], async api =>
        {
            await api.UpdateWritingSystem(ids[^1], type, new UpdateObjectInput<WritingSystem>().Set(ws => ws.Abbreviation, "edited").Set(ws => ws.Font, "Arial"));
            if (ids.Length > 2) await api.MoveWritingSystem(ids[^1], type, new(ids[0], ids[1]));
        }) with
        {
            ControlInFlex = flex =>
            {
                var project = flex.Cache.ServiceLocator.WritingSystems;
                var current = type == WritingSystemType.Vernacular ? project.CurrentVernacularWritingSystems : project.CurrentAnalysisWritingSystems;
                var ws = current[^1];
                ws.Abbreviation = "edited";
                ws.DefaultFont = new SIL.WritingSystems.FontDefinition("Arial");
                if (ids.Length <= 2) return;
                current.Remove(ws);
                current.Insert(1, ws);
            },
            Differences = _ =>
            {
                const string fonts = "special/external-resources", why = "In its file liblcm leaves the mark for the default on the old font, and notes the new one in the settings of this user only";
                var file = files.Objects[$"WritingSystemStore/{ids[^1]}.ldml"];
                var old = file.Parts[new(fonts)].Descendants().Single(e => e.Name.LocalName == "font").Attribute("name")!.Value;
                return
                [
                    InSync(file, fonts, WritingSystemTests.OnlyFont("Arial"), why),
                    OnlyInFlex(file, fonts, WritingSystemTests.OnlyFont(old).Replace("</external", "<font name=\"Arial\" /></external"), why),
                ];
            },
        };
    }, $"{nameof(WritingSystem_EditedAndMoved)}({type})");
}

public class WholeProjectRecordingTests(ITestOutputHelper output) : WholeProjectTests(output)
{
    private const string Audio = "seh-Zxxx-x-audio";

    /// <summary>One word gets the recording of another one, the second loses its own, and the third is merged into a fourth.</summary>
    [Fact]
    public Task Recordings_ReplacedRemovedAndMerged() => Check(files =>
    {
        var words = HiddenData.Stems(files)[..4];
        return Edit(words, async api =>
        {
            var other = (await Read(api, words[2])).CitationForm[Audio];
            await api.EditEntry(words[0], e => e.CitationForm[Audio] = other);
            await api.EditEntry(words[1], e => e.CitationForm.Values.Remove(Audio));
            var (source, target) = (await Read(api, words[2]), await Read(api, words[3]));
            await api.MergeEntries(source, target, target.Copy());
        }) with
        {
            FirstInFlex = flex => AddRecordings(flex, words),
            ControlInFlex = flex =>
            {
                flex.Set(flex.Get<ILexEntry>(words[0].Id), "CitationForm", (Audio, "word2.wav"));
                flex.Set(flex.Get<ILexEntry>(words[1].Id), "CitationForm", (Audio, ""));
                flex.Get<ILexEntry>(words[3].Id).MergeObject(flex.Get<ILexEntry>(words[2].Id), true);
            },
            Differences = files => [.. ChosenTexts(files.Objects[words[2].Id], files.Objects[words[3].Id]), .. CustomTexts(files.Objects[words[2].Id], files.Objects[words[3].Id])],
        };
    });

    private static void AddRecordings(ProjectEditor flex, RawObject[] words)
    {
        var project = flex.Cache.ServiceLocator.WritingSystems;
        flex.Cache.ServiceLocator.WritingSystemManager.GetOrSet(Audio, out var audio);
        project.VernacularWritingSystems.Add(audio);
        project.CurrentVernacularWritingSystems.Add(audio);
        var folder = Path.Combine(flex.Cache.LangProject.LinkedFilesRootDir, "AudioVisual");
        Directory.CreateDirectory(folder);
        var files = flex.Create<ICmFolder>(flex.Cache.LangProject, "Media");
        foreach (var (i, entry) in words.Select(w => flex.Get<ILexEntry>(w.Id)).Index())
        {
            var path = Path.Combine(folder, $"word{i}.wav");
            File.WriteAllBytes(path, [1, 2, 3]);
            flex.Set(entry, "CitationForm", (Audio, $"word{i}.wav"));
            flex.Set(entry.LexemeFormOA, "Form", (Audio, $"word{i}.wav"));
            flex.Set(entry.SensesOS[0].ExamplesOS[0], "Example", (Audio, $"word{i}.wav"));
            // The recording of a pronunciation is a file object of its own, which FwLite doesn't show
            var file = flex.Create<ICmFile>(files, "Files");
            file.InternalPath = Path.Combine("AudioVisual", $"word{i}.wav");
            flex.Create<ICmMedia>(entry.PronunciationsOS[^1], "MediaFiles").MediaFileRA = file;
        }
    }
}

/// <summary>The notebook of a project can have links to words, which are text for liblcm</summary>
public class WholeProjectNotebookTests(ITestOutputHelper output) : WholeProjectTests(output)
{
    [Fact]
    public Task LinkedWords_MergedMovedAndDeleted() => Check(files =>
    {
        var words = HiddenData.Stems(files)[..4];
        var moved = files.Senses(words[3])[0];
        return Edit(words, async api =>
        {
            var (source, target) = (await Read(api, words[0]), await Read(api, words[1]));
            await api.MergeEntries(source, target, target.Copy());
            await api.MoveSense(target.Id, moved.Guid, new BetweenPosition((await Read(api, words[1])).Senses[^1].Id, null), MoveKind.Reparent);
            await api.DeleteEntry(words[2].Guid);
        }) with
        {
            FirstInFlex = flex => AddRecord(flex, files, [.. words, moved]),
            ControlInFlex = flex =>
            {
                var target = flex.Get<ILexEntry>(words[1].Id);
                target.MergeObject(flex.Get<ILexEntry>(words[0].Id), true);
                target.SensesOS.Insert(target.SensesOS.Count, flex.Get<ILexSense>(moved.Id));
                flex.Get<ILexEntry>(words[2].Id).Delete();
            },
            Differences = _ => [.. ChosenTexts(words[0], words[1]), .. CustomTexts(words[0], words[1])],
        };
    });

    private static void AddRecord(ProjectEditor flex, RawProject files, RawObject[] linked)
    {
        var project = flex.Cache.LangProject;
        var notebook = project.ResearchNotebookOA ?? flex.Create<IRnResearchNbk>(project, "ResearchNotebook");
        var record = flex.Create<IRnGenericRec>(notebook, "Records");
        record.Title = flex.Text("notes about words", files.Analysis[0]);
        record.TextRA = flex.Cache.ServiceLocator.GetInstance<ITextRepository>().AllInstances().OrderBy(t => t.Guid).First();
        var description = flex.Create<IStText>(record, "Description");
        foreach (var target in linked)
        {
            var link = flex.Text("a word", files.Analysis[0]).GetBldr();
            link.SetStrPropValue(0, link.Length, (int)FwTextPropType.ktptObjData, (char)FwObjDataTypes.kodtExternalPathName + $"silfw://localhost/link?database=this%24&tool=lexiconEdit&guid={target.Id}&tag=");
            var paragraph = flex.Create<IStTxtPara>(description, "Paragraphs");
            paragraph.Contents = link.GetString();
        }
    }
}
